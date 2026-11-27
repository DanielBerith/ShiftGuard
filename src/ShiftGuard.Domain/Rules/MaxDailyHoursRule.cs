using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Settings;

namespace ShiftGuard.Domain.Rules;

/// <summary>
/// Total hours on one day must not exceed <see cref="RosterSettings.MaxHoursPerDay"/>.
/// A shift's hours all count on the day it starts, including shifts that cross midnight.
/// </summary>
public sealed class MaxDailyHoursRule : IAssignmentRule
{
    public string Code => RuleCodes.MaxDailyHours;

    public DateRange RequiredWindow(DateOnly shiftDate, RosterSettings settings) => DateRange.SingleDay(shiftDate);

    public IEnumerable<RuleViolation> Evaluate(AssignmentContext context)
    {
        var shift = context.Shift;
        var sameDay = context.OtherShifts.Where(o => o.Date == shift.Date).Append(shift).ToList();
        var total = sameDay.Sum(s => s.Hours);
        var limit = context.Settings.MaxHoursPerDay;

        if (total <= limit)
        {
            yield break;
        }

        yield return RuleViolation.Create(
            Code,
            $"{context.Employee.Name} would work {DisplayFormat.Hours(total)} on {DisplayFormat.Day(shift.Date)}; the daily maximum is {DisplayFormat.Hours(limit)}.",
            context.Employee,
            sameDay);
    }
}
