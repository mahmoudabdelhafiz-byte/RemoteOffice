using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace RemoteOffice.Connectors.Agents;

/// <summary>Where a Paperclip server is and the user API key ("board key") that reads it.</summary>
public record PaperclipConnection(string BaseUrl, string ApiKey);

public record PaperclipCompany(string Id, string Name);

/// <summary>An agent in Paperclip. Status: running, idle, paused, error, terminated…; LifecycleState: ready when set up.</summary>
/// <remarks>AdapterType/AdapterConfigJson: the engine it runs on and its settings, so a new hire can copy them.</remarks>
public record PaperclipAgent(string Id, string Name, string? Title, string? Role, string Status, string? LifecycleState, string? ReportsTo,
    string? AdapterType = null, string? AdapterConfigJson = null, string? PauseReason = null);

/// <summary>An engine (Paperclip "adapter") the server can run agents on.</summary>
public record PaperclipEngine(string Type, bool SupportsInstructions);

/// <summary>A new agent to hire. AdapterConfigJson null = the engine's defaults.</summary>
public record PaperclipHire(string Name, string Title, string? ReportsTo, string Capabilities, int BudgetMonthlyCents,
    string AdapterType, string? AdapterConfigJson, string Role = "general");

/// <summary>Status is "pending_approval" when the company needs a board member to approve hires.</summary>
public record PaperclipHireResult(string AgentId, string Status, string? ApprovalId);

/// <summary>The agent's instructions file (AGENTS.md); Editable false when its engine has none.</summary>
public record PaperclipInstructions(string? Text, bool Editable);

/// <summary>A run in progress (queued or running) and the task it works on, if any.</summary>
public record PaperclipRun(string AgentId, string? IssueId);

/// <remarks>AssigneeAgentId: who it's assigned to (Paperclip can hand back an existing ticket for a new one with the same title).</remarks>
public record PaperclipIssue(string Id, string Identifier, string Title, string? AssigneeAgentId = null);

public record PaperclipComment(string Id, string Body, bool FromAgent, DateTimeOffset CreatedAt);

/// <summary>
/// Talks to a Paperclip server (https://github.com/paperclipai/paperclip) with a user API key:
/// agents and live runs for the office doors, tickets and comments for chat and tasks, pause and resume.
/// </summary>
public interface IPaperclipClient
{
    Task<IReadOnlyList<PaperclipCompany>> GetCompaniesAsync(PaperclipConnection c, CancellationToken ct);
    Task<IReadOnlyList<PaperclipAgent>> GetAgentsAsync(PaperclipConnection c, string companyId, CancellationToken ct);
    Task<IReadOnlyList<PaperclipRun>> GetLiveRunsAsync(PaperclipConnection c, string companyId, CancellationToken ct);
    Task<PaperclipIssue> GetIssueAsync(PaperclipConnection c, string issueId, CancellationToken ct);

    /// <summary>The first ticket assigned to the agent with this key=value label, or null.</summary>
    Task<PaperclipIssue?> FindIssueAsync(PaperclipConnection c, string companyId, string agentId, string labelQuery, CancellationToken ct);

    Task<PaperclipIssue> CreateIssueAsync(PaperclipConnection c, string companyId, string agentId, string title, string? description,
        IReadOnlyDictionary<string, string>? labels, CancellationToken ct);

    Task<IReadOnlyList<PaperclipComment>> GetCommentsAsync(PaperclipConnection c, string issueId, CancellationToken ct);

    /// <summary>Adds a comment; Paperclip wakes the assigned agent for it.</summary>
    Task AddCommentAsync(PaperclipConnection c, string issueId, string body, CancellationToken ct);

    Task PauseAsync(PaperclipConnection c, string agentId, CancellationToken ct);
    Task ResumeAsync(PaperclipConnection c, string agentId, CancellationToken ct);

    Task<IReadOnlyList<PaperclipEngine>> GetEnginesAsync(PaperclipConnection c, CancellationToken ct);

