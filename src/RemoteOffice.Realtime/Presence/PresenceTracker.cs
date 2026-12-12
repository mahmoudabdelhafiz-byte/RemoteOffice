using RemoteOffice.Domain.Entities;

namespace RemoteOffice.Realtime.Presence;

public record PresenceChange(Guid UserId, Guid TenantId, PresenceStatus Status, DateTimeOffset? Until);

public record PresenceSnapshot(Guid UserId, PresenceStatus Status, DateTimeOffset? Until);

/// <summary>
/// Live presence for connected members. In-memory for a single Realtime instance; swap for a
/// Redis-backed implementation when running more than one instance.
/// </summary>
public interface IPresenceTracker
{
    PresenceChange? Connect(Guid tenantId, Guid userId, string connectionId, DateTimeOffset now);
    PresenceChange? Disconnect(Guid userId, string connectionId, DateTimeOffset now);
    /// <summary>Manual status from the user: Available, Focus or Away. Focus can have an end time.</summary>
    PresenceChange? SetStatus(Guid userId, PresenceStatus status, DateTimeOffset? until, DateTimeOffset now);
    PresenceChange? SetInCall(Guid userId, bool inCall);
    /// <summary>Mouse/keyboard activity from the client; brings an auto-away member back.</summary>
    PresenceChange? Activity(Guid userId, DateTimeOffset now);
    /// <summary>Applies time rules: idle members go Away, Focus ends when its time is up.</summary>
    IReadOnlyList<PresenceChange> Sweep(DateTimeOffset now, TimeSpan idleAfter);
    PresenceStatus GetStatus(Guid userId);
    IReadOnlyList<PresenceSnapshot> Snapshot(Guid tenantId);
}

public sealed class InMemoryPresenceTracker : IPresenceTracker
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, Entry> _entries = new();

    private sealed class Entry(Guid tenantId, Guid userId)
    {
        public Guid TenantId { get; } = tenantId;
        public Guid UserId { get; } = userId;
        public HashSet<string> Connections { get; } = new();
        public PresenceStatus BaseStatus { get; set; } = PresenceStatus.Available;
        public bool AutoAway { get; set; }
        public DateTimeOffset? Until { get; set; }
        public bool InCall { get; set; }
        public DateTimeOffset LastActivity { get; set; }

        public PresenceStatus Effective =>
            Connections.Count == 0 ? PresenceStatus.Offline
            : InCall ? PresenceStatus.InMeeting
            : BaseStatus;

        public PresenceChange ToChange() => new(UserId, TenantId, Effective, Effective == PresenceStatus.Focus ? Until : null);
    }

    public PresenceChange? Connect(Guid tenantId, Guid userId, string connectionId, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(userId, out var e))
            {
                e = new Entry(tenantId, userId);
                _entries[userId] = e;
            }
            return Mutate(e, () =>
            {
                if (e.Connections.Count == 0 && e.AutoAway)
                {
                    e.BaseStatus = PresenceStatus.Available;
                    e.AutoAway = false;
                }
                e.Connections.Add(connectionId);
                e.LastActivity = now;
            });
        }
    }

    public PresenceChange? Disconnect(Guid userId, string connectionId, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(userId, out var e)) return null;
            return Mutate(e, () =>
            {
                e.Connections.Remove(connectionId);
                if (e.Connections.Count == 0) e.InCall = false;
            });
        }
    }

    public PresenceChange? SetStatus(Guid userId, PresenceStatus status, DateTimeOffset? until, DateTimeOffset now)
    {
        if (status is not (PresenceStatus.Available or PresenceStatus.Focus or PresenceStatus.Away))
            throw new DomainException("You can set Available, Focus or Away.");
        if (until is { } u && u <= now)
            throw new DomainException("The end time must be in the future.");

        lock (_gate)
        {
            if (!_entries.TryGetValue(userId, out var e)) return null;
            return Mutate(e, () =>
            {
                e.BaseStatus = status;
                e.AutoAway = false;
                e.Until = status == PresenceStatus.Focus ? until : null;
                e.LastActivity = now;
            });
        }
    }

    public PresenceChange? SetInCall(Guid userId, bool inCall)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(userId, out var e)) return null;
            return Mutate(e, () => e.InCall = inCall);
        }
    }

    public PresenceChange? Activity(Guid userId, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(userId, out var e)) return null;
            return Mutate(e, () =>
            {
                e.LastActivity = now;
                if (e.AutoAway)
                {
                    e.AutoAway = false;
                    e.BaseStatus = PresenceStatus.Available;
                }
            });
        }
    }

    public IReadOnlyList<PresenceChange> Sweep(DateTimeOffset now, TimeSpan idleAfter)
    {
        var changes = new List<PresenceChange>();
        lock (_gate)
        {
            foreach (var e in _entries.Values)
            {
                var change = Mutate(e, () =>
                {
                    if (e.BaseStatus == PresenceStatus.Focus && e.Until is { } until && now >= until)
                    {
                        e.BaseStatus = PresenceStatus.Available;
                        e.Until = null;
                    }
                    if (e.BaseStatus == PresenceStatus.Available && !e.InCall && e.Connections.Count > 0
                        && now - e.LastActivity >= idleAfter)
                    {
                        e.BaseStatus = PresenceStatus.Away;
                        e.AutoAway = true;
                    }
                });
                if (change is not null) changes.Add(change);
            }
        }
        return changes;
    }

    public PresenceStatus GetStatus(Guid userId)
    {
        lock (_gate)
        {
            return _entries.TryGetValue(userId, out var e) ? e.Effective : PresenceStatus.Offline;
        }
    }

    public IReadOnlyList<PresenceSnapshot> Snapshot(Guid tenantId)
    {
        lock (_gate)
        {
            return _entries.Values
                .Where(e => e.TenantId == tenantId)
                .Select(e => new PresenceSnapshot(e.UserId, e.Effective, e.Effective == PresenceStatus.Focus ? e.Until : null))
                .ToList();
        }
    }

    /// <summary>Runs a change and reports it only if the visible status or focus end time changed.</summary>
    private static PresenceChange? Mutate(Entry e, Action change)
    {
        var beforeStatus = e.Effective;
        var beforeUntil = e.Until;
        change();
        return e.Effective != beforeStatus || (e.Effective == PresenceStatus.Focus && e.Until != beforeUntil)
            ? e.ToChange()
            : null;
    }
}
