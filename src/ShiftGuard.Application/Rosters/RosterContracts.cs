using ShiftGuard.Application.Common;
using ShiftGuard.Application.Shifts;
using ShiftGuard.Domain.Rosters;

namespace ShiftGuard.Application.Rosters;

public sealed record WeekValidationDto(
    DateOnly WeekStart,
    DateOnly WeekEnd,
    bool IsValid,
    bool IsPublished,
    DateTimeOffset? PublishedAt,
    int ShiftCount,
    IReadOnlyList<RuleViolationDto> Violations,
    IReadOnlyList<ShiftDto> UncoveredShifts)
{
    public static WeekValidationDto From(RosterValidationResult result, RosterWeek? rosterWeek)
        => new(
            result.Week.Start,
            result.Week.End,
            result.IsValid,
            rosterWeek?.Status == RosterWeekStatus.Published,
            rosterWeek?.PublishedAt,
            result.Shifts.Count,
            result.Violations.Select(RuleViolationDto.From).ToList(),
            result.UncoveredShifts.Select(ShiftDto.From).ToList());
}

public sealed record PublishedWeekDto(
    Guid Id,
    DateOnly WeekStart,
    DateOnly WeekEnd,
    DateTimeOffset PublishedAt,
    string? PublishedBy,
    int ShiftCount);

public sealed record WeekHoursDto(DateOnly WeekStart, DateOnly WeekEnd, IReadOnlyList<EmployeeHoursDto> Employees);

public sealed record EmployeeHoursDto(
    Guid EmployeeId,
    string Name,
    string Role,
    decimal ContractedHours,
    decimal TotalHours,
    decimal RegularHours,
    decimal OvertimeHours,
    int ShiftCount);
