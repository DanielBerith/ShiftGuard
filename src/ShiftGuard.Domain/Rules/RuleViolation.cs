using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.Domain.Rules;

/// <summary>One broken rule, with the employee and every shift involved (in chronological order).</summary>
public sealed record RuleViolation(string Rule, string Message, Guid EmployeeId, IReadOnlyList<Guid> ShiftIds)
{
    public static RuleViolation Create(string rule, string message, Employee employee, IEnumerable<ShiftSlot> shifts)
        => new(rule, message, employee.Id, shifts.OrderBy(s => s.StartsAt).Select(s => s.ShiftId).Distinct().ToList());

    /// <summary>
    /// Two violations with the same key describe the same problem. Validating a whole week checks
    /// each shift in turn, so the same overlap is found from both sides; this key removes duplicates.
    /// </summary>
    public string DeduplicationKey => $"{Rule}|{EmployeeId}|{string.Join(',', ShiftIds.Order())}";
}
