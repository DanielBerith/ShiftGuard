using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using ShiftGuard.Domain.Auditing;
using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Rosters;
using ShiftGuard.Domain.Settings;
using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.Infrastructure.Persistence;

public sealed class ShiftGuardDbContext(DbContextOptions<ShiftGuardDbContext> options) : DbContext(options)
{
    public DbSet<Employee> Employees => Set<Employee>();

    public DbSet<Shift> Shifts => Set<Shift>();

    public DbSet<RosterWeek> RosterWeeks => Set<RosterWeek>();

    public DbSet<RosterSettings> RosterSettings => Set<RosterSettings>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(ShiftGuardDbContext).Assembly);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // SQLite has no DateTimeOffset type and EF cannot order or compare it there. Every timestamp
        // we store is UTC (from TimeProvider.GetUtcNow), so store it as a UTC DateTime: sortable and readable.
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeOffsetConverter>();

        configurationBuilder.Properties<RoleName>()
            .HaveConversion<RoleNameConverter>()
            .HaveMaxLength(RoleName.MaxLength);
    }
}

internal sealed class UtcDateTimeOffsetConverter()
    : ValueConverter<DateTimeOffset, DateTime>(
        value => value.UtcDateTime,
        value => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)));

internal sealed class RoleNameConverter()
    : ValueConverter<RoleName, string>(
        value => value.Value,
        value => RoleName.From(value));
