using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nobat.Data;
using Nobat.Panel;
using Nobat.Sms;

namespace Nobat.Booking;

public record PhoneRequest([property: RegularExpression(@"^09\d{9}$", ErrorMessage = "شماره موبایل درست نیست")] string Phone);

public record BookRequest(int ServiceId, int StaffId, DateTime Start,
    [property: Required, StringLength(60, MinimumLength = 2, ErrorMessage = "نام باید ۲ تا ۶۰ حرف باشد")] string Name,
    [property: RegularExpression(@"^09\d{9}$", ErrorMessage = "شماره موبایل درست نیست")] string Phone,
    [property: Required, StringLength(6)] string Code);

// Everything a customer can do. No account needed: the phone number is checked with a code.
public static class BookingEndpoints
{
    private const int MaxOpenBookings = 3, MaxDaysAhead = 60;

    public static void MapBooking(this WebApplication app)
    {
        var api = app.MapGroup("/api").RequireRateLimiting("public");

        api.MapGet("/b/{slug}", async (string slug, NobatDb db) =>
        {
            if (await db.Businesses.AsNoTracking().FirstOrDefaultAsync(b => b.Slug == slug) is not { } business) return Results.NotFound();
            return Results.Ok(new
            {
                business.Name,
                business.CancelHours,
                Services = await db.Services.Where(s => s.BusinessId == business.Id && s.Active).OrderBy(s => s.Id)
                    .Select(s => new { s.Id, s.Name, s.Minutes, s.Price }).ToListAsync(),
                Staff = await db.Staff.Where(s => s.BusinessId == business.Id && db.WorkingHours.Any(w => w.StaffId == s.Id))
                    .OrderBy(s => s.Id).Select(s => new { s.Id, s.Name }).ToListAsync()
            });
        });

        api.MapGet("/b/{slug}/times", async (string slug, int serviceId, int staffId, DateOnly date, NobatDb db) =>
            await FreeAsync(db, slug, serviceId, staffId, date) is { } found ? Results.Ok(found.Free) : Results.NotFound());

        api.MapPost("/b/{slug}/code", async (string slug, PhoneRequest request, NobatDb db, PhoneCodeService codes) =>
        {
            if (!await db.Businesses.AnyAsync(b => b.Slug == slug)) return Results.NotFound();
            return await codes.SendAsync(request.Phone)
                ? Results.NoContent()
                : Results.Problem(title: "کد قبلی را همین حالا فرستادیم؛ یک دقیقه صبر کن", statusCode: 429);
        }).RequireRateLimiting("code");

        api.MapPost("/b/{slug}/bookings", BookAsync);

        api.MapGet("/bookings/{key}", async (string key, NobatDb db) =>
        {
            var found = await (from a in db.Appointments
                               join b in db.Businesses on a.BusinessId equals b.Id
                               join s in db.Services on a.ServiceId equals s.Id
                               join p in db.Staff on a.StaffId equals p.Id
                               where a.CancelKey == key
                               select new { Business = b.Name, b.CancelHours, Service = s.Name, Staff = p.Name, a.StartUtc, a.Status }).FirstOrDefaultAsync();
            return found is null ? Results.NotFound() : Results.Ok(found);
        });

        api.MapPost("/bookings/{key}/cancel", async (string key, NobatDb db, IHubContext<PanelHub> hub) =>
        {
            if (await db.Appointments.FirstOrDefaultAsync(a => a.CancelKey == key) is not { } appointment) return Results.NotFound();
            int hours = await db.Businesses.Where(b => b.Id == appointment.BusinessId).Select(b => b.CancelHours).SingleAsync();
            if (appointment.StartUtc < DateTime.UtcNow.AddHours(hours))
                return Results.Problem(title: "برای لغو دیر شده است؛ لطفاً تماس بگیر", statusCode: 409);
            await SetStatusAsync(db, hub, appointment, AppointmentStatus.Cancelled);
            return Results.NoContent();
        });
    }

