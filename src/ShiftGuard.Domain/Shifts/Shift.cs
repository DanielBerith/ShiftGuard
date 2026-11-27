using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Employees;

namespace ShiftGuard.Domain.Shifts;

public sealed class Shift : AggregateRoot
{
    // For EF Core.
    private Shift()
    {
        RequiredRole = null!;
    }

    public Guid Id { get; private set; }

    public DateOnly Date { get; private set; }

    public TimeOnly StartTime { get; private set; }

    public TimeOnly EndTime { get; private set; }

    public RoleName RequiredRole { get; private set; }

    public Guid? AssignedEmployeeId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public bool IsAssigned => AssignedEmployeeId.HasValue;

    public bool IsPublished => PublishedAt.HasValue;

    public ShiftSlot Slot => new(Id, Date, StartTime, EndTime, RequiredRole);

    public decimal Hours => Slot.Hours;

    /// <summary>Creates a new, unassigned shift.</summary>
    public static Shift Create(DateOnly date, TimeOnly startTime, TimeOnly endTime, RoleName requiredRole, DateTimeOffset now)
    {
        var id = Guid.CreateVersion7(now);
        _ = new ShiftSlot(id, date, startTime, endTime, requiredRole); // validates the times

        return new Shift
        {
            Id = id,
            Date = date,
            StartTime = startTime,
            EndTime = endTime,
            RequiredRole = requiredRole,
            CreatedAt = now,
        };
    }

    /// <summary>
    /// Changes when the shift happens and which role it needs. If the shift is assigned, the caller
    /// is responsible for checking the new slot against the rules first (see <see cref="Slot"/>).
    /// </summary>
    public void Reschedule(DateOnly date, TimeOnly startTime, TimeOnly endTime, RoleName requiredRole)
    {
        EnsureNotPublished();
        _ = new ShiftSlot(Id, date, startTime, endTime, requiredRole);

        Date = date;
        StartTime = startTime;
        EndTime = endTime;
        RequiredRole = requiredRole;
    }

    /// <summary>
    /// Puts <paramref name="employee"/> on the shift. Rule checks happen before this call;
    /// this method only records the change and raises <see cref="ShiftAssignmentChanged"/>.
    /// </summary>
    public void AssignTo(Employee employee, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(employee);
        EnsureNotPublished();

        if (AssignedEmployeeId == employee.Id)
        {
            return;
        }

        var previous = AssignedEmployeeId;
        AssignedEmployeeId = employee.Id;
        Raise(new ShiftAssignmentChanged(Id, Date, StartTime, EndTime, previous, employee.Id, now));
    }

    public void Unassign(DateTimeOffset now)
    {
        EnsureNotPublished();

        if (AssignedEmployeeId is not { } previous)
        {
            return;
        }

        AssignedEmployeeId = null;
        Raise(new ShiftAssignmentChanged(Id, Date, StartTime, EndTime, previous, null, now));
    }

    /// <summary>
    /// Call before deleting. Removing an assigned shift takes the employee off it, which is an
    /// assignment change and is raised (and audited) as one.
    /// </summary>
    public void PrepareForRemoval(DateTimeOffset now)
    {
        EnsureNotPublished();
        Unassign(now);
    }

    /// <summary>Locks the shift. Only <see cref="Rosters.RosterWeek.Publish"/> may do this.</summary>
    internal void MarkPublished(DateTimeOffset now)
    {
        PublishedAt ??= now;
    }

    private void EnsureNotPublished()
    {
        if (IsPublished)
        {
            throw new DomainException(
                "shift.published",
                $"The shift on {Slot.Describe()} is part of a published roster and cannot be changed.",
                DomainErrorKind.Conflict);
        }
    }
}
