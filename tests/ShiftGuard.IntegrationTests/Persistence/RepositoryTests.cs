using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShiftGuard.Application.Abstractions;
using ShiftGuard.Domain.Auditing;
using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Rosters;
using ShiftGuard.Infrastructure.Persistence;
using static ShiftGuard.IntegrationTests.Persistence.TestData;

namespace ShiftGuard.IntegrationTests.Persistence;

public class RepositoryTests : IAsyncLifetime
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly DateRange Week = new(D("2026-11-30"), D("2026-12-06"));
    private TestDatabase _db = null!;

    public async Task InitializeAsync() => _db = await TestDatabase.CreateAsync();

    public async Task DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task Date_range_queries_include_both_ends_and_return_shifts_in_start_order()
    {
        var mondayNight = Shift("2026-11-30", "22:00", "06:00");
        var mondayEarly = Shift("2026-11-30", "06:00", "14:00");
        var sundayLate = Shift("2026-12-06", "23:00", "07:00");
        await _db.AddAsync(Shift("2026-11-29", "22:00", "06:00"), mondayNight, sundayLate, mondayEarly, Shift("2026-12-07", "00:30", "08:30"));

        var found = await _db.InScopeAsync(sp => sp.GetRequiredService<IShiftRepository>().ListByDateRangeAsync(Week, None));

        Assert.Equal([mondayEarly.Id, mondayNight.Id, sundayLate.Id], found.Select(s => s.Id));
    }

    [Fact]
    public async Task Assigned_shift_queries_filter_by_employee_and_dates()
    {
        var (first, second) = (Employee("Employee A"), Employee("Employee B"));
        var mine = Shift("2026-11-30", "08:00", "16:00", first);
        await _db.AddAsync(
            first,
            second,
            mine,
            Shift("2026-12-08", "08:00", "16:00", first),
            Shift("2026-11-30", "08:00", "16:00", second),
            Shift("2026-11-30", "08:00", "16:00"));

        var found = await _db.InScopeAsync(sp => sp.GetRequiredService<IShiftRepository>().ListAssignedToEmployeeAsync(first.Id, Week, None));

        Assert.Equal(mine.Id, Assert.Single(found).Id);
    }

    [Fact]
    public async Task A_published_week_covers_exactly_its_own_dates()
    {
        await _db.AddAsync(RosterWeek.Publish(new RosterValidationResult(Week, [], [], []), null, Now));

        var published = await _db.InScopeAsync(async sp =>
        {
            var weeks = sp.GetRequiredService<IRosterWeekRepository>();
            var answers = new List<bool>();
            foreach (var date in new[] { "2026-11-29", "2026-11-30", "2026-12-06", "2026-12-07" })
            {
                answers.Add(await weeks.IsPublishedAsync(D(date), None));
            }

            return answers;
        });

        Assert.Equal([false, true, true, false], published);
    }

    [Fact]
    public async Task Roster_weeks_are_found_by_their_start_date_only()
    {
        await _db.AddAsync(RosterWeek.Publish(new RosterValidationResult(Week, [], [], []), "Test Manager", Now));

        var (byStart, byOtherDay) = await _db.InScopeAsync(async sp =>
        {
            var weeks = sp.GetRequiredService<IRosterWeekRepository>();
            return (await weeks.GetByStartDateAsync(D("2026-11-30"), None), await weeks.GetByStartDateAsync(D("2026-12-01"), None));
        });

        Assert.Equal((RosterWeekStatus.Published, "Test Manager"), (byStart!.Status, byStart.PublishedBy));
        Assert.Null(byOtherDay);
    }

    [Fact]
    public async Task Employees_are_listed_by_name_and_can_be_fetched_by_id()
    {
        var (c, a, b) = (Employee("Employee C"), Employee("Employee A"), Employee("Employee B"));
        await _db.AddAsync(c, a, b);

        var (all, some, none) = await _db.InScopeAsync(async sp =>
        {
            var employees = sp.GetRequiredService<IEmployeeRepository>();
            return (
                await employees.ListAsync(None),
                await employees.ListByIdsAsync([a.Id, c.Id], None),
                await employees.ListByIdsAsync([], None));
        });

        Assert.Equal(["Employee A", "Employee B", "Employee C"], all.Select(e => e.Name));
        Assert.Equal(new HashSet<Guid> { a.Id, c.Id }, some.Select(e => e.Id).ToHashSet());
        Assert.Empty(none);
    }

    [Fact]
    public async Task Audit_entries_come_back_newest_first_and_can_be_filtered()
    {
        var (shiftA, shiftB) = (Guid.NewGuid(), Guid.NewGuid());
        await _db.AddAsync(
            AuditEntry.Record(AuditActions.ShiftAssigned, "Shift", shiftA, "first", null, null, Now),
            AuditEntry.Record(AuditActions.ShiftUnassigned, "Shift", shiftA, "third", null, null, Now.AddHours(2)),
            AuditEntry.Record(AuditActions.ShiftAssigned, "Shift", shiftB, "second", null, null, Now.AddHours(1)));

        var (all, forA, latest) = await _db.InScopeAsync(async sp =>
        {
            var audit = sp.GetRequiredService<IAuditLog>();
            return (await audit.ListAsync(null, 10, None), await audit.ListAsync(shiftA, 10, None), await audit.ListAsync(null, 1, None));
        });

        Assert.Equal(["third", "second", "first"], all.Select(a => a.Description));
        Assert.Equal(["third", "first"], forA.Select(a => a.Description));
        Assert.Equal("third", Assert.Single(latest).Description);
    }

    [Fact]
    public async Task The_migration_seeds_the_default_limits()
    {
        var settings = await _db.InScopeAsync(sp => sp.GetRequiredService<IRosterSettingsRepository>().GetAsync(None));

        Assert.Equal(
            (12m, 48m, 11m, 6, DayOfWeek.Monday),
            (settings.MaxHoursPerDay, settings.MaxHoursPerWeek, settings.MinRestHoursBetweenShifts, settings.MaxConsecutiveWorkingDays, settings.WeekStartsOn));
    }

    [Fact]
    public async Task A_missing_settings_row_is_reported_clearly()
    {
        await _db.InScopeAsync(sp => sp.GetRequiredService<ShiftGuardDbContext>().RosterSettings.ExecuteDeleteAsync());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _db.InScopeAsync(sp => sp.GetRequiredService<IRosterSettingsRepository>().GetAsync(None)));

        Assert.Contains("migrations", error.Message);
    }
}
