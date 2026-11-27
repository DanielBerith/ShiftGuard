using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Employees;

namespace ShiftGuard.Domain.Shifts;

/// <summary>
/// An immutable description of when a shift happens and which role it needs.
/// <para>
/// Rules evaluate slots rather than <see cref="Shift"/> entities, so a proposed change (a new
/// time for an assigned shift, for example) can be checked before anything is modified.
/// </para>
/// <para>
/// Times are local wall-clock times in the roster's single time zone. A shift whose end time is
/// earlier than its start time finishes on the following day. All hours are attributed to
/// <see cref="Date"/>, the day the shift starts: a Monday 22:00-06:00 night counts as 8 hours on Monday.
/// </para>
/// </summary>
public sealed record ShiftSlot
{
    public ShiftSlot(Guid shiftId, DateOnly date, TimeOnly startTime, TimeOnly endTime, RoleName requiredRole)
    {
        if (startTime == endTime)
        {
            throw new DomainException("shift.zero_length", "A shift's start and end time cannot be the same.");
        }

        ShiftId = shiftId;
        Date = date;
        StartTime = startTime;
        EndTime = endTime;
        RequiredRole = requiredRole ?? throw new ArgumentNullException(nameof(requiredRole));
    }

    public Guid ShiftId { get; }

    /// <summary>The day the shift starts on. Hours, days and weeks are attributed to this date.</summary>
    public DateOnly Date { get; }

    public TimeOnly StartTime { get; }

    public TimeOnly EndTime { get; }

    public RoleName RequiredRole { get; }

    public bool CrossesMidnight => EndTime < StartTime;

    public DateTime StartsAt => Date.ToDateTime(StartTime);

    public DateTime EndsAt => (CrossesMidnight ? Date.AddDays(1) : Date).ToDateTime(EndTime);

    public TimeSpan Duration => EndsAt - StartsAt;

    public decimal Hours => (decimal)Duration.Ticks / TimeSpan.TicksPerHour;

    /// <summary>True when the two slots share any moment. Back-to-back slots (one ends as the other starts) do not overlap.</summary>
    public bool Overlaps(ShiftSlot other) => StartsAt < other.EndsAt && other.StartsAt < EndsAt;

    public string Describe()
        => $"{DisplayFormat.Day(Date)} {DisplayFormat.Time(StartTime)}-{DisplayFormat.Time(EndTime)}{(CrossesMidnight ? " (+1)" : string.Empty)}";

    public override string ToString() => Describe();
}
