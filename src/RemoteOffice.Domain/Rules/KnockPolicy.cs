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

    /// <summary>
    /// Whether the person sees a quiet "waiting at your door" card for a held knock. Only when their work hours are
    /// over: a closed door (Focus) or a meeting means "don't disturb", so those knocks stay silent.
    /// </summary>
    public static bool ShowsWaiting(PresenceStatus targetStatus, bool inWorkHours) =>
        !inWorkHours && targetStatus is PresenceStatus.Available or PresenceStatus.Away;

    /// <summary>What the knocker is told when their knock is held, with the real reason.</summary>
    public static string QueueNote(PresenceStatus targetStatus, bool inWorkHours, string name, WorkHours hours) => targetStatus switch
    {
        PresenceStatus.Focus => $"{name} has the door shut to focus. Your knock will ring when they open it.",
        PresenceStatus.InMeeting => $"{name} is in a meeting. Your knock will ring when they're out.",
        _ when !inWorkHours => $"{name}'s work hours are over ({hours.Start.ToString("HH:mm")}–{hours.End.ToString("HH:mm")} their time). " +
                               "They can see you're waiting and may let you in; otherwise your knock rings when they start.",
        _ => $"{name} is busy. Your knock will ring when they're free.",
    };

    /// <summary>A queued knock can ring once the target is free again.</summary>
    public static bool CanReleaseQueued(PresenceStatus targetStatus, bool targetInWorkHours) =>
        targetStatus is PresenceStatus.Available or PresenceStatus.Away && targetInWorkHours;
}
