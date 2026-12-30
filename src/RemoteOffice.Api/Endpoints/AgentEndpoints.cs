using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RemoteOffice.Api.Auth;
using RemoteOffice.Api.Paperclip;
using RemoteOffice.Connectors.Agents;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Domain.Rules;
using RemoteOffice.Infrastructure.Persistence;
using RemoteOffice.Realtime;
using RemoteOffice.Realtime.Hubs;
using RemoteOffice.Realtime.Services;

namespace RemoteOffice.Api.Endpoints;

/// <param name="BaseUrl">The ReachFits address, e.g. https://reachfits.example.</param>
/// <param name="ApiKey">The marketing employee's office key from ReachFits (shown once there).</param>
public record AddAgentRequest(string DisplayName, string? Title, string BaseUrl, string ApiKey);

public record AgentChatRequest(string Message);

/// <param name="Pending">True when the answer comes later (Paperclip agents reply in their own time; read it from /messages).</param>
public record AgentChatResponse(string? Reply, AgentStatusDto? Status, bool Pending = false);

/// <summary>
/// AI colleagues: an admin adds one (for example a ReachFits marketing employee) and it gets its own office.
/// Its door follows its status; people chat with it instead of knocking.
/// </summary>
public static class AgentEndpoints
{
    public static void MapAgentEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin/agents").RequireAuthorization(AuthPolicies.Admin);
        admin.MapPost("", AddAgent);
        admin.MapDelete("/{userId:guid}", RemoveAgent);
        var agents = app.MapGroup("/api/agents").RequireAuthorization();
        agents.MapPost("/{userId:guid}/chat", Chat);
        agents.MapGet("/{userId:guid}/messages", Messages);
    }

    private static async Task<Results<Ok<MemberDto>, ValidationProblem>> AddAgent(AddAgentRequest request, HttpContext http,
        AppDbContext db, IAgentClient client, AgentMonitor monitor, IHubContext<OfficeHub, IOfficeClient> hub, CancellationToken ct)
    {
        var tenantId = http.User.GetTenantId();
        var name = (request.DisplayName ?? "").Trim();
        var baseUrl = (request.BaseUrl ?? "").Trim().TrimEnd('/');
        var key = (request.ApiKey ?? "").Trim();
        var errors = new Dictionary<string, string[]>();
        if (name.Length is 0 or > 60) errors["displayName"] = ["Give the AI colleague a name (up to 60 characters)."];
        if (!AgentRules.IsValidBaseUrl(baseUrl)) errors["baseUrl"] = ["Use the service's https:// address."];
        if (key.Length is 0 or > 500) errors["apiKey"] = ["Paste the key from the service."];
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);

        AgentStatus status;
        try
        {
            status = await client.GetStatusAsync(baseUrl, key, ct);
        }
        catch (AgentUnavailableException ex)
        {
            var why = ex.Reason == "unauthorized" ? "the key wasn't accepted" : "it didn't answer";
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["apiKey"] = [$"Couldn't connect: {why}."] });
        }

        var adminUser = await db.Users.FirstAsync(u => u.Id == http.User.GetUserId(), ct);
        var agent = new User
        {
            TenantId = tenantId,
            DisplayName = name,
            Title = string.IsNullOrWhiteSpace(request.Title) ? status.Title : request.Title.Trim(),
            TimeZone = adminUser.TimeZone,
            AgentBaseUrl = baseUrl,
            AgentKeyProtected = monitor.Protect(key),
        };
        await AddWithOfficeAsync(db, agent, ct);
        await db.SaveChangesAsync(ct);

        await monitor.RefreshAsync(agent, status, ct);
        await hub.Clients.Group(Groups.Tenant(tenantId)).OfficeChanged();
        return TypedResults.Ok(OfficeEndpoints.ToMember(agent));
    }

    /// <summary>Adds an AI colleague (not yet saved) with a one-cell private office in the first free cell.</summary>
    public static async Task AddWithOfficeAsync(AppDbContext db, User agent, CancellationToken ct)
    {
        agent.IsAgent = true;
        if (string.IsNullOrEmpty(agent.Email)) agent.Email = $"agent-{Guid.NewGuid():N}@ai.unifyri-office";
        var office = await db.Offices.Include(o => o.Rooms).FirstAsync(o => o.TenantId == agent.TenantId, ct);
        var taken = office.Rooms.Select(r => (r.X, r.Y, r.Width, r.Height))
            .Concat(db.Rooms.Local.Where(r => r.OfficeId == office.Id && db.Entry(r).State == EntityState.Added)
                .Select(r => (r.X, r.Y, r.Width, r.Height)))
            .Distinct();
        var (x, y) = FloorPlanRules.FirstFreeCell(taken, office.Columns);
        var roomId = Guid.NewGuid();
        db.Users.Add(agent);
        db.Rooms.Add(new Room
        {
            Id = roomId,
            OfficeId = office.Id,
            TenantId = agent.TenantId,
            Type = RoomType.Private,
            Name = $"{agent.DisplayName.Split(' ')[0]}'s office",
            OwnerUserId = agent.Id,
            X = x,
            Y = y,
            Capacity = 6,
            LiveKitRoomName = $"room-{roomId:N}",
        });
    }

    /// <summary>Deactivates an AI colleague and removes its office (not yet saved).</summary>
    public static async Task RemoveWithOfficeAsync(AppDbContext db, User agent, CancellationToken ct)
    {
        agent.IsActive = false;
        agent.AgentKeyProtected = null;
        var rooms = await db.Rooms.Where(r => r.OwnerUserId == agent.Id).ToListAsync(ct);
        var roomIds = rooms.Select(r => r.Id).ToList();
        db.RoomDecor.RemoveRange(db.RoomDecor.Where(d => roomIds.Contains(d.RoomId)));
        db.RoomThemes.RemoveRange(db.RoomThemes.Where(t => roomIds.Contains(t.RoomId)));
        db.Rooms.RemoveRange(rooms);
    }

    private static async Task<Results<NoContent, NotFound>> RemoveAgent(Guid userId, HttpContext http, AppDbContext db,
        AgentMonitor monitor, IHubContext<OfficeHub, IOfficeClient> hub, CancellationToken ct)
    {
        var tenantId = http.User.GetTenantId();
        var agent = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId && u.IsAgent && u.IsActive, ct);
        if (agent is null) return TypedResults.NotFound();

        await RemoveWithOfficeAsync(db, agent, ct);
        await db.SaveChangesAsync(ct);

        await monitor.ForgetAsync(agent);
        await hub.Clients.Group(Groups.Tenant(tenantId)).OfficeChanged();
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<AgentChatResponse>, NotFound, BadRequest<string>, ProblemHttpResult>> Chat(Guid userId,
        AgentChatRequest request, HttpContext http, AppDbContext db, IAgentClient client, AgentMonitor monitor,
        IPaperclipClient paperclip, PaperclipSync sync, CancellationToken ct)
    {
        var tenantId = http.User.GetTenantId();
        var agent = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId && u.IsAgent && u.IsActive, ct);
        if (agent is null) return TypedResults.NotFound();
        var message = (request.Message ?? "").Trim();
        if (message.Length == 0) return TypedResults.BadRequest("Write a message first.");
        if (message.Length > AgentRules.MaxMessageLength) return TypedResults.BadRequest("That message is too long.");

        if (agent.PaperclipAgentId is not null)
        {
            if (await PaperclipEndpoints.FindAgentAsync(db, tenantId, userId, ct) is not var (pcAgent, link)) return TypedResults.NotFound();
            var me = await db.Users.FirstAsync(u => u.Id == http.User.GetUserId(), ct);
            try
            {
                await PaperclipEndpoints.ChatAsync(paperclip, sync, link, pcAgent, me, message, ct);
            }
            catch (AgentUnavailableException)
            {
                return PaperclipEndpoints.Unreachable(agent);
            }
            var current = monitor.StatusesFor(tenantId).FirstOrDefault(s => s.UserId == agent.Id);
            return TypedResults.Ok(new AgentChatResponse(null, current, Pending: true));
        }

        var asker = await db.Users.Where(u => u.Id == http.User.GetUserId()).Select(u => u.DisplayName).FirstAsync(ct);
        try
        {
            var answer = await client.ChatAsync(agent.AgentBaseUrl ?? "", monitor.Unprotect(agent), message, asker, ct);
            if (answer.Status is not null) await monitor.RefreshAsync(agent, answer.Status, ct);
            var status = monitor.StatusesFor(tenantId).FirstOrDefault(s => s.UserId == agent.Id);
            return TypedResults.Ok(new AgentChatResponse(answer.Reply, status));
        }
        catch (AgentUnavailableException)
        {
            return TypedResults.Problem($"{agent.DisplayName} can't be reached right now. Try again in a minute.",
                statusCode: StatusCodes.Status502BadGateway);
        }
    }

    /// <summary>Your conversation with an AI colleague, oldest first. ReachFits colleagues answer at once, so there is none to load.</summary>
    private static async Task<Results<Ok<IReadOnlyList<AgentChatLineDto>>, NotFound, ProblemHttpResult>> Messages(Guid userId,
        HttpContext http, AppDbContext db, IPaperclipClient paperclip, PaperclipSync sync, CancellationToken ct)
    {
        var tenantId = http.User.GetTenantId();
        var agent = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId && u.IsAgent && u.IsActive, ct);
        if (agent is null) return TypedResults.NotFound();
        if (agent.PaperclipAgentId is null) return TypedResults.Ok<IReadOnlyList<AgentChatLineDto>>([]);
        if (await PaperclipEndpoints.FindAgentAsync(db, tenantId, userId, ct) is not var (pcAgent, link)) return TypedResults.NotFound();
        try
        {
            return TypedResults.Ok(await PaperclipEndpoints.ChatHistoryAsync(paperclip, sync, link, pcAgent, http.User.GetUserId(), ct));
        }
        catch (AgentUnavailableException)
        {
            return PaperclipEndpoints.Unreachable(agent);
        }
    }
}
