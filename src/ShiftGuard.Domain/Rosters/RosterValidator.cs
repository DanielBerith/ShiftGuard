using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Rules;
using ShiftGuard.Domain.Settings;
using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.Domain.Rosters;

/// <summary>
/// Checks a whole roster week: every assigned shift against every rule, plus shifts nobody covers.
/// Uses the same rules as single assignments, so a week that was built one assignment at a time
/// only shows violations if data changed underneath it (settings, an employee's role, ...).
/// </summary>
public sealed class RosterValidator(AssignmentRuleEngine engine)
{
    /// <summary>The dates whose shifts must be passed to <see cref="Validate"/> for <paramref name="week"/>.</summary>
    public DateRange RequiredWindow(DateRange week, RosterSettings settings) => engine.RequiredWindow(week, settings);

    /// <param name="week">The roster week being validated.</param>
    /// <param name="shiftsInWindow">All shifts (assigned or not) in <see cref="RequiredWindow"/>.</param>
    /// <param name="employees">Every employee assigned to one of those shifts, by id.</param>
    /// <param name="settings">The current limits.</param>
    public RosterValidationResult Validate(
        DateRange week,
        IReadOnlyCollection<Shift> shiftsInWindow,
        IReadOnlyDictionary<Guid, Employee> employees,
        RosterSettings settings)
    {
        var shiftsInWeek = shiftsInWindow
            .Where(s => week.Contains(s.Date))
            .OrderBy(s => s.Slot.StartsAt)
            .ToList();

        var slotsByEmployee = shiftsInWindow
            .Where(s => s.IsAssigned)
            .GroupBy(s => s.AssignedEmployeeId!.Value)
            .ToDictionary(g => g.Key, g => g.Select(s => s.Slot).ToList());

        var violations = new List<RuleViolation>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var shift in shiftsInWeek.Where(s => s.IsAssigned))
        {
            var employeeId = shift.AssignedEmployeeId!.Value;
            if (!employees.TryGetValue(employeeId, out var employee))
            {
                throw new InvalidOperationException($"Employee {employeeId} assigned to shift {shift.Id} was not supplied.");
            }

            var context = new AssignmentContext(employee, shift.Slot, slotsByEmployee[employeeId], settings);
            foreach (var violation in engine.Evaluate(context))
            {
                if (seen.Add(violation.DeduplicationKey))
                {
                    violations.Add(violation);
                }
            }
        }

        var uncovered = shiftsInWeek.Where(s => !s.IsAssigned).ToList();
        return new RosterValidationResult(week, shiftsInWeek, violations, uncovered);
    }
}
