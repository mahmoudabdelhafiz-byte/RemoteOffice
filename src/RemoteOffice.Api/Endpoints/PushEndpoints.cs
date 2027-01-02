using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using RemoteOffice.Api.Auth;
using RemoteOffice.Api.Push;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Infrastructure.Persistence;
using RemoteOffice.Realtime;

namespace RemoteOffice.Api.Endpoints;

public record PushKeysDto(string P256dh, string Auth);

/// <summary>What a browser's PushManager.subscribe() gives: its push address and keys.</summary>
public record PushSubscriptionRequest(string Endpoint, PushKeysDto? Keys);

public record PushUnsubscribeRequest(string Endpoint);

public record PushPublicKeyDto(bool Enabled, string PublicKey);

/// <summary>Notifications for knocks and invitations, delivered by the browser's own push service (Web Push).</summary>
public static class PushEndpoints
{
    public static void MapPushEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/push/key", async (PushKeyStore keys, CancellationToken ct) =>
            TypedResults.Ok(new PushPublicKeyDto(true, (await keys.GetAsync(ct)).PublicKey))).AllowAnonymous();
        var group = app.MapGroup("/api/push/subscriptions").RequireAuthorization();
        group.MapPost("", Subscribe);
        group.MapDelete("", Unsubscribe);
    }

    private static async Task<Results<NoContent, ValidationProblem>> Subscribe(PushSubscriptionRequest request, HttpContext http,
        AppDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var endpoint = request.Endpoint?.Trim() ?? "";
        if (endpoint.Length > 1000 || !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrWhiteSpace(request.Keys?.P256dh) || string.IsNullOrWhiteSpace(request.Keys?.Auth)
            || request.Keys.P256dh.Length > 200 || request.Keys.Auth.Length > 100)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["subscription"] = ["That isn't a valid browser push subscription."] });

        // A browser belongs to whoever signed in on it last.
        var existing = await db.PushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == endpoint, ct);
        if (existing is null) db.PushSubscriptions.Add(existing = new PushSubscription { Endpoint = endpoint });
        existing.TenantId = http.User.GetTenantId();
        existing.UserId = http.User.GetUserId();
        existing.P256dh = request.Keys.P256dh.Trim();
        existing.Auth = request.Keys.Auth.Trim();
        existing.CreatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> Unsubscribe([Microsoft.AspNetCore.Mvc.FromBody] PushUnsubscribeRequest request, HttpContext http, AppDbContext db, CancellationToken ct)
    {
        var userId = http.User.GetUserId();
        await db.PushSubscriptions.Where(s => s.Endpoint == request.Endpoint && s.UserId == userId).ExecuteDeleteAsync(ct);
        return TypedResults.NoContent();
    }
}
