using RemoteOffice.Domain.Entities;

namespace RemoteOffice.Domain.Rules;

/// <summary>
/// AI colleagues (for example a ReachFits marketing employee): how their status shows on the door,
/// and where they may be reached.
/// </summary>
public static class AgentRules
{
    public const int MaxMessageLength = 2000;

    /// <summary>At work (working, idle, waiting for you) = door open; off work or unknown = door half-open (Away).</summary>
    public static PresenceStatus PresenceFor(string? state) => state switch
    {
        "working" or "idle" or "waiting_for_you" => PresenceStatus.Available,
        _ => PresenceStatus.Away,
    };

    /// <summary>HTTPS, or plain HTTP only on this machine (local testing).</summary>
    public static bool IsValidBaseUrl(string? url)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme == Uri.UriSchemeHttps) return true;
        return uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback;
    }
}

public static class FloorPlanRules
{
    /// <summary>The first empty grid cell, row by row, for a new one-cell office.</summary>
    public static (int X, int Y) FirstFreeCell(IEnumerable<(int X, int Y, int W, int H)> rooms, int columns)
    {
        var taken = new HashSet<(int, int)>();
        foreach (var r in rooms)
            for (var x = r.X; x < r.X + r.W; x++)
                for (var y = r.Y; y < r.Y + r.H; y++)
                    taken.Add((x, y));
        for (var y = 0; ; y++)
            for (var x = 0; x < Math.Max(1, columns); x++)
                if (!taken.Contains((x, y))) return (x, y);
    }
}
