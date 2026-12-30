using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RemoteOffice.Domain.Entities;

namespace RemoteOffice.Infrastructure.Persistence;

/// <summary>The real company to create on the very first start (settings under Bootstrap).</summary>
public record FirstCompany(string CompanyName, string AdminEmail, string AdminName, string? TimeZone);

public static class DbInitializer
{
    /// <summary>
    /// Creates the schema, keeps the global decor catalog up to date, and on the first start adds either the demo office
    /// or the real company with its first admin. Nothing is added once any company exists.
    /// </summary>
    public static async Task InitializeAsync(AppDbContext db, bool seedDemo, ILogger logger, FirstCompany? first = null,
        CancellationToken ct = default)
    {
        // PostgreSQL (production) uses migrations so updates never lose data.
        // SQLite (local development) and SQL Server create the schema directly.
        if (db.Database.ProviderName == "Npgsql.EntityFrameworkCore.PostgreSQL")
            await db.Database.MigrateAsync(ct);
        else
            await db.Database.EnsureCreatedAsync(ct);
        await SyncCatalogAsync(db, ct);

        if (seedDemo && !await db.Tenants.AnyAsync(ct))
        {
            await SeedDemoAsync(db, ct);
            logger.LogInformation("Seeded demo office. Sign in with any demo email, e.g. sara@demo.local");
        }
        else if (first is not null && !await db.Tenants.AnyAsync(ct))
        {
            var tenantId = await CreateFirstCompanyAsync(db, first, ct);
            logger.LogInformation("Created company {Company} (id {TenantId}) with admin {Email}", first.CompanyName, tenantId, first.AdminEmail);
        }
    }

    private static async Task<Guid> CreateFirstCompanyAsync(AppDbContext db, FirstCompany first, CancellationToken ct)
    {
        var tenant = new Tenant { Name = first.CompanyName.Trim() };
        db.Tenants.Add(tenant);
        var office = new Office { TenantId = tenant.Id, Name = "Head office", Columns = 4 };
        db.Offices.Add(office);
        var zone = first.TimeZone is { Length: > 0 } z && TimeZoneInfo.TryFindSystemTimeZoneById(z, out _) ? z : "UTC";
        var admin = new User
        {
            TenantId = tenant.Id,
            DisplayName = first.AdminName.Trim(),
            Email = first.AdminEmail.Trim().ToLowerInvariant(),
            Title = "Admin",
            TimeZone = zone,
            IsAdmin = true,
        };
        db.Users.Add(admin);
        // A starting floor: the admin's office, a meeting room and a lounge. Admins add more rooms and people later.
        db.Rooms.AddRange(
            NewRoom(office, tenant, RoomType.Private, $"{admin.DisplayName.Split(' ')[0]}'s office", x: 0, y: 0, owner: admin.Id, capacity: 6),
            NewRoom(office, tenant, RoomType.Meeting, "Meeting room", x: 1, y: 0, w: 2, capacity: 10),
            NewRoom(office, tenant, RoomType.Lounge, "Lounge", x: 0, y: 1, w: 2, capacity: 50));
        await db.SaveChangesAsync(ct);
        return tenant.Id;
    }

    private static async Task SyncCatalogAsync(AppDbContext db, CancellationToken ct)
    {
        var existing = await db.DecorItems.Where(i => i.TenantId == null).ToDictionaryAsync(i => i.Key, ct);
        foreach (var item in DecorCatalog.Items)
        {
            if (existing.TryGetValue(item.Key, out var current))
            {
                current.Name = item.Name;
                current.Category = item.Category;
                current.SlotType = item.SlotType;
                current.Variants = item.Variants;
                current.AcceptsImage = item.AcceptsImage;
                current.AcceptsLink = item.AcceptsLink;
                current.AcceptsLabel = item.AcceptsLabel;
            }
            else
            {
                db.DecorItems.Add(item);
            }
        }
        await db.SaveChangesAsync(ct);
    }

