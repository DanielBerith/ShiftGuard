using ShiftGuard.Domain.Common;

namespace ShiftGuard.Domain.Shifts;

/// <summary>
/// Raised whenever the employee on a shift changes: assigned (previous is null), unassigned
/// (new is null) or reassigned (both set). Notification handlers can tell both people.
/// </summary>
public sealed record ShiftAssignmentChanged(
    Guid ShiftId,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    Guid? PreviousEmployeeId,
    Guid? NewEmployeeId,
    DateTimeOffset OccurredAt) : IDomainEvent;