    /// <summary>Hires through Paperclip's hire flow, so the company's approval rule applies.</summary>
    Task<PaperclipHireResult> HireAsync(PaperclipConnection c, string companyId, PaperclipHire hire, CancellationToken ct);

    Task<PaperclipInstructions> GetInstructionsAsync(PaperclipConnection c, string agentId, CancellationToken ct);

    /// <summary>Saves the instructions file as a new revision; false when the agent's engine has no instructions file.</summary>
    Task<bool> SetInstructionsAsync(PaperclipConnection c, string agentId, string text, CancellationToken ct);

    Task<string?> GetCapabilitiesAsync(PaperclipConnection c, string agentId, CancellationToken ct);
    Task SetCapabilitiesAsync(PaperclipConnection c, string agentId, string capabilities, CancellationToken ct);
}

public sealed class PaperclipClient(IHttpClientFactory factory) : IPaperclipClient
{
    public const string HttpClientName = "paperclip";

    public async Task<IReadOnlyList<PaperclipCompany>> GetCompaniesAsync(PaperclipConnection c, CancellationToken ct)
    {
        var json = await SendAsync(c, HttpMethod.Get, "/companies", null, ct);
        return Items(json).Where(e => Str(e, "status") is null or "active")
            .Select(e => new PaperclipCompany(Str(e, "id") ?? "", Str(e, "name") ?? "Company"))
            .Where(x => x.Id.Length > 0).ToList();
    }

    public async Task<IReadOnlyList<PaperclipAgent>> GetAgentsAsync(PaperclipConnection c, string companyId, CancellationToken ct)
    {
        var json = await SendAsync(c, HttpMethod.Get, $"/companies/{Seg(companyId)}/agents", null, ct);
        return Items(json, "agents").Select(e => new PaperclipAgent(
                Str(e, "id") ?? "", Str(e, "name") ?? "Agent", Str(e, "title"), Str(e, "role"),
                Str(e, "status") ?? "idle", Str(e, "lifecycleState"), Str(e, "reportsTo"), Str(e, "adapterType"),
                e.TryGetProperty("adapterConfig", out var cfg) && cfg.ValueKind == JsonValueKind.Object ? cfg.GetRawText() : null,
                Str(e, "pauseReason")))
            .Where(a => a.Id.Length > 0).ToList();
    }

    public async Task<IReadOnlyList<PaperclipRun>> GetLiveRunsAsync(PaperclipConnection c, string companyId, CancellationToken ct)
    {
        var json = await SendAsync(c, HttpMethod.Get, $"/companies/{Seg(companyId)}/live-runs", null, ct);
        return Items(json, "runs")
            .Where(e => Str(e, "status") is "running" or "queued" && Str(e, "agentId") is not null)
            .Select(e => new PaperclipRun(Str(e, "agentId")!, Str(e, "issueId")))
            .ToList();
    }

    public async Task<PaperclipIssue> GetIssueAsync(PaperclipConnection c, string issueId, CancellationToken ct) =>
        ToIssue(await SendAsync(c, HttpMethod.Get, $"/issues/{Seg(issueId)}", null, ct));

    public async Task<PaperclipIssue?> FindIssueAsync(PaperclipConnection c, string companyId, string agentId, string labelQuery,
        CancellationToken ct)
    {
        var path = $"/companies/{Seg(companyId)}/issues?assigneeAgentId={Seg(agentId)}&kvLabel={Uri.EscapeDataString(labelQuery)}&view=index";
        var json = await SendAsync(c, HttpMethod.Get, path, null, ct);
        return Items(json, "issues").Where(e => Str(e, "assigneeAgentId") is null || Str(e, "assigneeAgentId") == agentId)
            .Select(ToIssue).FirstOrDefault();
    }

    public async Task<PaperclipIssue> CreateIssueAsync(PaperclipConnection c, string companyId, string agentId, string title,
        string? description, IReadOnlyDictionary<string, string>? labels, CancellationToken ct)
    {
        var body = new Dictionary<string, object?>
        {
            ["title"] = title,
            ["description"] = description,
            ["status"] = "todo",
            ["assigneeAgentId"] = agentId,
        };
        if (labels is { Count: > 0 }) body["kvLabels"] = labels;
        return ToIssue(await SendAsync(c, HttpMethod.Post, $"/companies/{Seg(companyId)}/issues", body, ct));
    }

