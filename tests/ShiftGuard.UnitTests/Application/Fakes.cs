using ShiftGuard.Application.Abstractions;
using ShiftGuard.Application.Common;
using ShiftGuard.Domain.Auditing;
using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Rosters;
using ShiftGuard.Domain.Settings;
using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.UnitTests.Application;

/// <summary>The data behind the fake repositories. Tests arrange and inspect state here directly.</summary>
internal sealed class InMemoryStore
{
    public List<Employee> Employees { get; } = [];

    public List<Shift> Shifts { get; } = [];

    /// <summary>Removed shifts are kept until the next save so their domain events are still dispatched.</summary>
    public List<Shift> RemovedShifts { get; } = [];

    public List<RosterWeek> RosterWeeks { get; } = [];

    public List<AuditEntry> AuditEntries { get; } = [];

    public RosterSettings Settings { get; set; } = RosterSettings.CreateDefault();

    public IEnumerable<AggregateRoot> Aggregates
        => Employees.Concat<AggregateRoot>(Shifts).Concat(RemovedShifts).Concat(RosterWeeks);
}

internal sealed class FakeEmployees(InMemoryStore store) : IEmployeeRepository
{
    public Task<Employee?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => Task.FromResult(store.Employees.SingleOrDefault(e => e.Id == id));

    public Task<IReadOnlyList<Employee>> ListAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Employee>>(store.Employees.OrderBy(e => e.Name, StringComparer.Ordinal).ToList());

    public Task<IReadOnlyList<Employee>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Employee>>(store.Employees.Where(e => ids.Contains(e.Id)).ToList());

    public void Add(Employee employee) => store.Employees.Add(employee);
}

internal sealed class FakeShifts(InMemoryStore store) : IShiftRepository
{
    public Task<Shift?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => Task.FromResult(store.Shifts.SingleOrDefault(s => s.Id == id));

    public Task<IReadOnlyList<Shift>> ListByDateRangeAsync(DateRange dates, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Shift>>(store.Shifts
            .Where(s => dates.Contains(s.Date))
            .OrderBy(s => s.Date)
            .ThenBy(s => s.StartTime)
            .ToList());

    public Task<IReadOnlyList<Shift>> ListAssignedToEmployeeAsync(Guid employeeId, DateRange dates, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Shift>>(store.Shifts
            .Where(s => s.AssignedEmployeeId == employeeId && dates.Contains(s.Date))
            .ToList());

    public void Add(Shift shift) => store.Shifts.Add(shift);

    public void Remove(Shift shift)
    {
        store.Shifts.Remove(shift);
        store.RemovedShifts.Add(shift);
    }
}

internal sealed class FakeRosterWeeks(InMemoryStore store) : IRosterWeekRepository
{
    public Task<bool> IsPublishedAsync(DateOnly date, CancellationToken cancellationToken)
        => Task.FromResult(store.RosterWeeks.Any(w => w.Status == RosterWeekStatus.Published && w.Dates.Contains(date)));

    public Task<RosterWeek?> GetByStartDateAsync(DateOnly startDate, CancellationToken cancellationToken)
        => Task.FromResult(store.RosterWeeks.SingleOrDefault(w => w.StartDate == startDate));

    public void Add(RosterWeek rosterWeek) => store.RosterWeeks.Add(rosterWeek);
}

internal sealed class FakeSettings(InMemoryStore store) : IRosterSettingsRepository
{
    public Task<RosterSettings> GetAsync(CancellationToken cancellationToken) => Task.FromResult(store.Settings);
}

internal sealed class FakeAuditLog(InMemoryStore store) : IAuditLog
{
    public (Guid? EntityId, int Take)? LastQuery { get; private set; }

    public void Add(AuditEntry entry) => store.AuditEntries.Add(entry);

    public Task<IReadOnlyList<AuditEntry>> ListAsync(Guid? entityId, int take, CancellationToken cancellationToken)
    {
        LastQuery = (entityId, take);
        return Task.FromResult<IReadOnlyList<AuditEntry>>(store.AuditEntries
            .Where(a => entityId is null || a.EntityId == entityId)
            .OrderByDescending(a => a.OccurredAt)
            .Take(take)
            .ToList());
    }
}

/// <summary>Records saves, transaction outcomes and the domain events a real unit of work would dispatch.</summary>
internal sealed class FakeUnitOfWork(InMemoryStore store) : IUnitOfWork
{
    public List<IDomainEvent> DispatchedEvents { get; } = [];

    public int Saves { get; private set; }

    public int Commits { get; private set; }

    public int Rollbacks { get; private set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        foreach (var aggregate in store.Aggregates)
        {
            DispatchedEvents.AddRange(aggregate.DomainEvents);
            aggregate.ClearDomainEvents();
        }

        store.RemovedShifts.Clear();
        Saves++;
        return Task.CompletedTask;
    }

    public async Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        try
        {
            var result = await operation(cancellationToken);
            if (result is Result { IsSuccess: false })
            {
                Rollbacks++;
            }
            else
            {
                Commits++;
            }

            return result;
        }
        catch
        {
            Rollbacks++;
            throw;
        }
    }
}

internal sealed class FixedUser(string? name) : ICurrentUser
{
    public string? Name => name;
}
