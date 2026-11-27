using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Settings;

namespace ShiftGuard.Domain.Rules;

/// <summary>The employee's role must match the role the shift requires.</summary>
public sealed class RoleMatchRule : IAssignmentRule
{
    public string Code => RuleCodes.RoleMatch;

    public DateRange RequiredWindow(DateOnly shiftDate, RosterSettings settings) => DateRange.SingleDay(shiftDate);

    public IEnumerable<RuleViolation> Evaluate(AssignmentContext context)
    {
        if (context.Employee.Role == context.Shift.RequiredRole)
        {
            yield break;
        }

        yield return RuleViolation.Create(
            Code,
            $"{context.Employee.Name}'s role is {context.Employee.Role}, but {context.Shift.Describe()} requires {context.Shift.RequiredRole}.",
            context.Employee,
            [context.Shift]);
    }
}