    public async Task<IReadOnlyList<PaperclipComment>> GetCommentsAsync(PaperclipConnection c, string issueId, CancellationToken ct)
    {
        var json = await SendAsync(c, HttpMethod.Get, $"/issues/{Seg(issueId)}/comments", null, ct);
        return Items(json, "comments").Select(e => new PaperclipComment(
            Str(e, "id") ?? "",
            Str(e, "body") ?? "",
            Str(e, "authorType") == "agent" || Str(e, "authorAgentId") is not null,
            DateTimeOffset.TryParse(Str(e, "createdAt"), out var at) ? at : DateTimeOffset.MinValue)).ToList();
    }

    public Task AddCommentAsync(PaperclipConnection c, string issueId, string body, CancellationToken ct) =>
        SendAsync(c, HttpMethod.Post, $"/issues/{Seg(issueId)}/comments", new { body }, ct);

    public Task PauseAsync(PaperclipConnection c, string agentId, CancellationToken ct) =>
        SendAsync(c, HttpMethod.Post, $"/agents/{Seg(agentId)}/pause", new { }, ct);

    public Task ResumeAsync(PaperclipConnection c, string agentId, CancellationToken ct) =>
        SendAsync(c, HttpMethod.Post, $"/agents/{Seg(agentId)}/resume", new { }, ct);

    public async Task<IReadOnlyList<PaperclipEngine>> GetEnginesAsync(PaperclipConnection c, CancellationToken ct)
    {
        var json = await SendAsync(c, HttpMethod.Get, "/adapters", null, ct);
        return Items(json, "adapters")
            .Where(e => Str(e, "type") is not null && !(e.TryGetProperty("disabled", out var d) && d.ValueKind == JsonValueKind.True))
            .Select(e => new PaperclipEngine(Str(e, "type")!,
                e.TryGetProperty("capabilities", out var caps) && caps.ValueKind == JsonValueKind.Object
                && caps.TryGetProperty("supportsInstructionsBundle", out var b) && b.ValueKind == JsonValueKind.True))
            .ToList();
    }

    public async Task<PaperclipHireResult> HireAsync(PaperclipConnection c, string companyId, PaperclipHire hire, CancellationToken ct)
    {
        var body = new Dictionary<string, object?>
        {
            ["name"] = hire.Name,
            ["role"] = hire.Role,
            ["title"] = hire.Title,
            ["reportsTo"] = hire.ReportsTo,
            ["capabilities"] = hire.Capabilities,
            ["budgetMonthlyCents"] = hire.BudgetMonthlyCents,
            ["adapterType"] = hire.AdapterType,
            ["adapterConfig"] = hire.AdapterConfigJson is null ? new Dictionary<string, object>() : JsonDocument.Parse(hire.AdapterConfigJson).RootElement,
        };
        var json = await SendAsync(c, HttpMethod.Post, $"/companies/{Seg(companyId)}/agent-hires", body, ct);
        var agent = json.ValueKind == JsonValueKind.Object && json.TryGetProperty("agent", out var a) ? a : json;
        var approval = json.ValueKind == JsonValueKind.Object && json.TryGetProperty("approval", out var ap) && ap.ValueKind == JsonValueKind.Object
            ? Str(ap, "id") : null;
        return new PaperclipHireResult(Str(agent, "id") ?? throw new AgentUnavailableException("bad_response"),
            approval is not null ? "pending_approval" : Str(agent, "status") ?? "idle", approval);
    }

