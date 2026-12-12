using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RemoteOffice.Domain.Abstractions;
using RemoteOffice.Realtime.Hubs;
using RemoteOffice.Realtime.Presence;

namespace RemoteOffice.Realtime.Services;

public class PresenceOptions
{
    public const string Section = "Presence";
    /// <summary>Members with no mouse/keyboard activity for this long show as Away.</summary>
    public int IdleMinutes { get; set; } = 10;
    public int TickSeconds { get; set; } = 5;
}

/// <summary>Runs every few seconds: presence time rules, knock expiry, queued and snoozed knocks.</summary>
public sealed class OfficeTimersService(
    IServiceScopeFactory scopes,
    IPresenceTracker presence,
    IHubContext<OfficeHub, IOfficeClient> hub,
    IOptions<PresenceOptions> options,
    TimeProvider clock,
    ILogger<OfficeTimersService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, options.Value.TickSeconds)));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var store = scope.ServiceProvider.GetRequiredService<IOfficeStore>();
                var now = clock.GetUtcNow();

                foreach (var change in presence.Sweep(now, TimeSpan.FromMinutes(options.Value.IdleMinutes)))
                {
                    await hub.Clients.Group(Groups.Tenant(change.TenantId)).PresenceChanged(new PresenceDto(change.UserId, change.Status, change.Until));
                    await store.AddPresenceLogAsync(change.UserId, change.Status, now, stoppingToken);
                }

                await scope.ServiceProvider.GetRequiredService<KnockService>().ProcessTimersAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Office timer tick failed");
            }
        }
    }
}
