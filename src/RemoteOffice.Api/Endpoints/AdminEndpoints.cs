using System.Security.Cryptography;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.SignalR;
using RemoteOffice.Domain.Rules;
using RemoteOffice.Realtime.Hubs;
using Microsoft.EntityFrameworkCore;
using RemoteOffice.Api.Auth;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Infrastructure.Persistence;
using RemoteOffice.Realtime;

namespace RemoteOffice.Api.Endpoints;

public record SettingsRequest(bool AllowImageUploads);

public record CreateApiClientRequest(string Name);

public record CreatedApiClientDto(Guid Id, string Name, string ApiKey);

public record CreateWebhookRequest(string Url, string Events);

public record CreatedWebhookDto(Guid Id, string Url, string Events, string Secret);

public record UpdateRoomRequest(string? Name, bool? DoorClosed, int? Capacity);

/// <param name="LogoAssetId">An image uploaded with POST /api/assets, or null to remove the logo.</param>
public record BrandingRequest(string CompanyName, string OfficeName, Guid? LogoAssetId, string PrimaryColor, string WallColor,
    string BackgroundColor);

public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin").RequireAuthorization(AuthPolicies.Admin);
        admin.MapPut("/settings", UpdateSettings);
        admin.MapPut("/branding", UpdateBranding);
        admin.MapPatch("/rooms/{roomId:guid}", UpdateRoom);
        admin.MapPost("/api-clients", CreateApiClient);
        admin.MapPost("/webhooks", CreateWebhook);
    }

    private static async Task<NoContent> UpdateSettings(SettingsRequest request, HttpContext http, AppDbContext db)
    {
        var tenant = await db.Tenants.FirstAsync(t => t.Id == http.User.GetTenantId());
        tenant.AllowImageUploads = request.AllowImageUploads;
        await db.SaveChangesAsync();
        return TypedResults.NoContent();
    }

    /// <summary>Company name, office name, logo and colours. Everyone's screen updates straight away.</summary>
    private static async Task<Results<Ok<BrandingDto>, ValidationProblem>> UpdateBranding(BrandingRequest request, HttpContext http,
        AppDbContext db, IHubContext<OfficeHub, IOfficeClient> hub)
    {
        var tenantId = http.User.GetTenantId();
        var primary = request.PrimaryColor?.Trim().ToLowerInvariant() ?? "";
        var walls = request.WallColor?.Trim().ToLowerInvariant() ?? "";
        var background = request.BackgroundColor?.Trim().ToLowerInvariant() ?? "";

        var errors = BrandingRules.Validate(request.CompanyName ?? "", request.OfficeName ?? "", primary, walls, background).ToList();
        if (request.LogoAssetId is { } logoId &&
            !await db.Assets.AnyAsync(a => a.Id == logoId && a.TenantId == tenantId && !a.Removed))
            errors.Add("The logo image no longer exists. Upload it again.");
        if (errors.Count > 0)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["branding"] = errors.ToArray() });

        var tenant = await db.Tenants.FirstAsync(t => t.Id == tenantId);
        var office = await db.Offices.FirstAsync(o => o.TenantId == tenantId);
        tenant.Name = request.CompanyName!.Trim();
        office.Name = request.OfficeName!.Trim();
        tenant.LogoAssetId = request.LogoAssetId;
        tenant.PrimaryColor = primary;
        tenant.WallColor = walls;
        tenant.BackgroundColor = background;
        await db.SaveChangesAsync();

        var branding = await OfficeEndpoints.BrandingOf(db, tenant, office);
        await hub.Clients.Group(Groups.Tenant(tenantId)).BrandingChanged(branding);
        return TypedResults.Ok(branding);
    }

    private static async Task<Results<NoContent, NotFound, BadRequest<string>>> UpdateRoom(Guid roomId, UpdateRoomRequest request,
        HttpContext http, AppDbContext db)
    {
        var room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == roomId && r.TenantId == http.User.GetTenantId());
        if (room is null) return TypedResults.NotFound();
        if (request.Name is { } name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 120) return TypedResults.BadRequest("Name must be 1-120 characters.");
            room.Name = name.Trim();
        }
        if (request.DoorClosed is { } closed) room.DoorClosed = room.Type == RoomType.Meeting && closed;
        if (request.Capacity is { } capacity)
        {
            if (capacity is < 1 or > 100) return TypedResults.BadRequest("Capacity must be 1-100.");
            room.Capacity = capacity;
        }
        await db.SaveChangesAsync();
        return TypedResults.NoContent();
    }

    /// <summary>Creates a key for a connected product. The key is shown once and only its hash is stored.</summary>
    private static async Task<Results<Ok<CreatedApiClientDto>, BadRequest<string>>> CreateApiClient(CreateApiClientRequest request,
        HttpContext http, AppDbContext db)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) return TypedResults.BadRequest("Name is required.");
        var key = ApiKeyHandler.NewKey();
        var client = new ApiClient { TenantId = http.User.GetTenantId(), Name = request.Name.Trim(), KeyHash = ApiKeyHandler.Hash(key) };
        db.ApiClients.Add(client);
        await db.SaveChangesAsync();
        return TypedResults.Ok(new CreatedApiClientDto(client.Id, client.Name, key));
    }

    private static async Task<Results<Ok<CreatedWebhookDto>, BadRequest<string>>> CreateWebhook(CreateWebhookRequest request,
        HttpContext http, AppDbContext db)
    {
        if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return TypedResults.BadRequest("Webhook URL must be https.");
        var subscription = new WebhookSubscription
        {
            TenantId = http.User.GetTenantId(),
            Url = request.Url,
            Events = string.IsNullOrWhiteSpace(request.Events) ? "*" : request.Events,
            Secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),
        };
        db.WebhookSubscriptions.Add(subscription);
        await db.SaveChangesAsync();
        return TypedResults.Ok(new CreatedWebhookDto(subscription.Id, subscription.Url, subscription.Events, subscription.Secret));
    }
}
