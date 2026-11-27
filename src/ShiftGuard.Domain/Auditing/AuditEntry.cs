namespace ShiftGuard.Domain.Auditing;

public static class AuditActions
{
    public const string ShiftAssigned = "ShiftAssigned";
    public const string ShiftUnassigned = "ShiftUnassigned";
    public const string ShiftReassigned = "ShiftReassigned";
    public const string RosterPublished = "RosterPublished";
}

/// <summary>An append-only record of something that changed the roster.</summary>
public sealed class AuditEntry
{
    // For EF Core.
    private AuditEntry()
    {
        Action = string.Empty;
        EntityType = string.Empty;
        Description = string.Empty;
    }

    public Guid Id { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public string Action { get; private set; }

    public string EntityType { get; private set; }

    public Guid EntityId { get; private set; }

    /// <summary>Who made the change. Null until user accounts exist.</summary>
    public string? Actor { get; private set; }

    public string Description { get; private set; }

    /// <summary>Structured details as JSON, for tooling and future exports.</summary>
    public string? Data { get; private set; }

    public static AuditEntry Record(
        string action,
        string entityType,
        Guid entityId,
        string description,
        string? data,
        string? actor,
        DateTimeOffset occurredAt)
        => new()
        {
            Id = Guid.CreateVersion7(occurredAt),
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Description = description,
            Data = data,
            Actor = actor,
            OccurredAt = occurredAt,
        };
}
