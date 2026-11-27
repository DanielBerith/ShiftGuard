using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Rules;
using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.Application.Common;

/// <summary>The application's expected errors, in one place so codes stay consistent.</summary>
public static class Errors
{
    public static Error EmployeeNotFound(Guid id)
        => Error.NotFound("employee.not_found", $"Employee {id} was not found.");

    public static Error ShiftNotFound(Guid id)
        => Error.NotFound("shift.not_found", $"Shift {id} was not found.");

    public static Error ShiftPublished(Shift shift)
        => Error.Conflict("shift.published", $"The shift on {shift.Slot.Describe()} is part of a published roster and cannot be changed.");

    public static Error WeekPublished(DateOnly date)
        => Error.Conflict("roster.week_published", $"{DisplayFormat.Day(date)} is in a published roster week; shifts cannot be added to or moved into it.");

    public static Error WeekAlreadyPublished(DateRange week)
        => Error.Conflict("roster.already_published", $"The week {DisplayFormat.Range(week)} is already published.");

    public static Error InvalidDateRange(string message)
        => Error.Validation("date_range.invalid", message);

    public static Error RulesBroken(string code, string message, IReadOnlyList<RuleViolation> violations)
        => new(ErrorKind.RuleViolation, code, message)
        {
            Extensions = new Dictionary<string, object?>
            {
                ["violations"] = violations.Select(RuleViolationDto.From).ToList(),
            },
        };
}

public sealed record RuleViolationDto(string Rule, string Message, Guid EmployeeId, IReadOnlyList<Guid> ShiftIds)
{
    public static RuleViolationDto From(RuleViolation violation)
        => new(violation.Rule, violation.Message, violation.EmployeeId, violation.ShiftIds);
}
