namespace RemoteOffice.Domain.Entities;

/// <summary>A customer company. Every other record belongs to exactly one tenant.</summary>
public class Tenant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Plan { get; set; } = "standard";
    public ConnectorType ConnectorType { get; set; } = ConnectorType.None;
    public bool AllowImageUploads { get; set; } = true;

    // Branding: shown across the whole office.
    public Guid? LogoAssetId { get; set; }
    /// <summary>Buttons, highlights and the top bar accent.</summary>
    public string PrimaryColor { get; set; } = "#1f2a33";
    /// <summary>Room walls on the floor plan.</summary>
    public string WallColor { get; set; } = "#26333d";
    /// <summary>Floor plan paper and hallways.</summary>
    public string BackgroundColor { get; set; } = "#e5e9e1";
}

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    /// <summary>Id of this person in the connected work tool (e.g. Unifyri).</summary>
    public string? ExternalId { get; set; }
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string? AvatarUrl { get; set; }
    public string? Title { get; set; }
    /// <summary>IANA time zone id, e.g. "Africa/Cairo".</summary>
    public string TimeZone { get; set; } = "UTC";
    public TimeOnly WorkStart { get; set; } = new(9, 0);
    public TimeOnly WorkEnd { get; set; } = new(18, 0);
    /// <summary>Working days as a bit mask, bit 0 = Sunday ... bit 6 = Saturday.</summary>
    public int WorkDays { get; set; } = WorkHours.SundayToThursday;
    public bool IsAdmin { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>An AI colleague (e.g. a ReachFits marketing employee): no sign-in; status and chat come from its service.</summary>
    public bool IsAgent { get; set; }
    public string? AgentBaseUrl { get; set; }
    /// <summary>The service key, encrypted with ASP.NET Data Protection. Never returned by the API.</summary>
    public string? AgentKeyProtected { get; set; }
    /// <summary>Set for an agent run in Paperclip: its agent id there. Its status and chat go through the tenant's <see cref="PaperclipLink"/>.</summary>
    public string? PaperclipAgentId { get; set; }

    public WorkHours GetWorkHours() => new(WorkStart, WorkEnd, WorkDays, TimeZone);

    /// <summary>Whether knocks follow the work hours. Off (the default): being online means being in the office.</summary>
    public bool UseWorkHours { get; set; }

    /// <summary>In the office as far as knocks go: always when work hours are off, otherwise within them.</summary>
    public bool IsInWorkHours(DateTimeOffset utcNow) => !UseWorkHours || GetWorkHours().IsWorkingAt(utcNow);
}

public class Office
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Name { get; set; } = "";
    public int Columns { get; set; } = 4;
    public List<Room> Rooms { get; set; } = new();
}

public class Room
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OfficeId { get; set; }
    public Guid TenantId { get; set; }
    public RoomType Type { get; set; }
    public string Name { get; set; } = "";
    public Guid? OwnerUserId { get; set; }
    public int Capacity { get; set; } = 1;
    /// <summary>Grid position on the floor plan.</summary>
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; } = 1;
    public int Height { get; set; } = 1;
    /// <summary>Meeting rooms can be closed: people must knock to join.</summary>
    public bool DoorClosed { get; set; }
    public string LiveKitRoomName { get; set; } = "";
    public int DecorVersion { get; set; }
}

public class PresenceLog
{
    public long Id { get; set; }
    public Guid UserId { get; set; }
    public PresenceStatus Status { get; set; }
    public DateTimeOffset From { get; set; }
    public DateTimeOffset? To { get; set; }
}

public class CallSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid? RoomId { get; set; }
    public string LiveKitRoomName { get; set; } = "";
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EndedAt { get; set; }
    public string? ExternalProjectId { get; set; }
    public List<CallParticipant> Participants { get; set; } = new();
}

public class CallParticipant
{
    public long Id { get; set; }
    public Guid CallSessionId { get; set; }
    public Guid UserId { get; set; }
    public DateTimeOffset JoinedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LeftAt { get; set; }
}

public class ChatMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public ChannelType ChannelType { get; set; }
    /// <summary>Lounge: office id. Room: room id. Direct: a stable id built from both user ids.</summary>
    public string ChannelId { get; set; } = "";
    public Guid SenderId { get; set; }
    public string Body { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EditedAt { get; set; }

    public static string DirectChannelId(Guid a, Guid b)
    {
        var (first, second) = a.CompareTo(b) <= 0 ? (a, b) : (b, a);
        return $"{first:N}-{second:N}";
    }
}

public class WebhookSubscription
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Url { get; set; } = "";
    /// <summary>Comma-separated event names, or "*" for all.</summary>
    public string Events { get; set; } = "*";
    public string Secret { get; set; } = "";
    public bool IsActive { get; set; } = true;

    public bool Wants(string eventName) =>
        IsActive && (Events == "*" || Events.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Contains(eventName, StringComparer.OrdinalIgnoreCase));
}

public class ApiClient
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Name { get; set; } = "";
    /// <summary>SHA-256 hash (hex) of the API key. The key itself is never stored.</summary>
    public string KeyHash { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

/// <summary>A tenant's connection to a Paperclip company: each of its agents gets an office.</summary>
public class PaperclipLink
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string BaseUrl { get; set; } = "";
    /// <summary>The Paperclip user API key, encrypted with ASP.NET Data Protection. Never returned by the API.</summary>
    public string KeyProtected { get; set; } = "";
    public string CompanyId { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public DateTimeOffset ConnectedAt { get; set; }
}

/// <summary>A browser (or installed app) that gets notifications for a person: its Web Push address and keys.</summary>
public class PushSubscription
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    /// <summary>The push service address the browser gave; unique.</summary>
    public string Endpoint { get; set; } = "";
    public string P256dh { get; set; } = "";
    public string Auth { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>A secret the server makes once and keeps (e.g. its Web Push key), encrypted with Data Protection.</summary>
public class ServerSecret
{
    public string Name { get; set; } = "";
    public string ValueProtected { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
