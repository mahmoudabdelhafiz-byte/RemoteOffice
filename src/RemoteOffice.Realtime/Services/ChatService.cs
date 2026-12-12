using Microsoft.AspNetCore.SignalR;
using RemoteOffice.Domain.Abstractions;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Realtime.Hubs;

namespace RemoteOffice.Realtime.Services;

public sealed class ChatService(IOfficeStore store, IHubContext<OfficeHub, IOfficeClient> hub, TimeProvider clock)
{
    public const int MaxLength = 4000;

    /// <param name="target">Lounge: ignored. Room: the room id. Direct: the other person's user id.</param>
    public async Task<MessageDto> SendAsync(Guid senderId, ChannelType channel, Guid target, string body, CancellationToken ct = default)
    {
        var sender = await store.GetUserAsync(senderId, ct) ?? throw new DomainException("Unknown user.");
        return channel switch
        {
            ChannelType.Lounge => await SendLoungeAsync(sender, body, ct),
            ChannelType.Room => await SendRoomAsync(sender, target, body, ct),
            ChannelType.Direct => await SendDirectAsync(sender, target, body, ct),
            _ => throw new DomainException("Unknown channel."),
        };
    }

    public async Task<MessageDto> SendDirectAsync(User sender, Guid toUserId, string body, CancellationToken ct = default)
    {
        var to = await store.GetUserAsync(toUserId, ct);
        if (to is null || to.TenantId != sender.TenantId) throw new DomainException("That person isn't in your office.");
        var message = await SaveAsync(sender, ChannelType.Direct, ChatMessage.DirectChannelId(sender.Id, to.Id), body, ct);
        await hub.Clients.Groups(Groups.User(sender.Id), Groups.User(to.Id)).MessageCreated(message);
        return message;
    }

    private async Task<MessageDto> SendLoungeAsync(User sender, string body, CancellationToken ct)
    {
        var officeId = await store.GetOfficeIdAsync(sender.TenantId, ct) ?? throw new DomainException("No office set up.");
        var message = await SaveAsync(sender, ChannelType.Lounge, officeId.ToString(), body, ct);
        await hub.Clients.Group(Groups.Tenant(sender.TenantId)).MessageCreated(message);
        return message;
    }

    private async Task<MessageDto> SendRoomAsync(User sender, Guid roomId, string body, CancellationToken ct)
    {
        var room = await store.GetRoomAsync(roomId, ct);
        if (room is null || room.TenantId != sender.TenantId) throw new DomainException("Room not found.");
        var message = await SaveAsync(sender, ChannelType.Room, room.Id.ToString(), body, ct);
        await hub.Clients.Group(Groups.RoomChat(room.Id)).MessageCreated(message);
        return message;
    }

    private async Task<MessageDto> SaveAsync(User sender, ChannelType channel, string channelId, string body, CancellationToken ct)
    {
        body = body?.Trim() ?? "";
        if (body.Length == 0) throw new DomainException("Message is empty.");
        if (body.Length > MaxLength) throw new DomainException($"Messages can be at most {MaxLength} characters.");

        var message = new ChatMessage
        {
            TenantId = sender.TenantId,
            ChannelType = channel,
            ChannelId = channelId,
            SenderId = sender.Id,
            Body = body,
            CreatedAt = clock.GetUtcNow(),
        };
        await store.AddMessageAsync(message, ct);
        return ToDto(message);
    }

    public static MessageDto ToDto(ChatMessage m) => new(m.Id, m.ChannelType, m.ChannelId, m.SenderId, m.Body, m.CreatedAt);
}
