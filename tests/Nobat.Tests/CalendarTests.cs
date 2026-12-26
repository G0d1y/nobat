using Nobat.Booking;
using Nobat.Data;

namespace Nobat.Tests;

public class CalendarTests
{
    private static readonly DateOnly Saturday = new(2026, 5, 2);
    private static readonly WorkingHour[] Hours =
    [
        new() { Day = DayOfWeek.Saturday, Start = new(9, 0), End = new(10, 0) },
        new() { Day = DayOfWeek.Saturday, Start = new(15, 0), End = new(16, 0) }
    ];

    private static string[] Free(int minutes, HashSet<DateTime>? taken = null, DateTime? now = null) =>
        [.. Calendar.FreeStarts(Saturday, minutes, Hours, taken ?? [], now ?? DateTime.MinValue)
            .Select(t => Calendar.ToLocal(t).ToString("HH:mm"))];

    [Fact]
    public void Service_must_fit_before_the_break() => Assert.Equal(["09:00", "09:15", "15:00", "15:15"], Free(45));

    [Fact]
    public void Taken_and_past_times_are_left_out()
    {
        var ten = Calendar.ToUtc(Saturday, new(9, 30));

        Assert.Equal(["09:00", "15:00", "15:15", "15:30"], Free(30, [ten]));
        Assert.Equal(["15:15", "15:30"], Free(30, now: Calendar.ToUtc(Saturday, new(15, 0))));
    }

    [Fact]
    public void Closed_day_has_no_times() => Assert.Empty(Calendar.FreeStarts(Saturday.AddDays(1), 15, Hours, new HashSet<DateTime>(), DateTime.MinValue));

    [Fact]
    public void Iran_time_and_persian_months_are_right()
    {
        Assert.Equal(new DateTime(2026, 5, 2, 5, 30, 0), Calendar.ToUtc(Saturday, new(9, 0)));
        var (from, to) = Calendar.PersianMonth(1405, 1);
        Assert.Equal(new DateTime(2026, 3, 20, 20, 30, 0), from);
        Assert.Equal(31, (to - from).TotalDays);
    }
}
