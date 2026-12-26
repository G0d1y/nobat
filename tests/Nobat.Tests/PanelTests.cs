using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nobat.Booking;
using Nobat.Data;

namespace Nobat.Tests;

public class PanelTests(App app) : IClassFixture<App>
{
    private static Task<JsonElement[]?> DayAsync(HttpClient client, DateOnly day) =>
        client.GetFromJsonAsync<JsonElement[]>($"/api/panel/day?date={day:yyyy-MM-dd}");

    [Fact]
    public async Task Staff_see_only_their_own_day_and_the_owner_sees_everyone()
    {
        var day = App.WorkDay(3);
        var guest = app.CreateClient();
        await app.BookAsync(guest, Calendar.ToUtc(day, new(9, 0)), staffId: 1);
        await app.BookAsync(guest, Calendar.ToUtc(day, new(9, 0)), staffId: 2);
        var owner = await app.LoginAsync("mina");
        var staff = await app.LoginAsync("negar");

        var all = (await DayAsync(owner, day))!;
        var mine = (await DayAsync(staff, day))!;

        Assert.Equal(2, all.Length);
        Assert.Equal("نگار", Assert.Single(mine).GetProperty("staff").GetString());
        int other = all.First(a => a.GetProperty("staff").GetString() == "مینا").GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.NotFound, (await staff.PostAsync($"/api/panel/appointments/{other}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/panel/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/panel/me")).StatusCode);
    }

    [Fact]
    public async Task Another_business_sees_and_changes_nothing()
    {
        var day = App.WorkDay(5);
        await app.BookAsync(app.CreateClient(), Calendar.ToUtc(day, new(9, 0)));
        int id = (await DayAsync(await app.LoginAsync("mina"), day))![0].GetProperty("id").GetInt32();
        var stranger = app.CreateClient();
        (await stranger.PostAsJsonAsync("/api/account/register",
            new { businessName = "سالن دیگر", slug = "other", name = "رعنا", username = "rana", password = "rana12345" })).EnsureSuccessStatusCode();

        Assert.Empty((await DayAsync(stranger, day))!);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync($"/api/panel/appointments/{id}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PutAsJsonAsync("/api/panel/staff/1/hours", Array.Empty<object>())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.DeleteAsync("/api/panel/services/1")).StatusCode);
    }

    [Fact]
    public async Task Owner_sets_up_a_business_and_a_customer_can_book_it()
    {
        var owner = app.CreateClient();
        (await owner.PostAsJsonAsync("/api/account/register",
            new { businessName = "آرایشگاه نو", slug = "new-salon", name = "آرش", username = "arash", password = "arash1234" })).EnsureSuccessStatusCode();
        (await owner.PostAsJsonAsync("/api/panel/services", new { name = "اصلاح", minutes = 30, price = 200000 })).EnsureSuccessStatusCode();
        var settings = await owner.GetFromJsonAsync<JsonElement>("/api/panel/settings");
        int staffId = settings.GetProperty("staff")[0].GetProperty("id").GetInt32(), serviceId = settings.GetProperty("services")[0].GetProperty("id").GetInt32();
        var day = App.WorkDay(7);

        Task<HttpResponseMessage> Hours(params (string Start, string End)[] hours) => owner.PutAsJsonAsync($"/api/panel/staff/{staffId}/hours",
            hours.Select(h => new { day = day.DayOfWeek.ToString(), start = h.Start, end = h.End }));
        Assert.Equal(HttpStatusCode.BadRequest, (await Hours(("09:00:00", "12:00:00"), ("11:00:00", "13:00:00"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Hours(("10:00:00", "11:00:00"))).StatusCode);

        var times = await owner.GetFromJsonAsync<DateTime[]>($"/api/b/new-salon/times?serviceId={serviceId}&staffId={staffId}&date={day:yyyy-MM-dd}");
        Assert.Equal(3, times!.Length);
    }

    [Fact]
    public async Task Month_report_matches_a_count_by_hand()
    {
        await using (var db = app.Db())
        {
            void Add(int day, AppointmentStatus status, int price) => db.Appointments.Add(new Appointment
            {
                BusinessId = 1, StaffId = 2, ServiceId = 1, CustomerName = "x", Phone = App.NewPhone(), Price = price, Status = status,
                StartUtc = Calendar.PersianMonth(1404, 2).From.AddDays(day), EndUtc = Calendar.PersianMonth(1404, 2).From.AddDays(day).AddHours(1),
                CancelKey = Guid.NewGuid().ToString("N")
            });
            Add(0, AppointmentStatus.Booked, 100);
            Add(30, AppointmentStatus.Booked, 250);
            Add(5, AppointmentStatus.NoShow, 100);
            Add(6, AppointmentStatus.Cancelled, 100);
            Add(-1, AppointmentStatus.Booked, 999);
            Add(31, AppointmentStatus.Booked, 999);
            await db.SaveChangesAsync();
        }

        var row = Assert.Single((await (await app.LoginAsync("mina")).GetFromJsonAsync<JsonElement[]>("/api/panel/report?year=1404&month=2"))!);

        Assert.Equal(2, row.GetProperty("done").GetInt32());
        Assert.Equal(1, row.GetProperty("noShow").GetInt32());
        Assert.Equal(1, row.GetProperty("cancelled").GetInt32());
        Assert.Equal(350, row.GetProperty("income").GetInt64());
    }

    [Theory]
    [InlineData("panel")]
    [InlineData("demo")]
    public async Task Address_in_use_is_refused(string slug) =>
        Assert.Equal(HttpStatusCode.Conflict, (await app.CreateClient().PostAsJsonAsync("/api/account/register",
            new { businessName = "x", slug, name = "x", username = "user_" + slug, password = "long-enough" })).StatusCode);

    [Fact]
    public async Task Wrong_password_is_refused()
    {
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await app.CreateClient().PostAsJsonAsync("/api/account/login", new { username = "mina", password = "wrong-one" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await app.CreateClient().PostAsJsonAsync("/api/account/login", new { username = "nobody", password = "wrong-one" })).StatusCode);
    }
}
