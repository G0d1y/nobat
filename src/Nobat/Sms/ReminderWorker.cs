using System.Runtime.ExceptionServices;
using Microsoft.EntityFrameworkCore;
using Nobat.Booking;
using Nobat.Data;

namespace Nobat.Sms;

public class ReminderWorker(IServiceScopeFactory scopes, ILogger<ReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await SendDueAsync(scope.ServiceProvider.GetRequiredService<NobatDb>(),
                    scope.ServiceProvider.GetRequiredService<ISmsSender>(), DateTime.UtcNow);
            }
            catch (Exception e) when (!stop.IsCancellationRequested) { logger.LogError(e, "Reminders failed, trying again in a minute"); }
        } while (await timer.WaitForNextTickAsync(stop));
    }

    public static async Task<int> SendDueAsync(NobatDb db, ISmsSender sms, DateTime now)
    {
        var due = await db.Appointments.AsNoTracking()
            .Where(a => a.RemindAtUtc <= now && a.StartUtc > now && a.Status == AppointmentStatus.Booked).Take(100).ToListAsync();
        int sent = 0;
        Exception? failed = null;
        foreach (var appointment in due)
        {
            // Claimed before sending: with two servers, or after a crash, nobody gets the same reminder twice.
            int claimed = await db.Appointments.Where(a => a.Id == appointment.Id && a.RemindAtUtc != null && a.Status == AppointmentStatus.Booked)
                .ExecuteUpdateAsync(set => set.SetProperty(a => a.RemindAtUtc, (DateTime?)null));
            if (claimed == 0) continue;
            try
            {
                await sms.SendAsync(appointment.Phone, $"یادآوری نوبت: {Calendar.Text(appointment.StartUtc)}");
                sent++;
            }
            catch (Exception e)
            {
                // The SMS service refused, so this reminder goes back in the queue. One bad number must not stop the others.
                failed ??= e;
                await db.Appointments.Where(a => a.Id == appointment.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(a => a.RemindAtUtc, appointment.RemindAtUtc));
            }
        }
        if (failed is not null) ExceptionDispatchInfo.Throw(failed);
        return sent;
    }
}
