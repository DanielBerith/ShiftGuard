using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Settings;

namespace ShiftGuard.Domain.Rules;

/// <summary>
/// An employee may not work more than <see cref="RosterSettings.MaxConsecutiveWorkingDays"/> days in a row.
/// A day counts as worked when a shift starts on it, so a Sunday-night shift ending on Monday morning
/// makes Sunday a working day, not Monday. Runs continue across week and month boundaries.
/// </summary>
public sealed class MaxConsecutiveDaysRule : IAssignmentRule
{
    public string Code => RuleCodes.MaxConsecutiveDays;

    // Seeing the limit's worth of days on either side is enough to know whether the run exceeds it.
    public DateRange RequiredWindow(DateOnly shiftDate, RosterSettings settings)
        => DateRange.Around(shiftDate, settings.MaxConsecutiveWorkingDays, settings.MaxConsecutiveWorkingDays);

    public IEnumerable<RuleViolation> Evaluate(AssignmentContext context)
    {
        var shift = context.Shift;
        var workedDays = context.OtherShifts.Select(o => o.Date).Append(shift.Date).ToHashSet();

        var first = shift.Date;
        while (workedDays.Contains(first.AddDays(-1)))
        {
            first = first.AddDays(-1);
        }

        var last = shift.Date;
        while (workedDays.Contains(last.AddDays(1)))
        {
            last = last.AddDays(1);
        }

        var run = new DateRange(first, last);
        var limit = context.Settings.MaxConsecutiveWorkingDays;

        if (run.DayCount <= limit)
        {
            yield break;
        }

        yield return RuleViolation.Create(
            Code,
            $"{context.Employee.Name} would work {run.DayCount} consecutive days ({DisplayFormat.Range(run)}); the maximum is {limit}.",
            context.Employee,
            context.OtherShifts.Where(o => run.Contains(o.Date)).Append(shift));
    }
}
