using ShiftGuard.Domain.Rules;
using static ShiftGuard.UnitTests.TestData.Build;

namespace ShiftGuard.UnitTests.Rules;

public class NoOverlappingShiftsRuleTests
{
    private readonly NoOverlappingShiftsRule _rule = new();

    [Fact]
    public void Separate_shifts_on_the_same_day_are_fine()
    {
        var violations = _rule.Evaluate(Context(Slot("2026-11-30", "15:00", "20:00"), [Slot("2026-11-30", "06:00", "14:00")]));

        Assert.Empty(violations);
    }

    [Fact]
    public void Back_to_back_shifts_do_not_overlap()
    {
        var violations = _rule.Evaluate(Context(Slot("2026-11-30", "14:00", "22:00"), [Slot("2026-11-30", "06:00", "14:00")]));

        Assert.Empty(violations);
    }

    [Fact]
    public void Overlapping_shifts_on_the_same_day_are_rejected_with_both_shift_ids_in_order()
    {
        var existing = Slot("2026-11-30", "06:00", "14:00");
        var candidate = Slot("2026-11-30", "12:00", "20:00");

        var violation = Assert.Single(_rule.Evaluate(Context(candidate, [existing])));

        Assert.Equal(RuleCodes.NoOverlap, violation.Rule);
        Assert.Equal([existing.ShiftId, candidate.ShiftId], violation.ShiftIds);
        Assert.Contains("double-booked", violation.Message);
    }

    [Fact]
    public void Previous_night_shift_crossing_midnight_and_month_end_overlaps_an_early_start()
    {
        var night = Slot("2026-11-30", "22:00", "06:00"); // ends Tue 1 Dec 06:00
        var early = Slot("2026-12-01", "05:00", "13:00");

        var violation = Assert.Single(_rule.Evaluate(Context(early, [night])));

        Assert.Equal([night.ShiftId, early.ShiftId], violation.ShiftIds);
    }

    [Fact]
    public void Candidate_crossing_midnight_overlaps_a_next_morning_shift()
    {
        var morning = Slot("2026-12-01", "05:00", "09:00");
        var night = Slot("2026-11-30", "22:00", "06:00");

        Assert.Single(_rule.Evaluate(Context(night, [morning])));
    }

    [Fact]
    public void Night_shift_ending_exactly_when_the_next_starts_is_not_an_overlap()
    {
        var violations = _rule.Evaluate(Context(Slot("2026-12-01", "06:00", "14:00"), [Slot("2026-11-30", "22:00", "06:00")]));

        Assert.Empty(violations);
    }

    [Fact]
    public void Each_conflicting_shift_is_reported()
    {
        var candidate = Slot("2026-11-30", "08:00", "20:00");

        var violations = _rule.Evaluate(Context(candidate, [Slot("2026-11-30", "07:00", "09:00"), Slot("2026-11-30", "19:00", "23:00")]));

        Assert.Equal(2, violations.Count());
    }

    [Fact]
    public void Needs_the_previous_and_next_day()
    {
        var window = _rule.RequiredWindow(Date("2026-12-01"), Settings());

        Assert.Equal((Date("2026-11-30"), Date("2026-12-02")), (window.Start, window.End));
    }
}
