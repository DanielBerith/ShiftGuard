using System.Globalization;
using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Rules;
using ShiftGuard.Domain.Settings;
using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.UnitTests.TestData;

/// <summary>
/// Terse builders for rule tests. Dates are ISO strings, times are "HH:mm".
/// Reference week: Mon 2026-11-30 to Sun 2026-12-06, which crosses the November/December month end.
/// </summary>
internal static class Build
{
    public static readonly RoleName Nurse = RoleName.From("Nurse");
    public static readonly RoleName Doctor = RoleName.From("Doctor");
    public static readonly DateTimeOffset Now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    /// <summary>An engine with every production rule.</summary>
    public static readonly AssignmentRuleEngine Engine = new(
    [
        new NoOverlappingShiftsRule(),
        new RoleMatchRule(),
        new MaxDailyHoursRule(),
        new MaxWeeklyHoursRule(),
        new MinimumRestRule(),
        new MaxConsecutiveDaysRule(),
    ]);

    public static DateOnly Date(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static TimeOnly Time(string hhmm) => TimeOnly.ParseExact(hhmm, "HH:mm", CultureInfo.InvariantCulture);

    public static ShiftSlot Slot(string date, string start, string end, RoleName? role = null)
        => new(Guid.NewGuid(), Date(date), Time(start), Time(end), role ?? Nurse);

    public static Shift Shift(string date, string start, string end, RoleName? role = null)
        => global::ShiftGuard.Domain.Shifts.Shift.Create(Date(date), Time(start), Time(end), role ?? Nurse, Now);

    public static Shift AssignedShift(Employee employee, string date, string start, string end)
    {
        var shift = Shift(date, start, end, employee.Role);
        shift.AssignTo(employee, Now);
        shift.ClearDomainEvents();
        return shift;
    }

    public static Employee Staff(string name = "Employee A", RoleName? role = null, decimal contractedHours = 38m)
        => Employee.Create(name, role ?? Nurse, contractedHours);

    public static RosterSettings Settings(
        decimal maxHoursPerDay = 12m,
        decimal maxHoursPerWeek = 48m,
        decimal minRestHours = 11m,
        int maxConsecutiveDays = 6,
        DayOfWeek weekStartsOn = DayOfWeek.Monday)
        => RosterSettings.Create(maxHoursPerDay, maxHoursPerWeek, minRestHours, maxConsecutiveDays, weekStartsOn);

    public static AssignmentContext Context(
        ShiftSlot candidate,
        IEnumerable<ShiftSlot>? others = null,
        RosterSettings? settings = null,
        Employee? employee = null)
        => new(employee ?? Staff(), candidate, others ?? [], settings ?? Settings());

    /// <summary>One slot per day from <paramref name="firstDate"/> for <paramref name="days"/> days, same times each day.</summary>
    public static List<ShiftSlot> Daily(string firstDate, int days, string start, string end)
        => Enumerable.Range(0, days)
            .Select(i => new ShiftSlot(Guid.NewGuid(), Date(firstDate).AddDays(i), Time(start), Time(end), Nurse))
            .ToList();
}
