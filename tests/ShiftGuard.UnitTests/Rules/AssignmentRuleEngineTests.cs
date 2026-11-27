using Microsoft.Extensions.DependencyInjection;
using ShiftGuard.Application;
using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Rules;
using static ShiftGuard.UnitTests.TestData.Build;

namespace ShiftGuard.UnitTests.Rules;

public class AssignmentRuleEngineTests
{
    private static readonly AssignmentRuleEngine Engine = new(
    [
        new NoOverlappingShiftsRule(),
        new RoleMatchRule(),
        new MaxDailyHoursRule(),
        new MaxWeeklyHoursRule(),
        new MinimumRestRule(),
        new MaxConsecutiveDaysRule(),
    ]);

    [Fact]
    public void Collects_violations_from_every_rule()
    {
        var existing = Slot("2026-11-30", "06:00", "14:00");
        var candidate = Slot("2026-11-30", "12:00", "20:00", Doctor);

        var rules = Engine.Evaluate(Context(candidate, [existing])).Select(v => v.Rule).ToHashSet();

        Assert.Equal(
            new HashSet<string> { RuleCodes.NoOverlap, RuleCodes.RoleMatch, RuleCodes.MaxDailyHours },
            rules);
    }

    [Fact]
    public void Clean_assignment_has_no_violations()
    {
        Assert.Empty(Engine.Evaluate(Context(Slot("2026-12-02", "08:00", "16:00"), [Slot("2026-11-30", "08:00", "16:00")])));
    }

    [Fact]
    public void Required_window_is_the_union_of_every_rules_window()
    {
        // Week: 30 Nov - 6 Dec. Consecutive days (6): 26 Nov - 8 Dec. Rest (11h): 30 Nov - 4 Dec. Overlap: 1 - 3 Dec.
        var window = Engine.RequiredWindow(Date("2026-12-02"), Settings());

        Assert.Equal((Date("2026-11-26"), Date("2026-12-08")), (window.Start, window.End));
    }

    [Fact]
    public void Required_window_for_a_week_covers_both_ends()
    {
        var week = new DateRange(Date("2026-11-30"), Date("2026-12-06"));

        var window = Engine.RequiredWindow(week, Settings());

        Assert.Equal((Date("2026-11-24"), Date("2026-12-12")), (window.Start, window.End));
    }

    [Fact]
    public void Application_registers_every_rule_in_the_domain_assembly()
    {
        using var provider = new ServiceCollection().AddApplication().BuildServiceProvider();

        var codes = provider.GetServices<IAssignmentRule>().Select(r => r.Code).ToHashSet();

        Assert.Equal(
            new HashSet<string>
            {
                RuleCodes.NoOverlap,
                RuleCodes.RoleMatch,
                RuleCodes.MaxDailyHours,
                RuleCodes.MaxWeeklyHours,
                RuleCodes.MinimumRest,
                RuleCodes.MaxConsecutiveDays,
            },
            codes);
    }
}
