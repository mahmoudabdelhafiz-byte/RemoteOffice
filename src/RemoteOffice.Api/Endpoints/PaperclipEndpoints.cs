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

/// <param name="BaseUrl">The Paperclip address, e.g. https://paperclip.example.com.</param>
/// <param name="ApiKey">A Paperclip user API key (paperclipai token board create).</param>
public record PaperclipCompaniesRequest(string BaseUrl, string ApiKey);

public record PaperclipConnectRequest(string BaseUrl, string ApiKey, string CompanyId);

public record PaperclipCompanyDto(string Id, string Name);

public record PaperclipLinkDto(string BaseUrl, string CompanyId, string CompanyName, DateTimeOffset ConnectedAt, int Agents);

public record PaperclipTaskRequest(string Title, string? Description);

public record PaperclipTaskDto(string Id, string Identifier, string Title);

public record AgentChatLineDto(string From, string Text, DateTimeOffset At);

/// <summary>
/// Paperclip: connect a company of AI agents run in Paperclip, and each agent gets an office.
/// People chat with them (comments on a ticket), give them tasks, and admins pause or resume them.
/// </summary>
public static class PaperclipEndpoints
{
    public static void MapPaperclipEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin/paperclip").RequireAuthorization(AuthPolicies.Admin);
        admin.MapPost("/companies", ListCompanies);
        admin.MapGet("", GetLink);
        admin.MapPut("", ConnectCompany);
        admin.MapDelete("", Disconnect);
        admin.MapPost("/agents/{userId:guid}/pause", (Guid userId, HttpContext http, AppDbContext db, IPaperclipClient client,
            PaperclipSync sync, CancellationToken ct) => Control(userId, pause: true, http, db, client, sync, ct));
        admin.MapPost("/agents/{userId:guid}/resume", (Guid userId, HttpContext http, AppDbContext db, IPaperclipClient client,
            PaperclipSync sync, CancellationToken ct) => Control(userId, pause: false, http, db, client, sync, ct));

