using Microsoft.Extensions.Time.Testing;
using ShiftGuard.Application.Abstractions;
using ShiftGuard.Application.Auditing;
using ShiftGuard.Application.Common;
using ShiftGuard.Application.Employees;
using ShiftGuard.Application.Rosters;
using ShiftGuard.Application.Settings;
using ShiftGuard.Application.Shifts;
using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Rosters;
using ShiftGuard.Domain.Shifts;
using ShiftGuard.UnitTests.TestData;

namespace ShiftGuard.UnitTests.Application;

/// <summary>Builds the application services over in-memory fakes and the real rule engine.</summary>
internal sealed class UseCaseHarness
{
    public const string ManagerName = "Test Manager";

    public UseCaseHarness()
    {
        UnitOfWork = new FakeUnitOfWork(Store);
        AuditLog = new FakeAuditLog(Store);
    }

    public InMemoryStore Store { get; } = new();

    public FakeUnitOfWork UnitOfWork { get; }

    public FakeAuditLog AuditLog { get; }

    public FakeTimeProvider Clock { get; } = new(Build.Now);

    public ICurrentUser User { get; set; } = new FixedUser(ManagerName);

    public ShiftService Shifts => new(
        new FakeShifts(Store),
        new FakeEmployees(Store),
        new FakeRosterWeeks(Store),
        new FakeSettings(Store),
        new AssignmentChecker(new FakeShifts(Store), Build.Engine),
        UnitOfWork,
        Clock);

    public RosterService Rosters => new(
        new FakeShifts(Store),
        new FakeEmployees(Store),
        new FakeRosterWeeks(Store),
        new FakeSettings(Store),
        new RosterValidator(Build.Engine),
        UnitOfWork,
        User,
        Clock);

    public EmployeeService Employees => new(new FakeEmployees(Store), UnitOfWork);

    public SettingsService Settings => new(new FakeSettings(Store), UnitOfWork);

    public AuditService Audit => new(AuditLog);

    public Employee AddEmployee(string name = "Employee A", string role = "Nurse", decimal contractedHours = 38m)
    {
        var employee = Employee.Create(name, RoleName.From(role), contractedHours);
        Store.Employees.Add(employee);
        return employee;
    }

    public Shift AddShift(string date, string start, string end, string role = "Nurse", Employee? assignee = null)
    {
        var shift = Build.Shift(date, start, end, RoleName.From(role));
        if (assignee is not null)
        {
            shift.AssignTo(assignee, Build.Now);
            shift.ClearDomainEvents();
        }

        Store.Shifts.Add(shift);
        return shift;
    }

    /// <summary>Marks the week containing <paramref name="anyDate"/> as published, locking its shifts.</summary>
    public RosterWeek PublishWeek(string anyDate)
    {
        var week = RosterCalendar.WeekContaining(Build.Date(anyDate), Store.Settings.WeekStartsOn);
        var shifts = Store.Shifts.Where(s => week.Contains(s.Date)).ToList();
        var rosterWeek = RosterWeek.Publish(new RosterValidationResult(week, shifts, [], []), ManagerName, Build.Now);
        rosterWeek.ClearDomainEvents();
        Store.RosterWeeks.Add(rosterWeek);
        return rosterWeek;
    }

    public static ShiftRequest Request(string date, string start, string end, string role = "Nurse")
        => new() { Date = Build.Date(date), StartTime = Build.Time(start), EndTime = Build.Time(end), RequiredRole = role };
}

internal static class ResultAssert
{
    public static Error Failed(Result result, ErrorKind kind, string code)
    {
        Assert.False(result.IsSuccess, "Expected a failed result.");
        Assert.Equal((kind, code), (result.Error!.Kind, result.Error.Code));
        return result.Error;
    }

    public static T Succeeded<T>(Result<T> result)
    {
        Assert.True(result.IsSuccess, result.Error is null ? null : $"{result.Error.Code}: {result.Error.Message}");
        return result.Value;
    }

    public static IReadOnlyList<RuleViolationDto> Violations(Error error)
        => Assert.IsAssignableFrom<IReadOnlyList<RuleViolationDto>>(error.Extensions["violations"]);
}
