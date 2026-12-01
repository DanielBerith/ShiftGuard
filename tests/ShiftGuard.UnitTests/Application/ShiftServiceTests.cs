using ShiftGuard.Application.Common;
using ShiftGuard.Application.Shifts;
using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Rules;
using ShiftGuard.Domain.Shifts;
using static ShiftGuard.UnitTests.Application.UseCaseHarness;
using static ShiftGuard.UnitTests.TestData.Build;

namespace ShiftGuard.UnitTests.Application;

public class ShiftServiceTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly UseCaseHarness _h = new();

    [Fact]
    public async Task Listing_rejects_a_range_that_ends_before_it_starts()
    {
        var result = await _h.Shifts.ListAsync(Date("2026-12-06"), Date("2026-11-30"), None);

        ResultAssert.Failed(result, ErrorKind.Validation, "date_range.invalid");
    }

    [Fact]
    public async Task Listing_rejects_ranges_longer_than_the_maximum()
    {
        Assert.True((await _h.Shifts.ListAsync(Date("2026-01-01"), Date("2027-01-01"), None)).IsSuccess); // 366 days

        var tooLong = await _h.Shifts.ListAsync(Date("2026-01-01"), Date("2027-01-02"), None);

        ResultAssert.Failed(tooLong, ErrorKind.Validation, "date_range.invalid");
    }

    [Fact]
    public async Task Listing_returns_shifts_starting_in_the_range_in_start_order()
    {
        _h.AddShift("2026-11-29", "22:00", "06:00");
        var tuesdayLate = _h.AddShift("2026-12-01", "14:00", "22:00");
        var mondayNight = _h.AddShift("2026-11-30", "22:00", "06:00");
        var tuesdayEarly = _h.AddShift("2026-12-01", "06:00", "14:00");
        _h.AddShift("2026-12-07", "06:00", "14:00");

        var listed = ResultAssert.Succeeded(await _h.Shifts.ListAsync(Date("2026-11-30"), Date("2026-12-06"), None));

        Assert.Equal([mondayNight.Id, tuesdayEarly.Id, tuesdayLate.Id], listed.Select(s => s.Id));
    }

    [Fact]
    public async Task Getting_an_unknown_shift_is_not_found()
    {
        ResultAssert.Failed(await _h.Shifts.GetAsync(Guid.NewGuid(), None), ErrorKind.NotFound, "shift.not_found");
    }

    [Fact]
    public async Task Created_shift_is_unassigned_and_stamped_with_the_clock()
    {
        _h.Clock.Advance(TimeSpan.FromHours(2));

        var created = ResultAssert.Succeeded(await _h.Shifts.CreateAsync(Request("2026-11-30", "22:00", "06:00"), None));

        var stored = Assert.Single(_h.Store.Shifts);
        Assert.Equal(created.Id, stored.Id);
        Assert.Equal(_h.Clock.GetUtcNow(), stored.CreatedAt);
        Assert.Null(created.AssignedEmployeeId);
        Assert.Equal((true, Date("2026-12-01"), 8m), (created.CrossesMidnight, created.EndDate, created.Hours));
        Assert.Equal((1, 1), (_h.UnitOfWork.Saves, _h.UnitOfWork.Commits));
    }

    [Fact]
    public async Task Creating_a_shift_inside_a_published_week_is_a_conflict()
    {
        _h.PublishWeek("2026-11-30");

        var result = await _h.Shifts.CreateAsync(Request("2026-12-02", "08:00", "16:00"), None);

        ResultAssert.Failed(result, ErrorKind.Conflict, "roster.week_published");
        Assert.Empty(_h.Store.Shifts);
        Assert.Equal((0, 1), (_h.UnitOfWork.Saves, _h.UnitOfWork.Rollbacks));
    }

    [Fact]
    public async Task Creating_a_shift_in_the_week_after_a_published_week_is_allowed()
    {
        _h.PublishWeek("2026-11-30");

        Assert.True((await _h.Shifts.CreateAsync(Request("2026-12-07", "08:00", "16:00"), None)).IsSuccess);
    }

    [Fact]
    public async Task Creating_a_shift_without_a_role_is_rejected_by_the_domain()
    {
        var error = await Assert.ThrowsAsync<DomainException>(() => _h.Shifts.CreateAsync(Request("2026-11-30", "08:00", "16:00", role: " "), None));

        Assert.Equal("role.required", error.Code);
        Assert.Equal(1, _h.UnitOfWork.Rollbacks);
    }

    [Fact]
    public async Task Updating_an_unknown_shift_is_not_found()
    {
        var result = await _h.Shifts.UpdateAsync(Guid.NewGuid(), Request("2026-11-30", "08:00", "16:00"), None);

        ResultAssert.Failed(result, ErrorKind.NotFound, "shift.not_found");
    }

    [Fact]
    public async Task Unassigned_shift_can_be_rescheduled_without_rule_checks()
    {
        var shift = _h.AddShift("2026-11-30", "08:00", "16:00");

        // 13 hours would break the daily limit for anyone assigned, but nobody is.
        var updated = ResultAssert.Succeeded(await _h.Shifts.UpdateAsync(shift.Id, Request("2026-12-01", "07:00", "20:00", "Doctor"), None));

        Assert.Equal((Date("2026-12-01"), 13m, "Doctor"), (updated.Date, updated.Hours, updated.RequiredRole));
        Assert.Equal(1, _h.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Updating_a_published_shift_is_a_conflict()
    {
        var shift = _h.AddShift("2026-11-30", "08:00", "16:00", assignee: _h.AddEmployee());
        _h.PublishWeek("2026-11-30");

        var result = await _h.Shifts.UpdateAsync(shift.Id, Request("2026-11-30", "09:00", "17:00"), None);

        ResultAssert.Failed(result, ErrorKind.Conflict, "shift.published");
        Assert.Equal(Time("08:00"), shift.StartTime);
    }

    [Fact]
    public async Task A_shift_cannot_be_moved_into_a_published_week()
    {
        _h.PublishWeek("2026-11-30");
        var nextWeek = _h.AddShift("2026-12-07", "08:00", "16:00");

        var result = await _h.Shifts.UpdateAsync(nextWeek.Id, Request("2026-12-02", "08:00", "16:00"), None);

        ResultAssert.Failed(result, ErrorKind.Conflict, "roster.week_published");
        Assert.Equal(Date("2026-12-07"), nextWeek.Date);
    }

    [Fact]
    public async Task Editing_an_assigned_shift_rechecks_the_rules_for_that_employee()
    {
        var nurse = _h.AddEmployee();
        _h.AddShift("2026-11-30", "06:00", "14:00", assignee: nurse);
        var later = _h.AddShift("2026-12-01", "14:00", "22:00", assignee: nurse);

        var result = await _h.Shifts.UpdateAsync(later.Id, Request("2026-11-30", "12:00", "20:00"), None);

        var error = ResultAssert.Failed(result, ErrorKind.RuleViolation, "shift.update_breaks_rules");
        Assert.Contains(ResultAssert.Violations(error), v => v.Rule == RuleCodes.NoOverlap);
        Assert.Equal(Date("2026-12-01"), later.Date);
        Assert.Equal(0, _h.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Editing_an_assigned_shift_within_the_rules_is_saved()
    {
        var nurse = _h.AddEmployee();
        var shift = _h.AddShift("2026-12-01", "14:00", "22:00", assignee: nurse);

        var updated = ResultAssert.Succeeded(await _h.Shifts.UpdateAsync(shift.Id, Request("2026-12-01", "15:00", "23:00"), None));

        Assert.Equal((Time("15:00"), nurse.Id), (updated.StartTime, updated.AssignedEmployeeId));
    }

    [Fact]
    public async Task An_edited_shift_is_not_checked_against_its_own_old_times()
    {
        var shift = _h.AddShift("2026-11-30", "08:00", "16:00", assignee: _h.AddEmployee());

        Assert.True((await _h.Shifts.UpdateAsync(shift.Id, Request("2026-11-30", "09:00", "17:00"), None)).IsSuccess);
    }

    [Fact]
    public async Task Editing_an_assigned_shift_to_a_role_the_employee_lacks_is_rejected()
    {
        var shift = _h.AddShift("2026-11-30", "08:00", "16:00", assignee: _h.AddEmployee(role: "Nurse"));

        var result = await _h.Shifts.UpdateAsync(shift.Id, Request("2026-11-30", "08:00", "16:00", "Doctor"), None);

        var error = ResultAssert.Failed(result, ErrorKind.RuleViolation, "shift.update_breaks_rules");
        Assert.Equal([RuleCodes.RoleMatch], ResultAssert.Violations(error).Select(v => v.Rule));
    }

    [Fact]
    public async Task Deleting_an_unassigned_shift_removes_it_quietly()
    {
        var shift = _h.AddShift("2026-11-30", "08:00", "16:00");

        Assert.True((await _h.Shifts.DeleteAsync(shift.Id, None)).IsSuccess);

        Assert.Empty(_h.Store.Shifts);
        Assert.Empty(_h.UnitOfWork.DispatchedEvents);
    }

    [Fact]
    public async Task Deleting_an_assigned_shift_records_the_employee_coming_off_it()
    {
        var nurse = _h.AddEmployee();
        var shift = _h.AddShift("2026-11-30", "08:00", "16:00", assignee: nurse);

        await _h.Shifts.DeleteAsync(shift.Id, None);

        var raised = Assert.IsType<ShiftAssignmentChanged>(Assert.Single(_h.UnitOfWork.DispatchedEvents));
        Assert.Equal((shift.Id, nurse.Id, (Guid?)null), (raised.ShiftId, raised.PreviousEmployeeId, raised.NewEmployeeId));
    }

    [Fact]
    public async Task Deleting_a_published_shift_is_a_conflict_and_keeps_it()
    {
        var shift = _h.AddShift("2026-11-30", "08:00", "16:00", assignee: _h.AddEmployee());
        _h.PublishWeek("2026-11-30");

        ResultAssert.Failed(await _h.Shifts.DeleteAsync(shift.Id, None), ErrorKind.Conflict, "shift.published");

        Assert.Single(_h.Store.Shifts);
    }

    [Fact]
    public async Task Deleting_an_unknown_shift_is_not_found()
    {
        ResultAssert.Failed(await _h.Shifts.DeleteAsync(Guid.NewGuid(), None), ErrorKind.NotFound, "shift.not_found");
    }

    [Fact]
    public async Task Assigning_needs_both_the_shift_and_the_employee_to_exist()
    {
        var nurse = _h.AddEmployee();
        var shift = _h.AddShift("2026-11-30", "08:00", "16:00");

        ResultAssert.Failed(await _h.Shifts.AssignAsync(Guid.NewGuid(), Assign(nurse.Id), None), ErrorKind.NotFound, "shift.not_found");
        ResultAssert.Failed(await _h.Shifts.AssignAsync(shift.Id, Assign(Guid.NewGuid()), None), ErrorKind.NotFound, "employee.not_found");
    }

    [Fact]
    public async Task Assignment_that_passes_every_rule_is_saved_and_announced()
    {
        var nurse = _h.AddEmployee();
        var shift = _h.AddShift("2026-11-30", "22:00", "06:00");
        _h.Clock.Advance(TimeSpan.FromMinutes(5));

        var assigned = ResultAssert.Succeeded(await _h.Shifts.AssignAsync(shift.Id, Assign(nurse.Id), None));

        Assert.Equal(nurse.Id, assigned.AssignedEmployeeId);
        var raised = Assert.IsType<ShiftAssignmentChanged>(Assert.Single(_h.UnitOfWork.DispatchedEvents));
        Assert.Equal((null, nurse.Id, _h.Clock.GetUtcNow()), (raised.PreviousEmployeeId, raised.NewEmployeeId, raised.OccurredAt));
        Assert.Equal((1, 1), (_h.UnitOfWork.Saves, _h.UnitOfWork.Commits));
    }

    [Fact]
    public async Task Assignment_that_breaks_rules_lists_every_violation_and_saves_nothing()
    {
        var carer = _h.AddEmployee(role: "Care Assistant");
        _h.AddShift("2026-11-30", "06:00", "14:00", "Care Assistant", assignee: carer);
        var nursing = _h.AddShift("2026-11-30", "12:00", "20:00", "Nurse");

        var result = await _h.Shifts.AssignAsync(nursing.Id, Assign(carer.Id), None);

        var error = ResultAssert.Failed(result, ErrorKind.RuleViolation, "assignment.breaks_rules");
        Assert.Equal(
            new HashSet<string> { RuleCodes.NoOverlap, RuleCodes.RoleMatch, RuleCodes.MaxDailyHours },
            ResultAssert.Violations(error).Select(v => v.Rule).ToHashSet());
        Assert.All(ResultAssert.Violations(error), v => Assert.Equal(carer.Id, v.EmployeeId));
        Assert.False(nursing.IsAssigned);
        Assert.Equal((0, 1), (_h.UnitOfWork.Saves, _h.UnitOfWork.Rollbacks));
    }

    [Fact]
    public async Task Other_peoples_shifts_do_not_count_against_an_employee()
    {
        var (first, second) = (_h.AddEmployee("Employee A"), _h.AddEmployee("Employee B"));
        _h.AddShift("2026-11-30", "06:00", "14:00", assignee: first);
        var overlapping = _h.AddShift("2026-11-30", "12:00", "20:00");

        Assert.True((await _h.Shifts.AssignAsync(overlapping.Id, Assign(second.Id), None)).IsSuccess);
    }

    [Fact]
    public async Task Shifts_outside_the_rules_window_are_not_considered()
    {
        var nurse = _h.AddEmployee();
        _h.AddShift("2026-11-01", "08:00", "16:00", assignee: nurse);
        var shift = _h.AddShift("2026-11-30", "08:00", "16:00");

        Assert.True((await _h.Shifts.AssignAsync(shift.Id, Assign(nurse.Id), None)).IsSuccess);
    }

    [Fact]
    public async Task Assigning_the_same_employee_again_changes_nothing()
    {
        var nurse = _h.AddEmployee();
        var shift = _h.AddShift("2026-11-30", "08:00", "16:00", assignee: nurse);

        Assert.True((await _h.Shifts.AssignAsync(shift.Id, Assign(nurse.Id), None)).IsSuccess);

        Assert.Equal(0, _h.UnitOfWork.Saves);
        Assert.Empty(_h.UnitOfWork.DispatchedEvents);
    }

    [Fact]
    public async Task Reassigning_reports_who_came_off_and_who_went_on()
    {
        var (first, second) = (_h.AddEmployee("Employee A"), _h.AddEmployee("Employee B"));
        var shift = _h.AddShift("2026-11-30", "08:00", "16:00", assignee: first);

        await _h.Shifts.AssignAsync(shift.Id, Assign(second.Id), None);

        var raised = Assert.IsType<ShiftAssignmentChanged>(Assert.Single(_h.UnitOfWork.DispatchedEvents));
        Assert.Equal((first.Id, second.Id), (raised.PreviousEmployeeId, raised.NewEmployeeId));
    }

    [Fact]
    public async Task Assigning_a_published_shift_is_a_conflict()
    {
        var shift = _h.AddShift("2026-11-30", "08:00", "16:00", assignee: _h.AddEmployee("Employee A"));
        _h.PublishWeek("2026-11-30");

        var result = await _h.Shifts.AssignAsync(shift.Id, Assign(_h.AddEmployee("Employee B").Id), None);

        ResultAssert.Failed(result, ErrorKind.Conflict, "shift.published");
    }

    [Fact]
    public async Task Unassigning_announces_the_change()
    {
        var nurse = _h.AddEmployee();
        var shift = _h.AddShift("2026-11-30", "08:00", "16:00", assignee: nurse);

        var result = ResultAssert.Succeeded(await _h.Shifts.UnassignAsync(shift.Id, None));

        Assert.Null(result.AssignedEmployeeId);
        var raised = Assert.IsType<ShiftAssignmentChanged>(Assert.Single(_h.UnitOfWork.DispatchedEvents));
        Assert.Equal((nurse.Id, (Guid?)null), (raised.PreviousEmployeeId, raised.NewEmployeeId));
    }

    [Fact]
    public async Task Unassigning_an_empty_shift_succeeds_without_an_event()
    {
        var shift = _h.AddShift("2026-11-30", "08:00", "16:00");

        Assert.True((await _h.Shifts.UnassignAsync(shift.Id, None)).IsSuccess);
        Assert.Empty(_h.UnitOfWork.DispatchedEvents);
    }

    [Fact]
    public async Task Unassigning_a_published_or_unknown_shift_fails()
    {
        var shift = _h.AddShift("2026-11-30", "08:00", "16:00", assignee: _h.AddEmployee());
        _h.PublishWeek("2026-11-30");

        ResultAssert.Failed(await _h.Shifts.UnassignAsync(shift.Id, None), ErrorKind.Conflict, "shift.published");
        ResultAssert.Failed(await _h.Shifts.UnassignAsync(Guid.NewGuid(), None), ErrorKind.NotFound, "shift.not_found");
        Assert.True(shift.IsAssigned);
    }

    private static AssignEmployeeRequest Assign(Guid employeeId) => new() { EmployeeId = employeeId };
}
