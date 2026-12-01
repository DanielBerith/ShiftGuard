using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using ShiftGuard.Application;
using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Shifts;
using ShiftGuard.Infrastructure;
using ShiftGuard.Infrastructure.Persistence;
using ShiftGuard.Infrastructure.Seeding;

namespace ShiftGuard.IntegrationTests.Persistence;

/// <summary>
/// A migrated temporary SQLite file with the real Application and Infrastructure services, without HTTP.
/// Each <see cref="InScopeAsync{T}"/> call gets its own scope and DbContext, like one request.
/// </summary>
internal sealed class TestDatabase : IAsyncDisposable
{
    private readonly string _path;

    private TestDatabase(string path, ServiceProvider services, FakeTimeProvider clock)
    {
        _path = path;
        Services = services;
        Clock = clock;
    }

    public ServiceProvider Services { get; }

    public FakeTimeProvider Clock { get; }

    public static async Task<TestDatabase> CreateAsync(bool seedSampleData = false, Action<IServiceCollection>? configure = null)
    {
        var path = Path.Combine(Path.GetTempPath(), $"shiftguard-test-{Guid.NewGuid():N}.db");
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.Zero));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ShiftGuard"] = $"Data Source={path}",
                [DatabaseInitializer.SampleDataSetting] = seedSampleData ? "true" : "false",
            })
            .Build();

        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton<TimeProvider>(clock)
            .AddLogging();
        services.AddApplication().AddInfrastructure();
        configure?.Invoke(services);

        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await provider.InitialiseDatabaseAsync();
        return new TestDatabase(path, provider, clock);
    }

    public async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = Services.CreateAsyncScope();
        return await work(scope.ServiceProvider);
    }

    public Task InScopeAsync(Func<IServiceProvider, Task> work)
        => InScopeAsync(async provider =>
        {
            await work(provider);
            return true;
        });

    /// <summary>Adds entities and saves them directly, bypassing domain event dispatch.</summary>
    public Task AddAsync(params object[] entities)
        => InScopeAsync(async provider =>
        {
            var db = provider.GetRequiredService<ShiftGuardDbContext>();
            db.AddRange(entities);
            await db.SaveChangesAsync();
        });

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _path, $"{_path}-wal", $"{_path}-shm", $"{_path}-journal" })
        {
            File.Delete(file);
        }
    }
}

internal static class TestData
{
    public static readonly RoleName Nurse = RoleName.From("Nurse");
    public static readonly DateTimeOffset Now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    public static DateOnly D(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static TimeOnly T(string hhmm) => TimeOnly.ParseExact(hhmm, "HH:mm", CultureInfo.InvariantCulture);

    public static Employee Employee(string name = "Employee A", string role = "Nurse", decimal hours = 38m)
        => Domain.Employees.Employee.Create(name, RoleName.From(role), hours);

    public static Shift Shift(string date, string start, string end, Employee? assignee = null, string role = "Nurse")
    {
        var shift = Domain.Shifts.Shift.Create(D(date), T(start), T(end), RoleName.From(role), Now);
        if (assignee is not null)
        {
            shift.AssignTo(assignee, Now);
            shift.ClearDomainEvents();
        }

        return shift;
    }
}
