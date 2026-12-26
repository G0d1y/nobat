using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Nobat.Data;

namespace Nobat.Sms;

// To send real messages, write one class for your SMS provider and register it in Program.cs.
public interface ISmsSender
{
    Task SendAsync(string phone, string text);
}

// Development only: prints the message in the console instead of sending it.
public class ConsoleSmsSender(ILogger<ConsoleSmsSender> logger) : ISmsSender
{
    public Task SendAsync(string phone, string text)
    {
        logger.LogInformation("SMS to {Phone}: {Text}", phone, text);
        return Task.CompletedTask;
    }
}

public class PhoneCodeService(NobatDb db, ISmsSender sms, IConfiguration config)
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(3), ResendDelay = TimeSpan.FromMinutes(1);

    // Returns false when a code was sent to this phone less than a minute ago.
    public async Task<bool> SendAsync(string phone)
    {
        string code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6"), hash = Hash(phone, code);
        DateTime now = DateTime.UtcNow, resendBefore = now - ResendDelay;
        int replaced = await db.PhoneCodes.Where(c => c.Phone == phone && c.SentAt < resendBefore)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.CodeHash, hash).SetProperty(c => c.SentAt, now).SetProperty(c => c.Attempts, 0));
        if (replaced == 0)
        {
            db.PhoneCodes.Add(new PhoneCode { Phone = phone, CodeHash = hash, SentAt = now });
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException e) when (e.IsDuplicate()) { return false; }
        }
        await sms.SendAsync(phone, $"کد تأیید نوبت: {code}");
        return true;
    }

    // Counts the try before comparing, so guessing in parallel does not help.
    public async Task<bool> CountTryAsync(string phone)
    {
        DateTime sentAfter = DateTime.UtcNow - Lifetime;
        return await db.PhoneCodes.Where(c => c.Phone == phone && c.SentAt > sentAfter && c.Attempts < MaxAttempts)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.Attempts, c => c.Attempts + 1)) == 1;
    }

    // A correct code works once. Inside a transaction, a booking that fails gives the code back.
    public async Task<bool> UseAsync(string phone, string code)
    {
        string hash = Hash(phone, code);
        return await db.PhoneCodes.Where(c => c.Phone == phone && c.CodeHash == hash).ExecuteDeleteAsync() == 1;
    }

    private string Hash(string phone, string code) =>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(config["CodeKey"]!), Encoding.UTF8.GetBytes($"{phone}:{code}")));
}
