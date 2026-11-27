using ShiftGuard.Application.Abstractions;
using ShiftGuard.Domain.Common;

namespace ShiftGuard.Infrastructure.Persistence;

internal sealed class UnitOfWork(ShiftGuardDbContext db, IDomainEventDispatcher dispatcher) : IUnitOfWork
{
    // Handlers may change aggregates and raise further events; this stops a handler cycle from spinning forever.
    private const int MaxDispatchRounds = 10;

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        for (var round = 1; ; round++)
        {
            var aggregates = db.ChangeTracker.Entries<AggregateRoot>()
                .Select(entry => entry.Entity)
                .Where(aggregate => aggregate.DomainEvents.Count > 0)
                .ToList();

            if (aggregates.Count == 0)
            {
                break;
            }

            if (round > MaxDispatchRounds)
            {
                throw new InvalidOperationException($"Domain events were still being raised after {MaxDispatchRounds} dispatch rounds.");
            }

            var events = aggregates.SelectMany(aggregate => aggregate.DomainEvents).ToList();
            aggregates.ForEach(aggregate => aggregate.ClearDomainEvents());

            foreach (var domainEvent in events)
            {
                await dispatcher.DispatchAsync(domainEvent, cancellationToken);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
