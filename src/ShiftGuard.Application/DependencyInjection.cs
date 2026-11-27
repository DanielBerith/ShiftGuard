using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ShiftGuard.Application.Abstractions;
using ShiftGuard.Application.Auditing;
using ShiftGuard.Application.Employees;
using ShiftGuard.Application.Rosters;
using ShiftGuard.Application.Settings;
using ShiftGuard.Application.Shifts;
using ShiftGuard.Domain.Rosters;
using ShiftGuard.Domain.Rules;

namespace ShiftGuard.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<ICurrentUser, AnonymousCurrentUser>();

        // Every rule in the Domain assembly is registered automatically: adding a rule is adding a class.
        foreach (var ruleType in ConcreteTypesAssignableTo(typeof(IAssignmentRule), typeof(IAssignmentRule).Assembly))
        {
            services.AddSingleton(typeof(IAssignmentRule), ruleType);
        }

        services.AddSingleton<AssignmentRuleEngine>();
        services.AddSingleton<RosterValidator>();

        // Domain event handlers in this assembly (audit today; notifications later).
        foreach (var handlerType in typeof(DependencyInjection).Assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false }))
        {
            var handlerInterfaces = handlerType.GetInterfaces()
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDomainEventHandler<>));

            foreach (var handlerInterface in handlerInterfaces)
            {
                services.AddScoped(handlerInterface, handlerType);
            }
        }

        services.AddScoped<AssignmentChecker>();
        services.AddScoped<EmployeeService>();
        services.AddScoped<ShiftService>();
        services.AddScoped<RosterService>();
        services.AddScoped<SettingsService>();
        services.AddScoped<AuditService>();

        return services;
    }

    private static IEnumerable<Type> ConcreteTypesAssignableTo(Type serviceType, System.Reflection.Assembly assembly)
        => assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && serviceType.IsAssignableFrom(t))
            .OrderBy(t => t.FullName, StringComparer.Ordinal);
}
