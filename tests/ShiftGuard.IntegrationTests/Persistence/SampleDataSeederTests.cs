using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShiftGuard.Application.Rosters;
using ShiftGuard.Infrastructure.Persistence;
using ShiftGuard.Infrastructure.Seeding;
using static ShiftGuard.IntegrationTests.Persistence.TestData;

namespace ShiftGuard.IntegrationTests.Persistence;

public class SampleDataSeederTests
{
    [Fact]
    public async Task Sample_data_is_next_weeks_roster_with_three_gaps_and_no_violations()
    {
        // The clock says Friday 27 November 2026, so "next week" is Mon 30 Nov - Sun 6 Dec.
        await using var db = await TestDatabase.CreateAsync(seedSampleData: true);

        var (employees, validation) = await db.InScopeAsync(async sp => (
            await sp.GetRequiredService<ShiftGuardDbContext>().Employees.ToListAsync(),
            await sp.GetRequiredService<RosterService>().ValidateWeekAsync(D("2026-11-30"), CancellationToken.None)));

        Assert.Equal(6, employees.Count);
        Assert.All(employees, e => Assert.StartsWith("Sample ", e.Name));
        Assert.Equal(3, employees.Select(e => e.Role).Distinct().Count());
        Assert.Equal((D("2026-11-30"), D("2026-12-06"), 26), (validation.WeekStart, validation.WeekEnd, validation.ShiftCount));
        Assert.Empty(validation.Violations);
        Assert.Equal(3, validation.UncoveredShifts.Count);
        Assert.Contains(validation.UncoveredShifts, s => s.CrossesMidnight);
    }

    [Fact]
    public async Task Seeding_runs_only_on_an_empty_database_and_leaves_no_audit_trail()
    {
        await using var db = await TestDatabase.CreateAsync(seedSampleData: true);

        await db.Services.InitialiseDatabaseAsync();

        var (employees, shifts, audit) = await db.InScopeAsync(async sp =>
        {
            var context = sp.GetRequiredService<ShiftGuardDbContext>();
            return (await context.Employees.CountAsync(), await context.Shifts.CountAsync(), await context.AuditEntries.CountAsync());
        });

        Assert.Equal((6, 26, 0), (employees, shifts, audit));
    }

    [Fact]
    public async Task Without_the_setting_only_the_schema_and_default_limits_exist()
    {
        await using var db = await TestDatabase.CreateAsync(seedSampleData: false);

        var (employees, shifts, settings) = await db.InScopeAsync(async sp =>
        {
            var context = sp.GetRequiredService<ShiftGuardDbContext>();
            return (await context.Employees.CountAsync(), await context.Shifts.CountAsync(), await context.RosterSettings.CountAsync());
        });

        Assert.Equal((0, 0, 1), (employees, shifts, settings));
    }
}
