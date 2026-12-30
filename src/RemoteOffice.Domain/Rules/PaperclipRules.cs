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
    private const int MaxActivity = 160;
    private const string ChatHeaderEnd = " (Unifyri Office):**\n\n";

    public record RemoteAgent(string Id, string Status);

    public record SyncPlan(IReadOnlyList<string> Add, IReadOnlyList<Guid> Remove, IReadOnlyList<string> Keep);

    public record Comment(string Body, bool FromAgent, DateTimeOffset CreatedAt);

    public record ChatLine(string From, string Text, DateTimeOffset At);

    /// <summary>Paperclip's agent status (and its setup state) as an office state.</summary>
    public static string StateFor(string? status, string? lifecycleState)
    {
        if (status == "terminated") return "gone";
        if (lifecycleState is not null && lifecycleState != "ready") return "setting_up";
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
    public static string ChatLabelValue(Guid userId) => userId.ToString("N");

    public static string ChatLabelQuery(Guid userId) => $"{ChatLabel}={ChatLabelValue(userId)}";

    public static string ChatTitle(string askerName) => $"Chat with {askerName} (Unifyri Office)";
}
