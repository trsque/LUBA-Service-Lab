namespace LubaLinkInspector;

internal static class DurationTextFormatter
{
    public static string Format(TimeSpan value)
    {
        var span = value < TimeSpan.Zero ? TimeSpan.Zero : value;
        return $"{(int)span.TotalHours:00}:{span.Minutes:00}:{span.Seconds:00}";
    }

    public static string FormatSeconds(double seconds) =>
        Format(TimeSpan.FromSeconds(Math.Max(0, seconds)));
}
