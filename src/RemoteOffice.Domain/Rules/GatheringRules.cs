using RemoteOffice.Domain.Entities;

namespace RemoteOffice.Domain.Rules;

public enum GatheringKind
{
    /// <summary>Everyone online is invited to the lounge.</summary>
    Coffee = 0,
    /// <summary>Chosen people are invited to a meeting room.</summary>
    Meeting = 1,
}

/// <summary>Rules for "Coffee time" and "Start meeting".</summary>
public static class GatheringRules
{
    /// <summary>Invited people who are free join automatically after this countdown unless they choose "Not now".</summary>
    public const int AutoJoinSeconds = 10;
    /// <summary>An invitation can be accepted for this long.</summary>
    public static readonly TimeSpan InviteLifetime = TimeSpan.FromMinutes(15);
    /// <summary>The same person can't call coffee time again straight away.</summary>
    public static readonly TimeSpan CoffeeCooldown = TimeSpan.FromMinutes(5);
    public const int MaxTopicLength = 140;

    /// <summary>
    /// Free people (door open or away) get a countdown and join on their own; people in Focus or already in a call
    /// are never moved: they see the invitation and join when ready. Offline people aren't invited.
    /// </summary>
    public static int? AutoJoinFor(PresenceStatus status) => status switch
    {
        PresenceStatus.Available or PresenceStatus.Away => AutoJoinSeconds,
        _ => null,
    };

    public static bool CanBeInvited(PresenceStatus status) => status != PresenceStatus.Offline;

    /// <summary>Whether everyone fits: people already inside (who aren't invited) + organizer + invitees.</summary>
    public static bool Fits(int capacity, IReadOnlyCollection<Guid> alreadyInside, Guid organizerId, IReadOnlyCollection<Guid> invitees)
    {
        var total = new HashSet<Guid>(alreadyInside) { organizerId };
        total.UnionWith(invitees);
        return total.Count <= capacity;
    }
}
