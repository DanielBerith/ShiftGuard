using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShiftGuard.Infrastructure.Persistence;

namespace ShiftGuard.Infrastructure.Seeding;

public static class DatabaseInitializer
{
    public const string SampleDataSetting = "Seeding:SampleData";

    /// <summary>Applies pending migrations, then seeds sample data when <c>Seeding:SampleData</c> is true.</summary>
    public static async Task InitialiseDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;

        await provider.GetRequiredService<ShiftGuardDbContext>().Database.MigrateAsync(cancellationToken);

        var configuration = provider.GetRequiredService<IConfiguration>();
        if (bool.TryParse(configuration[SampleDataSetting], out var seed) && seed)
        {
            await provider.GetRequiredService<SampleDataSeeder>().SeedAsync(cancellationToken);
        }
    }
}
