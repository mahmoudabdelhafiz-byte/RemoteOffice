using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Domain.Rules;
using RemoteOffice.Infrastructure.Persistence;
using RemoteOffice.Infrastructure.Storage;
using RemoteOffice.Realtime;
using RemoteOffice.Realtime.Hubs;

namespace RemoteOffice.Api.Endpoints;

public record CatalogItemDto(string Key, DecorCategory Category, string Name, SlotType SlotType, IReadOnlyList<string> Variants,
    bool AcceptsImage, bool AcceptsLink, bool AcceptsLabel);

public record SaveDecorRequest(ThemeDto Theme, IReadOnlyList<DecorPlacementDto> Items);

public record AssetDto(Guid Id, string Url);

public static class DecorEndpoints
{
    private static readonly Dictionary<string, (string Ext, byte[] Magic)> ImageTypes = new()
    {
        ["image/jpeg"] = (".jpg", [0xFF, 0xD8, 0xFF]),
        ["image/png"] = (".png", [0x89, 0x50, 0x4E, 0x47]),
        ["image/webp"] = (".webp", "RIFF"u8.ToArray()),
    };

    public static void MapDecorEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();
        api.MapGet("/decor/catalog", GetCatalog);
        api.MapGet("/rooms/{roomId:guid}/decor", GetRoomDecor);
        api.MapPut("/rooms/{roomId:guid}/decor", SaveRoomDecor);
        api.MapPost("/assets", UploadAsset).DisableAntiforgery();
        api.MapDelete("/assets/{id:guid}", DeleteAsset);
    }

    private static async Task<Ok<List<CatalogItemDto>>> GetCatalog(HttpContext http, AppDbContext db)
    {
        var tenantId = http.User.GetTenantId();
        var items = await db.DecorItems.Where(i => i.IsEnabled && (i.TenantId == null || i.TenantId == tenantId)).ToListAsync();
        return TypedResults.Ok(items
            .OrderBy(i => i.Category).ThenBy(i => i.Name)
            .Select(i => new CatalogItemDto(i.Key, i.Category, i.Name, i.SlotType, i.VariantList, i.AcceptsImage, i.AcceptsLink, i.AcceptsLabel))
            .ToList());
    }

    private static async Task<Results<Ok<RoomDto>, NotFound>> GetRoomDecor(Guid roomId, HttpContext http, AppDbContext db)
    {
        var room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == roomId && r.TenantId == http.User.GetTenantId());
        if (room is null) return TypedResults.NotFound();
        var theme = await db.RoomThemes.FirstOrDefaultAsync(t => t.RoomId == roomId);
        var decor = await LoadDecorAsync(db, [roomId]);
        return TypedResults.Ok(OfficeEndpoints.ToRoom(room, theme, decor.GetValueOrDefault(roomId) ?? []));
    }

    /// <summary>Replaces the whole layout of a room. Only the owner (or an admin) can decorate.</summary>
    private static async Task<Results<Ok<RoomDto>, NotFound, ForbidHttpResult, ValidationProblem>> SaveRoomDecor(
        Guid roomId, SaveDecorRequest request, HttpContext http, AppDbContext db, IHubContext<OfficeHub, IOfficeClient> hub)
    {
        var tenantId = http.User.GetTenantId();
        var userId = http.User.GetUserId();
        var room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == roomId && r.TenantId == tenantId);
        if (room is null) return TypedResults.NotFound();
        if (room.OwnerUserId != userId && !http.User.IsOfficeAdmin()) return TypedResults.Forbid();

        var tenant = await db.Tenants.FirstAsync(t => t.Id == tenantId);
        var catalog = await db.DecorItems.Where(i => i.TenantId == null || i.TenantId == tenantId).ToDictionaryAsync(i => i.Key);
        var placements = request.Items.Select(i => new DecorPlacement(i.ItemKey, i.SlotType, i.SlotIndex, i.Rotation,
            string.IsNullOrWhiteSpace(i.Variant) ? null : i.Variant,
            i.AssetId, string.IsNullOrWhiteSpace(i.LinkUrl) ? null : i.LinkUrl.Trim(),
            string.IsNullOrWhiteSpace(i.Label) ? null : i.Label.Trim())).ToList();

        var errors = DecorRules.Validate(placements, catalog, tenant.AllowImageUploads).ToList();
        if (!DecorRules.IsValidColor(request.Theme.WallColor)) errors.Add("Wall colour must look like #aabbcc.");
        if (!DecorRules.IsValidFloor(request.Theme.FloorType)) errors.Add("Unknown floor type.");

        // Images must belong to this tenant and still exist.
        var assetIds = placements.Where(p => p.AssetId is not null).Select(p => p.AssetId!.Value).Distinct().ToList();
        if (assetIds.Count > 0)
        {
            var found = await db.Assets.CountAsync(a => assetIds.Contains(a.Id) && a.TenantId == tenantId && !a.Removed);
            if (found != assetIds.Count) errors.Add("One of the images no longer exists.");
        }
        if (errors.Count > 0)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["decor"] = errors.ToArray() });

        db.RoomDecor.RemoveRange(db.RoomDecor.Where(d => d.RoomId == roomId));
        db.RoomDecor.AddRange(placements.Select(p => new RoomDecor
        {
            RoomId = roomId,
            DecorItemKey = p.ItemKey,
            SlotType = p.SlotType,
            SlotIndex = p.SlotIndex,
            Rotation = p.Rotation,
            Variant = p.Variant,
            AssetId = p.AssetId,
            LinkUrl = p.LinkUrl,
            Label = p.Label,
        }));

        var theme = await db.RoomThemes.FirstOrDefaultAsync(t => t.RoomId == roomId);
        if (theme is null) db.RoomThemes.Add(theme = new RoomTheme { RoomId = roomId });
        theme.WallColor = request.Theme.WallColor;
        theme.Wallpaper = request.Theme.Wallpaper;
        theme.FloorType = request.Theme.FloorType;
        room.DecorVersion++;
        await db.SaveChangesAsync();

        await hub.Clients.Group(Groups.Tenant(tenantId)).RoomDecorChanged(room.Id, room.DecorVersion);
        var decor = await LoadDecorAsync(db, [roomId]);
        return TypedResults.Ok(OfficeEndpoints.ToRoom(room, theme, decor.GetValueOrDefault(roomId) ?? []));
    }

    private static async Task<Results<Ok<AssetDto>, BadRequest<string>, ForbidHttpResult>> UploadAsset(
        IFormFile file, HttpContext http, AppDbContext db, IAssetStorage storage, CancellationToken ct)
    {
        var tenantId = http.User.GetTenantId();
        var tenant = await db.Tenants.FirstAsync(t => t.Id == tenantId, ct);
        // Admins can always upload (e.g. the company logo), even when member uploads are turned off.
        if (!tenant.AllowImageUploads && !http.User.IsOfficeAdmin()) return TypedResults.Forbid();
        if (file.Length == 0 || file.Length > storage.MaxBytes)
            return TypedResults.BadRequest($"Images must be under {storage.MaxBytes / (1024 * 1024)} MB.");
        if (!ImageTypes.TryGetValue(file.ContentType, out var type))
            return TypedResults.BadRequest("Use a JPG, PNG or WebP image.");

        // Check the file really is that image type, not just named like one.
        await using var stream = file.OpenReadStream();
        var header = new byte[type.Magic.Length];
        var read = await stream.ReadAsync(header, ct);
        if (read < header.Length || !header.SequenceEqual(type.Magic))
            return TypedResults.BadRequest("That file isn't a valid image.");
        stream.Position = 0;

        var asset = new Asset { TenantId = tenantId, OwnerUserId = http.User.GetUserId(), ContentType = file.ContentType, SizeBytes = file.Length };
        asset.Url = await storage.SaveAsync(tenantId, asset.Id, type.Ext, stream, ct);
        db.Assets.Add(asset);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new AssetDto(asset.Id, asset.Url));
    }

    private static async Task<Results<NoContent, NotFound, ForbidHttpResult>> DeleteAsset(Guid id, HttpContext http, AppDbContext db,
        IAssetStorage storage, IHubContext<OfficeHub, IOfficeClient> hub)
    {
        var tenantId = http.User.GetTenantId();
        var asset = await db.Assets.FirstOrDefaultAsync(a => a.Id == id && a.TenantId == tenantId && !a.Removed);
        if (asset is null) return TypedResults.NotFound();
        if (asset.OwnerUserId != http.User.GetUserId() && !http.User.IsOfficeAdmin()) return TypedResults.Forbid();

        asset.Removed = true;
        var tenant = await db.Tenants.FirstAsync(t => t.Id == tenantId);
        var logoRemoved = tenant.LogoAssetId == id;
        if (logoRemoved) tenant.LogoAssetId = null;
        var placements = await db.RoomDecor.Where(d => d.AssetId == id).ToListAsync();
        foreach (var p in placements) p.AssetId = null;
        var roomIds = placements.Select(p => p.RoomId).Distinct().ToList();
        var rooms = await db.Rooms.Where(r => roomIds.Contains(r.Id)).ToListAsync();
        foreach (var r in rooms) r.DecorVersion++;
        await db.SaveChangesAsync();
        await storage.DeleteAsync(asset.Url);

        foreach (var r in rooms)
            await hub.Clients.Group(Groups.Tenant(tenantId)).RoomDecorChanged(r.Id, r.DecorVersion);
        if (logoRemoved)
        {
            var office = await db.Offices.FirstAsync(o => o.TenantId == tenantId);
            await hub.Clients.Group(Groups.Tenant(tenantId)).BrandingChanged(await OfficeEndpoints.BrandingOf(db, tenant, office));
        }
        return TypedResults.NoContent();
    }

    public static async Task<Dictionary<Guid, IReadOnlyList<DecorPlacementDto>>> LoadDecorAsync(AppDbContext db, List<Guid> roomIds)
    {
        var rows = await db.RoomDecor.Where(d => roomIds.Contains(d.RoomId)).ToListAsync();
        var assetIds = rows.Where(r => r.AssetId != null).Select(r => r.AssetId!.Value).Distinct().ToList();
        var urls = await db.Assets.Where(a => assetIds.Contains(a.Id) && !a.Removed).ToDictionaryAsync(a => a.Id, a => a.Url);

        return rows.GroupBy(r => r.RoomId).ToDictionary(
            g => g.Key,
            g => (IReadOnlyList<DecorPlacementDto>)g
                .OrderBy(d => d.SlotType).ThenBy(d => d.SlotIndex)
                .Select(d => new DecorPlacementDto(d.DecorItemKey, d.SlotType, d.SlotIndex, d.Rotation, d.Variant, d.AssetId,
                    d.AssetId is { } a ? urls.GetValueOrDefault(a) : null, d.LinkUrl, d.Label))
                .ToList());
    }
}
