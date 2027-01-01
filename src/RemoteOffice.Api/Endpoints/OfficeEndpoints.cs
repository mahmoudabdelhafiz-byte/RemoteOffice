using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RemoteOffice.Api.Auth;
using RemoteOffice.Connectors.Abstractions;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Domain.Rules;
using RemoteOffice.Infrastructure.Persistence;
using RemoteOffice.Realtime;
using RemoteOffice.Realtime.Services;

namespace RemoteOffice.Api.Endpoints;

/// <summary>Which sign-in the web app shows: the identity provider (Authority) and/or email-only development sign-in.</summary>
/// <param name="UnifyriLoginUrl">Unifyri's page that signs someone in from Unifyri, when that's set up.</param>
public record AuthConfigDto(bool DevLogin, string? Authority, string? ClientId, string Scope, string? UnifyriLoginUrl);

/// <param name="Token">The pass Unifyri's server made (docs/UNIFYRI_INTEGRATION.md §7).</param>
public record UnifyriSignInRequest(string Token);

public record MemberDto(Guid Id, string DisplayName, string Email, string? Title, string? AvatarUrl, string TimeZone, bool IsAdmin,
    string WorkStart, string WorkEnd, bool IsAgent = false, string? AgentSource = null, int[]? WorkDays = null, bool UseWorkHours = false);

/// <param name="Start">"HH:mm" in the person's own time zone.</param>
/// <param name="End">"HH:mm"; before Start means a shift across midnight.</param>
/// <param name="Days">0 (Sunday) to 6 (Saturday).</param>
/// <param name="Enabled">Whether knocks follow these hours; off = being online means being in the office. On when left out.</param>
public record WorkHoursRequest(string Start, string End, int[] Days, bool? Enabled = null);

public record DecorPlacementDto(string ItemKey, SlotType SlotType, int SlotIndex, int Rotation, string? Variant, Guid? AssetId,
    string? ImageUrl, string? LinkUrl, string? Label);

public record ThemeDto(string WallColor, string? Wallpaper, string FloorType);

public record RoomDto(Guid Id, RoomType Type, string Name, Guid? OwnerUserId, int Capacity, int X, int Y, int Width, int Height,
    bool DoorClosed, int DecorVersion, ThemeDto Theme, IReadOnlyList<DecorPlacementDto> Decor);

public record OfficeDto(Guid Id, string Name, int Columns, bool AllowImageUploads, BrandingDto Branding, IReadOnlyList<RoomDto> Rooms,
    IReadOnlyList<MemberDto> Members, IReadOnlyList<AgentStatusDto> Agents);

public record LoginRequest(string Email);

public record LoginResponse(string Token, MemberDto User);

public static class OfficeEndpoints
{
    public static void MapOfficeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/dev-login", DevLogin).AllowAnonymous();
        app.MapGet("/api/auth/config", (Microsoft.Extensions.Options.IOptions<RemoteOffice.Api.Auth.AuthOptions> auth) =>
            TypedResults.Ok(new AuthConfigDto(auth.Value.DevLoginEnabled,
                string.IsNullOrWhiteSpace(auth.Value.Authority) ? null : auth.Value.Authority,
                string.IsNullOrWhiteSpace(auth.Value.Authority) ? null : auth.Value.ClientId,
                auth.Value.Scope,
                auth.Value.Unifyri.Enabled && auth.Value.Unifyri.LoginUrl.Length > 0 ? auth.Value.Unifyri.LoginUrl : null))).AllowAnonymous();
        app.MapPost("/api/auth/unifyri", UnifyriSignIn).AllowAnonymous();
        app.MapPut("/api/me/work-hours", SetWorkHours).RequireAuthorization();

