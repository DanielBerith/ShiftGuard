using ShiftGuard.Application.Abstractions;
using ShiftGuard.Application.Common;
using ShiftGuard.Application.Shifts;
using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Rosters;

namespace ShiftGuard.Application.Rosters;

/// <summary>Week-level use cases. Every method accepts any date and works on the roster week containing it.</summary>
public sealed class RosterService(
    IShiftRepository shifts,
    IEmployeeRepository employees,
    IRosterWeekRepository rosterWeeks,
    IRosterSettingsRepository settings,
    RosterValidator validator,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
{
    public async Task<WeekValidationDto> ValidateWeekAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var (validation, rosterWeek) = await ValidateCoreAsync(date, cancellationToken);
        return WeekValidationDto.From(validation, rosterWeek);
    }

    /// <summary>Publishes the week if, and only if, validation is clean. Locks every shift in it.</summary>
    public Task<Result<PublishedWeekDto>> PublishWeekAsync(DateOnly date, CancellationToken cancellationToken)
        => unitOfWork.InTransactionAsync(ct => PublishWeekCoreAsync(date, ct), cancellationToken);

    private async Task<Result<PublishedWeekDto>> PublishWeekCoreAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var (validation, existing) = await ValidateCoreAsync(date, cancellationToken);

        if (existing?.Status == RosterWeekStatus.Published)
        {
            return Errors.WeekAlreadyPublished(validation.Week);
        }

        if (!validation.IsValid)
        {
            return new Error(
                ErrorKind.RuleViolation,
                "roster.not_valid",
                $"The week {DisplayFormat.Range(validation.Week)} cannot be published: {validation.Violations.Count} rule violation(s), {validation.UncoveredShifts.Count} uncovered shift(s).")
            {
                Extensions = new Dictionary<string, object?>
                {
                    ["violations"] = validation.Violations.Select(RuleViolationDto.From).ToList(),
                    ["uncoveredShifts"] = validation.UncoveredShifts.Select(ShiftDto.From).ToList(),
                },
            };
        }

        var rosterWeek = RosterWeek.Publish(validation, currentUser.Name, timeProvider.GetUtcNow());
        rosterWeeks.Add(rosterWeek);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new PublishedWeekDto(
            rosterWeek.Id,
            rosterWeek.StartDate,
            rosterWeek.EndDate,
            rosterWeek.PublishedAt!.Value,
            rosterWeek.PublishedBy,
            validation.Shifts.Count);
    }

    /// <summary>Hours per employee for the week, split into regular and overtime against contracted hours.</summary>
    public async Task<WeekHoursDto> GetWeeklyHoursAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        var week = RosterCalendar.WeekContaining(date, current.WeekStartsOn);
        var shiftsInWeek = await shifts.ListByDateRangeAsync(week, cancellationToken);
        var everyone = await employees.ListAsync(cancellationToken);

        var rows = everyone
            .Select(e => (Employee: e, Hours: WeeklyHoursSummary.For(e, week, shiftsInWeek)))
            .Select(x => new EmployeeHoursDto(
                x.Employee.Id,
                x.Employee.Name,
                x.Employee.Role.Value,
                x.Hours.ContractedHours,
                x.Hours.TotalHours,
                x.Hours.RegularHours,
                x.Hours.OvertimeHours,
                x.Hours.ShiftCount))
            .ToList();

        return new WeekHoursDto(week.Start, week.End, rows);
    }

    private async Task<(RosterValidationResult Validation, RosterWeek? RosterWeek)> ValidateCoreAsync(
        DateOnly date,
        CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        var week = RosterCalendar.WeekContaining(date, current.WeekStartsOn);

        var shiftsInWindow = await shifts.ListByDateRangeAsync(validator.RequiredWindow(week, current), cancellationToken);
        var employeeIds = shiftsInWindow
            .Where(s => s.IsAssigned)
            .Select(s => s.AssignedEmployeeId!.Value)
            .ToHashSet();
        var assignedEmployees = await employees.ListByIdsAsync(employeeIds, cancellationToken);

        var validation = validator.Validate(week, shiftsInWindow, assignedEmployees.ToDictionary(e => e.Id), current);
        var rosterWeek = await rosterWeeks.GetByStartDateAsync(week.Start, cancellationToken);
        return (validation, rosterWeek);
    }
}
