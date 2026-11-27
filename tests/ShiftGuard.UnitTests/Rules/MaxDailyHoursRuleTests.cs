using ShiftGuard.Domain.Rules;
using static ShiftGuard.UnitTests.TestData.Build;

namespace ShiftGuard.UnitTests.Rules;

public class MaxDailyHoursRuleTests
{
    private readonly MaxDailyHoursRule _rule = new();

    [Fact]
    public void Single_normal_shift_is_fine()
    {
        Assert.Empty(_rule.Evaluate(Context(Slot("2026-11-30", "08:00", "16:00"))));
    }

    [Fact]
    public void Exactly_the_limit_is_allowed()
    {
        var violations = _rule.Evaluate(Context(Slot("2026-11-30", "14:00", "20:00"), [Slot("2026-11-30", "06:00", "12:00")]));

        Assert.Empty(violations);
    }

    [Fact]
    public void Going_over_the_limit_is_rejected_listing_every_shift_that_day()
    {
        var morning = Slot("2026-11-30", "06:00", "14:00");
        var evening = Slot("2026-11-30", "16:00", "22:00");

        var violation = Assert.Single(_rule.Evaluate(Context(evening, [morning])));

        Assert.Equal(RuleCodes.MaxDailyHours, violation.Rule);
        Assert.Equal([morning.ShiftId, evening.ShiftId], violation.ShiftIds);
        Assert.Equal("Employee A would work 14h on Mon 2026-11-30; the daily maximum is 12h.", violation.Message);
    }

    [Fact]
    public void One_shift_longer_than_the_limit_is_rejected_on_its_own()
    {
        Assert.Single(_rule.Evaluate(Context(Slot("2026-11-30", "07:00", "20:00"))));
    }

    [Fact]
    public void Shift_crossing_midnight_counts_entirely_on_the_day_it_starts()
    {
        var late = Slot("2026-11-30", "14:00", "22:00");
        var night = Slot("2026-11-30", "22:00", "06:00"); // 8h, all on Monday

        var violation = Assert.Single(_rule.Evaluate(Context(night, [late])));

        Assert.Contains("16h on Mon 2026-11-30", violation.Message);
    }

    [Fact]
    public void Hours_after_midnight_do_not_count_on_the_next_day_even_across_a_month_end()
    {
        var night = Slot("2026-11-30", "20:00", "08:00"); // 12h, ends Tue 1 Dec 08:00
        var tuesday = Slot("2026-12-01", "14:00", "22:00");

        Assert.Empty(_rule.Evaluate(Context(tuesday, [night])));
    }

    [Fact]
    public void Uses_the_configured_limit()
    {
        var violations = _rule.Evaluate(Context(Slot("2026-11-30", "08:00", "16:00"), settings: Settings(maxHoursPerDay: 6m)));

        Assert.Single(violations);
    }
}
