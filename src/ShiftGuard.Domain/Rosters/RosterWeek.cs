using ShiftGuard.Domain.Common;

namespace ShiftGuard.Domain.Rosters;

public enum RosterWeekStatus
{
    Draft,
    Published,
}

/// <summary>
/// A roster week's lifecycle record. Today a row exists only once a week is published; the status
/// leaves room for later states (e.g. generated, awaiting approval).
/// </summary>
public sealed class RosterWeek : AggregateRoot
{
    // For EF Core.
    private RosterWeek()
    {
    }

    public Guid Id { get; private set; }

    public DateOnly StartDate { get; private set; }

    public DateOnly EndDate { get; private set; }

    public RosterWeekStatus Status { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public string? PublishedBy { get; private set; }

    public DateRange Dates => new(StartDate, EndDate);

    /// <summary>
    /// Publishes a week. Only allowed when <paramref name="validation"/> is clean. Locks every shift in
    /// the week and raises <see cref="RosterPublished"/>.
    /// </summary>
    public static RosterWeek Publish(RosterValidationResult validation, string? publishedBy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(validation);

        if (!validation.IsValid)
        {
            throw new DomainException(
                "roster.not_valid",
                $"The week {DisplayFormat.Range(validation.Week)} has {validation.Violations.Count} rule violation(s) and {validation.UncoveredShifts.Count} uncovered shift(s) and cannot be published.",
                DomainErrorKind.Conflict);
        }

        var week = new RosterWeek
        {
            Id = Guid.CreateVersion7(now),
            StartDate = validation.Week.Start,
            EndDate = validation.Week.End,
            Status = RosterWeekStatus.Published,
            PublishedAt = now,
            PublishedBy = publishedBy,
        };

        foreach (var shift in validation.Shifts)
        {
            shift.MarkPublished(now);
        }

        week.Raise(new RosterPublished(
            week.Id,
            week.StartDate,
            week.EndDate,
            validation.Shifts.Select(s => s.Id).ToList(),
            validation.Shifts.Where(s => s.IsAssigned).Select(s => s.AssignedEmployeeId!.Value).Distinct().ToList(),
            publishedBy,
            now));

        return week;
    }
}
