using Microsoft.AspNetCore.SignalR;
using RemoteOffice.Connectors.Abstractions;
using RemoteOffice.Connectors.Webhooks;
using RemoteOffice.Domain.Abstractions;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Realtime.Hubs;
using RemoteOffice.Realtime.Media;
using RemoteOffice.Realtime.Presence;

namespace RemoteOffice.Realtime.Services;

/// <summary>Starts and joins LiveKit calls and keeps call records, presence and room occupancy in step.</summary>
public sealed class CallService(
    IOfficeStore store,
    IPresenceTracker presence,
    IRoomOccupancy occupancy,
    LiveKitTokenService tokens,
    IHubContext<OfficeHub, IOfficeClient> hub,
    IWorkConnector connector,
    IWebhookPublisher webhooks,
    TimeProvider clock)
{
    /// <summary>After an accepted knock: a call between the host (room owner) and the guest.</summary>
    public async Task<CallJoinDto> StartPrivateCallAsync(User host, User guest, CancellationToken ct = default)
    {
        var room = await store.GetPrivateRoomOfAsync(host.Id, ct);
        var call = new CallSession
        {
            TenantId = host.TenantId,
            RoomId = room?.Id,
            LiveKitRoomName = $"call-{Guid.NewGuid():N}",
            StartedAt = clock.GetUtcNow(),
        };
        await store.AddCallAsync(call, ct);

        var title = room?.Name ?? $"{host.DisplayName}'s office";

        // The guest steps inside the host's office; everyone sees them in that room until the call ends.
        if (room is not null)
            foreach (var changed in occupancy.Enter(room.Id, guest.Id))
                await hub.Clients.Group(Groups.Tenant(host.TenantId)).RoomOccupancyChanged(new OccupancyDto(changed, occupancy.Occupants(changed)));

        foreach (var user in new[] { host, guest })
        {
            await store.AddParticipantAsync(call.Id, user.Id, call.StartedAt, ct);
            await PublishPresence(presence.SetInCall(user.Id, true));
            var join = new CallJoinDto(call.Id, call.LiveKitRoomName, tokens.ServerUrl,
                tokens.CreateJoinToken(call.LiveKitRoomName, user.Id, user.DisplayName), title, room?.Id);
            await hub.Clients.Group(Groups.User(user.Id)).CallReady(join);
        }
        return new CallJoinDto(call.Id, call.LiveKitRoomName, tokens.ServerUrl, "", title, room?.Id);
    }

    /// <summary>Walk into a meeting room or the lounge and join its call.</summary>
    /// <param name="invited">True when joining a meeting or coffee time you were invited to: a closed door doesn't stop you.</param>
    public async Task<CallJoinDto> EnterRoomAsync(Guid userId, Guid roomId, CancellationToken ct = default, bool invited = false)
    {
        var user = await store.GetUserAsync(userId, ct) ?? throw new DomainException("Unknown user.");
        var room = await store.GetRoomAsync(roomId, ct);
        if (room is null || room.TenantId != user.TenantId) throw new DomainException("Room not found.");
        if (room.Type == RoomType.Private)
            throw new DomainException("This is someone's office. Knock on the door first.");

        var inside = occupancy.Occupants(room.Id);
        if (room.DoorClosed && !invited && inside.Count > 0 && !inside.Contains(userId))
            throw new DomainException("The door is closed. Knock or send a message to the people inside.");
        if (inside.Count >= room.Capacity && !inside.Contains(userId))
            throw new DomainException("This room is full.");

        // Leave any call the user is still in before joining this one.
        await LeaveCurrentAsync(userId, ct);

        var now = clock.GetUtcNow();
        var call = await store.GetActiveCallByLiveKitRoomAsync(room.LiveKitRoomName, ct);
        if (call is null)
        {
            call = new CallSession { TenantId = room.TenantId, RoomId = room.Id, LiveKitRoomName = room.LiveKitRoomName, StartedAt = now };
            await store.AddCallAsync(call, ct);
        }
        await store.AddParticipantAsync(call.Id, userId, now, ct);

        foreach (var changed in occupancy.Enter(room.Id, userId))
            await hub.Clients.Group(Groups.Tenant(room.TenantId)).RoomOccupancyChanged(new OccupancyDto(changed, occupancy.Occupants(changed)));
        await PublishPresence(presence.SetInCall(userId, true));

        return new CallJoinDto(call.Id, room.LiveKitRoomName, tokens.ServerUrl,
            tokens.CreateJoinToken(room.LiveKitRoomName, userId, user.DisplayName), room.Name, room.Id);
    }

    public IReadOnlyList<Guid> OccupantsOf(Guid roomId) => occupancy.Occupants(roomId);

    public async Task LeaveCallAsync(Guid userId, Guid callId, CancellationToken ct = default)
    {
        var call = await store.GetCallAsync(callId, ct);
        if (call is null) return;
        await FinishLeaveAsync(userId, call, ct);
    }

    /// <summary>Used when a user disconnects or joins another call.</summary>
    public async Task LeaveCurrentAsync(Guid userId, CancellationToken ct = default)
    {
        var call = await store.GetActiveCallForUserAsync(userId, ct);
        if (call is not null)
        {
            await FinishLeaveAsync(userId, call, ct);
            return;
        }
        if (occupancy.Leave(userId) is { } leftRoom)
        {
            var room = await store.GetRoomAsync(leftRoom, ct);
            if (room is not null)
                await hub.Clients.Group(Groups.Tenant(room.TenantId)).RoomOccupancyChanged(new OccupancyDto(leftRoom, occupancy.Occupants(leftRoom)));
        }
    }

    private async Task FinishLeaveAsync(Guid userId, CallSession call, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var ended = await store.LeaveCallAsync(call.Id, userId, now, ct);

        if (occupancy.RoomOf(userId) is { } leftRoom && leftRoom == call.RoomId)
        {
            occupancy.Leave(userId);
            await hub.Clients.Group(Groups.Tenant(call.TenantId)).RoomOccupancyChanged(new OccupancyDto(leftRoom, occupancy.Occupants(leftRoom)));
        }
        await PublishPresence(presence.SetInCall(userId, false));

        if (ended is not null) await OnCallEndedAsync(ended, ct);
    }

    private async Task OnCallEndedAsync(CallSession call, CancellationToken ct)
    {
        var participants = call.Participants.Select(p => p.UserId).Distinct().ToList();
        var endedAt = call.EndedAt ?? clock.GetUtcNow();
        webhooks.Publish("call.ended", call.TenantId, new
        {
            callId = call.Id,
            roomId = call.RoomId,
            startedAt = call.StartedAt,
            endedAt,
            durationSeconds = (int)(endedAt - call.StartedAt).TotalSeconds,
            participants,
            projectId = call.ExternalProjectId,
        });

        var externalIds = new List<string>();
        foreach (var id in participants)
            if ((await store.GetUserAsync(id, ct))?.ExternalId is { Length: > 0 } ext) externalIds.Add(ext);
        await connector.LinkCallAsync(new CallSummary(call.Id, call.ExternalProjectId, call.StartedAt, endedAt, externalIds), ct);
    }

    private async Task PublishPresence(PresenceChange? change)
    {
        if (change is null) return;
        await hub.Clients.Group(Groups.Tenant(change.TenantId)).PresenceChanged(new PresenceDto(change.UserId, change.Status, change.Until));
        await store.AddPresenceLogAsync(change.UserId, change.Status, clock.GetUtcNow());
    }
}
