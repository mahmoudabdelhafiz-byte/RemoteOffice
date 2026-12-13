using RemoteOffice.Domain.Entities;

namespace RemoteOffice.Infrastructure.Persistence;

/// <summary>The global decoration catalog (v1). Keys match the sprites in web/src/features/decor/sprites.tsx.</summary>
public static class DecorCatalog
{
    private const string Pots = "terracotta,white,charcoal,sage";
    private const string Woods = "oak,walnut,white,black";
    private const string Fabrics = "grey,navy,olive,rust";

    public static IReadOnlyList<DecorItem> Items { get; } =
    [
        // Plants (floor + desk)
        Item("plant-monstera", DecorCategory.Plants, "Monstera", SlotType.Floor, Pots),
        Item("plant-snake", DecorCategory.Plants, "Snake plant", SlotType.Floor, Pots),
        Item("plant-fiddle", DecorCategory.Plants, "Fiddle-leaf fig", SlotType.Floor, Pots),
        Item("plant-cactus", DecorCategory.Plants, "Cactus", SlotType.Desk, Pots),
        Item("plant-bonsai", DecorCategory.Plants, "Bonsai", SlotType.Desk, Pots),
        Item("plant-flowers", DecorCategory.Plants, "Flower vase", SlotType.Desk, "red,yellow,white,purple"),
        Item("plant-hanging", DecorCategory.Plants, "Hanging plant", SlotType.Wall, Pots),

        // Library
        Item("library-shelf-tall", DecorCategory.Library, "Tall bookshelf", SlotType.Floor, Woods, link: true, label: true),
        Item("library-shelf-small", DecorCategory.Library, "Small bookshelf", SlotType.Floor, Woods, link: true, label: true),
        Item("library-wall-shelf", DecorCategory.Library, "Wall shelf with books", SlotType.Wall, Woods, link: true, label: true),
        Item("library-book-stack", DecorCategory.Library, "Book stack", SlotType.Desk, "", link: true, label: true),
        Item("library-reading-lamp", DecorCategory.Library, "Reading lamp", SlotType.Floor, "brass,black,white"),

        // Wall art
        Item("art-frame", DecorCategory.WallArt, "Picture frame", SlotType.Wall, "black,white,oak,gold", image: true, label: true),
        Item("art-poster", DecorCategory.WallArt, "Poster frame", SlotType.Wall, "black,white,oak", image: true),
        Item("art-certificate", DecorCategory.WallArt, "Certificate frame", SlotType.Wall, "gold,black", image: true, label: true),
        Item("art-world-map", DecorCategory.WallArt, "World map", SlotType.Wall, ""),
        Item("art-whiteboard", DecorCategory.WallArt, "Whiteboard", SlotType.Wall, "", label: true),
        Item("art-clock", DecorCategory.WallArt, "Wall clock", SlotType.Wall, "black,white,oak"),
        Item("art-company-logo", DecorCategory.WallArt, "Company logo", SlotType.Wall, "black,white,oak,gold"),

        // Furniture
        Item("furniture-desk", DecorCategory.Furniture, "Desk", SlotType.Floor, Woods),
        Item("furniture-chair", DecorCategory.Furniture, "Office chair", SlotType.Floor, Fabrics),
        Item("furniture-sofa", DecorCategory.Furniture, "Sofa", SlotType.Floor, Fabrics),
        Item("furniture-rug", DecorCategory.Furniture, "Rug", SlotType.Floor, "sand,terracotta,navy,green"),
        Item("furniture-side-table", DecorCategory.Furniture, "Side table", SlotType.Floor, Woods),
        Item("furniture-coffee", DecorCategory.Furniture, "Coffee machine", SlotType.Desk, "silver,black,red"),
        Item("furniture-lamp", DecorCategory.Furniture, "Desk lamp", SlotType.Desk, "black,white,brass"),

        // Window views
        Item("window-city", DecorCategory.WindowView, "City skyline", SlotType.Window, ""),
        Item("window-sea", DecorCategory.WindowView, "Sea", SlotType.Window, ""),
        Item("window-port", DecorCategory.WindowView, "Port at night", SlotType.Window, ""),
        Item("window-desert", DecorCategory.WindowView, "Desert", SlotType.Window, ""),
        Item("window-mountains", DecorCategory.WindowView, "Mountains", SlotType.Window, ""),

        // Personal
        Item("personal-nameplate", DecorCategory.Personal, "Name plate", SlotType.Desk, "brass,silver,wood", label: true),
        Item("personal-flag", DecorCategory.Personal, "Desk flag", SlotType.Desk, "", label: true),
        Item("personal-trophy", DecorCategory.Personal, "Trophy", SlotType.Desk, "gold,silver,bronze", label: true),
        Item("personal-headphones", DecorCategory.Personal, "Headphones", SlotType.Desk, "black,white,red"),
        Item("personal-pet-bed", DecorCategory.Personal, "Pet bed", SlotType.Floor, "grey,brown,blue"),
    ];

    private static DecorItem Item(string key, DecorCategory category, string name, SlotType slot, string variants,
        bool image = false, bool link = false, bool label = false) => new()
    {
        Key = key,
        Category = category,
        Name = name,
        SlotType = slot,
        Variants = variants,
        AcceptsImage = image,
        AcceptsLink = link,
        AcceptsLabel = label,
    };
}
