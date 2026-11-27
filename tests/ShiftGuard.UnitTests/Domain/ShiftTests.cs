using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Shifts;
using static ShiftGuard.UnitTests.TestData.Build;

namespace ShiftGuard.UnitTests.Domain;

public class ShiftTests
{
    [Fact]
    public void New_shift_is_unassigned_and_unpublished()
    {
        var shift = Shift("2026-11-30", "22:00", "06:00");

        Assert.False(shift.IsAssigned);
        Assert.False(shift.IsPublished);
        Assert.Equal(Now, shift.CreatedAt);
        Assert.Empty(shift.DomainEvents);
    }

    [Fact]
    public void Assigning_raises_an_assignment_changed_event()
    {
        var employeeA = Staff("Employee A");
        var shift = Shift("2026-11-30", "08:00", "16:00");

        shift.AssignTo(employeeA, Now);

        var raised = Assert.IsType<ShiftAssignmentChanged>(Assert.Single(shift.DomainEvents));
        Assert.Equal((null, employeeA.Id), (raised.PreviousEmployeeId, raised.NewEmployeeId));
        Assert.Equal(shift.Id, raised.ShiftId);
        Assert.Equal(Now, raised.OccurredAt);
    }

    [Fact]
    public void Reassigning_reports_both_employees()
    {
        var (employeeA, employeeB) = (Staff("Employee A"), Staff("Employee B"));
        var shift = AssignedShift(employeeA, "2026-11-30", "08:00", "16:00");

        shift.AssignTo(employeeB, Now);

        var raised = Assert.IsType<ShiftAssignmentChanged>(Assert.Single(shift.DomainEvents));
        Assert.Equal((employeeA.Id, employeeB.Id), (raised.PreviousEmployeeId, raised.NewEmployeeId));
    }

    [Fact]
    public void Assigning_the_same_employee_again_changes_nothing()
    {
        var employeeA = Staff();
        var shift = AssignedShift(employeeA, "2026-11-30", "08:00", "16:00");

        shift.AssignTo(employeeA, Now);

        Assert.Empty(shift.DomainEvents);
    }

    [Fact]
    public void Unassigning_raises_an_event_only_when_someone_was_assigned()
    {
        var employeeA = Staff();
        var shift = AssignedShift(employeeA, "2026-11-30", "08:00", "16:00");

        shift.Unassign(Now);
        shift.Unassign(Now);

        var raised = Assert.IsType<ShiftAssignmentChanged>(Assert.Single(shift.DomainEvents));
        Assert.Equal((employeeA.Id, null), (raised.PreviousEmployeeId, raised.NewEmployeeId));
        Assert.False(shift.IsAssigned);
    }

    [Fact]
    public void Removing_an_assigned_shift_unassigns_it_first()
    {
        var shift = AssignedShift(Staff(), "2026-11-30", "08:00", "16:00");

        shift.PrepareForRemoval(Now);

        Assert.IsType<ShiftAssignmentChanged>(Assert.Single(shift.DomainEvents));
    }

    [Fact]
    public void Published_shift_cannot_be_changed_in_any_way()
    {
        var shift = AssignedShift(Staff(), "2026-11-30", "08:00", "16:00");
        shift.MarkPublished(Now);

        Action[] changes =
        [
            () => shift.AssignTo(Staff("Employee B"), Now),
            () => shift.Unassign(Now),
            () => shift.Reschedule(Date("2026-12-01"), Time("08:00"), Time("16:00"), Nurse),
            () => shift.PrepareForRemoval(Now),
        ];

        foreach (var change in changes)
        {
            var error = Assert.Throws<DomainException>(change);
            Assert.Equal(("shift.published", DomainErrorKind.Conflict), (error.Code, error.Kind));
        }

        Assert.Empty(shift.DomainEvents);
    }
}
