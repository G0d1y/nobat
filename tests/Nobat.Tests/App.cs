using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nobat.Booking;
using Nobat.Data;
using Nobat.Sms;

namespace Nobat.Tests;

public class Inbox : ISmsSender
{
    public readonly ConcurrentQueue<(string Phone, string Text)> Messages = new();
    public bool Broken;
    public string? BadPhone;

    public Task SendAsync(string phone, string text)
    {
        if (Broken || phone == BadPhone) throw new HttpRequestException("SMS service is down");
        Messages.Enqueue((phone, text));
        return Task.CompletedTask;
    }
}

// The real app on its own throwaway database, with the demo salon in it.
public class App : WebApplicationFactory<Program>, IAsyncLifetime
{
    private static int _phone = 100_000_000;
    private readonly string _connection =
        $@"Server=(localdb)\MSSQLLocalDB;Database=NobatTests_{Guid.NewGuid():N};Integrated Security=true";
    public readonly Inbox Sms = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:NobatDb", _connection);
        foreach (string limit in new[] { "public", "code", "login" }) builder.UseSetting($"Limits:{limit}", "10000");
        builder.ConfigureTestServices(services => services.AddSingleton<ISmsSender>(Sms));
    }

    public NobatDb Db() => new(new DbContextOptionsBuilder<NobatDb>().UseSqlServer(_connection).Options);

    public static string NewPhone() => "09" + Interlocked.Increment(ref _phone);

    // A day far enough ahead that every test can use its own.
    public static DateOnly WorkDay(int ahead)
    {
        var day = DateOnly.FromDateTime(Calendar.ToLocal(DateTime.UtcNow)).AddDays(ahead);
        return day.DayOfWeek == DayOfWeek.Friday ? day.AddDays(1) : day;
    }

    public async Task<string> CodeAsync(HttpClient client, string phone)
    {
        (await client.PostAsJsonAsync("/api/b/demo/code", new { phone })).EnsureSuccessStatusCode();
        return Regex.Match(Sms.Messages.Last(m => m.Phone == phone).Text, @"\d{6}").Value;
    }

    public async Task<HttpResponseMessage> BookAsync(HttpClient client, DateTime start, int staffId = 1, int serviceId = 1, string? phone = null)
    {
        phone ??= NewPhone();
        string code = await CodeAsync(client, phone);
        return await client.PostAsJsonAsync("/api/b/demo/bookings", new { serviceId, staffId, start, name = "سارا", phone, code });
    }

    public async Task<HttpClient> LoginAsync(string username, string password = "demo1234")
    {
        var client = CreateClient();
        (await client.PostAsJsonAsync("/api/account/login", new { username, password })).EnsureSuccessStatusCode();
        return client;
    }

    public Task InitializeAsync() => Task.CompletedTask;

    async Task IAsyncLifetime.DisposeAsync()
    {
        await using (var db = Db()) await db.Database.EnsureDeletedAsync();
        await base.DisposeAsync();
    }
}