    public async Task<PaperclipInstructions> GetInstructionsAsync(PaperclipConnection c, string agentId, CancellationToken ct)
    {
        var bundle = await SendAsync(c, HttpMethod.Get, $"/agents/{Seg(agentId)}/instructions-bundle", null, ct);
        if (!(bundle.ValueKind == JsonValueKind.Object && bundle.TryGetProperty("editable", out var ed) && ed.ValueKind == JsonValueKind.True))
            return new PaperclipInstructions(null, false);
        var entry = Str(bundle, "entryFile") ?? "AGENTS.md";
        var file = await SendAsync(c, HttpMethod.Get, $"/agents/{Seg(agentId)}/instructions-bundle/file?path={Seg(entry)}", null, ct);
        return new PaperclipInstructions(Str(file, "content") ?? "", true);
    }

    public async Task<bool> SetInstructionsAsync(PaperclipConnection c, string agentId, string text, CancellationToken ct)
    {
        var bundle = await SendAsync(c, HttpMethod.Get, $"/agents/{Seg(agentId)}/instructions-bundle", null, ct);
        if (!(bundle.ValueKind == JsonValueKind.Object && bundle.TryGetProperty("editable", out var ed) && ed.ValueKind == JsonValueKind.True))
            return false;
        var entry = Str(bundle, "entryFile") ?? "AGENTS.md";
        // Saving needs the revision it replaces (Paperclip keeps every version).
        var file = await SendAsync(c, HttpMethod.Get, $"/agents/{Seg(agentId)}/instructions-bundle/file?path={Seg(entry)}", null, ct);
        var revision = file.ValueKind == JsonValueKind.Object && file.TryGetProperty("revision", out var r) ? Str(r, "id") : null;
        await SendAsync(c, HttpMethod.Put, $"/agents/{Seg(agentId)}/instructions-bundle/file",
            new Dictionary<string, object?> { ["path"] = entry, ["content"] = text, ["baseRevisionId"] = revision }, ct);
        return true;
    }

    public async Task<string?> GetCapabilitiesAsync(PaperclipConnection c, string agentId, CancellationToken ct) =>
        Str(await SendAsync(c, HttpMethod.Get, $"/agents/{Seg(agentId)}", null, ct), "capabilities");

    public Task SetCapabilitiesAsync(PaperclipConnection c, string agentId, string capabilities, CancellationToken ct) =>
        SendAsync(c, HttpMethod.Patch, $"/agents/{Seg(agentId)}", new { capabilities }, ct);

    private async Task<JsonElement> SendAsync(PaperclipConnection c, HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, new Uri($"{c.BaseUrl.TrimEnd('/')}/api{path}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", c.ApiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (body is not null) request.Content = JsonContent.Create(body);
        HttpResponseMessage response;
        try
        {
            response = await factory.CreateClient(HttpClientName).SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new AgentUnavailableException(ex is TaskCanceledException ? "timeout" : "unreachable");
        }
        using (response)
        {
            if ((int)response.StatusCode is 401 or 403) throw new AgentUnavailableException("unauthorized");
            if (!response.IsSuccessStatusCode) throw new AgentUnavailableException($"http_{(int)response.StatusCode}");
            var text = await response.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(text)) return default;
            try
            {
                return JsonDocument.Parse(text).RootElement.Clone();
            }
            catch (JsonException)
            {
                throw new AgentUnavailableException("bad_response");
            }
        }
    }

    /// <summary>A list either as the body itself or under one of the usual keys.</summary>
    private static IEnumerable<JsonElement> Items(JsonElement json, string? key = null)
    {
        if (json.ValueKind == JsonValueKind.Array) return json.EnumerateArray();
        if (json.ValueKind == JsonValueKind.Object)
            foreach (var k in new[] { key, "items", "data" })
                if (k is not null && json.TryGetProperty(k, out var list) && list.ValueKind == JsonValueKind.Array)
                    return list.EnumerateArray();
        return [];
    }

    private static PaperclipIssue ToIssue(JsonElement e) =>
        new(Str(e, "id") ?? throw new AgentUnavailableException("bad_response"), Str(e, "identifier") ?? "", Str(e, "title") ?? "",
            Str(e, "assigneeAgentId"));

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string Seg(string s) => Uri.EscapeDataString(s);
}
