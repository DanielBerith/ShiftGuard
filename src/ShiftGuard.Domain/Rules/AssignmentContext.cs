using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Settings;
using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.Domain.Rules;

/// <summary>
/// Everything a rule needs to decide whether <see cref="Employee"/> may work <see cref="Shift"/>.
/// Plain data: no database, no clock. Future rules that need more facts (leave, availability,
/// public holidays) get them as extra properties here, loaded by the application layer.
/// </summary>
public sealed class AssignmentContext
{
    public AssignmentContext(Employee employee, ShiftSlot shift, IEnumerable<ShiftSlot> otherShifts, RosterSettings settings)
    {
        Employee = employee ?? throw new ArgumentNullException(nameof(employee));
        Shift = shift ?? throw new ArgumentNullException(nameof(shift));
        Settings = settings ?? throw new ArgumentNullException(nameof(settings));

        // The shift being checked must never count against itself (e.g. when re-checking an assigned shift after an edit).
        OtherShifts = otherShifts.Where(s => s.ShiftId != shift.ShiftId).ToList();
    }

    public Employee Employee { get; }

    /// <summary>The shift being checked, with its proposed date and times.</summary>
    public ShiftSlot Shift { get; }

    /// <summary>The employee's other assigned shifts, covering at least the rules' required window.</summary>
    public IReadOnlyList<ShiftSlot> OtherShifts { get; }

    public RosterSettings Settings { get; }
}