        app.MapGroup("/api/paperclip").RequireAuthorization().MapPost("/agents/{userId:guid}/tasks", GiveTask);
    }

    private static Dictionary<string, string[]>? Validate(string? baseUrl, string? key)
    {
        var errors = new Dictionary<string, string[]>();
        if (!AgentRules.IsValidBaseUrl(baseUrl)) errors["baseUrl"] = ["Use Paperclip's https:// address."];
        if (string.IsNullOrWhiteSpace(key) || key.Trim().Length > 500) errors["apiKey"] = ["Paste a Paperclip user API key."];
        return errors.Count > 0 ? errors : null;
    }

    private static ValidationProblem CouldNotConnect(AgentUnavailableException ex) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]>
        {
            ["apiKey"] = [$"Couldn't connect: {(ex.Reason == "unauthorized" ? "the key wasn't accepted" : "Paperclip didn't answer")}."],
        });

    private static async Task<Results<Ok<IReadOnlyList<PaperclipCompanyDto>>, ValidationProblem>> ListCompanies(
        PaperclipCompaniesRequest request, IPaperclipClient client, CancellationToken ct)
    {
        if (Validate(request.BaseUrl, request.ApiKey) is { } errors) return TypedResults.ValidationProblem(errors);
        try
        {
            var list = await client.GetCompaniesAsync(new(request.BaseUrl.Trim().TrimEnd('/'), request.ApiKey.Trim()), ct);
            return TypedResults.Ok<IReadOnlyList<PaperclipCompanyDto>>(list.Select(c => new PaperclipCompanyDto(c.Id, c.Name)).ToList());
        }
        catch (AgentUnavailableException ex)
        {
            return CouldNotConnect(ex);
        }
    }

    private static async Task<Results<Ok<PaperclipLinkDto>, NotFound>> GetLink(HttpContext http, AppDbContext db, CancellationToken ct)
    {
        var tenantId = http.User.GetTenantId();
        var link = await db.PaperclipLinks.FirstOrDefaultAsync(l => l.TenantId == tenantId, ct);
        return link is null ? TypedResults.NotFound() : TypedResults.Ok(await ToDtoAsync(db, link, ct));
    }

    private static async Task<PaperclipLinkDto> ToDtoAsync(AppDbContext db, PaperclipLink link, CancellationToken ct) =>
        new(link.BaseUrl, link.CompanyId, link.CompanyName, link.ConnectedAt,
            await db.Users.CountAsync(u => u.TenantId == link.TenantId && u.IsActive && u.PaperclipAgentId != null, ct));

    private static async Task<Results<Ok<PaperclipLinkDto>, ValidationProblem>> ConnectCompany(PaperclipConnectRequest request,
        HttpContext http, AppDbContext db, IPaperclipClient client, PaperclipSync sync, AgentMonitor monitor,
        IHubContext<OfficeHub, IOfficeClient> hub, TimeProvider clock, CancellationToken ct)
    {
        if (Validate(request.BaseUrl, request.ApiKey) is { } errors) return TypedResults.ValidationProblem(errors);
        var tenantId = http.User.GetTenantId();
        var baseUrl = request.BaseUrl.Trim().TrimEnd('/');
        var key = request.ApiKey.Trim();

        PaperclipCompany? company;
        try
        {
            company = (await client.GetCompaniesAsync(new(baseUrl, key), ct)).FirstOrDefault(c => c.Id == request.CompanyId);
        }
        catch (AgentUnavailableException ex)
        {
            return CouldNotConnect(ex);
        }
        if (company is null)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["companyId"] = ["Pick one of your Paperclip companies."] });

        PaperclipLink link = null!;
        await sync.ExclusiveAsync(tenantId, async () =>
        {
            var existing = await db.PaperclipLinks.FirstOrDefaultAsync(l => l.TenantId == tenantId, ct);
            if (existing is not null && (existing.BaseUrl != baseUrl || existing.CompanyId != company.Id))
            {
                // Another company: the old agents leave the office first.
                var gone = await sync.RemoveAllAsync(db, tenantId, ct);
                await db.SaveChangesAsync(ct);
                foreach (var u in gone) await monitor.ForgetAsync(u);
            }
            link = existing ?? db.PaperclipLinks.Add(new PaperclipLink { TenantId = tenantId }).Entity;
            link.BaseUrl = baseUrl;
            link.KeyProtected = sync.Protect(key);
            link.CompanyId = company.Id;
            link.CompanyName = company.Name.Length <= 200 ? company.Name : company.Name[..200];
            link.ConnectedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
        }, ct);

        await sync.SyncAsync(db, link, ct);
        await hub.Clients.Group(Groups.Tenant(tenantId)).OfficeChanged();
        return TypedResults.Ok(await ToDtoAsync(db, link, ct));
    }

    private static async Task<Results<NoContent, NotFound>> Disconnect(HttpContext http, AppDbContext db, PaperclipSync sync,
        AgentMonitor monitor, IHubContext<OfficeHub, IOfficeClient> hub, CancellationToken ct)
    {
        var tenantId = http.User.GetTenantId();
        var link = await db.PaperclipLinks.FirstOrDefaultAsync(l => l.TenantId == tenantId, ct);
        if (link is null) return TypedResults.NotFound();
        IReadOnlyList<User> gone = [];
        await sync.ExclusiveAsync(tenantId, async () =>
        {
            gone = await sync.RemoveAllAsync(db, tenantId, ct);
            db.PaperclipLinks.Remove(link);
            await db.SaveChangesAsync(ct);
        }, ct);
        foreach (var u in gone) await monitor.ForgetAsync(u);
        await hub.Clients.Group(Groups.Tenant(tenantId)).OfficeChanged();
        return TypedResults.NoContent();
    }

    /// <summary>The Paperclip agent behind an office member, with its company link; null when it isn't one.</summary>
    public static async Task<(User Agent, PaperclipLink Link)?> FindAgentAsync(AppDbContext db, Guid tenantId, Guid userId, CancellationToken ct)
    {
        var agent = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId && u.IsActive && u.PaperclipAgentId != null, ct);
        if (agent is null) return null;
        var link = await db.PaperclipLinks.FirstOrDefaultAsync(l => l.TenantId == tenantId, ct);
        return link is null ? null : (agent, link);
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> Control(Guid userId, bool pause, HttpContext http,
        AppDbContext db, IPaperclipClient client, PaperclipSync sync, CancellationToken ct)
    {
        if (await FindAgentAsync(db, http.User.GetTenantId(), userId, ct) is not var (agent, link)) return TypedResults.NotFound();
        try
        {
            var c = sync.ConnectionOf(link);
            if (pause) await client.PauseAsync(c, agent.PaperclipAgentId!, ct);
            else await client.ResumeAsync(c, agent.PaperclipAgentId!, ct);
        }
        catch (AgentUnavailableException)
        {
            return Unreachable(agent);
        }
        await sync.SyncAsync(db, link, ct);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<PaperclipTaskDto>, NotFound, BadRequest<string>, ProblemHttpResult>> GiveTask(Guid userId,
        PaperclipTaskRequest request, HttpContext http, AppDbContext db, IPaperclipClient client, PaperclipSync sync, CancellationToken ct)
    {
        var tenantId = http.User.GetTenantId();
        if (await FindAgentAsync(db, tenantId, userId, ct) is not var (agent, link)) return TypedResults.NotFound();
        var title = (request.Title ?? "").Trim();
        if (title.Length == 0) return TypedResults.BadRequest("Say what the task is.");
        if (title.Length > PaperclipRules.MaxTaskTitle) return TypedResults.BadRequest("Keep the task title short; put details in the description.");
        var asker = await db.Users.Where(u => u.Id == http.User.GetUserId()).Select(u => u.DisplayName).FirstAsync(ct);
        var description = $"{(request.Description ?? "").Trim()}\n\n_Given by {asker} in Unifyri Office._".TrimStart();
        try
        {
            var issue = await client.CreateIssueAsync(sync.ConnectionOf(link), link.CompanyId, agent.PaperclipAgentId!, title, description, null, ct);
            return TypedResults.Ok(new PaperclipTaskDto(issue.Id, issue.Identifier, issue.Title));
        }
        catch (AgentUnavailableException)
        {
            return Unreachable(agent);
        }
    }

    /// <summary>Sends a chat message as a comment on the asker's own chat ticket with the agent (made on first use).</summary>
    public static async Task ChatAsync(IPaperclipClient client, PaperclipSync sync, PaperclipLink link, User agent, User asker,
        string message, CancellationToken ct)
    {
        var c = sync.ConnectionOf(link);
        var ticket = await client.FindIssueAsync(c, link.CompanyId, agent.PaperclipAgentId!, PaperclipRules.ChatLabelQuery(asker.Id), ct)
            ?? await client.CreateIssueAsync(c, link.CompanyId, agent.PaperclipAgentId!, PaperclipRules.ChatTitle(asker.DisplayName),
                $"A conversation with {asker.DisplayName} from Unifyri Office. Answer their latest message in a comment.",
                new Dictionary<string, string> { [PaperclipRules.ChatLabel] = PaperclipRules.ChatLabelValue(asker.Id) }, ct);
        await client.AddCommentAsync(c, ticket.Id, PaperclipRules.ChatBody(asker.DisplayName, message), ct);
    }

    /// <summary>The asker's conversation with the agent, oldest first.</summary>
    public static async Task<IReadOnlyList<AgentChatLineDto>> ChatHistoryAsync(IPaperclipClient client, PaperclipSync sync,
        PaperclipLink link, User agent, Guid askerId, CancellationToken ct)
    {
        var c = sync.ConnectionOf(link);
        var ticket = await client.FindIssueAsync(c, link.CompanyId, agent.PaperclipAgentId!, PaperclipRules.ChatLabelQuery(askerId), ct);
        if (ticket is null) return [];
        var comments = await client.GetCommentsAsync(c, ticket.Id, ct);
        return PaperclipRules.ChatLines(comments.Select(x => new PaperclipRules.Comment(x.Body, x.FromAgent, x.CreatedAt)))
            .TakeLast(100)
            .Select(l => new AgentChatLineDto(l.From, l.Text, l.At))
            .ToList();
    }

    public static ProblemHttpResult Unreachable(User agent) =>
        TypedResults.Problem($"{agent.DisplayName} can't be reached right now. Try again in a minute.", statusCode: StatusCodes.Status502BadGateway);
}
