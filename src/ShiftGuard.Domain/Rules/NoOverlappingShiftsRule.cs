using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Settings;

namespace ShiftGuard.Domain.Rules;

/// <summary>An employee cannot be on two shifts at the same moment. Back-to-back shifts are not an overlap.</summary>
public sealed class NoOverlappingShiftsRule : IAssignmentRule
{
    public string Code => RuleCodes.NoOverlap;

    // A shift is shorter than 24h, so only the previous day's shift (crossing midnight into this one)
    // or the next day's shift (which this one may cross into) can overlap.
    public DateRange RequiredWindow(DateOnly shiftDate, RosterSettings settings) => DateRange.Around(shiftDate, 1, 1);

    public IEnumerable<RuleViolation> Evaluate(AssignmentContext context)
    {
        var shift = context.Shift;

        foreach (var other in context.OtherShifts.Where(o => o.Overlaps(shift)).OrderBy(o => o.StartsAt))
        {
            var (first, second) = other.StartsAt <= shift.StartsAt ? (other, shift) : (shift, other);
            yield return RuleViolation.Create(
                Code,
                $"{context.Employee.Name} would be double-booked: {first.Describe()} overlaps {second.Describe()}.",
                context.Employee,
                [first, second]);
        }
    }
}
