using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Nobat.Booking;
using Nobat.Data;
using Nobat.Panel;
using Nobat.Sms;

// Persian text in the console, for the SMS messages during development.
Console.OutputEncoding = System.Text.Encoding.UTF8;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

if (config["CodeKey"] is not { Length: >= 32 })
    throw new InvalidOperationException("Set CodeKey to a random secret of at least 32 characters");

builder.Services.AddDbContext<NobatDb>(options => options.UseSqlServer(config.GetConnectionString("NobatDb")));
builder.Services.AddScoped<PhoneCodeService>();
builder.Services.AddSingleton<IPasswordHasher<Staff>, PasswordHasher<Staff>>();
builder.Services.AddHostedService<ReminderWorker>();
builder.Services.AddSignalR();
builder.Services.AddValidation();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    // A missing or null field is an error, not a silent null.
    options.SerializerOptions.RespectNullableAnnotations = true;
    options.SerializerOptions.RespectRequiredConstructorParameters = true;
});

// Shows codes in the console. Outside development you must choose this on purpose, for a demo.
if (builder.Environment.IsDevelopment() || config.GetValue<bool>("Sms:Console")) builder.Services.AddScoped<ISmsSender, ConsoleSmsSender>();
else throw new InvalidOperationException("Register an ISmsSender for your SMS provider, or set Sms:Console=true for a demo");

// The page and the API share one address, so a cookie that JavaScript cannot read is the simplest safe login.
builder.Services.AddAuthentication("cookie").AddCookie("cookie", options =>
{
    options.Cookie.Name = "nobat";
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
    options.Events.OnRedirectToLogin = context => { context.Response.StatusCode = 401; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    void PerMinute(string name, int limit) => options.AddPolicy(name, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = config.GetValue($"Limits:{name}", limit), Window = TimeSpan.FromMinutes(1) }));
    PerMinute("public", 120);
    PerMinute("code", 5);
    PerMinute("login", 10);
});

var app = builder.Build();

if (app.Environment.IsDevelopment() || config.GetValue<bool>("Database:MigrateOnStart"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<NobatDb>();
    await db.Database.MigrateAsync();
    if (config.GetValue<bool>("Database:Demo")) await Demo.AddAsync(db, scope.ServiceProvider.GetRequiredService<IPasswordHasher<Staff>>());
}

app.UseExceptionHandler(new ExceptionHandlerOptions
{
    // Unreadable input is the sender's mistake (400), not a broken server (500).
    StatusCodeSelector = e => e is BadHttpRequestException bad ? bad.StatusCode : 500
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapBooking();
app.MapPanel();
app.MapHub<PanelHub>("/hub/panel");
app.MapFallback("/api/{**rest}", () => Results.NotFound());
app.MapFallbackToFile("index.html");
app.Run();

public partial class Program;
