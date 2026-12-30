using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RemoteOffice.Connectors.Unifyri;
using RemoteOffice.Connectors.Webhooks;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Infrastructure.Persistence;
using RemoteOffice.Realtime;
using RemoteOffice.Realtime.Hubs;

namespace RemoteOffice.Api.Endpoints;

/// <summary>
/// Events pushed by Unifyri: POST /api/webhooks/unifyri?tenant={tenantId}
/// Body: { "type": "task.assigned", "data": { ... } }, signed with the X-Unifyri-Office-Signature header.
/// </summary>
public static class IncomingWebhookEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static void MapIncomingWebhookEndpoints(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/webhooks/unifyri", HandleUnifyri).AllowAnonymous();

    private static async Task<Results<NoContent, UnauthorizedHttpResult, BadRequest<string>>> HandleUnifyri(
        Guid tenant, HttpRequest request, AppDbContext db, IOptions<UnifyriOptions> options, TimeProvider clock,
        IHubContext<OfficeHub, IOfficeClient> hub, ILogger<UnifyriOptions> logger)
    {
        using var reader = new StreamReader(request.Body);
        var body = await reader.ReadToEndAsync();
        if (!WebhookSignature.Verify(options.Value.WebhookSecret, body, request.Headers[WebhookSignature.HeaderName], clock.GetUtcNow()))
            return TypedResults.Unauthorized();

        UnifyriEvent? evt;
        try { evt = JsonSerializer.Deserialize<UnifyriEvent>(body, Json); }
        catch (JsonException) { return TypedResults.BadRequest("Invalid JSON."); }
        if (evt is null || !await db.Tenants.AnyAsync(t => t.Id == tenant)) return TypedResults.BadRequest("Unknown tenant or event.");

        switch (evt.Type)
        {
            case "task.assigned":
            {
                var data = evt.Data.Deserialize<TaskAssigned>(Json);
                var user = data is null ? null : await db.Users.FirstOrDefaultAsync(u => u.TenantId == tenant && u.ExternalId == data.AssigneeId);
                if (user is not null)
                    await hub.Clients.Group(Groups.Tenant(tenant)).DoorBadge(new DoorBadgeDto(user.Id, $"New task: {data!.Title}", data.Url));
                break;
            }
            case "user.created":
            case "user.updated":
            {
                var data = evt.Data.Deserialize<UserChanged>(Json);
                if (data is null || string.IsNullOrWhiteSpace(data.Email)) return TypedResults.BadRequest("User needs an email.");
                var email = data.Email.Trim().ToLowerInvariant();
                var user = await db.Users.FirstOrDefaultAsync(u => u.TenantId == tenant && (u.ExternalId == data.Id || u.Email == email));
                var isNew = user is null;
                user ??= new User { TenantId = tenant };
                user.ExternalId = data.Id;
                user.Email = email;
                user.DisplayName = data.Name;
                user.AvatarUrl = data.AvatarUrl;
                user.IsActive = true;
                if (!string.IsNullOrWhiteSpace(data.TimeZone)) user.TimeZone = data.TimeZone;
                // New people get their own office, like people an admin adds.
                if (isNew) await MemberEndpoints.AddWithOfficeAsync(db, user, CancellationToken.None);
                await db.SaveChangesAsync();
                if (isNew) await hub.Clients.Group(Groups.Tenant(tenant)).OfficeChanged();
                break;
            }
            case "user.deactivated":
            {
                var data = evt.Data.Deserialize<UserChanged>(Json);
                var user = data is null ? null : await db.Users.FirstOrDefaultAsync(u => u.TenantId == tenant && u.ExternalId == data.Id);
                if (user is not null)
                {
                    user.IsActive = false;
                    await db.SaveChangesAsync();
                }
                break;
            }
            default:
                logger.LogInformation("Ignored Unifyri event {Type}", evt.Type);
                break;
        }
        return TypedResults.NoContent();
    }

    private sealed record UnifyriEvent(string Type, JsonElement Data);
    private sealed record TaskAssigned(string AssigneeId, string Title, string? Url);
    private sealed record UserChanged(string Id, string Email, string Name, string? AvatarUrl, string? TimeZone);
}
