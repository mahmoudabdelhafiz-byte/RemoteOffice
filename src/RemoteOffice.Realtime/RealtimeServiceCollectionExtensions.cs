using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RemoteOffice.Realtime.Media;
using RemoteOffice.Realtime.Presence;
using RemoteOffice.Realtime.Services;

namespace RemoteOffice.Realtime;

public static class RealtimeServiceCollectionExtensions
{
    public static IServiceCollection AddRealtime(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<LiveKitOptions>(config.GetSection(LiveKitOptions.Section));
        services.Configure<PresenceOptions>(config.GetSection(PresenceOptions.Section));
        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton<IPresenceTracker, InMemoryPresenceTracker>();
        services.AddSingleton<IRoomOccupancy, InMemoryRoomOccupancy>();
        services.AddSingleton<LiveKitTokenService>();

        services.AddScoped<ChatService>();
        services.AddScoped<CallService>();
        services.AddScoped<KnockService>();
        services.AddSingleton<GatheringRegistry>();
        services.AddScoped<GatheringService>();
        services.AddHostedService<OfficeTimersService>();
        return services;
    }
}
