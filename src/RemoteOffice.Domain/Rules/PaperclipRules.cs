using System.Text.Json.Nodes;
using RemoteOffice.Domain.Entities;

namespace RemoteOffice.Domain.Rules;

/// <summary>
/// Paperclip (open-source orchestration for teams of AI agents): how its agents show in the office.
/// States used here: working, idle, off, error, setting_up, gone.
/// </summary>
public static class PaperclipRules
{
    public const string Source = "paperclip";
    public const string ChatLabel = "unifyri-chat";
    public const int MaxTaskTitle = 200;
    public const int MaxJobLength = 20_000;
    public const int MaxSummary = 300;
    /// <summary>Highest monthly budget (US dollars) a hire can be given from the office.</summary>
    public const int MaxMonthlyBudget = 10_000;
    private const string CopyPrefix = "copy:";
    private const int MaxActivity = 160;
    private const string ChatHeaderEnd = " (Unifyri Office):**\n\n";

    public record RemoteAgent(string Id, string Status);

    public record SyncPlan(IReadOnlyList<string> Add, IReadOnlyList<Guid> Remove, IReadOnlyList<string> Keep);

    public record Comment(string Body, bool FromAgent, DateTimeOffset CreatedAt);

    public record ChatLine(string From, string Text, DateTimeOffset At);

    /// <summary>Paperclip's agent status (and its setup state) as an office state.</summary>
    public static string StateFor(string? status, string? lifecycleState, string? pauseReason = null)
    {
        if (status == "terminated") return "gone";
        if (status == "pending_approval" || lifecycleState == "pending_approval") return "waiting";
        if (status == "paused" && pauseReason == "budget") return "budget";
        if (lifecycleState is not null && lifecycleState is not ("ready" or "paused")) return "setting_up";
        return status switch
        {
            "running" => "working",
            "idle" or "active" => "idle",
            "error" => "error",
            _ => "off",
        };
    }

    /// <summary>Working on a task = door shut (Focus); free = door open; paused, broken or setting up = Away.</summary>
    public static PresenceStatus PresenceFor(string state) => state switch
    {
        "working" => PresenceStatus.Focus,
        "idle" => PresenceStatus.Available,
        _ => PresenceStatus.Away,
    };

    /// <summary>The line on the door, e.g. "Working on BAR-3 · Design the login screen".</summary>
    public static string ActivityFor(string state, string? taskKey, string? taskTitle)
    {
        var text = state switch
        {
            "working" when taskKey is not null => $"Working on {taskKey}" + (string.IsNullOrWhiteSpace(taskTitle) ? "" : $" · {taskTitle.Trim()}"),
            "working" => "Working",
            "idle" => "Free for new work",
            "error" => "Needs attention in Paperclip",
            "setting_up" => "Setting up in Paperclip",
            "waiting" => "Waiting for approval in Paperclip",
            "budget" => "Stopped: budget limit in Paperclip",
            _ => "Paused in Paperclip",
        };
        return text.Length <= MaxActivity ? text : text[..(MaxActivity - 1)] + "…";
    }

    /// <summary>Which agents need a new office, which offices go (agent gone or terminated), which stay.</summary>
    public static SyncPlan PlanSync(IReadOnlyDictionary<string, Guid> existing, IEnumerable<RemoteAgent> remote)
    {
        var active = remote.Where(a => a.Status != "terminated").Select(a => a.Id).ToHashSet();
        return new SyncPlan(
            active.Where(id => !existing.ContainsKey(id)).ToList(),
            existing.Where(e => !active.Contains(e.Key)).Select(e => e.Value).ToList(),
            existing.Keys.Where(active.Contains).ToList());
    }

    /// <summary>A chat message as a ticket comment: who wrote it, then the message.</summary>
    public static string ChatBody(string askerName, string message) => $"**{askerName}{ChatHeaderEnd}{message}";

    public static string StripChatHeader(string body)
    {
        if (!body.StartsWith("**")) return body;
        var end = body.IndexOf(ChatHeaderEnd, StringComparison.Ordinal);
        return end < 0 ? body : body[(end + ChatHeaderEnd.Length)..];
    }

    /// <summary>Comments (any order) as chat lines, oldest first; empty ones are skipped.</summary>
    public static IReadOnlyList<ChatLine> ChatLines(IEnumerable<Comment> comments) =>
        comments
            .Where(c => !string.IsNullOrWhiteSpace(c.Body))
            .OrderBy(c => c.CreatedAt)
            .Select(c => new ChatLine(c.FromAgent ? "agent" : "me", c.FromAgent ? c.Body.Trim() : StripChatHeader(c.Body).Trim(), c.CreatedAt))
            .ToList();

    /// <summary>Each person has one chat ticket per agent, found by this label.</summary>
    /// <remarks>Unique per person and agent: Paperclip may hand back an existing ticket when a new one looks the same.</remarks>
    public static string ChatLabelValue(Guid userId, string paperclipAgentId) => $"{userId:N}.{paperclipAgentId}";

    public static string ChatLabelQuery(Guid userId, string paperclipAgentId) => $"{ChatLabel}={ChatLabelValue(userId, paperclipAgentId)}";

