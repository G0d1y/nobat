using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nobat.Booking;
using Nobat.Data;

namespace Nobat.Panel;

public record LoginRequest([property: Required] string Username, [property: Required] string Password);

public record NewBusiness(
    [property: Required, StringLength(80)] string BusinessName,
    [property: RegularExpression("^[a-z0-9-]{3,40}$", ErrorMessage = "آدرس فقط حرف کوچک انگلیسی، عدد و خط تیره، ۳ تا ۴۰ حرف")] string Slug,
    [property: Required, StringLength(60)] string Name,
    [property: RegularExpression("^[a-zA-Z0-9_.]{3,40}$", ErrorMessage = "نام کاربری انگلیسی، ۳ تا ۴۰ حرف")] string Username,
    [property: Required, StringLength(100, MinimumLength = 8, ErrorMessage = "رمز حداقل ۸ حرف")] string Password);

public record NewStaff(
    [property: Required, StringLength(60)] string Name,
    [property: RegularExpression("^[a-zA-Z0-9_.]{3,40}$", ErrorMessage = "نام کاربری انگلیسی، ۳ تا ۴۰ حرف")] string Username,
    [property: Required, StringLength(100, MinimumLength = 8, ErrorMessage = "رمز حداقل ۸ حرف")] string Password);

public record ServiceEdit(
    [property: Required, StringLength(60)] string Name,
    [property: Range(15, 480)] int Minutes,
    [property: Range(0, 1_000_000_000)] int Price);

public record HourEdit(DayOfWeek Day, TimeOnly Start, TimeOnly End);

