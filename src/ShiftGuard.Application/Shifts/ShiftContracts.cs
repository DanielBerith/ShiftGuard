using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.Application.Shifts;

/// <summary>
/// Body for creating or replacing a shift. Times are local; an end time earlier than the start
/// time means the shift finishes the next day (e.g. 22:00 to 06:00).
/// </summary>
public sealed record ShiftRequest
{
    public required DateOnly Date { get; init; }

    public required TimeOnly StartTime { get; init; }

    public required TimeOnly EndTime { get; init; }

    public required string RequiredRole { get; init; }
}

public sealed record AssignEmployeeRequest
{
    public required Guid EmployeeId { get; init; }
}

public sealed record ShiftDto(
    Guid Id,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    DateOnly EndDate,
    bool CrossesMidnight,
    decimal Hours,
    string RequiredRole,
    Guid? AssignedEmployeeId,
    bool IsPublished,
    DateTimeOffset? PublishedAt)
{
    public static ShiftDto From(Shift shift)
    {
        var slot = shift.Slot;
        return new ShiftDto(
            shift.Id,
            shift.Date,
            shift.StartTime,
            shift.EndTime,
            DateOnly.FromDateTime(slot.EndsAt),
            slot.CrossesMidnight,
            slot.Hours,
            shift.RequiredRole.Value,
            shift.AssignedEmployeeId,
            shift.IsPublished,
            shift.PublishedAt);
    }
}
