using System.Globalization;
using AudioBack.Cli;
using AudioBack.Core;
using AudioBack.Core.Configuration;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
for (int i = 0; i < args.Length; i++)
{
    if (!args[i].StartsWith("--", StringComparison.Ordinal)) continue;
    bool hasValue = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal);
    options[args[i][2..]] = hasValue ? args[++i] : "";
}

if (options.ContainsKey("help"))
{
    Console.WriteLine($"""
        {AppInfo.Name} {AppInfo.Version}

          AudioBack                      Interactive menu
          AudioBack --devices            List capture devices
          AudioBack --record SECONDS     Record, save one snapshot and exit
                    [--output DIR]       Folder for the saved files
                    [--tracks combined|microphoneonly|systemonly|separate]
                    [--format mp3|flac|wav]
        """);
    return 0;
}

var settings = Settings.Load(Settings.DefaultPath);
if (options.TryGetValue("output", out string? output)) settings = settings with { OutputDirectory = output };
if (options.TryGetValue("tracks", out string? tracks))
    settings = settings with { Tracks = Enum.Parse<AudioBack.Core.Export.ExportTracks>(tracks, ignoreCase: true) };

if (options.TryGetValue("format", out string? format))
    settings = settings with { Format = Enum.Parse<AudioBack.Core.Export.AudioFileFormat>(format, ignoreCase: true) };

if (options.ContainsKey("devices"))
{
    ConsoleApp.PrintDevices();
    return 0;
}

if (options.TryGetValue("record", out string? seconds))
    return ConsoleApp.RecordOnce(settings, TimeSpan.FromSeconds(double.Parse(seconds, CultureInfo.InvariantCulture)));

ConsoleApp.Menu(settings);
return 0;