    public static string ChatTitle(string askerName, string agentName) => $"Chat: {askerName} and {agentName} (Unifyri Office)";

    /// <summary>Problems with a hire request, by field; null when it's fine.</summary>
    public static Dictionary<string, string[]>? ValidateHire(string? name, string? title, string? job, int monthlyBudget)
    {
        var errors = new Dictionary<string, string[]>();
        var n = name?.Trim() ?? "";
        if (n.Length is 0 or > 60) errors["name"] = ["Give the agent a name (up to 60 characters)."];
        if ((title?.Trim().Length ?? 0) > 120) errors["title"] = ["Keep the job title under 120 characters."];
        var j = job?.Trim() ?? "";
        if (j.Length < 10) errors["job"] = ["Explain what the agent has to do, in a sentence or more."];
        else if (j.Length > MaxJobLength) errors["job"] = ["That job description is too long."];
        if (monthlyBudget is < 0 or > MaxMonthlyBudget) errors["budget"] = [$"Set a monthly budget from 0 to {MaxMonthlyBudget} dollars."];
        return errors.Count > 0 ? errors : null;
    }

    /// <summary>Engines offered when hiring: those that run with Paperclip's defaults. Others (custom command, HTTP, gateways) need setup in Paperclip.</summary>
    public static string? EngineLabel(string type) => type switch
    {
        "claude_local" => "Claude Code",
        "codex_local" => "Codex",
        "gemini_local" => "Gemini CLI",
        "cursor" => "Cursor",
        "opencode_local" => "OpenCode",
        "grok_local" => "Grok Build",
        "kimi_local" => "Kimi Code",
        "pi_local" => "Pi",
        "hermes_local" => "Hermes",
        _ => null,
    };

    /// <summary>"Same setup as …": the hire copies a teammate's engine and its settings.</summary>
    public static string CopyEngine(string paperclipAgentId) => CopyPrefix + paperclipAgentId;

    public static string? CopiedAgentId(string engine) => engine.StartsWith(CopyPrefix, StringComparison.Ordinal) ? engine[CopyPrefix.Length..] : null;

    /// <summary>The first line of the job, kept short: what colleagues see as the agent's capabilities.</summary>
    public static string JobSummary(string job, int max = MaxSummary)
    {
        var first = job.Trim().Split('\n', 2)[0].Trim();
        return first.Length <= max ? first : first[..(max - 1)] + "…";
    }

    private const string InstructionsIntro = "You work in a company run in Paperclip. People also reach you from Unifyri Office, " +
        "where you have an office; chat messages from there arrive as comments on a ticket, so answer them in a comment.";

    /// <summary>The agent's instructions file (AGENTS.md): who it is, then the job in the admin's own words.</summary>
    public static string InstructionsFor(string name, string? title, string job) =>
        $"# {name}{(string.IsNullOrWhiteSpace(title) ? "" : $", {title.Trim()}")}\n\n{InstructionsIntro}\n\n## Your job\n\n{job.Trim()}\n";

    /// <summary>The job part of an instructions file written by <see cref="InstructionsFor"/>; the whole file otherwise.</summary>
    public static string JobFromInstructions(string text)
    {
        const string marker = "## Your job\n\n";
        var i = text.IndexOf(marker, StringComparison.Ordinal);
        return (i < 0 ? text : text[(i + marker.Length)..]).Trim();
    }

    private const string Redacted = "***REDACTED***";

    /// <summary>
    /// A teammate's engine settings, ready to copy: Paperclip shows secret values as a placeholder and won't save it
    /// for a new agent, so those settings are left out (the new agent uses the server's own credentials).
    /// </summary>
    public static string? CopyableConfig(string? configJson)
    {
        if (string.IsNullOrWhiteSpace(configJson)) return null;
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(configJson);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
        if (root is not JsonObject obj) return null;
        Strip(obj);
        return obj.ToJsonString();
    }

    private static bool IsRedacted(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue<string>(out var s) && s == Redacted
        || node is JsonObject o && o.Count <= 2 && o["value"] is JsonValue inner && inner.TryGetValue<string>(out var t) && t == Redacted;

    private static void Strip(JsonObject obj)
    {
        foreach (var key in obj.Select(p => p.Key).ToList())
        {
            if (IsRedacted(obj[key])) obj.Remove(key);
            else if (obj[key] is JsonObject child) Strip(child);
        }
    }

    /// <summary>
    /// Paperclip treats a new ticket with the same title as an open one as the same request and hands that one back,
    /// whoever it's assigned to. When it belongs to another agent, the office asks again with the agent's name added.
    /// </summary>
    public static string TitleFor(string title, string agentName) => $"{title} ({agentName})";

    /// <summary>The roles Paperclip knows (the label in its org chart). What an agent does comes from its instructions.</summary>
    public static readonly IReadOnlyList<string> Roles =
        ["ceo", "cto", "cmo", "cfo", "security", "engineer", "designer", "pm", "qa", "devops", "researcher", "general"];

    public static bool IsRole(string? role) => role is not null && Roles.Contains(role);
}
