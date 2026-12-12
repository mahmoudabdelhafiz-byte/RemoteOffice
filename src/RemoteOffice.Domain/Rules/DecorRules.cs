using RemoteOffice.Domain.Entities;

namespace RemoteOffice.Domain.Rules;

public record DecorPlacement(string ItemKey, SlotType SlotType, int SlotIndex, int Rotation, string? Variant,
    Guid? AssetId, string? LinkUrl, string? Label);

public static class DecorRules
{
    public const int MaxLabelLength = 40;
    private static readonly string[] Floors = ["wood", "carpet", "tiles", "concrete"];

    /// <summary>Validates a full room layout against the catalog. Returns a list of problems (empty = valid).</summary>
    public static IReadOnlyList<string> Validate(IEnumerable<DecorPlacement> placements, IReadOnlyDictionary<string, DecorItem> catalog,
        bool uploadsAllowed)
    {
        var errors = new List<string>();
        var used = new HashSet<(SlotType, int)>();

        foreach (var p in placements)
        {
            if (!catalog.TryGetValue(p.ItemKey, out var item) || !item.IsEnabled)
            {
                errors.Add($"Item '{p.ItemKey}' is not available.");
                continue;
            }
            if (item.SlotType != p.SlotType)
                errors.Add($"'{item.Name}' goes on a {item.SlotType.ToString().ToLowerInvariant()} slot.");
            if (p.SlotIndex < 0 || p.SlotIndex >= RoomSlots.CountFor(p.SlotType))
                errors.Add($"Slot {p.SlotIndex} does not exist for {p.SlotType}.");
            if (!used.Add((p.SlotType, p.SlotIndex)))
                errors.Add($"Two items are in the same {p.SlotType} slot {p.SlotIndex}.");
            if (p.Rotation is not (0 or 90 or 180 or 270))
                errors.Add("Rotation must be 0, 90, 180 or 270.");
            if (p.Variant is not null && item.VariantList.Count > 0 && !item.VariantList.Contains(p.Variant))
                errors.Add($"'{p.Variant}' is not a colour option for '{item.Name}'.");
            if (p.AssetId is not null && (!item.AcceptsImage || !uploadsAllowed))
                errors.Add($"'{item.Name}' can't show an image.");
            if (p.LinkUrl is not null && (!item.AcceptsLink || !IsSafeLink(p.LinkUrl)))
                errors.Add($"Links must be https and only on library items.");
            if (p.Label is { Length: > MaxLabelLength })
                errors.Add($"Labels can be at most {MaxLabelLength} characters.");
        }
        return errors;
    }

    public static bool IsSafeLink(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    public static bool IsValidColor(string color) =>
        color.Length == 7 && color[0] == '#' && color[1..].All(Uri.IsHexDigit);

    public static bool IsValidFloor(string floor) => Floors.Contains(floor);
}
