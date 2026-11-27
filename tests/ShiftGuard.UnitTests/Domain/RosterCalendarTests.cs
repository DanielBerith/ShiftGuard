using ShiftGuard.Domain.Rosters;
using static ShiftGuard.UnitTests.TestData.Build;

namespace ShiftGuard.UnitTests.Domain;

public class RosterCalendarTests
{
    [Theory]
    [InlineData("2026-11-30", DayOfWeek.Monday, "2026-11-30", "2026-12-06")] // the start day itself
    [InlineData("2026-12-01", DayOfWeek.Monday, "2026-11-30", "2026-12-06")] // month end inside the week
    [InlineData("2026-12-06", DayOfWeek.Monday, "2026-11-30", "2026-12-06")] // the last day
    [InlineData("2027-01-01", DayOfWeek.Monday, "2026-12-28", "2027-01-03")] // year end inside the week
    [InlineData("2026-12-02", DayOfWeek.Sunday, "2026-11-29", "2026-12-05")]
    [InlineData("2026-11-29", DayOfWeek.Sunday, "2026-11-29", "2026-12-05")]
    public void Finds_the_roster_week_containing_a_date(string date, DayOfWeek weekStartsOn, string expectedStart, string expectedEnd)
    {
        var week = RosterCalendar.WeekContaining(Date(date), weekStartsOn);

        Assert.Equal((Date(expectedStart), Date(expectedEnd)), (week.Start, week.End));
        Assert.Equal(7, week.DayCount);
    }
}
