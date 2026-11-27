using ShiftGuard.Domain.Rules;
using static ShiftGuard.UnitTests.TestData.Build;

namespace ShiftGuard.UnitTests.Rules;

public class MaxWeeklyHoursRuleTests
{
    private readonly MaxWeeklyHoursRule _rule = new();

    [Fact]
    public void Exactly_the_weekly_limit_is_allowed()
    {
        var monToThu = Daily("2026-11-30", 4, "08:00", "18:00"); // 40h
        var friday = Slot("2026-12-04", "08:00", "16:00");       // 48h total

        Assert.Empty(_rule.Evaluate(Context(friday, monToThu)));
    }

    [Fact]
    public void Week_crossing_a_month_end_adds_November_and_December_hours_together()
    {
        var existing = Daily("2026-11-30", 4, "07:00", "19:00"); // Mon 30 Nov + Tue-Thu 1-3 Dec, 48h
        var friday = Slot("2026-12-04", "08:00", "12:00");

        var violation = Assert.Single(_rule.Evaluate(Context(friday, existing)));

        Assert.Equal(RuleCodes.MaxWeeklyHours, violation.Rule);
        Assert.Equal(5, violation.ShiftIds.Count);
        Assert.Equal("Employee A would work 52h in the week Mon 2026-11-30 to Sun 2026-12-06; the weekly maximum is 48h.", violation.Message);
    }

    [Fact]
    public void Shifts_in_the_previous_week_do_not_count()
    {
        var previousWeek = Daily("2026-11-24", 6, "08:00", "18:00"); // Tue 24 - Sun 29 Nov, 60h
        var monday = Slot("2026-11-30", "08:00", "16:00");

        Assert.Empty(_rule.Evaluate(Context(monday, previousWeek)));
    }

    [Fact]
    public void Night_shift_starting_on_the_last_day_counts_in_its_own_week()
    {
        var monToThu = Daily("2026-11-30", 4, "08:00", "18:00");  // 40h
        var sundayNight = Slot("2026-12-06", "20:00", "06:00");    // 10h, ends Mon 7 Dec

        var violation = Assert.Single(_rule.Evaluate(Context(sundayNight, monToThu)));

        Assert.Contains("50h", violation.Message);
    }

    [Fact]
    public void Night_shift_from_the_previous_week_does_not_count_even_though_it_ends_this_week()
    {
        var previousSundayNight = Slot("2026-11-29", "20:00", "06:00"); // ends Mon 30 Nov 06:00
        var existing = Daily("2026-11-30", 4, "08:00", "18:00").Append(previousSundayNight); // 40h in week
        var friday = Slot("2026-12-04", "08:00", "16:00");

        Assert.Empty(_rule.Evaluate(Context(friday, existing)));
    }

    [Fact]
    public void Week_boundaries_follow_the_week_start_setting()
    {
        var sunday = Slot("2026-11-29", "06:00", "18:00");         // 12h
        var monToWed = Daily("2026-11-30", 3, "06:00", "18:00");    // 36h
        var thursday = Slot("2026-12-03", "08:00", "16:00");        // 8h
        var existing = monToWed.Append(sunday).ToList();

        var mondayWeeks = _rule.Evaluate(Context(thursday, existing, Settings(weekStartsOn: DayOfWeek.Monday)));
        var sundayWeeks = _rule.Evaluate(Context(thursday, existing, Settings(weekStartsOn: DayOfWeek.Sunday)));

        Assert.Empty(mondayWeeks); // 44h in Mon 30 Nov - Sun 6 Dec
        var violation = Assert.Single(sundayWeeks); // 56h in Sun 29 Nov - Sat 5 Dec
        Assert.Contains("Sun 2026-11-29 to Sat 2026-12-05", violation.Message);
    }

    [Fact]
    public void Needs_the_whole_roster_week()
    {
        var window = _rule.RequiredWindow(Date("2026-12-02"), Settings());

        Assert.Equal((Date("2026-11-30"), Date("2026-12-06")), (window.Start, window.End));
    }
}