    private static async Task<(Service Service, List<DateTime> Free)?> FreeAsync(NobatDb db, string slug, int serviceId, int staffId, DateOnly date)
    {
        var now = DateTime.UtcNow;
        var service = await (from b in db.Businesses
                             join s in db.Services on b.Id equals s.BusinessId
                             join p in db.Staff on b.Id equals p.BusinessId
                             where b.Slug == slug && s.Id == serviceId && s.Active && p.Id == staffId
                             select s).AsNoTracking().FirstOrDefaultAsync();
        if (service is null) return null;
        if (date > DateOnly.FromDateTime(Calendar.ToLocal(now)).AddDays(MaxDaysAhead)) return (service, []);

        var (from, to) = Calendar.Day(date);
        var hours = await db.WorkingHours.AsNoTracking().Where(w => w.StaffId == staffId && w.Day == date.DayOfWeek).ToListAsync();
        var taken = await db.BookedSlots.Where(s => s.StaffId == staffId && s.StartUtc >= from && s.StartUtc < to).Select(s => s.StartUtc).ToListAsync();
        return (service, Calendar.FreeStarts(date, service.Minutes, hours, taken.ToHashSet(), now));
    }

    private static async Task<IResult> BookAsync(string slug, BookRequest request, NobatDb db, PhoneCodeService codes,
        ISmsSender sms, IHubContext<PanelHub> hub, HttpRequest http, ILogger<BookRequest> logger)
    {
        DateTime start = request.Start.ToUniversalTime(), now = DateTime.UtcNow;
        if (await FreeAsync(db, slug, request.ServiceId, request.StaffId, DateOnly.FromDateTime(Calendar.ToLocal(start))) is not { } found)
            return Results.NotFound();
        if (!found.Free.Contains(start)) return Taken();
        if (!await codes.CountTryAsync(request.Phone)) return WrongCode();

        var appointment = new Appointment
        {
            BusinessId = found.Service.BusinessId, StaffId = request.StaffId, ServiceId = found.Service.Id, Price = found.Service.Price,
            CustomerName = request.Name.Trim(), Phone = request.Phone, StartUtc = start, EndUtc = start.AddMinutes(found.Service.Minutes),
            CancelKey = RandomNumberGenerator.GetHexString(32, lowercase: true),
            RemindAtUtc = start.AddHours(-24) > now ? start.AddHours(-24) : start.AddHours(-2) > now ? start.AddHours(-2) : null
        };
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            // Using the code locks its row, so two bookings of one phone run one after the other and the limit below holds.
            if (!await codes.UseAsync(request.Phone, request.Code)) return WrongCode();
            if (await db.Appointments.CountAsync(a => a.BusinessId == appointment.BusinessId && a.Phone == request.Phone
                    && a.StartUtc > now && a.Status == AppointmentStatus.Booked) >= MaxOpenBookings)
                return Results.Problem(title: "برای هر شماره حداکثر سه نوبت باز می‌شود گرفت", statusCode: 409);
            db.Appointments.Add(appointment);
            await db.SaveChangesAsync();
            db.BookedSlots.AddRange(Calendar.Slots(start, found.Service.Minutes).Select(slot =>
                new BookedSlot { StaffId = request.StaffId, StartUtc = slot, AppointmentId = appointment.Id }));
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException e) when (e.IsDuplicate()) { return Taken(); }
            await transaction.CommitAsync();
        }

        await PanelHub.TellAsync(hub, appointment);
        // The appointment is saved. A broken SMS service must not turn it into an error.
        try { await sms.SendAsync(request.Phone, $"نوبت ثبت شد: {Calendar.Text(start)}\nلغو: {http.Scheme}://{http.Host}/n/{appointment.CancelKey}"); }
        catch (Exception e) { logger.LogError(e, "Confirmation SMS failed"); }
        return Results.Created($"/api/bookings/{appointment.CancelKey}", new { Key = appointment.CancelKey });

        static IResult Taken() => Results.Problem(title: "این ساعت دیگر خالی نیست", statusCode: 409);
        static IResult WrongCode() => Results.Problem(title: "کد اشتباه است یا وقتش تمام شده", statusCode: 400);
    }

    public static async Task SetStatusAsync(NobatDb db, IHubContext<PanelHub> hub, Appointment appointment, AppointmentStatus status)
    {
        // Status and slots change together, or not at all.
        await using var transaction = await db.Database.BeginTransactionAsync();
        int changed = await db.Appointments.Where(a => a.Id == appointment.Id && a.Status == AppointmentStatus.Booked)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.Status, status));
        if (changed == 1 && status == AppointmentStatus.Cancelled)
            await db.BookedSlots.Where(s => s.AppointmentId == appointment.Id).ExecuteDeleteAsync();
        await transaction.CommitAsync();
        if (changed == 1) await PanelHub.TellAsync(hub, appointment);
    }
}
