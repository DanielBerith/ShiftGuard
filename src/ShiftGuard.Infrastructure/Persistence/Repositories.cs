using Microsoft.EntityFrameworkCore;
using ShiftGuard.Application.Abstractions;
using ShiftGuard.Domain.Auditing;
using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Rosters;
using ShiftGuard.Domain.Settings;
using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.Infrastructure.Persistence;

internal sealed class EmployeeRepository(ShiftGuardDbContext db) : IEmployeeRepository
{
    public async Task<Employee?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => await db.Employees.FindAsync([id], cancellationToken);

    public async Task<IReadOnlyList<Employee>> ListAsync(CancellationToken cancellationToken)
        => await db.Employees.OrderBy(e => e.Name).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Employee>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
        => ids.Count == 0 ? [] : await db.Employees.Where(e => ids.Contains(e.Id)).ToListAsync(cancellationToken);

    public void Add(Employee employee) => db.Employees.Add(employee);
}

internal sealed class ShiftRepository(ShiftGuardDbContext db) : IShiftRepository
{
    public async Task<Shift?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => await db.Shifts.FindAsync([id], cancellationToken);

    public async Task<IReadOnlyList<Shift>> ListByDateRangeAsync(DateRange dates, CancellationToken cancellationToken)
    {
        var (from, to) = (dates.Start, dates.End);
        return await db.Shifts
            .Where(s => s.Date >= from && s.Date <= to)
            .OrderBy(s => s.Date)
            .ThenBy(s => s.StartTime)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Shift>> ListAssignedToEmployeeAsync(Guid employeeId, DateRange dates, CancellationToken cancellationToken)
    {
        var (from, to) = (dates.Start, dates.End);
        return await db.Shifts
            .Where(s => s.AssignedEmployeeId == employeeId && s.Date >= from && s.Date <= to)
            .ToListAsync(cancellationToken);
    }

    public void Add(Shift shift) => db.Shifts.Add(shift);

    public void Remove(Shift shift) => db.Shifts.Remove(shift);
}

internal sealed class RosterWeekRepository(ShiftGuardDbContext db) : IRosterWeekRepository
{
    public Task<bool> IsPublishedAsync(DateOnly date, CancellationToken cancellationToken)
        => db.RosterWeeks.AnyAsync(
            w => w.Status == RosterWeekStatus.Published && w.StartDate <= date && w.EndDate >= date,
            cancellationToken);

    public Task<RosterWeek?> GetByStartDateAsync(DateOnly startDate, CancellationToken cancellationToken)
        => db.RosterWeeks.FirstOrDefaultAsync(w => w.StartDate == startDate, cancellationToken);

    public void Add(RosterWeek rosterWeek) => db.RosterWeeks.Add(rosterWeek);
}

internal sealed class RosterSettingsRepository(ShiftGuardDbContext db) : IRosterSettingsRepository
{
    public async Task<RosterSettings> GetAsync(CancellationToken cancellationToken)
        => await db.RosterSettings.SingleOrDefaultAsync(s => s.Id == RosterSettings.SingletonId, cancellationToken)
            ?? throw new InvalidOperationException("The roster settings row is missing. Apply the database migrations.");
}

internal sealed class AuditLog(ShiftGuardDbContext db) : IAuditLog
{
    public void Add(AuditEntry entry) => db.AuditEntries.Add(entry);

    public async Task<IReadOnlyList<AuditEntry>> ListAsync(Guid? entityId, int take, CancellationToken cancellationToken)
    {
        var query = db.AuditEntries.AsNoTracking();
        if (entityId is { } id)
        {
            query = query.Where(a => a.EntityId == id);
        }

        return await query
            .OrderByDescending(a => a.OccurredAt)
            .ThenByDescending(a => a.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }
}
