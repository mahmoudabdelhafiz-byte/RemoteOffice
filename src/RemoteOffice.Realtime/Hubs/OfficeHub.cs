using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using RemoteOffice.Domain.Abstractions;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Realtime.Presence;
using RemoteOffice.Realtime.Services;

namespace RemoteOffice.Realtime.Hubs;

/// <summary>
/// The live connection between the office and each browser: presence, knocks, calls and chat.
/// Errors from rules (DomainException) reach the browser as HubException messages.
/// </summary>
[Authorize]
public sealed class OfficeHub(
    IPresenceTracker presence,
    IRoomOccupancy occupancy,
    IOfficeStore store,
    KnockService knocks,
    CallService calls,
    GatheringService gatherings,
    ChatService chat,
    TimeProvider clock) : Hub<IOfficeClient>
{
    private Guid UserId => Context.User.GetUserId();
    private Guid TenantId => Context.User.GetTenantId();

    public override async Task OnConnectedAsync()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, Realtime.Groups.Tenant(TenantId));
        await Groups.AddToGroupAsync(Context.ConnectionId, Realtime.Groups.User(UserId));
        await Publish(presence.Connect(TenantId, UserId, Context.ConnectionId, clock.GetUtcNow()));
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var change = presence.Disconnect(UserId, Context.ConnectionId, clock.GetUtcNow());
        if (change?.Status == PresenceStatus.Offline)
            await calls.LeaveCurrentAsync(UserId);
        await Publish(change);
        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>Everything the client needs right after connecting.</summary>
    public async Task<OfficeState> GetState() => new(
        presence.Snapshot(TenantId).Select(p => new PresenceDto(p.UserId, p.Status, p.Until)).ToList(),
        occupancy.All().Select(kv => new OccupancyDto(kv.Key, kv.Value)).ToList(),
        await knocks.OpenOnFloorAsync(TenantId));

    public Task SetStatus(PresenceStatus status, int? minutes) => Guard(async () =>
    {
        var now = clock.GetUtcNow();
        DateTimeOffset? until = minutes is > 0 ? now.AddMinutes(Math.Min(minutes.Value, 12 * 60)) : null;
        await Publish(presence.SetStatus(UserId, status, until, now));
    });

    public Task Activity() => Guard(() => Publish(presence.Activity(UserId, clock.GetUtcNow())));

    public Task<KnockDto> Knock(Guid toUserId, string? reason) => Guard(() => knocks.KnockAsync(UserId, toUserId, reason));

    public Task<KnockDto> AnswerKnock(Guid knockId, KnockAnswer answer) => Guard(() => knocks.AnswerAsync(UserId, knockId, answer));

    public Task CancelKnock(Guid knockId) => Guard(() => knocks.CancelAsync(UserId, knockId));

    public Task<CallJoinDto> EnterRoom(Guid roomId) => Guard(async () =>
    {
        var join = await calls.EnterRoomAsync(UserId, roomId);
        await Groups.AddToGroupAsync(Context.ConnectionId, Realtime.Groups.RoomChat(roomId));
        return join;
    });

    /// <summary>Invite everyone online to the lounge. The caller walks in straight away.</summary>
    public Task<GatheringStartedDto> StartCoffeeTime() => Guard(async () =>
    {
        var started = await gatherings.StartCoffeeAsync(UserId);
        await Groups.AddToGroupAsync(Context.ConnectionId, Realtime.Groups.RoomChat(started.Join.RoomId!.Value));
        return started;
    });

    /// <summary>Invite chosen people to a meeting room. The caller walks in straight away.</summary>
    public Task<GatheringStartedDto> StartMeeting(Guid roomId, Guid[] userIds, string? topic) => Guard(async () =>
    {
        var started = await gatherings.StartMeetingAsync(UserId, roomId, userIds ?? [], topic);
        await Groups.AddToGroupAsync(Context.ConnectionId, Realtime.Groups.RoomChat(roomId));
        return started;
    });

    public Task<CallJoinDto> JoinGathering(Guid gatheringId) => Guard(async () =>
    {
        var join = await gatherings.JoinAsync(UserId, gatheringId);
        await Groups.AddToGroupAsync(Context.ConnectionId, Realtime.Groups.RoomChat(join.RoomId!.Value));
        return join;
    });

    public Task DeclineGathering(Guid gatheringId) => Guard(() => gatherings.DeclineAsync(UserId, gatheringId));

    public Task LeaveCall(Guid callId) => Guard(async () =>
    {
        var roomId = occupancy.RoomOf(UserId);
        await calls.LeaveCallAsync(UserId, callId);
        if (roomId is not null) await Groups.RemoveFromGroupAsync(Context.ConnectionId, Realtime.Groups.RoomChat(roomId.Value));
    });

    /// <param name="target">Room id for room chat, the other person's id for direct messages, empty for the lounge.</param>
    public Task<MessageDto> SendMessage(ChannelType channel, Guid target, string body) =>
        Guard(() => chat.SendAsync(UserId, channel, target, body));

    private async Task Publish(PresenceChange? change)
    {
        if (change is null) return;
        await Clients.Group(Realtime.Groups.Tenant(change.TenantId)).PresenceChanged(new PresenceDto(change.UserId, change.Status, change.Until));
        await store.AddPresenceLogAsync(change.UserId, change.Status, clock.GetUtcNow());
    }

    private static async Task Guard(Func<Task> action)
    {
        try { await action(); }
        catch (DomainException ex) { throw new HubException(ex.Message); }
    }

    private static async Task<T> Guard<T>(Func<Task<T>> action)
    {
        try { return await action(); }
        catch (DomainException ex) { throw new HubException(ex.Message); }
    }
}

public record OfficeState(IReadOnlyList<PresenceDto> Presence, IReadOnlyList<OccupancyDto> Occupancy, IReadOnlyList<DoorKnockDto> Knocks);
