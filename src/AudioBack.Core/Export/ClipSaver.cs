using AudioBack.Core.Buffering;
using AudioBack.Core.Configuration;

namespace AudioBack.Core.Export;

/// <summary>Instant replay naming and default folder.</summary>
public static class ClipSaver
{
    public static string Directory(Settings settings) => settings.OutputDirectory
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), AppInfo.Name);

    public static IReadOnlyList<string> Save(AudioSnapshot snapshot, Settings settings, DateTime now)
    {
        string directory = Directory(settings);
        string stem = $"Replay {now:yyyy-MM-dd HH.mm.ss}";
        string name = stem;
        for (int n = 2; System.IO.Directory.Exists(directory) && System.IO.Directory.EnumerateFiles(directory, name + "*.wav").Any(); n++)
            name = $"{stem} ({n})";

        return WavExporter.Export(snapshot, directory, name, settings.Tracks);
    }
}
