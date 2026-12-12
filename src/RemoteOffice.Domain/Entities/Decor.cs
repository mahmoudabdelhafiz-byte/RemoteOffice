namespace RemoteOffice.Domain.Entities;

/// <summary>A catalog item a member can place in their room.</summary>
public class DecorItem
{
    /// <summary>Stable key, also used by the web client to pick the sprite (e.g. "plant-monstera").</summary>
    public string Key { get; set; } = "";
    /// <summary>Null for the global catalog; set for company-branded items.</summary>
    public Guid? TenantId { get; set; }
    public DecorCategory Category { get; set; }
    public string Name { get; set; } = "";
    public SlotType SlotType { get; set; }
    /// <summary>Comma-separated colour variants, e.g. "terracotta,white,black". Empty = no variants.</summary>
    public string Variants { get; set; } = "";
    public bool AcceptsImage { get; set; }
    public bool AcceptsLink { get; set; }
    public bool AcceptsLabel { get; set; }
    public bool IsEnabled { get; set; } = true;

    public IReadOnlyList<string> VariantList =>
        Variants.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}

/// <summary>One item placed in a room slot.</summary>
public class RoomDecor
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RoomId { get; set; }
    public string DecorItemKey { get; set; } = "";
    public SlotType SlotType { get; set; }
    public int SlotIndex { get; set; }
    public int Rotation { get; set; }
    public string? Variant { get; set; }
    public Guid? AssetId { get; set; }
    public string? LinkUrl { get; set; }
    public string? Label { get; set; }
}

public class RoomTheme
{
    public Guid RoomId { get; set; }
    public string WallColor { get; set; } = "#f4efe6";
    public string? Wallpaper { get; set; }
    public string FloorType { get; set; } = "wood";
}

public class Asset
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid OwnerUserId { get; set; }
    public string Url { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public bool Removed { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Fixed number of slots per room so every room renders the same size.</summary>
public static class RoomSlots
{
    public static int CountFor(SlotType type) => type switch
    {
        SlotType.Wall => 4,
        SlotType.Floor => 6,
        SlotType.Desk => 2,
        SlotType.Window => 1,
        _ => 0,
    };
}
