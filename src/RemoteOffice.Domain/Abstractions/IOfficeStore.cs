using RemoteOffice.Domain.Entities;

namespace RemoteOffice.Domain.Abstractions;

/// <summary>
/// Persistence used by the real-time layer. Implemented with EF Core in RemoteOffice.Infrastructure,
/// so the hub and its rules don't depend on a database library.
/// </summary>
public interface IOfficeStore
{
    Task<User?> GetUserAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<User>> GetUsersAsync(Guid tenantId, CancellationToken ct = default);
    /// <summary>Active ReachFits AI colleagues in every company (Paperclip agents are kept up by their own sync).</summary>
    Task<IReadOnlyList<User>> GetAgentsAsync(CancellationToken ct = default);
    Task<Room?> GetRoomAsync(Guid roomId, CancellationToken ct = default);
    Task<IReadOnlyList<Room>> GetRoomsAsync(Guid tenantId, CancellationToken ct = default);
    Task<Room?> GetPrivateRoomOfAsync(Guid userId, CancellationToken ct = default);
    Task<Guid?> GetOfficeIdAsync(Guid tenantId, CancellationToken ct = default);

    Task AddKnockAsync(Knock knock, CancellationToken ct = default);
    Task<Knock?> GetKnockAsync(Guid knockId, CancellationToken ct = default);
    Task UpdateKnockAsync(Knock knock, CancellationToken ct = default);
    Task<IReadOnlyList<Knock>> GetOpenKnocksAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Knock>> GetQueuedKnocksForAsync(Guid toUserId, CancellationToken ct = default);

    Task AddCallAsync(CallSession call, CancellationToken ct = default);
    Task<CallSession?> GetCallAsync(Guid callId, CancellationToken ct = default);
    Task<CallSession?> GetActiveCallByLiveKitRoomAsync(string liveKitRoomName, CancellationToken ct = default);
    Task<CallSession?> GetActiveCallForUserAsync(Guid userId, CancellationToken ct = default);
    Task AddParticipantAsync(Guid callId, Guid userId, DateTimeOffset at, CancellationToken ct = default);
    /// <summary>Marks the participant as left. Returns the call when it has nobody left in it (and ends it).</summary>
    Task<CallSession?> LeaveCallAsync(Guid callId, Guid userId, DateTimeOffset at, CancellationToken ct = default);

    Task AddMessageAsync(ChatMessage message, CancellationToken ct = default);

    Task AddPresenceLogAsync(Guid userId, PresenceStatus status, DateTimeOffset at, CancellationToken ct = default);
    Task<IReadOnlyList<WebhookSubscription>> GetWebhooksAsync(Guid tenantId, CancellationToken ct = default);
}
