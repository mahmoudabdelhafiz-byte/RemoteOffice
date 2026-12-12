using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RemoteOffice.Domain.Abstractions;
using RemoteOffice.Infrastructure.Persistence;
using RemoteOffice.Infrastructure.Storage;

namespace RemoteOffice.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Database: "Database:Provider" = SqlServer (default) or Sqlite, connection string "ConnectionStrings:Default".
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var provider = config["Database:Provider"] ?? "SqlServer";
        var connection = config.GetConnectionString("Default")
                         ?? (provider == "Sqlite" ? "Data Source=remoteoffice.db" : throw new InvalidOperationException("ConnectionStrings:Default is missing."));

        services.AddDbContext<AppDbContext>(options =>
        {
            if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase)) options.UseSqlite(connection);
            else options.UseSqlServer(connection, sql => sql.EnableRetryOnFailure());
        });

        services.AddScoped<IOfficeStore, EfOfficeStore>();
        services.Configure<AssetStorageOptions>(config.GetSection(AssetStorageOptions.Section));
        services.AddSingleton<IAssetStorage, LocalDiskAssetStorage>();
        return services;
    }
}
