using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShiftGuard.Domain.Auditing;
using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Rosters;
using ShiftGuard.Domain.Settings;
using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.Infrastructure.Persistence;

internal sealed class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> builder)
    {
        builder.ToTable("Employees");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Name).HasMaxLength(Employee.MaxNameLength).IsRequired();
        builder.Property(e => e.Role).IsRequired();
        builder.Property(e => e.ContractedWeeklyHours).HasPrecision(6, 2);
        builder.Ignore(e => e.DomainEvents);
    }
}

internal sealed class ShiftConfiguration : IEntityTypeConfiguration<Shift>
{
    public void Configure(EntityTypeBuilder<Shift> builder)
    {
        builder.ToTable("Shifts");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.RequiredRole).IsRequired();

        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(s => s.AssignedEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(s => s.Date);
        builder.HasIndex(s => new { s.AssignedEmployeeId, s.Date });

        builder.Ignore(s => s.DomainEvents);
        builder.Ignore(s => s.Slot);
        builder.Ignore(s => s.Hours);
        builder.Ignore(s => s.IsAssigned);
        builder.Ignore(s => s.IsPublished);
    }
}

internal sealed class RosterWeekConfiguration : IEntityTypeConfiguration<RosterWeek>
{
    public void Configure(EntityTypeBuilder<RosterWeek> builder)
    {
        builder.ToTable("RosterWeeks");
        builder.HasKey(w => w.Id);
        builder.Property(w => w.Id).ValueGeneratedNever();
        builder.Property(w => w.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(w => w.PublishedBy).HasMaxLength(200);
        builder.HasIndex(w => w.StartDate).IsUnique();
        builder.Ignore(w => w.Dates);
        builder.Ignore(w => w.DomainEvents);
    }
}

internal sealed class RosterSettingsConfiguration : IEntityTypeConfiguration<RosterSettings>
{
    public void Configure(EntityTypeBuilder<RosterSettings> builder)
    {
        builder.ToTable("RosterSettings");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.MaxHoursPerDay).HasPrecision(5, 2);
        builder.Property(s => s.MaxHoursPerWeek).HasPrecision(5, 2);
        builder.Property(s => s.MinRestHoursBetweenShifts).HasPrecision(5, 2);
        builder.Property(s => s.WeekStartsOn).HasConversion<string>().HasMaxLength(10);

        // The rules cannot run without limits, so the defaults are part of the schema, not sample data.
        builder.HasData(RosterSettings.CreateDefault());
    }
}

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("AuditEntries");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Action).HasMaxLength(50).IsRequired();
        builder.Property(a => a.EntityType).HasMaxLength(50).IsRequired();
        builder.Property(a => a.Actor).HasMaxLength(200);
        builder.Property(a => a.Description).HasMaxLength(1000).IsRequired();
        builder.HasIndex(a => a.OccurredAt);
        builder.HasIndex(a => a.EntityId);
    }
}
