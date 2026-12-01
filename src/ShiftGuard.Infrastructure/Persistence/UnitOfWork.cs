using Microsoft.EntityFrameworkCore;
using ShiftGuard.Application.Abstractions;
using ShiftGuard.Application.Common;
using ShiftGuard.Domain.Common;

namespace ShiftGuard.Infrastructure.Persistence;

internal sealed class UnitOfWork(ShiftGuardDbContext db, IDomainEventDispatcher dispatcher) : IUnitOfWork
{
    // Handlers may change aggregates and raise further events; this stops a handler cycle from spinning forever.
    internal const int MaxDispatchRounds = 10;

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

    public async Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);

        if (db.Database.CurrentTransaction is not null)
        {
            return await operation(cancellationToken);
        }

        // On SQLite this issues BEGIN IMMEDIATE, which takes the database write lock up front: concurrent
        // writers queue here (Microsoft.Data.Sqlite retries while the database is busy) instead of all
        // reading the same "before" state. Another provider needs an equivalent (e.g. serializable or a row lock).
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var result = await operation(cancellationToken);

        if (result is Result { IsSuccess: false })
        {
            await transaction.RollbackAsync(cancellationToken);
        }
        else
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return result;
    }
}
