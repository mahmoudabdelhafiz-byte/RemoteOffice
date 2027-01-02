using Microsoft.EntityFrameworkCore;
using RemoteOffice.Domain.Entities;

namespace RemoteOffice.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Office> Offices => Set<Office>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<PresenceLog> PresenceLogs => Set<PresenceLog>();
    public DbSet<Knock> Knocks => Set<Knock>();
    public DbSet<CallSession> CallSessions => Set<CallSession>();
    public DbSet<CallParticipant> CallParticipants => Set<CallParticipant>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<WebhookSubscription> WebhookSubscriptions => Set<WebhookSubscription>();
    public DbSet<ApiClient> ApiClients => Set<ApiClient>();
    public DbSet<DecorItem> DecorItems => Set<DecorItem>();
    public DbSet<RoomDecor> RoomDecor => Set<RoomDecor>();
    public DbSet<RoomTheme> RoomThemes => Set<RoomTheme>();
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<PaperclipLink> PaperclipLinks => Set<PaperclipLink>();
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();
    public DbSet<ServerSecret> ServerSecrets => Set<ServerSecret>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Tenant>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Plan).HasMaxLength(50);
            e.Property(x => x.PrimaryColor).HasMaxLength(7);
            e.Property(x => x.WallColor).HasMaxLength(7);
            e.Property(x => x.BackgroundColor).HasMaxLength(7);
        });

        b.Entity<User>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.Email }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.ExternalId });
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.DisplayName).HasMaxLength(120);
            e.Property(x => x.Title).HasMaxLength(120);
            e.Property(x => x.ExternalId).HasMaxLength(128);
            e.Property(x => x.TimeZone).HasMaxLength(64);
            e.Property(x => x.AgentBaseUrl).HasMaxLength(300);
            e.Property(x => x.AgentKeyProtected).HasMaxLength(2000);
            e.Property(x => x.PaperclipAgentId).HasMaxLength(64);
            e.Property(x => x.AvatarUrl).HasMaxLength(500);
        });

        b.Entity<PushSubscription>(e =>
        {
            e.HasIndex(x => x.Endpoint).IsUnique();
            e.HasIndex(x => x.UserId);
            e.Property(x => x.Endpoint).HasMaxLength(1000);
            e.Property(x => x.P256dh).HasMaxLength(200);
            e.Property(x => x.Auth).HasMaxLength(100);
        });

        b.Entity<ServerSecret>(e =>
        {
            e.HasKey(x => x.Name);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.ValueProtected).HasMaxLength(4000);
        });

        b.Entity<PaperclipLink>(e =>
        {
            e.HasIndex(x => x.TenantId).IsUnique();
            e.Property(x => x.BaseUrl).HasMaxLength(300);
            e.Property(x => x.KeyProtected).HasMaxLength(2000);
            e.Property(x => x.CompanyId).HasMaxLength(64);
            e.Property(x => x.CompanyName).HasMaxLength(200);
        });

        b.Entity<Office>(e =>
        {
            e.HasIndex(x => x.TenantId);
            e.Property(x => x.Name).HasMaxLength(120);
            e.HasMany(x => x.Rooms).WithOne().HasForeignKey(r => r.OfficeId);
        });

        b.Entity<Room>(e =>
        {
            e.HasIndex(x => x.OwnerUserId);
            e.HasIndex(x => x.LiveKitRoomName).IsUnique();
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.LiveKitRoomName).HasMaxLength(100);
        });

        b.Entity<PresenceLog>(e => e.HasIndex(x => new { x.UserId, x.From }));

        b.Entity<Knock>(e =>
        {
            e.HasIndex(x => new { x.Status, x.ToUserId });
            e.Property(x => x.Reason).HasMaxLength(Knock.MaxReasonLength);
            e.Ignore(x => x.IsOpen);
        });

        b.Entity<CallSession>(e =>
        {
            e.HasIndex(x => new { x.LiveKitRoomName, x.EndedAt });
            e.HasIndex(x => x.ExternalProjectId);
            e.Property(x => x.LiveKitRoomName).HasMaxLength(100);
            e.Property(x => x.ExternalProjectId).HasMaxLength(128);
            e.HasMany(x => x.Participants).WithOne().HasForeignKey(p => p.CallSessionId);
        });

        b.Entity<ChatMessage>(e =>
        {
            e.HasIndex(x => new { x.TenantId, x.ChannelType, x.ChannelId, x.CreatedAt });
            e.Property(x => x.ChannelId).HasMaxLength(80);
            e.Property(x => x.Body).HasMaxLength(4000);
        });

        b.Entity<WebhookSubscription>(e =>
        {
            e.HasIndex(x => x.TenantId);
            e.Property(x => x.Url).HasMaxLength(500);
            e.Property(x => x.Events).HasMaxLength(500);
            e.Property(x => x.Secret).HasMaxLength(200);
        });

        b.Entity<ApiClient>(e =>
        {
            e.HasIndex(x => x.KeyHash).IsUnique();
            e.Property(x => x.KeyHash).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(120);
        });

        b.Entity<DecorItem>(e =>
        {
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Variants).HasMaxLength(300);
            e.Ignore(x => x.VariantList);
        });

        b.Entity<RoomDecor>(e =>
        {
            e.HasIndex(x => new { x.RoomId, x.SlotType, x.SlotIndex }).IsUnique();
            e.Property(x => x.DecorItemKey).HasMaxLength(64);
            e.Property(x => x.Variant).HasMaxLength(40);
            e.Property(x => x.LinkUrl).HasMaxLength(500);
            e.Property(x => x.Label).HasMaxLength(40);
        });

        b.Entity<RoomTheme>(e =>
        {
            e.HasKey(x => x.RoomId);
            e.Property(x => x.WallColor).HasMaxLength(7);
            e.Property(x => x.Wallpaper).HasMaxLength(40);
            e.Property(x => x.FloorType).HasMaxLength(20);
        });

        b.Entity<Asset>(e =>
        {
            e.HasIndex(x => x.TenantId);
            e.Property(x => x.Url).HasMaxLength(500);
            e.Property(x => x.ContentType).HasMaxLength(50);
        });

        // PostgreSQL stores DateTimeOffset as "timestamp with time zone", which only accepts UTC values.
        if (Database.ProviderName == "Npgsql.EntityFrameworkCore.PostgreSQL")
        {
            foreach (var entity in b.Model.GetEntityTypes())
            foreach (var property in entity.GetProperties()
                         .Where(p => p.ClrType == typeof(DateTimeOffset) || p.ClrType == typeof(DateTimeOffset?)))
            {
                property.SetValueConverter(property.ClrType == typeof(DateTimeOffset)
                    ? new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTimeOffset, DateTimeOffset>(
                        v => v.ToUniversalTime(), v => v)
                    : new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTimeOffset?, DateTimeOffset?>(
                        v => v.HasValue ? v.Value.ToUniversalTime() : null, v => v));
            }
        }

        // SQLite can't order or compare DateTimeOffset natively; store as UTC ticks there.
        if (Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            foreach (var entity in b.Model.GetEntityTypes())
            foreach (var property in entity.GetProperties()
                         .Where(p => p.ClrType == typeof(DateTimeOffset) || p.ClrType == typeof(DateTimeOffset?)))
            {
                property.SetValueConverter(property.ClrType == typeof(DateTimeOffset)
                    ? new Microsoft.EntityFrameworkCore.Storage.ValueConversion.DateTimeOffsetToBinaryConverter()
                    : new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTimeOffset?, long?>(
                        v => v.HasValue ? v.Value.ToUniversalTime().Ticks : null,
                        v => v.HasValue ? new DateTimeOffset(v.Value, TimeSpan.Zero) : null));
            }
        }
    }
}
