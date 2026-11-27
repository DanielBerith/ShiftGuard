using ShiftGuard.Domain.Common;

namespace ShiftGuard.Application.Abstractions;

/// <summary>
/// Reacts to a domain event. Handlers run inside the unit of work, just before it saves, so
/// anything they write is committed atomically with the change that raised the event.
/// <para>
/// Handlers with outside side effects (email, push notifications) should not call out directly:
/// write an outbox record here and send it after the commit, so a failed save never notifies anyone.
/// </para>
/// </summary>
public interface IDomainEventHandler<in TEvent>
    where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken);
}

public interface IDomainEventDispatcher
{
    Task DispatchAsync(IDomainEvent domainEvent, CancellationToken cancellationToken);
}
