using Microsoft.EntityFrameworkCore;
using RemoteOffice.Domain.Abstractions;
using RemoteOffice.Domain.Entities;

namespace RemoteOffice.Infrastructure.Persistence;

public sealed class EfOfficeStore(AppDbContext db) : IOfficeStore
{
    public Task<User?> GetUserAsync(Guid userId, CancellationToken ct = default) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);

    public async Task<IReadOnlyList<User>> GetAgentsAsync(CancellationToken ct = default) =>
        await db.Users.Where(u => u.IsAgent && u.IsActive && u.PaperclipAgentId == null).ToListAsync(ct);

    public async Task<IReadOnlyList<User>> GetUsersAsync(Guid tenantId, CancellationToken ct = default) =>
        await db.Users.Where(u => u.TenantId == tenantId && u.IsActive).OrderBy(u => u.DisplayName).ToListAsync(ct);

    public Task<Room?> GetRoomAsync(Guid roomId, CancellationToken ct = default) =>
        db.Rooms.FirstOrDefaultAsync(r => r.Id == roomId, ct);

    public async Task<IReadOnlyList<Room>> GetRoomsAsync(Guid tenantId, CancellationToken ct = default) =>
        await db.Rooms.Where(r => r.TenantId == tenantId).OrderBy(r => r.Y).ThenBy(r => r.X).ToListAsync(ct);

    public Task<Room?> GetPrivateRoomOfAsync(Guid userId, CancellationToken ct = default) =>
        db.Rooms.FirstOrDefaultAsync(r => r.OwnerUserId == userId && r.Type == RoomType.Private, ct);

    public async Task<Guid?> GetOfficeIdAsync(Guid tenantId, CancellationToken ct = default) =>
        await db.Offices.Where(o => o.TenantId == tenantId).Select(o => (Guid?)o.Id).FirstOrDefaultAsync(ct);

    public async Task AddKnockAsync(Knock knock, CancellationToken ct = default)
    {
        db.Knocks.Add(knock);
        await db.SaveChangesAsync(ct);
    }

    public Task<Knock?> GetKnockAsync(Guid knockId, CancellationToken ct = default) =>
        db.Knocks.FirstOrDefaultAsync(k => k.Id == knockId, ct);

    public async Task UpdateKnockAsync(Knock knock, CancellationToken ct = default)
    {
        if (db.Entry(knock).State == EntityState.Detached) db.Knocks.Update(knock);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<Knock>> GetOpenKnocksAsync(CancellationToken ct = default) =>
        await db.Knocks.Where(k => k.Status == KnockStatus.Pending || k.Status == KnockStatus.Snoozed).ToListAsync(ct);

    public async Task<IReadOnlyList<Knock>> GetQueuedKnocksForAsync(Guid toUserId, CancellationToken ct = default) =>
        await db.Knocks.Where(k => k.ToUserId == toUserId && k.Status == KnockStatus.Pending && k.Queued).ToListAsync(ct);

    public async Task AddCallAsync(CallSession call, CancellationToken ct = default)
    {
        db.CallSessions.Add(call);
        await db.SaveChangesAsync(ct);
    }

    public Task<CallSession?> GetCallAsync(Guid callId, CancellationToken ct = default) =>
        db.CallSessions.Include(c => c.Participants).FirstOrDefaultAsync(c => c.Id == callId, ct);

    public Task<CallSession?> GetActiveCallByLiveKitRoomAsync(string liveKitRoomName, CancellationToken ct = default) =>
        db.CallSessions.Include(c => c.Participants)
            .FirstOrDefaultAsync(c => c.LiveKitRoomName == liveKitRoomName && c.EndedAt == null, ct);

    public Task<CallSession?> GetActiveCallForUserAsync(Guid userId, CancellationToken ct = default) =>
        db.CallSessions.Include(c => c.Participants)
            .Where(c => c.EndedAt == null && c.Participants.Any(p => p.UserId == userId && p.LeftAt == null))
            .OrderByDescending(c => c.StartedAt)
            .FirstOrDefaultAsync(ct);

    public async Task AddParticipantAsync(Guid callId, Guid userId, DateTimeOffset at, CancellationToken ct = default)
    {
        var alreadyIn = await db.CallParticipants.AnyAsync(p => p.CallSessionId == callId && p.UserId == userId && p.LeftAt == null, ct);
        if (alreadyIn) return;
        db.CallParticipants.Add(new CallParticipant { CallSessionId = callId, UserId = userId, JoinedAt = at });
        await db.SaveChangesAsync(ct);
    }

    public async Task<CallSession?> LeaveCallAsync(Guid callId, Guid userId, DateTimeOffset at, CancellationToken ct = default)
    {
        var call = await db.CallSessions.Include(c => c.Participants).FirstOrDefaultAsync(c => c.Id == callId, ct);
        if (call is null || call.EndedAt is not null) return null;

        foreach (var p in call.Participants.Where(p => p.UserId == userId && p.LeftAt is null))
            p.LeftAt = at;

        var ended = call.Participants.All(p => p.LeftAt is not null);
        if (ended) call.EndedAt = at;
        await db.SaveChangesAsync(ct);
        return ended ? call : null;
    }

    public async Task AddMessageAsync(ChatMessage message, CancellationToken ct = default)
    {
        db.ChatMessages.Add(message);
        await db.SaveChangesAsync(ct);
    }

    public async Task AddPresenceLogAsync(Guid userId, PresenceStatus status, DateTimeOffset at, CancellationToken ct = default)
    {
        var open = await db.PresenceLogs.Where(l => l.UserId == userId && l.To == null).ToListAsync(ct);
        foreach (var log in open) log.To = at;
        db.PresenceLogs.Add(new PresenceLog { UserId = userId, Status = status, From = at });
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<WebhookSubscription>> GetWebhooksAsync(Guid tenantId, CancellationToken ct = default) =>
        await db.WebhookSubscriptions.Where(w => w.TenantId == tenantId && w.IsActive).ToListAsync(ct);
}
