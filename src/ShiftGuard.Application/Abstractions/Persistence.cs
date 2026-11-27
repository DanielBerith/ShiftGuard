using ShiftGuard.Domain.Auditing;
using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Rosters;
using ShiftGuard.Domain.Settings;
using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.Application.Abstractions;

public interface IEmployeeRepository
{
    Task<Employee?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Employee>> ListAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Employee>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    void Add(Employee employee);
}

public interface IShiftRepository
{
    Task<Shift?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>All shifts (assigned or not) starting within <paramref name="dates"/>, in start order.</summary>
    Task<IReadOnlyList<Shift>> ListByDateRangeAsync(DateRange dates, CancellationToken cancellationToken);

    /// <summary>Shifts assigned to one employee starting within <paramref name="dates"/>.</summary>
    Task<IReadOnlyList<Shift>> ListAssignedToEmployeeAsync(Guid employeeId, DateRange dates, CancellationToken cancellationToken);

    void Add(Shift shift);

    void Remove(Shift shift);
}

public interface IRosterWeekRepository
{
    /// <summary>True when <paramref name="date"/> falls inside a published roster week.</summary>
    Task<bool> IsPublishedAsync(DateOnly date, CancellationToken cancellationToken);

    Task<RosterWeek?> GetByStartDateAsync(DateOnly startDate, CancellationToken cancellationToken);

    void Add(RosterWeek rosterWeek);
}

public interface IRosterSettingsRepository
{
    Task<RosterSettings> GetAsync(CancellationToken cancellationToken);
}

public interface IAuditLog
{
    void Add(AuditEntry entry);

    Task<IReadOnlyList<AuditEntry>> ListAsync(Guid? entityId, int take, CancellationToken cancellationToken);
}

public interface IUnitOfWork
{
    /// <summary>
    /// Dispatches pending domain events to their handlers, then saves everything (including what the
    /// handlers added, such as audit entries) in one transaction.
    /// </summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
