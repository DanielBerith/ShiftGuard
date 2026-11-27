using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Settings;
using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.Domain.Rules;

/// <summary>
/// The gap between a shift and the employee's previous and next shift must be at least
/// <see cref="RosterSettings.MinRestHoursBetweenShifts"/>. Gaps are measured on actual clock time,
/// so a night shift ending at 06:00 the next morning is measured from 06:00. Overlapping shifts
/// are left to <see cref="NoOverlappingShiftsRule"/>.
/// </summary>
public sealed class MinimumRestRule : IAssignmentRule
{
    public string Code => RuleCodes.MinimumRest;

    public DateRange RequiredWindow(DateOnly shiftDate, RosterSettings settings)
    {
        // A neighbouring shift can start up to one day before (and end the day after) the day it is attributed to.
        var days = (int)Math.Ceiling(settings.MinRestHoursBetweenShifts / 24m) + 1;
        return DateRange.Around(shiftDate, days, days);
    }

    public IEnumerable<RuleViolation> Evaluate(AssignmentContext context)
    {
        var minimum = TimeSpan.FromTicks((long)(context.Settings.MinRestHoursBetweenShifts * TimeSpan.TicksPerHour));
        if (minimum <= TimeSpan.Zero)
        {
            yield break;
        }

        var shift = context.Shift;

        var previous = context.OtherShifts.Where(o => o.EndsAt <= shift.StartsAt).MaxBy(o => o.EndsAt);
        if (previous is not null && shift.StartsAt - previous.EndsAt < minimum)
        {
            yield return Violation(context, previous, shift, minimum);
        }

        var next = context.OtherShifts.Where(o => o.StartsAt >= shift.EndsAt).MinBy(o => o.StartsAt);
        if (next is not null && next.StartsAt - shift.EndsAt < minimum)
        {
            yield return Violation(context, shift, next, minimum);
        }
    }

    private RuleViolation Violation(AssignmentContext context, ShiftSlot earlier, ShiftSlot later, TimeSpan minimum)
    {
        var rest = (decimal)(later.StartsAt - earlier.EndsAt).Ticks / TimeSpan.TicksPerHour;
        var required = (decimal)minimum.Ticks / TimeSpan.TicksPerHour;

        return RuleViolation.Create(
            Code,
            $"{context.Employee.Name} would only get {DisplayFormat.Hours(rest)} rest between {earlier.Describe()} and {later.Describe()}; the minimum is {DisplayFormat.Hours(required)}.",
            context.Employee,
            [earlier, later]);
    }
}
