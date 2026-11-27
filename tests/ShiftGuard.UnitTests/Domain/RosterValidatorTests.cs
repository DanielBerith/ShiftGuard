using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Rosters;
using ShiftGuard.Domain.Rules;
using ShiftGuard.Domain.Settings;
using ShiftGuard.Domain.Shifts;
using static ShiftGuard.UnitTests.TestData.Build;

namespace ShiftGuard.UnitTests.Domain;

public class RosterValidatorTests
{
    private static readonly DateRange Week = new(Date("2026-11-30"), Date("2026-12-06"));

    private static readonly RosterValidator Validator = new(new AssignmentRuleEngine(
    [
        new NoOverlappingShiftsRule(),
        new RoleMatchRule(),
        new MaxDailyHoursRule(),
        new MaxWeeklyHoursRule(),
        new MinimumRestRule(),
        new MaxConsecutiveDaysRule(),
    ]));

    [Fact]
    public void Fully_covered_week_without_violations_is_valid()
    {
        var employeeA = Staff("Employee A");
        var shifts = new[]
        {
            AssignedShift(employeeA, "2026-11-30", "08:00", "16:00"),
            AssignedShift(employeeA, "2026-12-01", "08:00", "16:00"),
        };

        var result = Validate(shifts, [employeeA]);

        Assert.True(result.IsValid);
        Assert.Equal(2, result.Shifts.Count);
    }

    [Fact]
    public void Unassigned_shifts_are_reported_as_uncovered()
    {
        var employeeA = Staff("Employee A");
        var open = Shift("2026-12-03", "22:00", "06:00");

        var result = Validate([AssignedShift(employeeA, "2026-11-30", "08:00", "16:00"), open], [employeeA]);

        Assert.False(result.IsValid);
        Assert.Empty(result.Violations);
        Assert.Equal(open.Id, Assert.Single(result.UncoveredShifts).Id);
    }

    [Fact]
    public void The_same_problem_found_from_both_shifts_is_reported_once()
    {
        var employeeA = Staff("Employee A");
        var first = AssignedShift(employeeA, "2026-11-30", "06:00", "14:00");
        var second = AssignedShift(employeeA, "2026-11-30", "12:00", "16:00");

        var result = Validate([first, second], [employeeA]);

        var overlap = Assert.Single(result.Violations, v => v.Rule == RuleCodes.NoOverlap);
        Assert.Equal([first.Id, second.Id], overlap.ShiftIds);
    }

    [Fact]
    public void Rest_across_the_week_boundary_uses_shifts_from_the_previous_week()
    {
        var employeeA = Staff("Employee A");
        var previousSundayNight = AssignedShift(employeeA, "2026-11-29", "22:00", "06:00");
        var monday = AssignedShift(employeeA, "2026-11-30", "10:00", "18:00");

        var result = Validate([previousSundayNight, monday], [employeeA]);

        var violation = Assert.Single(result.Violations);
        Assert.Equal(RuleCodes.MinimumRest, violation.Rule);
        Assert.Single(result.Shifts); // the previous week's shift informs the check but is not part of this week
    }

    [Fact]
    public void Assignments_that_no_longer_fit_after_data_changes_are_caught()
    {
        var employeeA = Staff("Employee A", Nurse);
        var shift = AssignedShift(employeeA, "2026-11-30", "08:00", "16:00");
        employeeA.Update("Employee A", Doctor, 38m); // role changed after the assignment was made

        var result = Validate([shift], [employeeA], Settings(maxHoursPerDay: 6m));

        Assert.Equal(
            new HashSet<string> { RuleCodes.RoleMatch, RuleCodes.MaxDailyHours },
            result.Violations.Select(v => v.Rule).ToHashSet());
    }

    private static RosterValidationResult Validate(IReadOnlyCollection<Shift> shifts, IEnumerable<Employee> employees, RosterSettings? settings = null)
        => Validator.Validate(Week, shifts, employees.ToDictionary(e => e.Id), settings ?? Settings());
}
