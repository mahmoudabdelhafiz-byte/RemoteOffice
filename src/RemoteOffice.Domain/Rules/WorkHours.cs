namespace RemoteOffice.Domain.Entities;

/// <summary>A member's working hours in their own time zone.</summary>
public readonly record struct WorkHours(TimeOnly Start, TimeOnly End, int DaysMask, string TimeZoneId)
{
    public const int SundayToThursday = 0b0011111;  // Sun..Thu (Saudi Arabia, Egypt)
    public const int MondayToFriday = 0b0111110;    // Mon..Fri
    public const int EveryDay = 0b1111111;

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
