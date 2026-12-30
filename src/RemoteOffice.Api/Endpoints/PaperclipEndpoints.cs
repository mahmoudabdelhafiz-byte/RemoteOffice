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

public record PaperclipEngineDto(string Id, string Label);

public record PaperclipManagerDto(Guid UserId, string Name, string Title);

public record PaperclipHireOptionsDto(IReadOnlyList<PaperclipEngineDto> Engines, IReadOnlyList<PaperclipManagerDto> Managers);

/// <param name="Job">What the agent has to do, in plain words. Becomes its instructions file in Paperclip.</param>
/// <param name="Engine">An engine id from hire-options: a Paperclip engine type, or "copy:{agent}" for a teammate's setup.</param>
/// <param name="MonthlyBudget">US dollars per month.</param>
/// <param name="Role">One of Paperclip's roles (ceo, cto, cfo, engineer, qa…); general when left out.</param>
public record PaperclipHireRequest(string Name, string? Title, Guid? ReportsToUserId, string Job, string Engine, int MonthlyBudget, string? Role = null);

/// <param name="Status">"hired", or "waiting_approval" when Paperclip needs a board member to approve.</param>
public record PaperclipHiredDto(Guid? UserId, string Status);

public record PaperclipJobDto(string Text, bool Editable);

public record PaperclipJobRequest(string Text);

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

        admin.MapGet("/hire-options", HireOptions);
        admin.MapPost("/agents", HireAgent);
        admin.MapGet("/agents/{userId:guid}/job", GetJob);
        admin.MapPut("/agents/{userId:guid}/job", SetJob);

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

    private static async Task<PaperclipLink?> LinkOfAsync(AppDbContext db, HttpContext http, CancellationToken ct)
    {
        var tenantId = http.User.GetTenantId();
        return await db.PaperclipLinks.FirstOrDefaultAsync(l => l.TenantId == tenantId, ct);
    }

    /// <summary>What a hire can run on (engines set up on the server, or a teammate's setup) and who it can report to.</summary>
    private static async Task<Results<Ok<PaperclipHireOptionsDto>, NotFound, ProblemHttpResult>> HireOptions(HttpContext http,
        AppDbContext db, IPaperclipClient client, PaperclipSync sync, CancellationToken ct)
    {
        if (await LinkOfAsync(db, http, ct) is not { } link) return TypedResults.NotFound();
        var tenantId = link.TenantId;
        var members = await db.Users.Where(u => u.TenantId == tenantId && u.IsActive && u.PaperclipAgentId != null)
            .OrderBy(u => u.DisplayName).ToListAsync(ct);
        IReadOnlyList<PaperclipEngine> engines;
        IReadOnlyList<PaperclipAgent> agents;
        try
        {
            var c = sync.ConnectionOf(link);
            engines = await client.GetEnginesAsync(c, ct);
            agents = await client.GetAgentsAsync(c, link.CompanyId, ct);
        }
        catch (AgentUnavailableException)
        {
            return TypedResults.Problem("Paperclip can't be reached right now.", statusCode: StatusCodes.Status502BadGateway);
        }
        var choices = engines.Select(e => (e.Type, Label: PaperclipRules.EngineLabel(e.Type)))
            .Where(e => e.Label is not null)
            .Select(e => new PaperclipEngineDto(e.Type, e.Label!))
            .ToList();
        foreach (var m in members)
            if (agents.Any(a => a.Id == m.PaperclipAgentId && a.AdapterType is not null))
                choices.Add(new PaperclipEngineDto(PaperclipRules.CopyEngine(m.PaperclipAgentId!), $"Same setup as {m.DisplayName}"));
        return TypedResults.Ok(new PaperclipHireOptionsDto(choices,
            members.Select(m => new PaperclipManagerDto(m.Id, m.DisplayName, m.Title)).ToList()));
    }

    private static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    /// <summary>
    /// Hires an agent in Paperclip with the admin's job description as its instructions; it gets an office at once.
    /// The company's approval rule still applies: the door then says it's waiting for approval.
    /// </summary>
    private static async Task<Results<Ok<PaperclipHiredDto>, NotFound, ValidationProblem, ProblemHttpResult>> HireAgent(
        PaperclipHireRequest request, HttpContext http, AppDbContext db, IPaperclipClient client, PaperclipSync sync, CancellationToken ct)
    {
        if (await LinkOfAsync(db, http, ct) is not { } link) return TypedResults.NotFound();
        if (PaperclipRules.ValidateHire(request.Name, request.Title, request.Job, request.MonthlyBudget) is { } errors)
            return TypedResults.ValidationProblem(errors);
        var role = string.IsNullOrWhiteSpace(request.Role) ? "general" : request.Role.Trim();
        if (!PaperclipRules.IsRole(role)) return Invalid("role", "Pick one of Paperclip's roles.");
        var name = request.Name.Trim();
        var title = string.IsNullOrWhiteSpace(request.Title) ? "AI agent" : request.Title.Trim();
        var job = request.Job.Trim();

        string? reportsTo = null;
        if (request.ReportsToUserId is { } managerId)
        {
            reportsTo = await db.Users.Where(u => u.Id == managerId && u.TenantId == link.TenantId && u.IsActive && u.PaperclipAgentId != null)
                .Select(u => u.PaperclipAgentId).FirstOrDefaultAsync(ct);
            if (reportsTo is null) return Invalid("reportsToUserId", "Pick one of your Paperclip agents as the manager.");
        }

        var c = sync.ConnectionOf(link);
        try
        {
            string adapterType;
            string? adapterConfig = null;
            bool instructions;
            if (PaperclipRules.CopiedAgentId(request.Engine ?? "") is { } copyFrom)
            {
                var source = (await client.GetAgentsAsync(c, link.CompanyId, ct)).FirstOrDefault(a => a.Id == copyFrom && a.AdapterType is not null);
                if (source is null) return Invalid("engine", "That teammate isn't in Paperclip any more.");
                adapterType = source.AdapterType!;
                adapterConfig = PaperclipRules.CopyableConfig(source.AdapterConfigJson);
                instructions = (await client.GetEnginesAsync(c, ct)).Any(e => e.Type == adapterType && e.SupportsInstructions);
            }
            else
            {
                var engine = (await client.GetEnginesAsync(c, ct)).FirstOrDefault(e => e.Type == request.Engine);
                if (engine is null || PaperclipRules.EngineLabel(engine.Type) is null) return Invalid("engine", "Pick an engine from the list.");
                adapterType = engine.Type;
                instructions = engine.SupportsInstructions;
            }

            // Engines without an instructions file read the job from the agent's capabilities instead.
            var capabilities = instructions ? PaperclipRules.JobSummary(job) : job;
            var hired = await client.HireAsync(c, link.CompanyId,
                new PaperclipHire(name, title, reportsTo, capabilities, request.MonthlyBudget * 100, adapterType, adapterConfig, role), ct);
            if (instructions) await client.SetInstructionsAsync(c, hired.AgentId, PaperclipRules.InstructionsFor(name, title, job), ct);

            await sync.SyncAsync(db, link, ct);
            var userId = await db.Users.Where(u => u.TenantId == link.TenantId && u.IsActive && u.PaperclipAgentId == hired.AgentId)
                .Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct);
            return TypedResults.Ok(new PaperclipHiredDto(userId, hired.Status == "pending_approval" ? "waiting_approval" : "hired"));
        }
        catch (AgentUnavailableException ex)
        {
            return TypedResults.Problem(ex.Reason.StartsWith("http_4")
                ? "Paperclip didn't accept this hire. Check the engine is set up there."
                : "Paperclip can't be reached right now.", statusCode: StatusCodes.Status502BadGateway);
        }
    }

    /// <summary>The agent's job: from its instructions file, or its capabilities when its engine has no such file.</summary>
    private static async Task<Results<Ok<PaperclipJobDto>, NotFound, ProblemHttpResult>> GetJob(Guid userId, HttpContext http,
        AppDbContext db, IPaperclipClient client, PaperclipSync sync, CancellationToken ct)
    {
        if (await FindAgentAsync(db, http.User.GetTenantId(), userId, ct) is not var (agent, link)) return TypedResults.NotFound();
        try
        {
            var c = sync.ConnectionOf(link);
            var file = await client.GetInstructionsAsync(c, agent.PaperclipAgentId!, ct);
            return TypedResults.Ok(file.Editable
                ? new PaperclipJobDto(PaperclipRules.JobFromInstructions(file.Text ?? ""), true)
                : new PaperclipJobDto(await client.GetCapabilitiesAsync(c, agent.PaperclipAgentId!, ct) ?? "", false));
        }
        catch (AgentUnavailableException)
        {
            return Unreachable(agent);
        }
    }

    private static async Task<Results<NoContent, NotFound, ValidationProblem, ProblemHttpResult>> SetJob(Guid userId,
        PaperclipJobRequest request, HttpContext http, AppDbContext db, IPaperclipClient client, PaperclipSync sync, CancellationToken ct)
    {
        if (await FindAgentAsync(db, http.User.GetTenantId(), userId, ct) is not var (agent, link)) return TypedResults.NotFound();
        if (PaperclipRules.ValidateHire(agent.DisplayName, null, request.Text, 0)?.GetValueOrDefault("job") is { } problem)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["text"] = problem });
        var job = request.Text.Trim();
        try
        {
            var c = sync.ConnectionOf(link);
            var saved = await client.SetInstructionsAsync(c, agent.PaperclipAgentId!, PaperclipRules.InstructionsFor(agent.DisplayName, agent.Title, job), ct);
            await client.SetCapabilitiesAsync(c, agent.PaperclipAgentId!, saved ? PaperclipRules.JobSummary(job) : job, ct);
            return TypedResults.NoContent();
        }
        catch (AgentUnavailableException)
        {
            return Unreachable(agent);
        }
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
            var issue = await CreateForAgentAsync(client, sync.ConnectionOf(link), link.CompanyId, agent, title, description, null, ct);
            if (issue is null) return TypedResults.Problem("Paperclip already has an open task with that title. Give it a different one.",
                statusCode: StatusCodes.Status409Conflict);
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
        var agentId = agent.PaperclipAgentId!;
        var ticket = await client.FindIssueAsync(c, link.CompanyId, agentId, PaperclipRules.ChatLabelQuery(asker.Id, agentId), ct)
            ?? await CreateForAgentAsync(client, c, link.CompanyId, agent, PaperclipRules.ChatTitle(asker.DisplayName, agent.DisplayName),
                $"A conversation with {asker.DisplayName} from Unifyri Office. Answer their latest message in a comment.",
                new Dictionary<string, string> { [PaperclipRules.ChatLabel] = PaperclipRules.ChatLabelValue(asker.Id, agentId) }, ct)
            ?? throw new AgentUnavailableException("ticket_conflict");
        await client.AddCommentAsync(c, ticket.Id, PaperclipRules.ChatBody(asker.DisplayName, message), ct);
    }

    /// <summary>
    /// Creates a ticket for the agent. Paperclip hands back an existing open ticket with the same title, whoever has it:
    /// one of this agent's is fine (the same task), another agent's never is, so it asks once more with the agent's
    /// name in the title. Null when that is taken too.
    /// </summary>
    private static async Task<PaperclipIssue?> CreateForAgentAsync(IPaperclipClient client, PaperclipConnection c, string companyId,
        User agent, string title, string? description, IReadOnlyDictionary<string, string>? labels, CancellationToken ct)
    {
        var agentId = agent.PaperclipAgentId!;
        var issue = await client.CreateIssueAsync(c, companyId, agentId, title, description, labels, ct);
        if (issue.AssigneeAgentId is null || issue.AssigneeAgentId == agentId) return issue;
        issue = await client.CreateIssueAsync(c, companyId, agentId, PaperclipRules.TitleFor(title, agent.DisplayName), description, labels, ct);
        return issue.AssigneeAgentId is null || issue.AssigneeAgentId == agentId ? issue : null;
    }

    /// <summary>The asker's conversation with the agent, oldest first.</summary>
    public static async Task<IReadOnlyList<AgentChatLineDto>> ChatHistoryAsync(IPaperclipClient client, PaperclipSync sync,
        PaperclipLink link, User agent, Guid askerId, CancellationToken ct)
    {
        var c = sync.ConnectionOf(link);
        var ticket = await client.FindIssueAsync(c, link.CompanyId, agent.PaperclipAgentId!, PaperclipRules.ChatLabelQuery(askerId, agent.PaperclipAgentId!), ct);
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
