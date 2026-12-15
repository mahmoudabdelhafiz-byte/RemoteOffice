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
    /// Database: "Database:Provider" = Postgres (default), SqlServer or Sqlite; connection string "ConnectionStrings:Default".
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var provider = (config["Database:Provider"] ?? "Postgres").ToLowerInvariant();
        var connection = config.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connection))
        {
            connection = provider == "sqlite" ? "Data Source=unifyri-office.db" : throw new InvalidOperationException("ConnectionStrings:Default is missing.");
        }

        services.AddDbContext<AppDbContext>(options =>
        {
            switch (provider)
            {
                case "postgres" or "postgresql" or "npgsql":
                    options.UseNpgsql(connection, pg => pg.EnableRetryOnFailure());
                    break;
                case "sqlserver":
                    options.UseSqlServer(connection, sql => sql.EnableRetryOnFailure());
                    break;
                case "sqlite":
                    options.UseSqlite(connection);
                    break;
                default:
                    throw new InvalidOperationException($"Unknown Database:Provider '{provider}'. Use Postgres, SqlServer or Sqlite.");
            }
        });

        services.AddScoped<IOfficeStore, EfOfficeStore>();
        services.Configure<AssetStorageOptions>(config.GetSection(AssetStorageOptions.Section));
        services.AddSingleton<IAssetStorage, LocalDiskAssetStorage>();
        return services;
    }
}
