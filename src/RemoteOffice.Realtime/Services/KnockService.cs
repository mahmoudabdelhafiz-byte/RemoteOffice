using Microsoft.AspNetCore.SignalR;
using RemoteOffice.Connectors.Abstractions;
using RemoteOffice.Connectors.Webhooks;
using RemoteOffice.Domain.Abstractions;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Domain.Rules;
using RemoteOffice.Realtime.Hubs;
using RemoteOffice.Realtime.Presence;

namespace RemoteOffice.Realtime.Services;

/// <summary>Knock on a door, answer, cancel, expire. Scoped: one instance per hub call or background tick.</summary>
public sealed class KnockService(
    IOfficeStore store,
    IPresenceTracker presence,
    IHubContext<OfficeHub, IOfficeClient> hub,
    CallService calls,
    ChatService chat,
    IWorkConnector connector,
    IWebhookPublisher webhooks,
    PushQueue push,
    TimeProvider clock)
{
    public async Task<KnockDto> KnockAsync(Guid fromUserId, Guid toUserId, string? reason, CancellationToken ct = default)
    {
        var from = await store.GetUserAsync(fromUserId, ct) ?? throw new DomainException("Unknown user.");
        var to = await store.GetUserAsync(toUserId, ct);
        if (to is null || !to.IsActive || to.TenantId != from.TenantId) throw new DomainException("That person isn't in your office.");
        if (to.IsAgent) throw new DomainException($"{to.DisplayName} is an AI colleague: open a chat instead of knocking.");

        var now = clock.GetUtcNow();
        var knock = Knock.Create(from.TenantId, from.Id, to.Id, reason, now);
        var status = presence.GetStatus(to.Id);
        var inHours = to.IsInWorkHours(now);
        var delivery = KnockPolicy.Decide(status, inHours);

        switch (delivery)
        {
            case KnockDelivery.Ring:
                knock.Deliver(now);
                await store.AddKnockAsync(knock, ct);
                await ShowOnFloorAsync(knock);
                await hub.Clients.Group(Groups.User(to.Id)).KnockReceived(await ToDtoAsync(knock, from, to, withContext: true, ct: ct));
                push.Notify(to.Id, PushMessages.Knock(knock.Id, from.DisplayName, knock.Reason));
                return await ToDtoAsync(knock, from, to, note: $"Knocking on {to.DisplayName}'s door…", ct: ct);

            case KnockDelivery.Queue:
                knock.Queue();
                await store.AddKnockAsync(knock, ct);
                await ShowOnFloorAsync(knock);
                if (KnockPolicy.ShowsWaiting(status, inHours))
                    await hub.Clients.Group(Groups.User(to.Id)).KnockWaiting(await ToDtoAsync(knock, from, to, withContext: true, ct: ct));
                return await ToDtoAsync(knock, from, to,
                    note: KnockPolicy.QueueNote(status, inHours, to.DisplayName.Split(' ')[0], to.GetWorkHours()), ct: ct);

            default:
                // Offline: nothing rings. Leave a direct message so the request isn't lost.
                knock.Queue();
                knock.Status = KnockStatus.Expired;
                await store.AddKnockAsync(knock, ct);
                var text = knock.Reason is null ? "Knocked on your door while you were offline." : $"Knocked on your door while you were offline: {knock.Reason}";
                await chat.SendDirectAsync(from, to.Id, text, ct);
                return await ToDtoAsync(knock, from, to, note: $"{to.DisplayName} is offline. We left them a message.", ct: ct);
        }
    }

    public async Task<KnockDto> AnswerAsync(Guid userId, Guid knockId, KnockAnswer answer, CancellationToken ct = default)
    {
        var knock = await store.GetKnockAsync(knockId, ct) ?? throw new DomainException("Knock not found.");
        if (knock.ToUserId != userId) throw new DomainException("This knock isn't for you.");

        var now = clock.GetUtcNow();
        knock.Answer(answer, now);
        var from = (await store.GetUserAsync(knock.FromUserId, ct))!;
        var to = (await store.GetUserAsync(knock.ToUserId, ct))!;

        if (answer == KnockAnswer.Accept)
        {
            var call = await calls.StartPrivateCallAsync(to, from, ct);
            knock.CallSessionId = call.CallId;
            webhooks.Publish("knock.accepted", knock.TenantId, new { knockId = knock.Id, fromUserId = from.Id, toUserId = to.Id, callId = call.CallId });
        }
        await store.UpdateKnockAsync(knock, ct);
        await ShowOnFloorAsync(knock);

        var note = answer switch
        {
            KnockAnswer.Accept => $"{to.DisplayName} says come in.",
            KnockAnswer.Decline => $"{to.DisplayName} can't talk right now.",
            _ => $"{to.DisplayName} will be free in 5 minutes. Your knock will ring again then.",
        };
        var dto = await ToDtoAsync(knock, from, to, note: note, ct: ct);
        await hub.Clients.Group(Groups.User(from.Id)).KnockAnswered(dto);
        await hub.Clients.Group(Groups.User(to.Id)).KnockClosed(dto);
        return dto;
    }

    public async Task CancelAsync(Guid userId, Guid knockId, CancellationToken ct = default)
    {
        var knock = await store.GetKnockAsync(knockId, ct) ?? throw new DomainException("Knock not found.");
        knock.Cancel(userId);
        await store.UpdateKnockAsync(knock, ct);
        await ShowOnFloorAsync(knock);
        var dto = await ToDtoAsync(knock, ct: ct);
        await hub.Clients.Group(Groups.User(knock.ToUserId)).KnockClosed(dto);
        await hub.Clients.Group(Groups.User(knock.FromUserId)).KnockClosed(dto);
    }

    /// <summary>Background tick: expire unanswered knocks, ring snoozed ones again, release queued ones.</summary>
    public async Task ProcessTimersAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var userCache = new Dictionary<Guid, User?>();
        async Task<User?> UserAsync(Guid id) => userCache.TryGetValue(id, out var u) ? u : userCache[id] = await store.GetUserAsync(id, ct);

        foreach (var knock in await store.GetOpenKnocksAsync(ct))
        {
            var to = await UserAsync(knock.ToUserId);
            var from = await UserAsync(knock.FromUserId);
            if (to is null || from is null) continue;

            if (knock.ShouldExpire(now))
            {
                knock.Expire();
                await store.UpdateKnockAsync(knock, ct);
                await ShowOnFloorAsync(knock);
                var dto = await ToDtoAsync(knock, from, to, note: $"No answer from {to.DisplayName}.", ct: ct);
                await hub.Clients.Group(Groups.User(from.Id)).KnockAnswered(dto);
                await hub.Clients.Group(Groups.User(to.Id)).KnockClosed(dto);
                continue;
            }

            var status = presence.GetStatus(to.Id);
            var free = KnockPolicy.CanReleaseQueued(status, to.IsInWorkHours(now));
            var release = (knock.Queued && free) || (knock.ShouldRingAgain(now) && free);
            if (!release) continue;

            knock.Deliver(now);
            await store.UpdateKnockAsync(knock, ct);
            await ShowOnFloorAsync(knock);
            await hub.Clients.Group(Groups.User(to.Id)).KnockReceived(await ToDtoAsync(knock, from, to, withContext: true, ct: ct));
            push.Notify(to.Id, PushMessages.Knock(knock.Id, from.DisplayName, knock.Reason));
            await hub.Clients.Group(Groups.User(from.Id)).KnockAnswered(await ToDtoAsync(knock, from, to, note: $"Your knock is ringing at {to.DisplayName}'s door now.", ct: ct));
        }
    }

    /// <summary>Everyone in the office sees the knocker walk to the door, wait there, go in, or walk back.</summary>
    private Task ShowOnFloorAsync(Knock knock) =>
        hub.Clients.Group(Groups.Tenant(knock.TenantId)).DoorKnock(DoorKnockDto.From(knock));

    /// <summary>Knocks still open in a company, for screens that connect while someone is at a door.</summary>
    public async Task<IReadOnlyList<DoorKnockDto>> OpenOnFloorAsync(Guid tenantId, CancellationToken ct = default) =>
        (await store.GetOpenKnocksAsync(ct)).Where(k => k.TenantId == tenantId).Select(DoorKnockDto.From).ToList();

    private async Task<KnockDto> ToDtoAsync(Knock knock, User? from = null, User? to = null, bool withContext = false,
        string? note = null, CancellationToken ct = default)
    {
        from ??= await store.GetUserAsync(knock.FromUserId, ct);
        to ??= await store.GetUserAsync(knock.ToUserId, ct);

        IReadOnlyList<WorkTask>? context = null;
        if (withContext && from?.ExternalId is { Length: > 0 } externalId)
            context = (await connector.GetCurrentTasksAsync(externalId, ct)).Take(3).ToList();

        return new KnockDto(knock.Id, knock.FromUserId, from?.DisplayName ?? "", knock.ToUserId, to?.DisplayName ?? "",
            knock.Reason, knock.Status, knock.Queued, knock.CreatedAt,
            knock.DeliveredAt is { } d && knock.Status == KnockStatus.Pending ? d + Knock.RingTime : null,
            knock.SnoozedUntil, context, note);
    }
}
