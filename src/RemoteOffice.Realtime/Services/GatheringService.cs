using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using RemoteOffice.Domain.Abstractions;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Domain.Rules;
using RemoteOffice.Realtime.Hubs;
using RemoteOffice.Realtime.Presence;

namespace RemoteOffice.Realtime.Services;

/// <summary>An open invitation: who called it, where, and who may join.</summary>
public sealed record Gathering(Guid Id, Guid TenantId, GatheringKind Kind, Guid RoomId, Guid OrganizerId, IReadOnlySet<Guid> Invitees,
    string? Topic, DateTimeOffset ExpiresAt);

/// <summary>Open gatherings, kept in memory: they only matter for a few minutes.</summary>
public sealed class GatheringRegistry
{
    private readonly ConcurrentDictionary<Guid, Gathering> _open = new();
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _lastCoffee = new();

    public void Add(Gathering g) => _open[g.Id] = g;

    public Gathering? Get(Guid id, DateTimeOffset now)
    {
        if (!_open.TryGetValue(id, out var g)) return null;
        if (g.ExpiresAt > now) return g;
        _open.TryRemove(id, out _);
        return null;
    }

    /// <summary>Records a coffee time; returns false if this person called one too recently.</summary>
    public bool TryStartCoffee(Guid organizerId, DateTimeOffset now)
    {
        var allowed = true;
        _lastCoffee.AddOrUpdate(organizerId, now, (_, last) =>
        {
            if (now - last < GatheringRules.CoffeeCooldown)
            {
                allowed = false;
                return last;
            }
            return now;
        });
        return allowed;
    }
}

/// <summary>"Coffee time" (everyone online to the lounge) and "Start meeting" (chosen people to a meeting room).</summary>
public sealed class GatheringService(
    IOfficeStore store,
    IPresenceTracker presence,
    CallService calls,
    ChatService chat,
    GatheringRegistry registry,
    IHubContext<OfficeHub, IOfficeClient> hub,
    PushQueue push,
    TimeProvider clock)
{
    public async Task<GatheringStartedDto> StartCoffeeAsync(Guid organizerId, CancellationToken ct = default)
    {
        var organizer = await store.GetUserAsync(organizerId, ct) ?? throw new DomainException("Unknown user.");
        var lounge = (await store.GetRoomsAsync(organizer.TenantId, ct)).FirstOrDefault(r => r.Type == RoomType.Lounge)
                     ?? throw new DomainException("This office has no lounge yet.");
        if (!registry.TryStartCoffee(organizerId, clock.GetUtcNow()))
            throw new DomainException("You called coffee time a few minutes ago. Give it a little while.");

        var everyone = (await store.GetUsersAsync(organizer.TenantId, ct)).Where(u => u.Id != organizerId && !u.IsAgent).ToList();
        return await StartAsync(organizer, lounge, GatheringKind.Coffee, everyone, topic: null, ct);
    }

    public async Task<GatheringStartedDto> StartMeetingAsync(Guid organizerId, Guid roomId, IReadOnlyList<Guid> userIds, string? topic,
        CancellationToken ct = default)
    {
        var organizer = await store.GetUserAsync(organizerId, ct) ?? throw new DomainException("Unknown user.");
        var room = await store.GetRoomAsync(roomId, ct);
        if (room is null || room.TenantId != organizer.TenantId || room.Type != RoomType.Meeting)
            throw new DomainException("Pick one of the meeting rooms.");

        var ids = userIds.Where(id => id != organizerId).Distinct().ToList();
        if (ids.Count == 0) throw new DomainException("Pick at least one person to invite.");

        var members = (await store.GetUsersAsync(organizer.TenantId, ct)).Where(u => !u.IsAgent).ToDictionary(u => u.Id);
        if (ids.Any(id => !members.ContainsKey(id))) throw new DomainException("Some of those people aren't in your office.");

        if (!GatheringRules.Fits(room.Capacity, calls.OccupantsOf(room.Id), organizerId, ids))
            throw new DomainException($"{room.Name} fits {room.Capacity} people. Pick a bigger room or fewer people.");

        topic = string.IsNullOrWhiteSpace(topic) ? null : topic.Trim();
        if (topic is { Length: > GatheringRules.MaxTopicLength }) topic = topic[..GatheringRules.MaxTopicLength];

        return await StartAsync(organizer, room, GatheringKind.Meeting, ids.Select(id => members[id]).ToList(), topic, ct);
    }

    private async Task<GatheringStartedDto> StartAsync(User organizer, Room room, GatheringKind kind, List<User> people, string? topic,
        CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var invited = new List<Guid>();
        var busy = new List<Guid>();
        var offline = new List<Guid>();
        foreach (var person in people)
        {
            var status = presence.GetStatus(person.Id);
            if (!GatheringRules.CanBeInvited(status)) offline.Add(person.Id);
            else if (GatheringRules.AutoJoinFor(status) is null) busy.Add(person.Id);
            else invited.Add(person.Id);
        }

        var gathering = new Gathering(Guid.NewGuid(), organizer.TenantId, kind, room.Id, organizer.Id,
            // People with the office closed can join a meeting from its notification.
            invited.Concat(busy).Concat(kind == GatheringKind.Meeting ? offline : []).ToHashSet(), topic, now + GatheringRules.InviteLifetime);
        registry.Add(gathering);

        // The organizer walks in first, so everyone sees where to go.
        var join = await calls.EnterRoomAsync(organizer.Id, room.Id, ct, invited: true);

        foreach (var id in invited.Concat(busy))
        {
            var invite = new GatheringInviteDto(gathering.Id, kind, organizer.Id, organizer.DisplayName, room.Id, room.Name, topic,
                GatheringRules.AutoJoinFor(presence.GetStatus(id)), gathering.ExpiresAt);
            await hub.Clients.Group(Groups.User(id)).GatheringInvite(invite);
            push.Notify(id, PushMessages.Invite(gathering.Id, kind, organizer.DisplayName, room.Name, topic));
        }

        // Meeting invites for people who are offline arrive as a direct message instead.
        if (kind == GatheringKind.Meeting)
            foreach (var id in offline)
            {
                push.Notify(id, PushMessages.Invite(gathering.Id, kind, organizer.DisplayName, room.Name, topic));
                await chat.SendDirectAsync(organizer, id,
                    $"I invited you to a meeting in {room.Name}{(topic is null ? "" : $": {topic}")}. Walk in when you're back.", ct);
            }

        return new GatheringStartedDto(gathering.Id, kind, join, invited, busy, offline);
    }

    public async Task<CallJoinDto> JoinAsync(Guid userId, Guid gatheringId, CancellationToken ct = default)
    {
        var g = registry.Get(gatheringId, clock.GetUtcNow()) ?? throw new DomainException("This invitation has ended.");
        if (!g.Invitees.Contains(userId)) throw new DomainException("This invitation isn't for you.");
        return await calls.EnterRoomAsync(userId, g.RoomId, ct, invited: true);
    }

    public async Task DeclineAsync(Guid userId, Guid gatheringId, CancellationToken ct = default)
    {
        var g = registry.Get(gatheringId, clock.GetUtcNow());
        if (g is null || !g.Invitees.Contains(userId)) return;
        var user = await store.GetUserAsync(userId, ct);
        await hub.Clients.Group(Groups.User(g.OrganizerId)).GatheringDeclined(g.Id, userId, user?.DisplayName ?? "Someone");
    }
}
