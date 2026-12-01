using ShiftGuard.Application.Abstractions;
using ShiftGuard.Application.Common;
using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.Application.Shifts;

public sealed class ShiftService(
    IShiftRepository shifts,
    IEmployeeRepository employees,
    IRosterWeekRepository rosterWeeks,
    IRosterSettingsRepository settings,
    AssignmentChecker checker,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public const int MaxListDays = 366;

    public async Task<Result<IReadOnlyList<ShiftDto>>> ListAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (to < from)
        {
            return Errors.InvalidDateRange("'to' must be on or after 'from'.");
        }

        var range = new DateRange(from, to);
        if (range.DayCount > MaxListDays)
        {
            return Errors.InvalidDateRange($"A date range can cover at most {MaxListDays} days.");
        }

        var found = await shifts.ListByDateRangeAsync(range, cancellationToken);
        return Result.Success<IReadOnlyList<ShiftDto>>(found.Select(ShiftDto.From).ToList());
    }

    public async Task<Result<ShiftDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var shift = await shifts.GetByIdAsync(id, cancellationToken);
        return shift is null ? Errors.ShiftNotFound(id) : ShiftDto.From(shift);
    }

    public Task<Result<ShiftDto>> CreateAsync(ShiftRequest request, CancellationToken cancellationToken)
        => unitOfWork.InTransactionAsync(ct => CreateCoreAsync(request, ct), cancellationToken);

    private async Task<Result<ShiftDto>> CreateCoreAsync(ShiftRequest request, CancellationToken cancellationToken)
    {
        var role = RoleName.From(request.RequiredRole);

        if (await rosterWeeks.IsPublishedAsync(request.Date, cancellationToken))
        {
            return Errors.WeekPublished(request.Date);
        }

        var shift = Shift.Create(request.Date, request.StartTime, request.EndTime, role, timeProvider.GetUtcNow());
        shifts.Add(shift);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ShiftDto.From(shift);
    }

    /// <summary>
    /// Replaces a shift's date, times and role. If someone is assigned, the new slot is checked
    /// against the rules for them first, so an edit cannot sneak a violation past the assignment check.
    /// </summary>
    public Task<Result<ShiftDto>> UpdateAsync(Guid id, ShiftRequest request, CancellationToken cancellationToken)
        => unitOfWork.InTransactionAsync(ct => UpdateCoreAsync(id, request, ct), cancellationToken);

    private async Task<Result<ShiftDto>> UpdateCoreAsync(Guid id, ShiftRequest request, CancellationToken cancellationToken)
    {
        var shift = await shifts.GetByIdAsync(id, cancellationToken);
        if (shift is null)
        {
            return Errors.ShiftNotFound(id);
        }

        if (shift.IsPublished)
        {
            return Errors.ShiftPublished(shift);
        }

        if (request.Date != shift.Date && await rosterWeeks.IsPublishedAsync(request.Date, cancellationToken))
        {
            return Errors.WeekPublished(request.Date);
        }

        var proposed = new ShiftSlot(shift.Id, request.Date, request.StartTime, request.EndTime, RoleName.From(request.RequiredRole));

        if (shift.AssignedEmployeeId is { } employeeId)
        {
            var employee = await employees.GetByIdAsync(employeeId, cancellationToken)
                ?? throw new InvalidOperationException($"Shift {shift.Id} is assigned to missing employee {employeeId}.");

            var violations = await checker.CheckAsync(employee, proposed, await settings.GetAsync(cancellationToken), cancellationToken);
            if (violations.Count > 0)
            {
                return Errors.RulesBroken(
                    "shift.update_breaks_rules",
                    $"This change would break {violations.Count} rule(s) for {employee.Name}, who is assigned to the shift.",
                    violations);
            }
        }

        shift.Reschedule(proposed.Date, proposed.StartTime, proposed.EndTime, proposed.RequiredRole);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ShiftDto.From(shift);
    }

    public Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken)
        => unitOfWork.InTransactionAsync(ct => DeleteCoreAsync(id, ct), cancellationToken);

    private async Task<Result> DeleteCoreAsync(Guid id, CancellationToken cancellationToken)
    {
        var shift = await shifts.GetByIdAsync(id, cancellationToken);
        if (shift is null)
        {
            return Errors.ShiftNotFound(id);
        }

        if (shift.IsPublished)
        {
            return Errors.ShiftPublished(shift);
        }

        shift.PrepareForRemoval(timeProvider.GetUtcNow());
        shifts.Remove(shift);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>Assigns (or reassigns) an employee after checking every rule. Nothing is saved if any rule is broken.</summary>
    public Task<Result<ShiftDto>> AssignAsync(Guid shiftId, AssignEmployeeRequest request, CancellationToken cancellationToken)
        => unitOfWork.InTransactionAsync(ct => AssignCoreAsync(shiftId, request, ct), cancellationToken);

    private async Task<Result<ShiftDto>> AssignCoreAsync(Guid shiftId, AssignEmployeeRequest request, CancellationToken cancellationToken)
    {
        var shift = await shifts.GetByIdAsync(shiftId, cancellationToken);
        if (shift is null)
        {
            return Errors.ShiftNotFound(shiftId);
        }

        if (shift.IsPublished)
        {
            return Errors.ShiftPublished(shift);
        }

        var employee = await employees.GetByIdAsync(request.EmployeeId, cancellationToken);
        if (employee is null)
        {
            return Errors.EmployeeNotFound(request.EmployeeId);
        }

        if (shift.AssignedEmployeeId == employee.Id)
        {
            return ShiftDto.From(shift);
        }

        var violations = await checker.CheckAsync(employee, shift.Slot, await settings.GetAsync(cancellationToken), cancellationToken);
        if (violations.Count > 0)
        {
            return Errors.RulesBroken(
                "assignment.breaks_rules",
                $"{employee.Name} cannot be assigned to {shift.Slot.Describe()}: {violations.Count} rule(s) broken.",
                violations);
        }

        shift.AssignTo(employee, timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ShiftDto.From(shift);
    }

    public Task<Result<ShiftDto>> UnassignAsync(Guid shiftId, CancellationToken cancellationToken)
        => unitOfWork.InTransactionAsync(ct => UnassignCoreAsync(shiftId, ct), cancellationToken);

    private async Task<Result<ShiftDto>> UnassignCoreAsync(Guid shiftId, CancellationToken cancellationToken)
    {
        var shift = await shifts.GetByIdAsync(shiftId, cancellationToken);
        if (shift is null)
        {
            return Errors.ShiftNotFound(shiftId);
        }

        if (shift.IsPublished)
        {
            return Errors.ShiftPublished(shift);
        }

        shift.Unassign(timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ShiftDto.From(shift);
    }
}
