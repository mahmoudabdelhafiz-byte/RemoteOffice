using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace RemoteOffice.Infrastructure.Persistence;

/// <summary>
/// Used only by the "dotnet ef" tool to create PostgreSQL migrations. It never connects to a database.
///   dotnet tool restore
///   dotnet ef migrations add NameOfChange -p src/RemoteOffice.Infrastructure -o Persistence/Migrations
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=remoteoffice_design;Username=design;Password=design")
            .Options);
}
