using System.Globalization;

namespace SpotifyPlayer.Core;

public static class Format
{
    /// <summary>3:07, or 1:02:03 past an hour.</summary>
    public static string Time(int ms)
    {
        var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return t.TotalHours >= 1
            ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
            : $"{t.Minutes}:{t.Seconds:00}";
    }

    /// <summary>Parses "90", "1:30" or "1:02:03" as a position. Null if it isn't one.</summary>
    public static int? ParseTime(string text)
    {
        var parts = text.Trim().Split(':');
        if (parts.Length is 0 or > 3)
            return null;
        long seconds = 0;
        foreach (var p in parts)
        {
            if (!int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                return null;
            seconds = seconds * 60 + n;
        }
        return (int)Math.Min(seconds * 1000, int.MaxValue);
    }

    public static string Songs(int count) => count == 1 ? "1 song" : $"{count:N0} songs";
}
