using System.Text.Json;
using AudioBack.Core.Export;

namespace AudioBack.Core.Configuration;

public enum AppTheme
{
    System,
    Light,
    Dark,
}

public sealed record Settings
{
    public static readonly TimeSpan MinimumBuffer = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan MaximumBuffer = TimeSpan.FromMinutes(120);

    public int BufferSeconds { get; init; } = 300;
    public bool MicrophoneEnabled { get; init; } = true;
    public bool SystemEnabled { get; init; } = true;

    /// <summary>Null follows the Windows default device.</summary>
    public string? MicrophoneId { get; init; }

    public string? SystemDeviceId { get; init; }
    public ExportTracks Tracks { get; init; } = ExportTracks.Combined;

    public AudioFileFormat Format { get; init; } = AudioFileFormat.Mp3;
    public int Mp3Kbps { get; init; } = 192;

    /// <summary>Null uses the Music folder.</summary>
    public string? OutputDirectory { get; init; }

    public Hotkey Shortcut { get; init; } = Hotkey.Default;
    public AppTheme Theme { get; init; } = AppTheme.System;
    public bool OnboardingDone { get; init; }
    public bool MinimizeToTray { get; init; } = true;

    /// <summary>Ask GitHub at startup and once a day whether there is a newer version.</summary>
    public bool CheckForUpdates { get; init; } = true;

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Name, "settings.json");

    public static Settings Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new Settings();
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? new Settings();
            double seconds = Math.Clamp(settings.BufferSeconds, MinimumBuffer.TotalSeconds, MaximumBuffer.TotalSeconds);
            return settings with
            {
                BufferSeconds = (int)seconds,
                Format = Enum.IsDefined(settings.Format) ? settings.Format : AudioFileFormat.Mp3,
                Mp3Kbps = AudioFileFormats.Mp3Bitrates.Contains(settings.Mp3Kbps) ? settings.Mp3Kbps : 192,
                Shortcut = settings.Shortcut is { } shortcut && (shortcut.IsValid || shortcut == Hotkey.None) ? shortcut : Hotkey.Default,
            };
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new Settings();
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, path, overwrite: true);
    }
}
