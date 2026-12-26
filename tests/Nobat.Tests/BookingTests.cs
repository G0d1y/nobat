using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nobat.Booking;
using Nobat.Data;
using Nobat.Sms;

namespace Nobat.Tests;

public class BookingTests(App app) : IClassFixture<App>
{
    private readonly HttpClient _client = app.CreateClient();

    private Task<DateTime[]?> TimesAsync(DateOnly day, int staff = 1, int service = 1) =>
        _client.GetFromJsonAsync<DateTime[]>($"/api/b/demo/times?serviceId={service}&staffId={staff}&date={day:yyyy-MM-dd}");

    [Fact]
    public async Task Ten_people_want_the_same_time_and_one_gets_it()
    {
        var start = (await TimesAsync(App.WorkDay(3)))![0];

        var answers = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => app.BookAsync(_client, start)));

        Assert.Equal(1, answers.Count(a => a.StatusCode == HttpStatusCode.Created));
        Assert.Equal(9, answers.Count(a => a.StatusCode == HttpStatusCode.Conflict));
        await using var db = app.Db();
        Assert.Equal(1, await db.Appointments.CountAsync(a => a.StartUtc == start && a.StaffId == 1));
    }

    [Fact]
    public async Task Overlapping_times_are_refused_but_another_person_is_free()
    {
        var day = App.WorkDay(5);
        var nine = Calendar.ToUtc(day, new(9, 0));
        Assert.Equal(HttpStatusCode.Created, (await app.BookAsync(_client, nine)).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await app.BookAsync(_client, nine.AddMinutes(30))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await app.BookAsync(_client, nine.AddMinutes(45))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await app.BookAsync(_client, nine, staffId: 2)).StatusCode);
    }

    [Fact]
    public async Task Time_outside_working_hours_is_refused()
    {
        var day = App.WorkDay(7);
        Assert.Equal(HttpStatusCode.Conflict, (await app.BookAsync(_client, Calendar.ToUtc(day, new(3, 0)))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await app.BookAsync(_client, Calendar.ToUtc(day, new(12, 30)))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await app.BookAsync(_client, Calendar.ToUtc(day, new(9, 5)))).StatusCode);
    }

    [Fact]
    public async Task Cancelling_frees_the_time_again()
    {
        var day = App.WorkDay(9);
        var start = (await TimesAsync(day))![0];
        var booked = await (await app.BookAsync(_client, start)).Content.ReadFromJsonAsync<JsonElement>();
        string key = booked.GetProperty("key").GetString()!;
        Assert.DoesNotContain(start, (await TimesAsync(day))!);

        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"/api/bookings/{key}/cancel", null)).StatusCode);

        Assert.Contains(start, (await TimesAsync(day))!);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.PostAsync("/api/bookings/wrong/cancel", null)).StatusCode);
    }

    [Fact]
    public async Task Late_cancel_is_refused()
    {
        string key = await AddDirectlyAsync(DateTime.UtcNow.AddHours(1), remindAt: null);

        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsync($"/api/bookings/{key}/cancel", null)).StatusCode);
    }

    [Fact]
    public async Task Wrong_code_books_nothing_and_guessing_stops_after_five_tries()
    {
        string phone = App.NewPhone(), code = await app.CodeAsync(_client, phone);
        var start = Calendar.ToUtc(App.WorkDay(11), new(9, 0));
        Task<HttpResponseMessage> Try(string guess) => _client.PostAsJsonAsync("/api/b/demo/bookings",
            new { serviceId = 1, staffId = 1, start, name = "سارا", phone, code = guess });

        for (int i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.BadRequest, (await Try(code == "000000" ? "111111" : "000000")).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await Try(code)).StatusCode);
    }

    [Fact]
    public async Task One_phone_can_hold_three_open_bookings()
    {
        string phone = App.NewPhone();
        var nine = Calendar.ToUtc(App.WorkDay(13), new(9, 0));
        for (int i = 0; i < 3; i++) await AddDirectlyAsync(nine.AddDays(20).AddHours(i), null, phone);

        var fourth = await app.BookAsync(_client, nine, phone: phone);

        Assert.Equal(HttpStatusCode.Conflict, fourth.StatusCode);
    }

    [Fact]
    public async Task Missing_or_wrong_fields_are_refused()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/b/demo/code", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/b/demo/code", new { phone = "123" })).StatusCode);
    }

    [Fact]
    public async Task Reminder_goes_out_once_and_waits_while_the_sms_service_is_down()
    {
        string phone = App.NewPhone();
        await AddDirectlyAsync(DateTime.UtcNow.AddHours(5), DateTime.UtcNow.AddMinutes(-1), phone);
        var down = new Inbox { Broken = true };
        await using (var db = app.Db())
            await Assert.ThrowsAsync<HttpRequestException>(() => ReminderWorker.SendDueAsync(db, down, DateTime.UtcNow));

        var inbox = new Inbox();
        await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
        {
            await using var db = app.Db();
            await ReminderWorker.SendDueAsync(db, inbox, DateTime.UtcNow);
        }));

        Assert.Single(inbox.Messages, m => m.Phone == phone);
    }

    [Fact]
    public async Task One_bad_number_does_not_stop_the_other_reminders()
    {
        string bad = App.NewPhone(), good = App.NewPhone();
        await AddDirectlyAsync(DateTime.UtcNow.AddHours(6), DateTime.UtcNow.AddMinutes(-1), bad);
        await AddDirectlyAsync(DateTime.UtcNow.AddHours(7), DateTime.UtcNow.AddMinutes(-1), good);
        var inbox = new Inbox { BadPhone = bad };
        await using (var db = app.Db())
            await Assert.ThrowsAsync<HttpRequestException>(() => ReminderWorker.SendDueAsync(db, inbox, DateTime.UtcNow));
        Assert.Single(inbox.Messages, m => m.Phone == good);

        inbox.BadPhone = null;
        await using (var db = app.Db()) await ReminderWorker.SendDueAsync(db, inbox, DateTime.UtcNow);
        Assert.Single(inbox.Messages, m => m.Phone == bad);
    }

    private async Task<string> AddDirectlyAsync(DateTime start, DateTime? remindAt, string? phone = null)
    {
        string key = Guid.NewGuid().ToString("N");
        await using var db = app.Db();
        db.Appointments.Add(new Appointment
        {
            BusinessId = 1, StaffId = 1, ServiceId = 1, CustomerName = "x", Phone = phone ?? App.NewPhone(),
            StartUtc = start, EndUtc = start.AddMinutes(45), CancelKey = key, RemindAtUtc = remindAt
        });
        await db.SaveChangesAsync();
        return key;
    }
}
