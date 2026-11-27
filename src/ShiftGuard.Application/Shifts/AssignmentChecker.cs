using ShiftGuard.Application.Abstractions;
using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Rules;
using ShiftGuard.Domain.Settings;
using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.Application.Shifts;

/// <summary>Loads exactly the history the rules ask for and runs them for one employee on one slot.</summary>
public sealed class AssignmentChecker(IShiftRepository shifts, AssignmentRuleEngine engine)
{
    public async Task<IReadOnlyList<RuleViolation>> CheckAsync(
        Employee employee,
        ShiftSlot slot,
        RosterSettings settings,
        CancellationToken cancellationToken)
    {
        var window = engine.RequiredWindow(slot.Date, settings);
        var assigned = await shifts.ListAssignedToEmployeeAsync(employee.Id, window, cancellationToken);
        var context = new AssignmentContext(employee, slot, assigned.Select(s => s.Slot), settings);
        return engine.Evaluate(context);
    }
}
