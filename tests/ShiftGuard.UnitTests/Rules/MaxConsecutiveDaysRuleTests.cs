using ShiftGuard.Domain.Rules;
using static ShiftGuard.UnitTests.TestData.Build;

namespace ShiftGuard.UnitTests.Rules;

public class MaxConsecutiveDaysRuleTests
{
    private readonly MaxConsecutiveDaysRule _rule = new();

    [Fact]
    public void Six_days_in_a_row_is_allowed()
    {
        var existing = Daily("2026-11-30", 5, "08:00", "16:00");

        Assert.Empty(_rule.Evaluate(Context(Slot("2026-12-05", "08:00", "16:00"), existing)));
    }

    [Fact]
    public void A_seventh_day_in_a_row_is_rejected_listing_the_whole_run()
    {
        var existing = Daily("2026-11-30", 6, "08:00", "16:00");
        var sunday = Slot("2026-12-06", "08:00", "16:00");

        var violation = Assert.Single(_rule.Evaluate(Context(sunday, existing)));

        Assert.Equal(RuleCodes.MaxConsecutiveDays, violation.Rule);
        Assert.Equal(7, violation.ShiftIds.Count);
        Assert.Equal("Employee A would work 7 consecutive days (Mon 2026-11-30 to Sun 2026-12-06); the maximum is 6.", violation.Message);
    }

    [Fact]
    public void Runs_continue_across_a_month_end()
    {
        var existing = Daily("2026-11-25", 6, "08:00", "16:00"); // Wed 25 - Mon 30 Nov
        var tuesday = Slot("2026-12-01", "08:00", "16:00");

        var violation = Assert.Single(_rule.Evaluate(Context(tuesday, existing)));

        Assert.Contains("(Wed 2026-11-25 to Tue 2026-12-01)", violation.Message);
    }

    [Fact]
    public void Runs_continue_across_a_year_end()
    {
        var existing = Daily("2026-12-26", 6, "08:00", "16:00"); // Sat 26 - Thu 31 Dec

        Assert.Single(_rule.Evaluate(Context(Slot("2027-01-01", "08:00", "16:00"), existing)));
    }

    [Fact]
    public void A_day_off_breaks_the_run()
    {
        var existing = Daily("2026-11-30", 3, "08:00", "16:00").Concat(Daily("2026-12-04", 2, "08:00", "16:00"));

        Assert.Empty(_rule.Evaluate(Context(Slot("2026-12-06", "08:00", "16:00"), existing)));
    }

    [Fact]
    public void Filling_a_day_off_can_join_two_runs_into_one_that_is_too_long()
    {
        var existing = Daily("2026-11-30", 3, "08:00", "16:00").Concat(Daily("2026-12-04", 3, "08:00", "16:00"));
        var thursday = Slot("2026-12-03", "08:00", "16:00");

        var violation = Assert.Single(_rule.Evaluate(Context(thursday, existing)));

        Assert.Contains("7 consecutive days", violation.Message);
    }

    [Fact]
    public void Night_shift_counts_only_on_the_day_it_starts()
    {
        // Mon-Fri nights end on Tue-Sat mornings. Saturday is not a working day, so Sunday starts a new run.
        var nights = Daily("2026-11-30", 5, "22:00", "06:00");

        Assert.Empty(_rule.Evaluate(Context(Slot("2026-12-06", "08:00", "16:00"), nights)));
    }

    [Fact]
    public void Two_shifts_on_one_day_count_as_one_working_day()
    {
        var existing = Daily("2026-11-30", 5, "06:00", "10:00").Concat(Daily("2026-11-30", 5, "18:00", "22:00"));

        Assert.Empty(_rule.Evaluate(Context(Slot("2026-12-05", "08:00", "16:00"), existing)));
    }

    [Fact]
    public void Needs_the_limit_in_days_either_side()
    {
        var window = _rule.RequiredWindow(Date("2026-12-02"), Settings(maxConsecutiveDays: 6));

        Assert.Equal((Date("2026-11-26"), Date("2026-12-08")), (window.Start, window.End));
    }
}
