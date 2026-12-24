using Microsoft.Windows.ApplicationModel.Resources;

namespace AudioBack.App.Services;

/// <summary>Strings from Strings/en-US/Resources.resw, and the formatting built on them.</summary>
public static class Text
{
    private static readonly ResourceLoader Loader = new();

    public static string Get(string key, params object[] args)
    {
        string value = Loader.GetString(key);
        return args.Length == 0 ? value : string.Format(value, args);
    }

    public static string Duration(TimeSpan time)
    {
        double seconds = Math.Round(time.TotalSeconds);
        if (seconds < 60) return Get("Seconds", seconds);
        if (seconds == 60) return Get("OneMinute");
        return Get("Minutes", Math.Round(seconds / 60, 2));
    }

    public static string Clock(TimeSpan time) =>
        time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");

    public static string When(DateTime when) =>
        when.Date == DateTime.Today ? Get("Today", when.ToString("HH:mm"))
        : when.Date == DateTime.Today.AddDays(-1) ? Get("Yesterday", when.ToString("HH:mm"))
        : when.ToString("d MMM yyyy, HH:mm", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
}
