using ShiftGuard.Domain.Rules;
using static ShiftGuard.UnitTests.TestData.Build;

namespace ShiftGuard.UnitTests.Rules;

public class MinimumRestRuleTests
{
    private readonly MinimumRestRule _rule = new();

    [Fact]
    public void Plenty_of_rest_is_fine()
    {
        Assert.Empty(_rule.Evaluate(Context(Slot("2026-12-01", "06:00", "14:00"), [Slot("2026-11-30", "06:00", "14:00")])));
    }

    [Fact]
    public void Exactly_the_minimum_rest_is_allowed()
    {
        var violations = _rule.Evaluate(Context(Slot("2026-12-01", "01:00", "05:00"), [Slot("2026-11-30", "06:00", "14:00")]));

        Assert.Empty(violations);
    }

    [Fact]
    public void Rest_after_a_night_shift_is_measured_from_when_it_actually_ends()
    {
        var night = Slot("2026-11-30", "22:00", "06:00"); // ends Tue 1 Dec 06:00, across the month end
        var afternoon = Slot("2026-12-01", "14:00", "22:00");

        var violation = Assert.Single(_rule.Evaluate(Context(afternoon, [night])));

        Assert.Equal(RuleCodes.MinimumRest, violation.Rule);
        Assert.Equal([night.ShiftId, afternoon.ShiftId], violation.ShiftIds);
        Assert.Equal(
            "Employee A would only get 8h rest between Mon 2026-11-30 22:00-06:00 (+1) and Tue 2026-12-01 14:00-22:00; the minimum is 11h.",
            violation.Message);
    }

    [Fact]
    public void Too_little_rest_before_the_next_shift_is_rejected()
    {
        var candidate = Slot("2026-11-30", "14:00", "22:00");
        var next = Slot("2026-12-01", "06:00", "14:00");

        var violation = Assert.Single(_rule.Evaluate(Context(candidate, [next])));

        Assert.Equal([candidate.ShiftId, next.ShiftId], violation.ShiftIds);
    }

    [Fact]
    public void Night_shift_too_close_to_the_next_shift_is_rejected()
    {
        var candidate = Slot("2026-11-30", "22:00", "06:00");
        var next = Slot("2026-12-01", "14:00", "22:00");

        Assert.Single(_rule.Evaluate(Context(candidate, [next])));
    }

    [Fact]
    public void Back_to_back_shifts_have_zero_rest()
    {
        var violation = Assert.Single(_rule.Evaluate(Context(Slot("2026-11-30", "14:00", "22:00"), [Slot("2026-11-30", "06:00", "14:00")])));

        Assert.Contains("only get 0h rest", violation.Message);
    }

    [Fact]
    public void Gaps_on_both_sides_are_each_reported()
    {
        var violations = _rule.Evaluate(Context(
            Slot("2026-12-01", "06:00", "14:00"),
            [Slot("2026-11-30", "14:00", "22:00"), Slot("2026-12-01", "20:00", "23:00")]));

        Assert.Equal(2, violations.Count());
    }

    [Fact]
    public void Overlapping_shifts_are_left_to_the_overlap_rule()
    {
        Assert.Empty(_rule.Evaluate(Context(Slot("2026-11-30", "12:00", "20:00"), [Slot("2026-11-30", "06:00", "14:00")])));
    }

    [Fact]
    public void Only_the_nearest_previous_shift_is_judged()
    {
        var older = Slot("2026-11-29", "08:00", "12:00");
        var nearest = Slot("2026-11-30", "06:00", "14:00");
        var candidate = Slot("2026-11-30", "20:00", "23:00");

        var violation = Assert.Single(_rule.Evaluate(Context(candidate, [older, nearest])));

        Assert.Equal([nearest.ShiftId, candidate.ShiftId], violation.ShiftIds);
    }

    [Fact]
    public void Zero_minimum_disables_the_rule()
    {
        var violations = _rule.Evaluate(Context(Slot("2026-11-30", "14:00", "22:00"), [Slot("2026-11-30", "06:00", "14:00")], Settings(minRestHours: 0m)));

        Assert.Empty(violations);
    }

    [Theory]
    [InlineData(11, 2)]
    [InlineData(24, 2)]
    [InlineData(30, 3)]
    public void Looks_far_enough_either_side_for_the_configured_rest(int restHours, int expectedDays)
    {
        var date = Date("2026-12-02");

        var window = _rule.RequiredWindow(date, Settings(minRestHours: restHours));

        Assert.Equal((date.AddDays(-expectedDays), date.AddDays(expectedDays)), (window.Start, window.End));
    }
}
