namespace RemoteOffice.Domain.Rules;

/// <summary>
/// Checks a company's colours so the office stays readable whatever brand is chosen.
/// Status colours (door open, focus, away, in a call) are not brandable: they carry meaning.
/// </summary>
public static class BrandingRules
{
    public const int MaxNameLength = 80;

    /// <summary>Text colour used on the floor and in panels.</summary>
    private const string Ink = "#1f2a33";

    public static IReadOnlyList<string> Validate(string companyName, string officeName, string primary, string walls, string background)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(companyName) || companyName.Trim().Length > MaxNameLength)
            errors.Add($"Company name must be 1-{MaxNameLength} characters.");
        if (string.IsNullOrWhiteSpace(officeName) || officeName.Trim().Length > MaxNameLength)
            errors.Add($"Office name must be 1-{MaxNameLength} characters.");

        foreach (var (label, value) in new[] { ("Brand colour", primary), ("Wall colour", walls), ("Background colour", background) })
            if (!DecorRules.IsValidColor(value)) errors.Add($"{label} must look like #aabbcc.");
        if (errors.Count > 0) return errors;

        if (Contrast(background, Ink) < 7)
            errors.Add("Background colour is too dark for text to read on it. Choose a lighter colour.");
        if (Contrast(walls, background) < 3)
            errors.Add("Wall colour is too close to the background. Choose a darker wall colour so rooms stand out.");
        return errors;
    }

    /// <summary>Black or white, whichever reads better on the colour.</summary>
    public static string TextOn(string hex) => Contrast(hex, "#ffffff") >= Contrast(hex, "#111111") ? "#ffffff" : "#111111";

    /// <summary>WCAG contrast ratio between two colours (1 to 21).</summary>
    public static double Contrast(string a, string b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    public static double Luminance(string hex)
    {
        static double Channel(string h, int start)
        {
            var c = Convert.ToInt32(h.Substring(start, 2), 16) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(hex, 1) + 0.7152 * Channel(hex, 3) + 0.0722 * Channel(hex, 5);
    }
}
