using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using RemoteOffice.Api.Auth;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Infrastructure.Persistence;
using RemoteOffice.Realtime;
using RemoteOffice.Realtime.Presence;
using RemoteOffice.Realtime.Services;

namespace RemoteOffice.Api.Endpoints;

public record PublicPresenceDto(Guid UserId, string? ExternalId, PresenceStatus Status, DateTimeOffset? Until);

public record PublicRoomDto(Guid Id, string Name, RoomType Type, Guid? OwnerUserId, IReadOnlyList<Guid> Occupants);

public record PublicCallDto(Guid Id, Guid? RoomId, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, string? ProjectId,
    IReadOnlyList<Guid> Participants);

public record PublicKnockRequest(Guid FromUserId, Guid ToUserId, string? Reason);

public record LinkCallRequest(string ProjectId);

/// <summary>
/// Versioned API for connected products (Unifyri first). Auth: X-Api-Key header.
/// Users can be addressed by office id; presence also returns each member's external (Unifyri) id.
/// </summary>
public static class PublicApiEndpoints
{
    public static void MapPublicApiEndpoints(this IEndpointRouteBuilder app)
    {
        var v1 = app.MapGroup("/api/v1").RequireAuthorization(AuthPolicies.PublicApi);
        v1.MapGet("/presence", GetPresence);
        v1.MapGet("/rooms", GetRooms);
        v1.MapGet("/calls", GetCalls);
        v1.MapPost("/calls/{callId:guid}/project", LinkCallToProject);
        v1.MapPost("/knocks", CreateKnock);
    }

    /// <param name="userIds">Optional comma-separated office user ids.</param>
    /// <param name="externalIds">Optional comma-separated external (Unifyri) user ids.</param>
    private static async Task<Ok<List<PublicPresenceDto>>> GetPresence(string? userIds, string? externalIds, HttpContext http,
        AppDbContext db, IPresenceTracker presence)
    {
        var tenantId = http.User.GetTenantId();
        var query = db.Users.Where(u => u.TenantId == tenantId && u.IsActive);

        var ids = ParseGuids(userIds);
        var external = externalIds?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
        if (ids.Count > 0 || external.Length > 0)
            query = query.Where(u => ids.Contains(u.Id) || (u.ExternalId != null && external.Contains(u.ExternalId)));

        var users = await query.ToListAsync();
        var snapshot = presence.Snapshot(tenantId).ToDictionary(p => p.UserId);
        return TypedResults.Ok(users.Select(u => snapshot.TryGetValue(u.Id, out var p)
            ? new PublicPresenceDto(u.Id, u.ExternalId, p.Status, p.Until)
            : new PublicPresenceDto(u.Id, u.ExternalId, PresenceStatus.Offline, null)).ToList());
    }

    private static async Task<Ok<List<PublicRoomDto>>> GetRooms(HttpContext http, AppDbContext db, IRoomOccupancy occupancy)
    {
        var tenantId = http.User.GetTenantId();
        var rooms = await db.Rooms.Where(r => r.TenantId == tenantId).OrderBy(r => r.Y).ThenBy(r => r.X).ToListAsync();
        return TypedResults.Ok(rooms.Select(r => new PublicRoomDto(r.Id, r.Name, r.Type, r.OwnerUserId, occupancy.Occupants(r.Id))).ToList());
    }

    private static async Task<Ok<List<PublicCallDto>>> GetCalls(string? projectId, int? take, HttpContext http, AppDbContext db)
    {
        var tenantId = http.User.GetTenantId();
        var query = db.CallSessions.Include(c => c.Participants).Where(c => c.TenantId == tenantId);
        if (!string.IsNullOrWhiteSpace(projectId)) query = query.Where(c => c.ExternalProjectId == projectId);
        var calls = await query.OrderByDescending(c => c.StartedAt).Take(Math.Clamp(take ?? 50, 1, 200)).ToListAsync();
        return TypedResults.Ok(calls.Select(c => new PublicCallDto(c.Id, c.RoomId, c.StartedAt, c.EndedAt, c.ExternalProjectId,
            c.Participants.Select(p => p.UserId).Distinct().ToList())).ToList());
    }

    private static async Task<Results<NoContent, NotFound>> LinkCallToProject(Guid callId, LinkCallRequest request, HttpContext http, AppDbContext db)
    {
        var call = await db.CallSessions.FirstOrDefaultAsync(c => c.Id == callId && c.TenantId == http.User.GetTenantId());
        if (call is null) return TypedResults.NotFound();
        call.ExternalProjectId = request.ProjectId;
        await db.SaveChangesAsync();
        return TypedResults.NoContent();
    }

    /// <summary>Knock from inside Unifyri, e.g. a "Talk now" button on a ticket.</summary>
    private static async Task<Results<Ok<KnockDto>, BadRequest<string>>> CreateKnock(PublicKnockRequest request, HttpContext http,
        AppDbContext db, KnockService knocks)
    {
        var tenantId = http.User.GetTenantId();
        var fromOk = await db.Users.AnyAsync(u => u.Id == request.FromUserId && u.TenantId == tenantId && u.IsActive);
        if (!fromOk) return TypedResults.BadRequest("fromUserId is not a member of this office.");
        try
        {
            return TypedResults.Ok(await knocks.KnockAsync(request.FromUserId, request.ToUserId, request.Reason));
        }
        catch (DomainException ex)
        {
            return TypedResults.BadRequest(ex.Message);
        }
    }

    private static List<Guid> ParseGuids(string? csv) =>
        (csv ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToList();
}
