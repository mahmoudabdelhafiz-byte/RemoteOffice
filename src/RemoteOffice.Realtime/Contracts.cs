using RemoteOffice.Connectors.Abstractions;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Domain.Rules;

namespace RemoteOffice.Realtime;

public record PresenceDto(Guid UserId, PresenceStatus Status, DateTimeOffset? Until);

public record KnockDto(
    Guid Id,
    Guid FromUserId,
    string FromName,
    Guid ToUserId,
    string ToName,
    string? Reason,
    KnockStatus Status,
    bool Queued,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RingsUntil,
    DateTimeOffset? SnoozedUntil,
    IReadOnlyList<WorkTask>? Context,
    string? Note);

public record CallJoinDto(Guid CallId, string LiveKitRoom, string ServerUrl, string Token, string Title, Guid? RoomId);

public record MessageDto(Guid Id, ChannelType ChannelType, string ChannelId, Guid SenderId, string Body, DateTimeOffset CreatedAt);

public record OccupancyDto(Guid RoomId, IReadOnlyList<Guid> UserIds);

public record DoorBadgeDto(Guid UserId, string Text, string? Url);

/// <summary>An invitation to coffee time or a meeting. AutoJoinSeconds is null when the person shouldn't be moved automatically.</summary>
public record GatheringInviteDto(Guid Id, GatheringKind Kind, Guid OrganizerId, string OrganizerName, Guid RoomId, string RoomName,
    string? Topic, int? AutoJoinSeconds, DateTimeOffset ExpiresAt);

/// <summary>What the organizer gets back: their own call and who was invited, busy or offline.</summary>
public record GatheringStartedDto(Guid Id, GatheringKind Kind, CallJoinDto Join, IReadOnlyList<Guid> Invited, IReadOnlyList<Guid> Busy,
    IReadOnlyList<Guid> Offline);

public record BrandingDto(string CompanyName, string OfficeName, Guid? LogoAssetId, string? LogoUrl, string PrimaryColor, string WallColor,
    string BackgroundColor);

/// <summary>What everyone on the floor sees of a knock: who is at whose door. The reason stays private.</summary>
public record DoorKnockDto(Guid KnockId, Guid FromUserId, Guid ToUserId, KnockStatus Status, bool Queued)
{
    public static DoorKnockDto From(Knock k) => new(k.Id, k.FromUserId, k.ToUserId, k.Status, k.Queued);
}

/// <summary>Events the server sends to browsers. Method names are the SignalR event names.</summary>
public interface IOfficeClient
{
    Task PresenceChanged(PresenceDto presence);
    Task KnockReceived(KnockDto knock);
    Task KnockAnswered(KnockDto knock);
    Task KnockClosed(KnockDto knock);
    Task CallReady(CallJoinDto call);
    Task RoomOccupancyChanged(OccupancyDto occupancy);
    Task MessageCreated(MessageDto message);
    Task RoomDecorChanged(Guid roomId, int version);
    Task DoorBadge(DoorBadgeDto badge);
    /// <summary>Sent to the whole office when a knock starts, waits, or ends, so everyone sees the walk to the door.</summary>
    Task DoorKnock(DoorKnockDto knock);
    /// <summary>The company changed its name, logo or colours.</summary>
    Task BrandingChanged(BrandingDto branding);
    /// <summary>You're invited to coffee time or a meeting.</summary>
    Task GatheringInvite(GatheringInviteDto invite);
    /// <summary>To the organizer: someone chose "Not now".</summary>
    Task GatheringDeclined(Guid gatheringId, Guid userId, string name);
}

public static class Groups
{
    public static string Tenant(Guid tenantId) => $"tenant:{tenantId:N}";
    public static string User(Guid userId) => $"user:{userId:N}";
    public static string RoomChat(Guid roomId) => $"roomchat:{roomId:N}";
}
