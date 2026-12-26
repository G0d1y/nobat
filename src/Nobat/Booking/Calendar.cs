using System.Globalization;
using Nobat.Data;

namespace Nobat.Booking;

// Times are stored in UTC. Only this class knows about Iran's clock and calendar.
public static class Calendar
{
    public const int SlotMinutes = 15;
    private static readonly TimeZoneInfo Iran = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
    private static readonly PersianCalendar Persian = new();

    public static DateTime ToUtc(DateOnly date, TimeOnly time) => TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(time), Iran);

    public static DateTime ToLocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, Iran);

    public static (DateTime From, DateTime To) Day(DateOnly date) => (ToUtc(date, default), ToUtc(date.AddDays(1), default));

    public static (DateTime From, DateTime To) PersianMonth(int year, int month)
    {
        var first = DateOnly.FromDateTime(Persian.ToDateTime(year, month, 1, 0, 0, 0, 0));
        return (ToUtc(first, default), ToUtc(first.AddDays(Persian.GetDaysInMonth(year, month)), default));
    }

    public static string Text(DateTime utc)
    {
        var local = ToLocal(utc);
        return $"{Persian.GetYear(local)}/{Persian.GetMonth(local):00}/{Persian.GetDayOfMonth(local):00} ساعت {local:HH:mm}";
    }

    // Every start time at which the whole service fits: inside working hours, not taken, and not in the past.
    public static List<DateTime> FreeStarts(DateOnly date, int minutes, IEnumerable<WorkingHour> hours, IReadOnlySet<DateTime> taken, DateTime nowUtc)
    {
        var free = new List<DateTime>();
        foreach (var hour in hours.Where(h => h.Day == date.DayOfWeek).OrderBy(h => h.Start))
        {
            DateTime end = ToUtc(date, hour.End);
            for (var start = ToUtc(date, hour.Start); start.AddMinutes(minutes) <= end; start = start.AddMinutes(SlotMinutes))
                if (start > nowUtc && !Slots(start, minutes).Any(taken.Contains)) free.Add(start);
        }
        return free;
    }

    public static IEnumerable<DateTime> Slots(DateTime start, int minutes) =>
        Enumerable.Range(0, minutes / SlotMinutes).Select(i => start.AddMinutes(i * SlotMinutes));
}