        var api = app.MapGroup("/api").RequireAuthorization();
        api.MapGet("/me", Me);
        api.MapGet("/office", GetOffice);
        api.MapGet("/users/{id:guid}/work", GetWork);
        api.MapGet("/chat", GetChat);
    }

    private static async Task<Results<Ok<LoginResponse>, NotFound, ForbidHttpResult>> DevLogin(
        LoginRequest request, AppDbContext db, DevTokenIssuer issuer, IOptions<AuthOptions> options)
    {
        if (!options.Value.DevLoginEnabled) return TypedResults.Forbid();
        var email = request.Email?.Trim().ToLowerInvariant() ?? "";
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email && u.IsActive && !u.IsAgent);
        if (user is null) return TypedResults.NotFound();
        return TypedResults.Ok(new LoginResponse(issuer.Issue(user), ToMember(user)));
    }

    /// <summary>Your own work hours: knocks outside them wait quietly instead of ringing.</summary>
    private static async Task<Results<NoContent, ValidationProblem, NotFound>> SetWorkHours(WorkHoursRequest request, HttpContext http,
        AppDbContext db, Microsoft.AspNetCore.SignalR.IHubContext<RemoteOffice.Realtime.Hubs.OfficeHub, RemoteOffice.Realtime.IOfficeClient> hub)
    {
        if (!WorkHours.TryParse(request.Start, request.End, request.Days, out var start, out var end, out var mask))
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["workHours"] = ["Give a start and end time (HH:mm) that differ, and at least one day."],
            });
        var userId = http.User.GetUserId();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return TypedResults.NotFound();
        (user.WorkStart, user.WorkEnd, user.WorkDays, user.UseWorkHours) = (start, end, mask, request.Enabled ?? true);
        await db.SaveChangesAsync();
        await hub.Clients.Group(RemoteOffice.Realtime.Groups.Tenant(user.TenantId)).OfficeChanged();
        return TypedResults.NoContent();
    }

    /// <summary>Exchanges a pass from Unifyri for an office session: found by Unifyri user id first, then email.</summary>
    private static async Task<Results<Ok<LoginResponse>, NotFound, ForbidHttpResult, UnauthorizedHttpResult>> UnifyriSignIn(
        UnifyriSignInRequest request, AppDbContext db, DevTokenIssuer issuer, UnifyriPassCheck check, IOptions<AuthOptions> options)
    {
        if (!options.Value.Unifyri.Enabled) return TypedResults.Forbid();
        if (await check.CheckAsync(request.Token) is not { } holder) return TypedResults.Unauthorized();
        var people = db.Users.Where(u => u.IsActive && !u.IsAgent);
        var user = (holder.UnifyriUserId is { } id ? await people.FirstOrDefaultAsync(u => u.ExternalId == id) : null)
            ?? (holder.Email is { } email ? await people.FirstOrDefaultAsync(u => u.Email == email) : null);
        if (user is null) return TypedResults.NotFound();
        if (user.ExternalId is null && holder.UnifyriUserId is not null)
        {
            user.ExternalId = holder.UnifyriUserId;
            await db.SaveChangesAsync();
        }
        return TypedResults.Ok(new LoginResponse(issuer.Issue(user), ToMember(user)));
    }

    private static async Task<Results<Ok<MemberDto>, NotFound>> Me(HttpContext http, AppDbContext db)
    {
        var id = http.User.GetUserId();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id);
        return user is null ? TypedResults.NotFound() : TypedResults.Ok(ToMember(user));
    }

    private static async Task<Results<Ok<OfficeDto>, NotFound>> GetOffice(HttpContext http, AppDbContext db, AgentMonitor agents)
    {
        var tenantId = http.User.GetTenantId();
        var tenant = await db.Tenants.FirstAsync(t => t.Id == tenantId);
        var office = await db.Offices.Include(o => o.Rooms).FirstOrDefaultAsync(o => o.TenantId == tenantId);
        if (office is null) return TypedResults.NotFound();

        var members = await db.Users.Where(u => u.TenantId == tenantId && u.IsActive).OrderBy(u => u.DisplayName).ToListAsync();
        var roomIds = office.Rooms.Select(r => r.Id).ToList();
        var decor = await DecorEndpoints.LoadDecorAsync(db, roomIds);
        var themes = await db.RoomThemes.Where(t => roomIds.Contains(t.RoomId)).ToDictionaryAsync(t => t.RoomId);

        var rooms = office.Rooms
            .OrderBy(r => r.Y).ThenBy(r => r.X)
            .Select(r => ToRoom(r, themes.GetValueOrDefault(r.Id), decor.GetValueOrDefault(r.Id) ?? []))
            .ToList();

        var branding = await BrandingOf(db, tenant, office);
        return TypedResults.Ok(new OfficeDto(office.Id, office.Name, office.Columns, tenant.AllowImageUploads, branding, rooms,
            members.Select(ToMember).ToList(), agents.StatusesFor(tenantId)));
    }

    private static async Task<Results<Ok<IReadOnlyList<WorkTask>>, NotFound>> GetWork(Guid id, HttpContext http, AppDbContext db,
        IWorkConnector connector, CancellationToken ct)
    {
        var tenantId = http.User.GetTenantId();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id && u.TenantId == tenantId, ct);
        if (user is null) return TypedResults.NotFound();
        if (string.IsNullOrEmpty(user.ExternalId)) return TypedResults.Ok<IReadOnlyList<WorkTask>>([]);
        return TypedResults.Ok(await connector.GetCurrentTasksAsync(user.ExternalId, ct));
    }

    /// <summary>Message history, newest first. target = room id (Room), other person's id (Direct), ignored (Lounge).</summary>
    private static async Task<Results<Ok<List<MessageDto>>, BadRequest<string>>> GetChat(ChannelType channel, Guid? target,
        DateTimeOffset? before, int? take, HttpContext http, AppDbContext db)
    {
        var tenantId = http.User.GetTenantId();
        var me = http.User.GetUserId();

        string channelId;
        switch (channel)
        {
            case ChannelType.Lounge:
                var officeId = await db.Offices.Where(o => o.TenantId == tenantId).Select(o => o.Id).FirstAsync();
                channelId = officeId.ToString();
                break;
            case ChannelType.Room when target is { } roomId:
                channelId = roomId.ToString();
                break;
            case ChannelType.Direct when target is { } other:
                channelId = ChatMessage.DirectChannelId(me, other);
                break;
            default:
                return TypedResults.BadRequest("target is required for room and direct chat.");
        }

        var limit = Math.Clamp(take ?? 50, 1, 200);
        var query = db.ChatMessages.Where(m => m.TenantId == tenantId && m.ChannelType == channel && m.ChannelId == channelId);
        if (before is { } b)
        {
            var beforeUtc = b.ToUniversalTime();
            query = query.Where(m => m.CreatedAt < beforeUtc);
        }
        var messages = await query.OrderByDescending(m => m.CreatedAt).Take(limit).ToListAsync();
        return TypedResults.Ok(messages.Select(ChatService.ToDto).ToList());
    }

    public static async Task<BrandingDto> BrandingOf(AppDbContext db, Tenant tenant, Office office)
    {
        var logoUrl = tenant.LogoAssetId is { } logoId
            ? await db.Assets.Where(a => a.Id == logoId && !a.Removed).Select(a => a.Url).FirstOrDefaultAsync()
            : null;
        return new BrandingDto(tenant.Name, office.Name, logoUrl is null ? null : tenant.LogoAssetId, logoUrl, tenant.PrimaryColor, tenant.WallColor, tenant.BackgroundColor);
    }

    public static MemberDto ToMember(User u) => new(u.Id, u.DisplayName, u.Email, u.Title, u.AvatarUrl, u.TimeZone, u.IsAdmin,
        u.WorkStart.ToString("HH:mm"), u.WorkEnd.ToString("HH:mm"), u.IsAgent,
        !u.IsAgent ? null : u.PaperclipAgentId is null ? "reachfits" : PaperclipRules.Source, WorkHours.DaysOf(u.WorkDays), u.UseWorkHours);

    public static RoomDto ToRoom(Room r, RoomTheme? theme, IReadOnlyList<DecorPlacementDto> decor) => new(
        r.Id, r.Type, r.Name, r.OwnerUserId, r.Capacity, r.X, r.Y, r.Width, r.Height, r.DoorClosed, r.DecorVersion,
        theme is null ? new ThemeDto("#f4efe6", null, "wood") : new ThemeDto(theme.WallColor, theme.Wallpaper, theme.FloorType),
        decor);
}
