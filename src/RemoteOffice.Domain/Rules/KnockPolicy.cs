using RemoteOffice.Domain.Entities;

namespace RemoteOffice.Domain.Rules;

public enum KnockDelivery
{
    /// <summary>Ring now.</summary>
    Ring,
    /// <summary>Hold until the person is available (Focus, in a meeting, or outside work hours).</summary>
    Queue,
    /// <summary>The person is offline: tell the knocker and leave a chat message instead.</summary>
    Unreachable,
}

public static class KnockPolicy
{
    public static KnockDelivery Decide(PresenceStatus targetStatus, bool targetInWorkHours) => targetStatus switch
    {
        PresenceStatus.Offline => KnockDelivery.Unreachable,
        PresenceStatus.Focus => KnockDelivery.Queue,
        PresenceStatus.InMeeting => KnockDelivery.Queue,
        _ when !targetInWorkHours => KnockDelivery.Queue,
        // Away still rings: the toast waits on their screen and the knock expires after a minute.
        _ => KnockDelivery.Ring,
    };

    /// <summary>A queued knock can ring once the target is free again.</summary>
    public static bool CanReleaseQueued(PresenceStatus targetStatus, bool targetInWorkHours) =>
        targetStatus is PresenceStatus.Available or PresenceStatus.Away && targetInWorkHours;
}
