using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ShiftGuard.Infrastructure.Persistence;

/// <summary>Lets `dotnet ef migrations add` build the model without starting the API.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ShiftGuardDbContext>
{
    public ShiftGuardDbContext CreateDbContext(string[] args)
        => new(new DbContextOptionsBuilder<ShiftGuardDbContext>().UseSqlite("Data Source=shiftguard.db").Options);
}
