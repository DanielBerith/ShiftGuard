using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Rosters;
using ShiftGuard.Domain.Settings;
using static ShiftGuard.UnitTests.TestData.Build;

namespace ShiftGuard.UnitTests.Domain;

public class RosterWeekTests
{
    private static readonly DateRange Week = new(Date("2026-11-30"), Date("2026-12-06"));

    [Fact]
    public void Publishing_a_clean_week_locks_every_shift_and_raises_an_event()
    {
        var (employeeA, employeeB) = (Staff("Employee A"), Staff("Employee B"));
        var shifts = new[]
        {
            AssignedShift(employeeA, "2026-11-30", "08:00", "16:00"),
            AssignedShift(employeeB, "2026-12-06", "22:00", "06:00"),
        };
        var validation = new RosterValidationResult(Week, shifts, [], []);

        var rosterWeek = RosterWeek.Publish(validation, "manager", Now);

        Assert.Equal(RosterWeekStatus.Published, rosterWeek.Status);
        Assert.All(shifts, s => Assert.True(s.IsPublished));
        var raised = Assert.IsType<RosterPublished>(Assert.Single(rosterWeek.DomainEvents));
        Assert.Equal(shifts.Select(s => s.Id), raised.ShiftIds);
        Assert.Equal(new HashSet<Guid> { employeeA.Id, employeeB.Id }, raised.EmployeeIds.ToHashSet());
        Assert.Equal((Week.Start, Week.End, "manager"), (raised.WeekStart, raised.WeekEnd, raised.PublishedBy));
    }

    [Fact]
    public void A_week_with_problems_cannot_be_published()
    {
        var open = Shift("2026-11-30", "08:00", "16:00");
        var validation = new RosterValidationResult(Week, [open], [], [open]);

        var error = Assert.Throws<DomainException>(() => RosterWeek.Publish(validation, null, Now));

        Assert.Equal(DomainErrorKind.Conflict, error.Kind);
        Assert.False(open.IsPublished);
    }
}

public class WeeklyHoursSummaryTests
{
    private static readonly DateRange Week = new(Date("2026-11-30"), Date("2026-12-06"));

    [Fact]
    public void Hours_within_the_contract_are_all_regular()
    {
        var employeeA = Staff(contractedHours: 38m);
        var shifts = Enumerable.Range(0, 4).Select(i => AssignedShift(employeeA, $"2026-12-0{i + 1}", "08:00", "15:30")); // 4 x 7.5h

        var summary = WeeklyHoursSummary.For(employeeA, Week, shifts);

        Assert.Equal((30m, 30m, 0m, 4), (summary.TotalHours, summary.RegularHours, summary.OvertimeHours, summary.ShiftCount));
    }

    [Fact]
    public void Hours_beyond_the_contract_are_overtime()
    {
        var employeeA = Staff(contractedHours: 38m);
        var shifts = Enumerable.Range(0, 4).Select(i => AssignedShift(employeeA, $"2026-12-0{i + 1}", "07:00", "18:00")); // 4 x 11h

        var summary = WeeklyHoursSummary.For(employeeA, Week, shifts);

        Assert.Equal((44m, 38m, 6m), (summary.TotalHours, summary.RegularHours, summary.OvertimeHours));
    }

    [Fact]
    public void Counts_this_employees_shifts_that_start_in_the_week_across_the_month_end()
    {
        var (employeeA, employeeB) = (Staff("Employee A"), Staff("Employee B"));
        var shifts = new[]
        {
            AssignedShift(employeeA, "2026-11-29", "22:00", "06:00"), // previous week: excluded although it ends on Monday
            AssignedShift(employeeA, "2026-11-30", "22:00", "06:00"), // Monday 30 Nov: 8h
            AssignedShift(employeeA, "2026-12-01", "22:00", "06:00"), // Tuesday 1 Dec: 8h
            AssignedShift(employeeA, "2026-12-06", "20:00", "06:00"), // Sunday night into next week: 10h, counted here
            AssignedShift(employeeB, "2026-12-02", "08:00", "16:00"),   // someone else
            Shift("2026-12-03", "08:00", "16:00"),                // unassigned
        };

        var summary = WeeklyHoursSummary.For(employeeA, Week, shifts);

        Assert.Equal((26m, 3), (summary.TotalHours, summary.ShiftCount));
    }

    [Fact]
    public void Zero_hour_contract_makes_every_hour_overtime()
    {
        var casual = Staff(contractedHours: 0m);

        var summary = WeeklyHoursSummary.For(casual, Week, [AssignedShift(casual, "2026-12-01", "08:00", "12:00")]);

        Assert.Equal((0m, 4m), (summary.RegularHours, summary.OvertimeHours));
    }
}

public class RosterSettingsTests
{
    [Fact]
    public void Defaults_are_sensible_working_time_limits()
    {
        var defaults = RosterSettings.CreateDefault();

        Assert.Equal(
            (12m, 48m, 11m, 6, DayOfWeek.Monday),
            (defaults.MaxHoursPerDay, defaults.MaxHoursPerWeek, defaults.MinRestHoursBetweenShifts, defaults.MaxConsecutiveWorkingDays, defaults.WeekStartsOn));
    }

    [Theory]
    [InlineData(0, 48, 11, 6)]   // no daily hours
    [InlineData(25, 48, 11, 6)]  // more than a day
    [InlineData(12, 10, 11, 6)]  // daily above weekly
    [InlineData(12, 48, -1, 6)]  // negative rest
    [InlineData(12, 48, 11, 0)]  // no working days
    [InlineData(12, 48, 11, 32)] // beyond the supported limit
    public void Invalid_limits_are_rejected(int maxDay, int maxWeek, int minRest, int maxConsecutive)
    {
        var error = Assert.Throws<DomainException>(() => RosterSettings.Create(maxDay, maxWeek, minRest, maxConsecutive, DayOfWeek.Monday));

        Assert.Equal("settings.invalid", error.Code);
    }
}
