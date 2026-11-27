using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.Domain.Rosters;

/// <summary>
/// One employee's hours in one roster week, split against their contracted hours: hours up to the
/// contract are regular, anything beyond is overtime. Shifts count in the week they start.
/// </summary>
public sealed record WeeklyHoursSummary(
    Guid EmployeeId,
    DateRange Week,
    decimal ContractedHours,
    decimal TotalHours,
    int ShiftCount)
{
    public decimal RegularHours => Math.Min(TotalHours, ContractedHours);

    public decimal OvertimeHours => Math.Max(0m, TotalHours - ContractedHours);

    public static WeeklyHoursSummary For(Employee employee, DateRange week, IEnumerable<Shift> shifts)
    {
        ArgumentNullException.ThrowIfNull(employee);

        var worked = shifts
            .Where(s => s.AssignedEmployeeId == employee.Id && week.Contains(s.Date))
            .ToList();

        return new WeeklyHoursSummary(employee.Id, week, employee.ContractedWeeklyHours, worked.Sum(s => s.Hours), worked.Count);
    }
}
