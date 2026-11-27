using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShiftGuard.Application.Abstractions;
using ShiftGuard.Infrastructure.Events;
using ShiftGuard.Infrastructure.Persistence;
using ShiftGuard.Infrastructure.Seeding;

namespace ShiftGuard.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "ShiftGuard";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        // Read the connection string when the context is built, so hosts and tests can override configuration late.
        services.AddDbContext<ShiftGuardDbContext>((provider, options) =>
        {
            var connectionString = provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringName)
                ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");
            options.UseSqlite(connectionString);
        });

        services.AddScoped<IEmployeeRepository, EmployeeRepository>();
        services.AddScoped<IShiftRepository, ShiftRepository>();
        services.AddScoped<IRosterWeekRepository, RosterWeekRepository>();
        services.AddScoped<IRosterSettingsRepository, RosterSettingsRepository>();
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
        services.AddScoped<SampleDataSeeder>();

        return services;
    }
}
