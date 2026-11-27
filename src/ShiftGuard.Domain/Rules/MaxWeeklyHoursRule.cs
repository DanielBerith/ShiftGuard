using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Rosters;
using ShiftGuard.Domain.Settings;

namespace ShiftGuard.Domain.Rules;

/// <summary>
/// Total hours in a roster week must not exceed <see cref="RosterSettings.MaxHoursPerWeek"/>.
/// Weeks start on <see cref="RosterSettings.WeekStartsOn"/>, not on calendar months.
/// </summary>
public sealed class MaxWeeklyHoursRule : IAssignmentRule
{
    public string Code => RuleCodes.MaxWeeklyHours;

    public DateRange RequiredWindow(DateOnly shiftDate, RosterSettings settings)
        => RosterCalendar.WeekContaining(shiftDate, settings.WeekStartsOn);

    public IEnumerable<RuleViolation> Evaluate(AssignmentContext context)
    {
        var shift = context.Shift;
        var week = RosterCalendar.WeekContaining(shift.Date, context.Settings.WeekStartsOn);
        var inWeek = context.OtherShifts.Where(o => week.Contains(o.Date)).Append(shift).ToList();
        var total = inWeek.Sum(s => s.Hours);
        var limit = context.Settings.MaxHoursPerWeek;

        if (total <= limit)
        {
            yield break;
        }

        yield return RuleViolation.Create(
            Code,
            $"{context.Employee.Name} would work {DisplayFormat.Hours(total)} in the week {DisplayFormat.Range(week)}; the weekly maximum is {DisplayFormat.Hours(limit)}.",
            context.Employee,
            inWeek);
    }
}
