using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RemoteOffice.Api.Auth;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Domain.Rules;
using RemoteOffice.Infrastructure.Persistence;
using RemoteOffice.Realtime;
using RemoteOffice.Realtime.Hubs;

namespace RemoteOffice.Api.Endpoints;

/// <param name="TimeZone">An IANA time zone such as Africa/Cairo; the admin's own when left out.</param>
public record AddMemberRequest(string Email, string Name, string? Title, string? TimeZone);

public record AddedMemberDto(Guid Id, string Email, string DisplayName);

/// <summary>
/// People in the office. Offices connected to Unifyri get their people from its webhooks; any admin can also add
/// someone here. Either way each person gets a private office. They sign in through the shared identity provider
/// with the same email.
/// </summary>
public static class MemberEndpoints
{
    public static void MapMemberEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/members").RequireAuthorization(AuthPolicies.Admin);
        group.MapPost("", AddMember);
        group.MapDelete("/{userId:guid}", RemoveMember);
    }

    private static async Task<Results<Ok<AddedMemberDto>, ValidationProblem, Conflict<string>>> AddMember(AddMemberRequest request,
        HttpContext http, AppDbContext db, IHubContext<OfficeHub, IOfficeClient> hub, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        var email = (request.Email ?? "").Trim().ToLowerInvariant();
        var name = (request.Name ?? "").Trim();
        if (email.Length is < 3 or > 200 || email.Count(c => c == '@') != 1 || email.StartsWith('@') || email.EndsWith('@') || email.Contains(' '))
            errors["email"] = ["Enter the person's work email."];
        if (name.Length is 0 or > 60) errors["name"] = ["Enter their name (up to 60 characters)."];
        if ((request.Title?.Length ?? 0) > 120) errors["title"] = ["Keep the job title under 120 characters."];
        if (request.TimeZone is { Length: > 0 } tz && !TimeZoneInfo.TryFindSystemTimeZoneById(tz, out _))
            errors["timeZone"] = ["Use a time zone such as Africa/Cairo."];
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);

        // Sign-in matches people by email across companies, so an email belongs to one active person only.
        if (await db.Users.AnyAsync(u => u.Email == email && u.IsActive, ct)) return TypedResults.Conflict("Someone with that email is already a member.");
        // Someone removed before keeps their old record under a retired email, so the email is free again.
        foreach (var old in await db.Users.Where(u => u.Email == email && !u.IsActive).ToListAsync(ct))
            old.Email = $"removed-{old.Id:N}@removed.unifyri-office";

        var tenantId = http.User.GetTenantId();
        var adminZone = await db.Users.Where(u => u.Id == http.User.GetUserId()).Select(u => u.TimeZone).FirstAsync(ct);
        var user = new User
        {
            TenantId = tenantId,
            Email = email,
            DisplayName = name,
            Title = request.Title?.Trim() ?? "",
            TimeZone = request.TimeZone is { Length: > 0 } zone ? zone : adminZone,
        };
        await AddWithOfficeAsync(db, user, ct);
        await db.SaveChangesAsync(ct);
        await hub.Clients.Group(Groups.Tenant(tenantId)).OfficeChanged();
        return TypedResults.Ok(new AddedMemberDto(user.Id, user.Email, user.DisplayName));
    }

    /// <summary>Removes a person (not an AI colleague, not yourself): they can't sign in any more and their office goes.</summary>
    private static async Task<Results<NoContent, NotFound, BadRequest<string>>> RemoveMember(Guid userId, HttpContext http,
        AppDbContext db, IHubContext<OfficeHub, IOfficeClient> hub, CancellationToken ct)
    {
        var tenantId = http.User.GetTenantId();
        if (userId == http.User.GetUserId()) return TypedResults.BadRequest("You can't remove yourself.");
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId && u.IsActive && !u.IsAgent, ct);
        if (user is null) return TypedResults.NotFound();
        user.IsActive = false;
        var rooms = await db.Rooms.Where(r => r.OwnerUserId == user.Id).ToListAsync(ct);
        var roomIds = rooms.Select(r => r.Id).ToList();
        db.RoomDecor.RemoveRange(db.RoomDecor.Where(d => roomIds.Contains(d.RoomId)));
        db.RoomThemes.RemoveRange(db.RoomThemes.Where(t => roomIds.Contains(t.RoomId)));
        db.Rooms.RemoveRange(rooms);
        await db.SaveChangesAsync(ct);
        await hub.Clients.Group(Groups.Tenant(tenantId)).OfficeChanged();
        return TypedResults.NoContent();
    }

    /// <summary>Adds a person or AI colleague (not yet saved) with a one-cell private office in the first free cell.</summary>
    public static async Task AddWithOfficeAsync(AppDbContext db, User user, CancellationToken ct)
    {
        var office = await db.Offices.Include(o => o.Rooms).FirstAsync(o => o.TenantId == user.TenantId, ct);
        var taken = office.Rooms.Select(r => (r.X, r.Y, r.Width, r.Height))
            .Concat(db.Rooms.Local.Where(r => r.OfficeId == office.Id && db.Entry(r).State == EntityState.Added)
                .Select(r => (r.X, r.Y, r.Width, r.Height)))
            .Distinct();
        var (x, y) = FloorPlanRules.FirstFreeCell(taken, office.Columns);
        var roomId = Guid.NewGuid();
        if (db.Entry(user).State == EntityState.Detached) db.Users.Add(user);
        db.Rooms.Add(new Room
        {
            Id = roomId,
            OfficeId = office.Id,
            TenantId = user.TenantId,
            Type = RoomType.Private,
            Name = $"{user.DisplayName.Split(' ')[0]}'s office",
            OwnerUserId = user.Id,
            X = x,
            Y = y,
            Capacity = 6,
            LiveKitRoomName = $"room-{roomId:N}",
        });
    }
}
