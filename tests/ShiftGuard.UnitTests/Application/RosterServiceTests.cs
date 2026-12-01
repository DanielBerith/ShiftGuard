using ShiftGuard.Application.Common;
using ShiftGuard.Application.Shifts;
using ShiftGuard.Domain.Rosters;
using ShiftGuard.Domain.Rules;
using static ShiftGuard.UnitTests.TestData.Build;

namespace ShiftGuard.UnitTests.Application;

public class RosterServiceTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly UseCaseHarness _h = new();

    [Theory]
    [InlineData("2026-11-30")]
    [InlineData("2026-12-03")]
    [InlineData("2026-12-06")]
    public async Task Validation_works_on_the_week_containing_any_date(string date)
    {
        var validation = await _h.Rosters.ValidateWeekAsync(Date(date), None);

        Assert.Equal((Date("2026-11-30"), Date("2026-12-06")), (validation.WeekStart, validation.WeekEnd));
    }

    [Fact]
    public async Task Validation_follows_the_week_start_setting()
    {
        _h.Store.Settings = Settings(weekStartsOn: DayOfWeek.Sunday);

        var validation = await _h.Rosters.ValidateWeekAsync(Date("2026-12-03"), None);

        Assert.Equal((Date("2026-11-29"), Date("2026-12-05")), (validation.WeekStart, validation.WeekEnd));
    }

    [Fact]
    public async Task Fully_covered_week_without_violations_is_valid()
    {
        var nurse = _h.AddEmployee();
        _h.AddShift("2026-11-30", "08:00", "16:00", assignee: nurse);
        _h.AddShift("2026-12-01", "08:00", "16:00", assignee: nurse);

        var validation = await _h.Rosters.ValidateWeekAsync(Date("2026-11-30"), None);

        Assert.True(validation.IsValid);
        Assert.Equal((2, false), (validation.ShiftCount, validation.IsPublished));
    }

    [Fact]
    public async Task Validation_lists_uncovered_shifts_and_assignments_that_no_longer_fit()
    {
        var nurse = _h.AddEmployee();
        var assigned = _h.AddShift("2026-11-30", "08:00", "16:00", assignee: nurse);
        var open = _h.AddShift("2026-12-02", "22:00", "06:00");
        nurse.Update(nurse.Name, Doctor, 38m); // the role changed after the assignment was made

        var validation = await _h.Rosters.ValidateWeekAsync(Date("2026-11-30"), None);

        Assert.False(validation.IsValid);
        var violation = Assert.Single(validation.Violations);
        Assert.Equal((RuleCodes.RoleMatch, nurse.Id), (violation.Rule, violation.EmployeeId));
        Assert.Equal([assigned.Id], violation.ShiftIds);
        Assert.Equal(open.Id, Assert.Single(validation.UncoveredShifts).Id);
    }

    [Fact]
    public async Task Validation_uses_the_neighbouring_weeks_for_rest_and_consecutive_days()
    {
        var nurse = _h.AddEmployee();
        _h.AddShift("2026-11-29", "22:00", "06:00", assignee: nurse); // previous week, ends Mon 06:00
        _h.AddShift("2026-11-30", "12:00", "20:00", assignee: nurse);

        var validation = await _h.Rosters.ValidateWeekAsync(Date("2026-11-30"), None);

        Assert.Equal([RuleCodes.MinimumRest], validation.Violations.Select(v => v.Rule));
        Assert.Equal(1, validation.ShiftCount);
    }

    [Fact]
    public async Task Publishing_a_clean_week_locks_it_and_records_who_published()
    {
        var nurse = _h.AddEmployee();
        var monday = _h.AddShift("2026-11-30", "08:00", "16:00", assignee: nurse);
        var tuesday = _h.AddShift("2026-12-01", "08:00", "16:00", assignee: nurse);
        _h.Clock.Advance(TimeSpan.FromHours(1));

        var published = ResultAssert.Succeeded(await _h.Rosters.PublishWeekAsync(Date("2026-12-02"), None));

        Assert.Equal((Date("2026-11-30"), Date("2026-12-06"), 2), (published.WeekStart, published.WeekEnd, published.ShiftCount));
        Assert.Equal((_h.Clock.GetUtcNow(), UseCaseHarness.ManagerName), (published.PublishedAt, published.PublishedBy));
        Assert.True(monday.IsPublished && tuesday.IsPublished);
        Assert.Equal(published.Id, Assert.Single(_h.Store.RosterWeeks).Id);
        var raised = Assert.IsType<RosterPublished>(Assert.Single(_h.UnitOfWork.DispatchedEvents));
        Assert.Equal([nurse.Id], raised.EmployeeIds);
        Assert.Equal(1, _h.UnitOfWork.Commits);
    }

    [Fact]
    public async Task Publishing_is_refused_with_the_reasons_when_the_week_is_not_clean()
    {
        var nurse = _h.AddEmployee();
        _h.AddShift("2026-11-30", "06:00", "14:00", assignee: nurse);
        var overlapping = _h.AddShift("2026-11-30", "12:00", "20:00", assignee: nurse); // e.g. imported data
        var open = _h.AddShift("2026-12-01", "08:00", "16:00");

        var result = await _h.Rosters.PublishWeekAsync(Date("2026-11-30"), None);

        var error = ResultAssert.Failed(result, ErrorKind.RuleViolation, "roster.not_valid");
        Assert.Contains(ResultAssert.Violations(error), v => v.Rule == RuleCodes.NoOverlap);
        var uncovered = Assert.IsAssignableFrom<IReadOnlyList<ShiftDto>>(error.Extensions["uncoveredShifts"]);
        Assert.Equal(open.Id, Assert.Single(uncovered).Id);
        Assert.Empty(_h.Store.RosterWeeks);
        Assert.False(overlapping.IsPublished);
        Assert.Equal((0, 1), (_h.UnitOfWork.Saves, _h.UnitOfWork.Rollbacks));
    }

    [Fact]
    public async Task Publishing_the_same_week_twice_is_a_conflict()
    {
        Assert.True((await _h.Rosters.PublishWeekAsync(Date("2026-11-30"), None)).IsSuccess);

        var again = await _h.Rosters.PublishWeekAsync(Date("2026-12-04"), None);

        ResultAssert.Failed(again, ErrorKind.Conflict, "roster.already_published");
        Assert.Single(_h.Store.RosterWeeks);
    }

    [Fact]
    public async Task An_empty_week_can_be_published_to_lock_it()
    {
        var published = ResultAssert.Succeeded(await _h.Rosters.PublishWeekAsync(Date("2026-11-30"), None));

        Assert.Equal(0, published.ShiftCount);
    }

    [Fact]
    public async Task Validation_reports_the_publication_state()
    {
        _h.AddShift("2026-11-30", "08:00", "16:00", assignee: _h.AddEmployee());
        await _h.Rosters.PublishWeekAsync(Date("2026-11-30"), None);

        var validation = await _h.Rosters.ValidateWeekAsync(Date("2026-12-01"), None);

        Assert.Equal((true, Now), (validation.IsPublished, validation.PublishedAt));
    }

    [Fact]
    public async Task Hours_list_every_employee_split_into_regular_and_overtime()
    {
        var parttimer = _h.AddEmployee("Employee A", contractedHours: 8m);
        _h.AddEmployee("Employee B", contractedHours: 38m);
        _h.AddShift("2026-11-30", "08:00", "16:00", assignee: parttimer);
        _h.AddShift("2026-12-02", "22:00", "06:00", assignee: parttimer);

        var hours = await _h.Rosters.GetWeeklyHoursAsync(Date("2026-12-05"), None);

        Assert.Equal((Date("2026-11-30"), Date("2026-12-06")), (hours.WeekStart, hours.WeekEnd));
        Assert.Collection(
            hours.Employees,
            a => Assert.Equal(("Employee A", 16m, 8m, 8m, 2), (a.Name, a.TotalHours, a.RegularHours, a.OvertimeHours, a.ShiftCount)),
            b => Assert.Equal(("Employee B", 0m, 0m, 0m, 0), (b.Name, b.TotalHours, b.RegularHours, b.OvertimeHours, b.ShiftCount)));
    }

    [Fact]
    public async Task Hours_count_only_shifts_that_start_in_the_week()
    {
        var nurse = _h.AddEmployee();
        _h.AddShift("2026-11-29", "22:00", "06:00", assignee: nurse); // previous week
        _h.AddShift("2026-12-06", "22:00", "06:00", assignee: nurse); // ends next week, counts here

        var row = Assert.Single((await _h.Rosters.GetWeeklyHoursAsync(Date("2026-11-30"), None)).Employees);

        Assert.Equal((8m, 1), (row.TotalHours, row.ShiftCount));
    }
}
