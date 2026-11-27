using ShiftGuard.Domain.Common;

namespace ShiftGuard.Domain.Rosters;

/// <summary>Raised when a roster week is published. Notification handlers can tell every rostered employee.</summary>
public sealed record RosterPublished(
    Guid RosterWeekId,
    DateOnly WeekStart,
    DateOnly WeekEnd,
    IReadOnlyList<Guid> ShiftIds,
    IReadOnlyList<Guid> EmployeeIds,
    string? PublishedBy,
    DateTimeOffset OccurredAt) : IDomainEvent;
