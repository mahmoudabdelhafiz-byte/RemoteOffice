namespace RemoteOffice.Domain.Rules;

/// <summary>A button on a system notification.</summary>
public record PushAction(string Action, string Title);

/// <summary>A system notification: what it says, where clicking goes, and how long it's worth delivering.</summary>
public record PushMessage(string Title, string Body, string Tag, string Url, IReadOnlyList<PushAction> Actions,
    bool RequireInteraction, int TtlSeconds);

/// <summary>What people see when someone knocks or invites them while the office isn't in front of them.</summary>
public static class PushMessages
{
    private const int MaxBody = 140;

    public static PushMessage Knock(Guid knockId, string fromName, string? reason) => new(
        $"{fromName} is knocking",
        Short(string.IsNullOrWhiteSpace(reason) ? "Knock knock. Let them in?" : reason.Trim()),
        $"knock-{knockId:N}",
        $"/?knock={knockId}",
        [new("accept", "Come in"), new("decline", "Not now")],
        RequireInteraction: true,
        // A knock rings for about a minute; after that the notification is old news.
        TtlSeconds: 120);

    public static PushMessage Invite(Guid gatheringId, GatheringKind kind, string organizerName, string roomName, string? topic) => new(
        kind == GatheringKind.Coffee ? $"Coffee time with {organizerName}" : $"{organizerName} invites you to a meeting",
        Short(kind == GatheringKind.Coffee
            ? $"In the {roomName}"
            : string.IsNullOrWhiteSpace(topic) ? $"In the {roomName}" : $"{topic.Trim()} · {roomName}"),
        $"gathering-{gatheringId:N}",
        $"/?gathering={gatheringId}",
        [new("join", "Join"), new("decline", "Not now")],
        RequireInteraction: true,
        TtlSeconds: 300);

    private static string Short(string s) => s.Length <= MaxBody ? s : s[..(MaxBody - 1)] + "…";
}
