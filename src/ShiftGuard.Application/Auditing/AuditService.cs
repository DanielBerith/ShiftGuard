using System.Text.Json;
using ShiftGuard.Application.Abstractions;
using ShiftGuard.Domain.Auditing;

namespace ShiftGuard.Application.Auditing;

public sealed record AuditEntryDto(
    Guid Id,
    DateTimeOffset OccurredAt,
    string Action,
    string EntityType,
    Guid EntityId,
    string? Actor,
    string Description,
    JsonElement? Data)
{
    public static AuditEntryDto From(AuditEntry entry)
        => new(
            entry.Id,
            entry.OccurredAt,
            entry.Action,
            entry.EntityType,
            entry.EntityId,
            entry.Actor,
            entry.Description,
            entry.Data is null ? null : JsonSerializer.Deserialize<JsonElement>(entry.Data));
}

public sealed class AuditService(IAuditLog auditLog)
{
    public const int DefaultTake = 100;
    public const int MaxTake = 500;

    /// <summary>Most recent first, optionally for one shift or roster week.</summary>
    public async Task<IReadOnlyList<AuditEntryDto>> ListAsync(Guid? entityId, int? take, CancellationToken cancellationToken)
    {
        var limit = Math.Clamp(take ?? DefaultTake, 1, MaxTake);
        var entries = await auditLog.ListAsync(entityId, limit, cancellationToken);
        return entries.Select(AuditEntryDto.From).ToList();
    }
}
