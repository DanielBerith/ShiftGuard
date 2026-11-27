using System.Text.Json;
using ShiftGuard.Application.Abstractions;
using ShiftGuard.Domain.Auditing;
using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Rosters;
using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.Application.Auditing;

/// <summary>Writes an audit entry for every assignment change, whatever code path caused it.</summary>
internal sealed class AuditShiftAssignmentChanged(IAuditLog auditLog, IEmployeeRepository employees, ICurrentUser currentUser)
    : IDomainEventHandler<ShiftAssignmentChanged>
{
    public async Task HandleAsync(ShiftAssignmentChanged domainEvent, CancellationToken cancellationToken)
    {
        var shift = $"{DisplayFormat.Day(domainEvent.Date)} {DisplayFormat.Time(domainEvent.StartTime)}-{DisplayFormat.Time(domainEvent.EndTime)}";
        var previous = await NameOf(domainEvent.PreviousEmployeeId, cancellationToken);
        var next = await NameOf(domainEvent.NewEmployeeId, cancellationToken);

        var (action, description) = (previous, next) switch
        {
            (null, not null) => (AuditActions.ShiftAssigned, $"{next} assigned to {shift}."),
            (not null, null) => (AuditActions.ShiftUnassigned, $"{previous} removed from {shift}."),
            _ => (AuditActions.ShiftReassigned, $"{shift} reassigned from {previous} to {next}."),
        };

        var data = JsonSerializer.Serialize(
            new
            {
                domainEvent.PreviousEmployeeId,
                domainEvent.NewEmployeeId,
                domainEvent.Date,
                domainEvent.StartTime,
                domainEvent.EndTime,
            },
            AuditJson.Options);

        auditLog.Add(AuditEntry.Record(action, "Shift", domainEvent.ShiftId, description, data, currentUser.Name, domainEvent.OccurredAt));
    }

    private async Task<string?> NameOf(Guid? employeeId, CancellationToken cancellationToken)
    {
        if (employeeId is not { } id)
        {
            return null;
        }

        var employee = await employees.GetByIdAsync(id, cancellationToken);
        return employee?.Name ?? id.ToString();
    }
}

/// <summary>Writes an audit entry for every published roster week.</summary>
internal sealed class AuditRosterPublished(IAuditLog auditLog, ICurrentUser currentUser)
    : IDomainEventHandler<RosterPublished>
{
    public Task HandleAsync(RosterPublished domainEvent, CancellationToken cancellationToken)
    {
        var week = new DateRange(domainEvent.WeekStart, domainEvent.WeekEnd);
        var description = $"Roster for {DisplayFormat.Range(week)} published with {domainEvent.ShiftIds.Count} shift(s).";
        var data = JsonSerializer.Serialize(
            new
            {
                domainEvent.WeekStart,
                domainEvent.WeekEnd,
                domainEvent.ShiftIds,
                domainEvent.EmployeeIds,
            },
            AuditJson.Options);

        auditLog.Add(AuditEntry.Record(
            AuditActions.RosterPublished,
            "RosterWeek",
            domainEvent.RosterWeekId,
            description,
            data,
            currentUser.Name,
            domainEvent.OccurredAt));

        return Task.CompletedTask;
    }
}

internal static class AuditJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
