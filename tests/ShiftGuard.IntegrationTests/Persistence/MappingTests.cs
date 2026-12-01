using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Rosters;
using ShiftGuard.Infrastructure.Persistence;
using static ShiftGuard.IntegrationTests.Persistence.TestData;

namespace ShiftGuard.IntegrationTests.Persistence;

public class MappingTests : IAsyncLifetime
{
    private TestDatabase _db = null!;

    public async Task InitializeAsync() => _db = await TestDatabase.CreateAsync();

    public async Task DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task The_schema_matches_the_model_and_every_migration_is_applied()
    {
        var (pendingChanges, pending, applied) = await _db.InScopeAsync(async sp =>
        {
            var database = sp.GetRequiredService<ShiftGuardDbContext>().Database;
            return (database.HasPendingModelChanges(), await database.GetPendingMigrationsAsync(), await database.GetAppliedMigrationsAsync());
        });

        Assert.False(pendingChanges, "The model has changes without a migration. Run dotnet ef migrations add.");
        Assert.Empty(pending);
        Assert.Contains(applied, m => m.EndsWith("_InitialCreate", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_night_shift_round_trips_with_its_dates_times_and_role()
    {
        var shift = Shift("2026-11-30", "22:00", "06:30", role: "Care Assistant");
        await _db.AddAsync(shift);

        var loaded = await _db.InScopeAsync(sp => sp.GetRequiredService<ShiftGuardDbContext>().Shifts.SingleAsync());

        Assert.Equal((D("2026-11-30"), T("22:00"), T("06:30")), (loaded.Date, loaded.StartTime, loaded.EndTime));
        Assert.Equal("Care Assistant", loaded.RequiredRole.Value);
        Assert.Equal(new DateTime(2026, 12, 1, 6, 30, 0), loaded.Slot.EndsAt);
        Assert.Equal(8.5m, loaded.Hours);
        Assert.Empty(loaded.DomainEvents);
    }

    [Fact]
    public async Task Timestamps_are_stored_as_sortable_utc_text_and_read_back_as_utc()
    {
        var shift = Shift("2026-11-30", "08:00", "16:00");
        await _db.AddAsync(shift);

        var (loaded, stored) = await _db.InScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ShiftGuardDbContext>();
            return (await db.Shifts.SingleAsync(), await db.Database.SqlQueryRaw<string>("SELECT CreatedAt AS Value FROM Shifts").SingleAsync());
        });

        Assert.Equal(Now, loaded.CreatedAt);
        Assert.Equal(TimeSpan.Zero, loaded.CreatedAt.Offset);
        Assert.StartsWith("2026-11-27 09:00:00", stored);
    }

    [Fact]
    public async Task Decimal_hours_keep_their_exact_value()
    {
        await _db.AddAsync(Employee("Employee A", hours: 37.5m));

        var loaded = await _db.InScopeAsync(sp => sp.GetRequiredService<ShiftGuardDbContext>().Employees.SingleAsync());

        Assert.Equal(37.5m, loaded.ContractedWeeklyHours);
    }

    [Fact]
    public async Task An_employee_still_on_a_shift_cannot_be_deleted()
    {
        var employee = Employee();
        await _db.AddAsync(employee, Shift("2026-11-30", "08:00", "16:00", employee));

        await Assert.ThrowsAsync<DbUpdateException>(() => _db.InScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ShiftGuardDbContext>();
            db.Employees.Remove(await db.Employees.SingleAsync());
            await db.SaveChangesAsync();
        }));
    }

    [Fact]
    public async Task Only_one_roster_week_can_start_on_a_given_date()
    {
        var week = new DateRange(D("2026-11-30"), D("2026-12-06"));
        await _db.AddAsync(RosterWeek.Publish(new RosterValidationResult(week, [], [], []), null, Now));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => _db.AddAsync(RosterWeek.Publish(new RosterValidationResult(week, [], [], []), null, Now)));
    }
}
