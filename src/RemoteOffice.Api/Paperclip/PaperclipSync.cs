using System.Collections.Concurrent;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RemoteOffice.Api.Endpoints;
using RemoteOffice.Connectors.Agents;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Domain.Rules;
using RemoteOffice.Infrastructure.Persistence;
using RemoteOffice.Realtime;
using RemoteOffice.Realtime.Hubs;
using RemoteOffice.Realtime.Services;

namespace RemoteOffice.Api.Paperclip;

public class PaperclipOptions
{
    public const string Section = "Paperclip";
    /// <summary>How often each connected Paperclip company is read (agents and live runs).</summary>
    public int PollSeconds { get; set; } = 10;
}

/// <summary>
/// Keeps a tenant's Paperclip agents in the office: an office for each agent (new hires get one, agents that leave
/// lose theirs) and a door that follows what each agent is doing right now.
/// </summary>
public sealed class PaperclipSync(
    IPaperclipClient client,
    AgentMonitor monitor,
    IHubContext<OfficeHub, IOfficeClient> hub,
    IDataProtectionProvider protection,
    ILogger<PaperclipSync> logger)
{
    private readonly IDataProtector _keys = protection.CreateProtector("RemoteOffice.PaperclipKeys");
    private readonly ConcurrentDictionary<string, PaperclipIssue> _issues = new();
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _locks = new();

    public string Protect(string key) => _keys.Protect(key);

    public PaperclipConnection ConnectionOf(PaperclipLink link) => new(link.BaseUrl, _keys.Unprotect(link.KeyProtected));

    /// <summary>Reads the company's agents and live runs, adds or removes offices, then updates every door.</summary>
    public Task SyncAsync(AppDbContext db, PaperclipLink link, CancellationToken ct) =>
        ExclusiveAsync(link.TenantId, () => SyncLockedAsync(db, link, ct), ct);

    /// <summary>Runs work for one tenant's Paperclip link while no sync for it is running (connect, disconnect).</summary>
    public async Task ExclusiveAsync(Guid tenantId, Func<Task> work, CancellationToken ct)
    {
        var gate = _locks.GetOrAdd(tenantId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            await work();
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task SyncLockedAsync(AppDbContext db, PaperclipLink link, CancellationToken ct)
    {
        // Disconnected (or switched) while this sync waited: nothing to keep up.
        if (!await db.PaperclipLinks.AsNoTracking().AnyAsync(l => l.Id == link.Id && l.CompanyId == link.CompanyId && l.BaseUrl == link.BaseUrl, ct))
            return;
        var mine = await db.Users
            .Where(u => u.TenantId == link.TenantId && u.IsAgent && u.IsActive && u.PaperclipAgentId != null)
            .ToListAsync(ct);

        IReadOnlyList<PaperclipAgent> agents;
        IReadOnlyList<PaperclipRun> runs;
        try
        {
            var c = ConnectionOf(link);
            agents = await client.GetAgentsAsync(c, link.CompanyId, ct);
            runs = await client.GetLiveRunsAsync(c, link.CompanyId, ct);
        }
        catch (Exception ex) when (ex is AgentUnavailableException or System.Security.Cryptography.CryptographicException)
        {
            logger.LogInformation("Paperclip for tenant {TenantId} unreachable: {Reason}", link.TenantId, ex.Message);
            foreach (var u in mine) await monitor.UnreachableAsync(u);
            return;
        }

        var byRemoteId = mine.ToDictionary(u => u.PaperclipAgentId!, u => u);
        var plan = PaperclipRules.PlanSync(byRemoteId.ToDictionary(p => p.Key, p => p.Value.Id),
            agents.Select(a => new PaperclipRules.RemoteAgent(a.Id, a.Status)));

        var changed = false;
        var timeZone = await db.Users.Where(u => u.TenantId == link.TenantId && u.IsAdmin && !u.IsAgent)
            .Select(u => u.TimeZone).FirstOrDefaultAsync(ct) ?? "UTC";
        foreach (var id in plan.Add)
        {
            var a = agents.First(x => x.Id == id);
            var user = new User
            {
                TenantId = link.TenantId,
                DisplayName = Trim(a.Name, 60),
                Title = TitleOf(a),
                TimeZone = timeZone,
                PaperclipAgentId = a.Id,
            };
            await AgentEndpoints.AddWithOfficeAsync(db, user, ct);
            byRemoteId[a.Id] = user;
            changed = true;
        }

        var removed = mine.Where(u => plan.Remove.Contains(u.Id)).ToList();
        foreach (var u in removed)
        {
            await AgentEndpoints.RemoveWithOfficeAsync(db, u, ct);
            byRemoteId.Remove(u.PaperclipAgentId!);
            changed = true;
        }

        foreach (var a in agents)
        {
            if (!byRemoteId.TryGetValue(a.Id, out var u)) continue;
            var name = Trim(a.Name, 60);
            var title = TitleOf(a);
            if (u.DisplayName != name || u.Title != title)
            {
                (u.DisplayName, u.Title) = (name, title);
                changed = true;
            }
        }

        if (changed)
        {
            await db.SaveChangesAsync(ct);
            foreach (var u in removed) await monitor.ForgetAsync(u);
            await hub.Clients.Group(Groups.Tenant(link.TenantId)).OfficeChanged();
        }

        foreach (var a in agents)
        {
            if (!byRemoteId.TryGetValue(a.Id, out var u)) continue;
            var state = PaperclipRules.StateFor(a.Status, a.LifecycleState, a.PauseReason);
            var task = state == "working" ? await TaskOfAsync(link, runs.FirstOrDefault(r => r.AgentId == a.Id), ct) : null;
            await monitor.PublishAsync(u, PaperclipRules.PresenceFor(state), state,
                PaperclipRules.ActivityFor(state, task?.Identifier, task?.Title));
        }
    }

    /// <summary>Removes every Paperclip agent's office for the tenant (not yet saved).</summary>
    public async Task<IReadOnlyList<User>> RemoveAllAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var mine = await db.Users.Where(u => u.TenantId == tenantId && u.IsAgent && u.IsActive && u.PaperclipAgentId != null).ToListAsync(ct);
        foreach (var u in mine) await AgentEndpoints.RemoveWithOfficeAsync(db, u, ct);
        return mine;
    }

    private async Task<PaperclipIssue?> TaskOfAsync(PaperclipLink link, PaperclipRun? run, CancellationToken ct)
    {
        if (run?.IssueId is not { } issueId) return null;
        if (_issues.TryGetValue(issueId, out var known)) return known;
        try
        {
            var issue = await client.GetIssueAsync(ConnectionOf(link), issueId, ct);
            if (_issues.Count > 2000) _issues.Clear();
            return _issues[issueId] = issue;
        }
        catch (AgentUnavailableException)
        {
            return null;
        }
    }

    private static string TitleOf(PaperclipAgent a) => Trim(a.Title ?? a.Role ?? "AI agent", 120);

    private static string Trim(string s, int max) => s.Trim().Length <= max ? s.Trim() : s.Trim()[..max];
}

/// <summary>Reads every connected Paperclip company on a timer.</summary>
public sealed class PaperclipPollingService(
    IServiceScopeFactory scopes,
    PaperclipSync sync,
    IOptions<PaperclipOptions> options,
    ILogger<PaperclipPollingService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, options.Value.PollSeconds)));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                foreach (var link in await db.PaperclipLinks.ToListAsync(stoppingToken))
                    await sync.SyncAsync(db, link, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Reading Paperclip failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