    private static async Task SeedDemoAsync(AppDbContext db, CancellationToken ct)
    {
        var tenant = new Tenant { Name = "Demo Company" };
        db.Tenants.Add(tenant);

        var office = new Office { TenantId = tenant.Id, Name = "Head office", Columns = 4 };
        db.Offices.Add(office);

        (string Name, string Email, string Title, string Zone, bool Admin)[] people =
        [
            ("Admin User", "admin@demo.local", "Team lead", "Asia/Riyadh", true),
            ("Sara Hassan", "sara@demo.local", "Backend developer", "Africa/Cairo", false),
            ("Omar Khaled", "omar@demo.local", "Frontend developer", "Africa/Cairo", false),
            ("Lina Farouk", "lina@demo.local", "AI engineer", "Asia/Riyadh", false),
            ("Youssef Adel", "youssef@demo.local", "QA engineer", "Africa/Cairo", false),
            ("Nour Samir", "nour@demo.local", "Designer", "Asia/Dubai", false),
        ];

        var users = people.Select(p => new User
        {
            TenantId = tenant.Id,
            DisplayName = p.Name,
            Email = p.Email,
            Title = p.Title,
            TimeZone = p.Zone,
            IsAdmin = p.Admin,
            WorkStart = new TimeOnly(0, 0),
            WorkEnd = new TimeOnly(23, 59),
            WorkDays = WorkHours.EveryDay, // demo users are always "at work" so knocks ring while testing
        }).ToList();
        db.Users.AddRange(users);

        // Floor plan on a 4-column grid: six offices, two meeting rooms, one lounge.
        var rooms = new List<Room>();
        for (var i = 0; i < users.Count; i++)
        {
            rooms.Add(NewRoom(office, tenant, RoomType.Private, $"{users[i].DisplayName.Split(' ')[0]}'s office",
                x: i % 4, y: i / 4, owner: users[i].Id, capacity: 6));
        }
        rooms.Add(NewRoom(office, tenant, RoomType.Meeting, "Meeting room A", x: 2, y: 1, w: 2, capacity: 12));
        rooms.Add(NewRoom(office, tenant, RoomType.Meeting, "Meeting room B", x: 0, y: 2, w: 2, capacity: 8));
        rooms.Add(NewRoom(office, tenant, RoomType.Lounge, "Lounge", x: 2, y: 2, w: 2, capacity: 50));
        db.Rooms.AddRange(rooms);

        // A little starter decoration so the floor doesn't look empty.
        string[] windows = ["window-city", "window-sea", "window-port", "window-desert", "window-mountains", "window-city"];
        string[] plants = ["plant-monstera", "plant-snake", "plant-fiddle", "plant-monstera", "plant-snake", "plant-fiddle"];
        for (var i = 0; i < users.Count; i++)
        {
            var roomId = rooms[i].Id;
            db.RoomDecor.Add(new RoomDecor { RoomId = roomId, DecorItemKey = windows[i], SlotType = SlotType.Window, SlotIndex = 0 });
            db.RoomDecor.Add(new RoomDecor { RoomId = roomId, DecorItemKey = plants[i], SlotType = SlotType.Floor, SlotIndex = 0, Variant = "terracotta" });
            db.RoomDecor.Add(new RoomDecor { RoomId = roomId, DecorItemKey = "furniture-desk", SlotType = SlotType.Floor, SlotIndex = 2, Variant = "oak" });
            db.RoomDecor.Add(new RoomDecor
            {
                RoomId = roomId, DecorItemKey = "library-wall-shelf", SlotType = SlotType.Wall, SlotIndex = 1, Variant = "walnut",
                Label = "Favourite reads", LinkUrl = "https://en.wikipedia.org/wiki/Book",
            });
            db.RoomThemes.Add(new RoomTheme { RoomId = roomId });
        }

        await db.SaveChangesAsync(ct);
    }

    private static Room NewRoom(Office office, Tenant tenant, RoomType type, string name, int x, int y, int w = 1, int h = 1,
        Guid? owner = null, int capacity = 1)
    {
        var id = Guid.NewGuid();
        return new Room
        {
            Id = id,
            OfficeId = office.Id,
            TenantId = tenant.Id,
            Type = type,
            Name = name,
            OwnerUserId = owner,
            X = x,
            Y = y,
            Width = w,
            Height = h,
            Capacity = capacity,
            LiveKitRoomName = $"room-{id:N}",
        };
    }
}
