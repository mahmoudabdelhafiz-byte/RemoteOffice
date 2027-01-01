namespace RemoteOffice.Domain.Entities;

/// <summary>A member's working hours in their own time zone.</summary>
public readonly record struct WorkHours(TimeOnly Start, TimeOnly End, int DaysMask, string TimeZoneId)
{
    public const int SundayToThursday = 0b0011111;  // Sun..Thu (Saudi Arabia, Egypt)
    public const int MondayToFriday = 0b0111110;    // Mon..Fri
    public const int EveryDay = 0b1111111;

    /// <summary>
    /// Reads work hours as people enter them: "HH:mm" times and days 0 (Sunday) to 6 (Saturday). Start and end must
    /// differ (an end before the start is a night shift) and at least one day is needed.
    /// </summary>
    public static bool TryParse(string? start, string? end, IEnumerable<int>? days, out TimeOnly startTime, out TimeOnly endTime, out int mask)
    {
        mask = 0;
        endTime = default;
        var ok = TimeOnly.TryParseExact(start ?? "", "HH:mm", out startTime) & TimeOnly.TryParseExact(end ?? "", "HH:mm", out endTime);
        foreach (var d in days ?? [])
        {
            if (d is < 0 or > 6) return false;
            mask |= 1 << d;
        }
        return ok && startTime != endTime && mask != 0;
    }

    /// <summary>The days in a stored mask, 0 (Sunday) to 6 (Saturday).</summary>
    public static int[] DaysOf(int mask) => Enumerable.Range(0, 7).Where(d => (mask & (1 << d)) != 0).ToArray();

    public bool IsWorkingAt(DateTimeOffset utcNow)
    {
        var local = TimeZoneInfo.ConvertTime(utcNow, ResolveZone(TimeZoneId));
        var dayBit = 1 << (int)local.DayOfWeek;
        if ((DaysMask & dayBit) == 0) return false;

        var time = TimeOnly.FromDateTime(local.DateTime);
        // Supports shifts that pass midnight, e.g. 22:00 - 06:00.
        return Start <= End
            ? time >= Start && time < End
            : time >= Start || time < End;
    }

    public DateTimeOffset LocalTime(DateTimeOffset utcNow) =>
        TimeZoneInfo.ConvertTime(utcNow, ResolveZone(TimeZoneId));

    public static TimeZoneInfo ResolveZone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return TimeZoneInfo.Utc;
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.Utc; }
        catch (InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
    }
}