public static class PanelEndpoints
{
    public static void MapPanel(this WebApplication app)
    {
        var account = app.MapGroup("/api/account").RequireRateLimiting("login");
        account.MapPost("/register", RegisterAsync);
        account.MapPost("/login", async (LoginRequest request, NobatDb db, IPasswordHasher<Staff> hasher, HttpContext http) =>
        {
            var staff = await db.Staff.FirstOrDefaultAsync(s => s.Username == request.Username);
            // An unknown name takes as long as a wrong password, so names cannot be discovered.
            staff ??= new Staff { Name = "", Username = "", PasswordHash = NobodysHash };
            if (hasher.VerifyHashedPassword(staff, staff.PasswordHash, request.Password) == PasswordVerificationResult.Failed || staff.Id == 0)
                return Results.Problem(title: "نام کاربری یا رمز درست نیست", statusCode: 401);
            await SignInAsync(http, staff);
            return Results.NoContent();
        });
        account.MapPost("/logout", (HttpContext http) => http.SignOutAsync());

        var panel = app.MapGroup("/api/panel").RequireAuthorization();
        panel.MapGet("/me", async (ClaimsPrincipal user, NobatDb db) => await (
            from s in db.Staff
            join b in db.Businesses on s.BusinessId equals b.Id
            where s.Id == user.StaffId()
            select new { s.Name, Owner = s.Role == Role.Owner, Business = b.Name, b.Slug }).SingleAsync());

        panel.MapGet("/day", async (DateOnly date, ClaimsPrincipal user, NobatDb db) =>
        {
            var (from, to) = Calendar.Day(date);
            return await (from a in Mine(db, user)
                          join s in db.Services on a.ServiceId equals s.Id
                          join p in db.Staff on a.StaffId equals p.Id
                          where a.StartUtc >= @from && a.StartUtc < to && a.Status != AppointmentStatus.Cancelled
                          orderby a.StartUtc
                          select new { a.Id, a.CustomerName, a.Phone, a.StartUtc, a.EndUtc, a.Status, Service = s.Name, Staff = p.Name }).ToListAsync();
        });
        panel.MapPost("/appointments/{id:int}/cancel", (int id, ClaimsPrincipal user, NobatDb db, IHubContext<PanelHub> hub) =>
            ChangeAsync(id, AppointmentStatus.Cancelled, user, db, hub));
        panel.MapPost("/appointments/{id:int}/no-show", (int id, ClaimsPrincipal user, NobatDb db, IHubContext<PanelHub> hub) =>
            ChangeAsync(id, AppointmentStatus.NoShow, user, db, hub));

        var owner = panel.MapGroup("").RequireAuthorization(policy => policy.RequireRole(nameof(Role.Owner)));
        owner.MapGet("/report", async (int year, int month, ClaimsPrincipal user, NobatDb db) =>
        {
            if (year is < 1400 or > 1500 || month is < 1 or > 12) return Results.Problem(title: "ماه درست نیست", statusCode: 400);
            var (from, to) = Calendar.PersianMonth(year, month);
            var now = DateTime.UtcNow;
            return Results.Ok(await (from a in db.Appointments
                                     join s in db.Staff on a.StaffId equals s.Id
                                     where a.BusinessId == user.BusinessId() && a.StartUtc >= @from && a.StartUtc < to
                                     group a by new { s.Id, s.Name } into g
                                     orderby g.Key.Id
                                     select new
                                     {
                                         Staff = g.Key.Name,
                                         Done = g.Count(a => a.Status == AppointmentStatus.Booked && a.EndUtc <= now),
                                         Upcoming = g.Count(a => a.Status == AppointmentStatus.Booked && a.EndUtc > now),
                                         NoShow = g.Count(a => a.Status == AppointmentStatus.NoShow),
                                         Cancelled = g.Count(a => a.Status == AppointmentStatus.Cancelled),
                                         Income = g.Sum(a => a.Status == AppointmentStatus.Booked && a.EndUtc <= now ? (long)a.Price : 0)
                                     }).ToListAsync());
        });

        owner.MapGet("/settings", async (ClaimsPrincipal user, NobatDb db) => new
        {
            Services = await db.Services.Where(s => s.BusinessId == user.BusinessId() && s.Active).OrderBy(s => s.Id)
                .Select(s => new { s.Id, s.Name, s.Minutes, s.Price }).ToListAsync(),
            Staff = await db.Staff.Where(s => s.BusinessId == user.BusinessId()).OrderBy(s => s.Id).Select(s => new
            {
                s.Id, s.Name, s.Username,
                Hours = db.WorkingHours.Where(w => w.StaffId == s.Id).Select(w => new { w.Day, w.Start, w.End }).ToList()
            }).ToListAsync()
        });
        owner.MapPost("/services", async (ServiceEdit edit, ClaimsPrincipal user, NobatDb db) =>
        {
            if (edit.Minutes % Calendar.SlotMinutes != 0) return Results.Problem(title: "مدت باید مضرب ۱۵ دقیقه باشد", statusCode: 400);
            db.Services.Add(new Service { BusinessId = user.BusinessId(), Name = edit.Name.Trim(), Minutes = edit.Minutes, Price = edit.Price });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        // Hidden, not deleted: old appointments still point to it.
        owner.MapDelete("/services/{id:int}", async (int id, ClaimsPrincipal user, NobatDb db) =>
            await db.Services.Where(s => s.Id == id && s.BusinessId == user.BusinessId())
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.Active, false)) == 1 ? Results.NoContent() : Results.NotFound());
        owner.MapPost("/staff", async (NewStaff request, ClaimsPrincipal user, NobatDb db, IPasswordHasher<Staff> hasher) =>
        {
            db.Staff.Add(Person(user.BusinessId(), request.Name, request.Username, request.Password, Role.Staff, hasher));
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException e) when (e.IsDuplicate()) { return Results.Problem(title: "این نام کاربری گرفته شده است", statusCode: 409); }
            return Results.NoContent();
        });
        // Replaces the whole week. Appointments that already exist stay as they are.
        owner.MapPut("/staff/{id:int}/hours", async (int id, HourEdit[] hours, ClaimsPrincipal user, NobatDb db) =>
        {
            if (!await db.Staff.AnyAsync(s => s.Id == id && s.BusinessId == user.BusinessId())) return Results.NotFound();
            if (hours.Length > 21 || hours.Any(h => h.End <= h.Start || !Enum.IsDefined(h.Day)
                    || h.Start.Minute % Calendar.SlotMinutes != 0 || h.Start.Second != 0
                    || hours.Any(o => o != h && o.Day == h.Day && o.Start < h.End && h.Start < o.End))
                || hours.Distinct().Count() != hours.Length)
                return Results.Problem(title: "ساعت‌ها درست نیستند یا روی هم افتاده‌اند", statusCode: 400);
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.WorkingHours.Where(w => w.StaffId == id).ExecuteDeleteAsync();
            db.WorkingHours.AddRange(hours.Select(h => new WorkingHour { StaffId = id, Day = h.Day, Start = h.Start, End = h.End }));
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Results.NoContent();
        });
    }

    // Addresses the app itself uses.
    private static readonly string[] OwnAddresses = ["panel", "api", "hub", "assets"];

    private static readonly string NobodysHash = new PasswordHasher<Staff>().HashPassword(null!, Guid.NewGuid().ToString());

    // The one place that decides which appointments a person may touch.
    private static IQueryable<Appointment> Mine(NobatDb db, ClaimsPrincipal user)
    {
        int business = user.BusinessId(), staff = user.StaffId();
        bool owner = user.IsOwner();
        return db.Appointments.Where(a => a.BusinessId == business && (owner || a.StaffId == staff));
    }

    private static async Task<IResult> ChangeAsync(int id, AppointmentStatus status, ClaimsPrincipal user, NobatDb db, IHubContext<PanelHub> hub)
    {
        if (await Mine(db, user).FirstOrDefaultAsync(a => a.Id == id) is not { } appointment) return Results.NotFound();
        if (status == AppointmentStatus.NoShow && appointment.StartUtc > DateTime.UtcNow)
            return Results.Problem(title: "هنوز وقت این نوبت نشده است", statusCode: 409);
        await BookingEndpoints.SetStatusAsync(db, hub, appointment, status);
        return Results.NoContent();
    }

    private static async Task<IResult> RegisterAsync(NewBusiness request, NobatDb db, IPasswordHasher<Staff> hasher, HttpContext http)
    {
        if (OwnAddresses.Contains(request.Slug)) return Results.Problem(title: "این آدرس یا نام کاربری گرفته شده است", statusCode: 409);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var business = new Business { Slug = request.Slug, Name = request.BusinessName.Trim() };
        db.Businesses.Add(business);
        Staff owner;
        try
        {
            await db.SaveChangesAsync();
            db.Staff.Add(owner = Person(business.Id, request.Name, request.Username, request.Password, Role.Owner, hasher));
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException e) when (e.IsDuplicate())
        {
            return Results.Problem(title: "این آدرس یا نام کاربری گرفته شده است", statusCode: 409);
        }
        await transaction.CommitAsync();
        await SignInAsync(http, owner);
        return Results.NoContent();
    }

    private static Staff Person(int businessId, string name, string username, string password, Role role, IPasswordHasher<Staff> hasher)
    {
        var staff = new Staff { BusinessId = businessId, Name = name.Trim(), Username = username, Role = role };
        staff.PasswordHash = hasher.HashPassword(staff, password);
        return staff;
    }

    private static Task SignInAsync(HttpContext http, Staff staff) => http.SignInAsync(new ClaimsPrincipal(new ClaimsIdentity(
        [new("staff", staff.Id.ToString()), new("business", staff.BusinessId.ToString()), new(ClaimTypes.Role, staff.Role.ToString())], "cookie")));
}
