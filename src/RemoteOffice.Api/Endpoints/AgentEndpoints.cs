using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RemoteOffice.Api.Auth;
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

public record AgentChatResponse(string Reply, AgentStatusDto? Status);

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
        app.MapGroup("/api/agents").RequireAuthorization().MapPost("/{userId:guid}/chat", Chat);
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

        var office = await db.Offices.Include(o => o.Rooms).FirstAsync(o => o.TenantId == tenantId, ct);
        var adminUser = await db.Users.FirstAsync(u => u.Id == http.User.GetUserId(), ct);
        var agent = new User
        {
            TenantId = tenantId,
            Email = $"agent-{Guid.NewGuid():N}@ai.unifyri-office",
            DisplayName = name,
            Title = string.IsNullOrWhiteSpace(request.Title) ? status.Title : request.Title.Trim(),
            TimeZone = adminUser.TimeZone,
            IsAgent = true,
            AgentBaseUrl = baseUrl,
            AgentKeyProtected = monitor.Protect(key),
        };
        var (x, y) = FloorPlanRules.FirstFreeCell(office.Rooms.Select(r => (r.X, r.Y, r.Width, r.Height)), office.Columns);
        var roomId = Guid.NewGuid();
        db.Users.Add(agent);
        db.Rooms.Add(new Room
        {
            Id = roomId,
            OfficeId = office.Id,
            TenantId = tenantId,
            Type = RoomType.Private,
            Name = $"{name.Split(' ')[0]}'s office",
            OwnerUserId = agent.Id,
            X = x,
            Y = y,
            Capacity = 6,
            LiveKitRoomName = $"room-{roomId:N}",
        });
        await db.SaveChangesAsync(ct);

        await monitor.RefreshAsync(agent, status, ct);
        await hub.Clients.Group(Groups.Tenant(tenantId)).OfficeChanged();
        return TypedResults.Ok(OfficeEndpoints.ToMember(agent));
    }

    private static async Task<Results<NoContent, NotFound>> RemoveAgent(Guid userId, HttpContext http, AppDbContext db,
        AgentMonitor monitor, IHubContext<OfficeHub, IOfficeClient> hub, CancellationToken ct)
    {
        var tenantId = http.User.GetTenantId();
        var agent = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId && u.IsAgent && u.IsActive, ct);
        if (agent is null) return TypedResults.NotFound();

        agent.IsActive = false;
        agent.AgentKeyProtected = null;
        var rooms = await db.Rooms.Where(r => r.OwnerUserId == agent.Id).ToListAsync(ct);
        var roomIds = rooms.Select(r => r.Id).ToList();
        db.RoomDecor.RemoveRange(db.RoomDecor.Where(d => roomIds.Contains(d.RoomId)));
        db.RoomThemes.RemoveRange(db.RoomThemes.Where(t => roomIds.Contains(t.RoomId)));
        db.Rooms.RemoveRange(rooms);
        await db.SaveChangesAsync(ct);

        await monitor.ForgetAsync(agent);
        await hub.Clients.Group(Groups.Tenant(tenantId)).OfficeChanged();
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<AgentChatResponse>, NotFound, BadRequest<string>, ProblemHttpResult>> Chat(Guid userId,
        AgentChatRequest request, HttpContext http, AppDbContext db, IAgentClient client, AgentMonitor monitor, CancellationToken ct)
    {
        var tenantId = http.User.GetTenantId();
        var agent = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId && u.IsAgent && u.IsActive, ct);
        if (agent is null) return TypedResults.NotFound();
        var message = (request.Message ?? "").Trim();
        if (message.Length == 0) return TypedResults.BadRequest("Write a message first.");
        if (message.Length > AgentRules.MaxMessageLength) return TypedResults.BadRequest("That message is too long.");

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
}
