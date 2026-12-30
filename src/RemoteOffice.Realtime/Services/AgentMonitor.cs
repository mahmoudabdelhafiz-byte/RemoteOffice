using System.Collections.Concurrent;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RemoteOffice.Connectors.Agents;
using RemoteOffice.Domain.Abstractions;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Domain.Rules;
using RemoteOffice.Realtime.Hubs;
using RemoteOffice.Realtime.Presence;

namespace RemoteOffice.Realtime.Services;

public class AgentOptions
{
    public const string Section = "Agents";
    /// <summary>How often each AI colleague's status is asked for.</summary>
    public int PollSeconds { get; set; } = 60;
}

/// <summary>
/// Keeps AI colleagues on the floor: asks their service what they're doing, turns that into presence
/// (door open at work, half-open off work, closed when the service can't be reached) and tells everyone.
/// </summary>
public sealed class AgentMonitor(
    IAgentClient client,
    IPresenceTracker presence,
    IHubContext<OfficeHub, IOfficeClient> hub,
    IDataProtectionProvider protection,
    TimeProvider clock,
    ILogger<AgentMonitor> logger)
{
    private const string Connection = "agent-service";
    private readonly IDataProtector _keys = protection.CreateProtector("RemoteOffice.AgentKeys");
    private readonly ConcurrentDictionary<Guid, (Guid TenantId, AgentStatusDto Status)> _statuses = new();

    public string Protect(string key) => _keys.Protect(key);

    public string Unprotect(User agent) => _keys.Unprotect(agent.AgentKeyProtected ?? "");

    public IReadOnlyList<AgentStatusDto> StatusesFor(Guid tenantId) =>
        _statuses.Values.Where(v => v.TenantId == tenantId).Select(v => v.Status).ToList();

    /// <summary>Asks the agent's service for its status (or uses one just received) and updates the floor.</summary>
    public async Task RefreshAsync(User agent, AgentStatus? known = null, CancellationToken ct = default)
    {
        AgentStatusDto dto;
        var before = presence.GetStatus(agent.Id);
        var now = clock.GetUtcNow();
        try
        {
            var status = known ?? await client.GetStatusAsync(agent.AgentBaseUrl ?? "", Unprotect(agent), ct);
            presence.Connect(agent.TenantId, agent.Id, Connection, now);
            presence.SetStatus(agent.Id, AgentRules.PresenceFor(status.State), null, now);
            presence.Activity(agent.Id, now);
            dto = new AgentStatusDto(agent.Id, status.State, status.Activity, status.NeedsYou.Drafts, status.NeedsYou.Replies,
                status.NeedsYou.FollowUps);
        }
        catch (Exception ex) when (ex is AgentUnavailableException or System.Security.Cryptography.CryptographicException)
        {
            logger.LogInformation("AI colleague {AgentId} unreachable: {Reason}", agent.Id, ex.Message);
            presence.Disconnect(agent.Id, Connection, now);
            dto = new AgentStatusDto(agent.Id, "unreachable", "Can't reach its service right now", 0, 0, 0);
        }

        var after = presence.GetStatus(agent.Id);
        var group = hub.Clients.Group(Groups.Tenant(agent.TenantId));
        if (after != before) await group.PresenceChanged(new PresenceDto(agent.Id, after, null));
        var changed = !_statuses.TryGetValue(agent.Id, out var old) || old.Status != dto;
        _statuses[agent.Id] = (agent.TenantId, dto);
        if (changed) await group.AgentStatusChanged(dto);
    }

    /// <summary>Shows a status worked out elsewhere (Paperclip agents) on the door and tells everyone.</summary>
    public Task PublishAsync(User agent, PresenceStatus status, string state, string activity) =>
        ApplyAsync(agent, new AgentStatusDto(agent.Id, state, activity, 0, 0, 0), now =>
        {
            presence.Connect(agent.TenantId, agent.Id, Connection, now);
            presence.SetStatus(agent.Id, status, null, now);
            presence.Activity(agent.Id, now);
        });

    /// <summary>The agent's service can't be reached: door closed (Offline).</summary>
    public Task UnreachableAsync(User agent) =>
        ApplyAsync(agent, new AgentStatusDto(agent.Id, "unreachable", "Can't reach its service right now", 0, 0, 0),
            now => presence.Disconnect(agent.Id, Connection, now));

    private async Task ApplyAsync(User agent, AgentStatusDto dto, Action<DateTimeOffset> update)
    {
        var before = presence.GetStatus(agent.Id);
        update(clock.GetUtcNow());
        var after = presence.GetStatus(agent.Id);
        var group = hub.Clients.Group(Groups.Tenant(agent.TenantId));
        if (after != before) await group.PresenceChanged(new PresenceDto(agent.Id, after, null));
        var changed = !_statuses.TryGetValue(agent.Id, out var old) || old.Status != dto;
        _statuses[agent.Id] = (agent.TenantId, dto);
        if (changed) await group.AgentStatusChanged(dto);
    }

    public async Task ForgetAsync(User agent)
    {
        presence.Disconnect(agent.Id, Connection, clock.GetUtcNow());
        _statuses.TryRemove(agent.Id, out _);
        await hub.Clients.Group(Groups.Tenant(agent.TenantId)).PresenceChanged(new PresenceDto(agent.Id, PresenceStatus.Offline, null));
    }
}

/// <summary>Polls every AI colleague's status on a timer.</summary>
public sealed class AgentPollingService(
    IServiceScopeFactory scopes,
    AgentMonitor monitor,
    IOptions<AgentOptions> options,
    ILogger<AgentPollingService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, options.Value.PollSeconds)));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var agents = await scope.ServiceProvider.GetRequiredService<IOfficeStore>().GetAgentsAsync(stoppingToken);
                foreach (var agent in agents) await monitor.RefreshAsync(agent, null, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Polling AI colleagues failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
