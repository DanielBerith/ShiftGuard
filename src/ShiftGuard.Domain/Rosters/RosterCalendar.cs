using ShiftGuard.Domain.Common;

namespace ShiftGuard.Domain.Rosters;

public static class RosterCalendar
{
    /// <summary>The seven-day roster week containing <paramref name="date"/>.</summary>
    public static DateRange WeekContaining(DateOnly date, DayOfWeek weekStartsOn)
    {
        var offset = ((int)date.DayOfWeek - (int)weekStartsOn + 7) % 7;
        var start = date.AddDays(-offset);
        return new DateRange(start, start.AddDays(6));
    }
}
