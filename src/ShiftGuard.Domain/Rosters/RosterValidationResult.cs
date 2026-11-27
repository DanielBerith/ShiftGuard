using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Rules;
using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.Domain.Rosters;

public sealed record RosterValidationResult(
    DateRange Week,
    IReadOnlyList<Shift> Shifts,
    IReadOnlyList<RuleViolation> Violations,
    IReadOnlyList<Shift> UncoveredShifts)
{
    public bool IsValid => Violations.Count == 0 && UncoveredShifts.Count == 0;
}
