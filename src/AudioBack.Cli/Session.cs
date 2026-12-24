using AudioBack.Core;
using AudioBack.Core.Audio;
using AudioBack.Core.Capture;
using AudioBack.Core.Configuration;
using AudioBack.Core.Export;
using AudioBack.Windows.Encoding;
using AudioBack.Windows.Wasapi;

namespace AudioBack.Cli;

/// <summary>A running engine with its enabled sources.</summary>
internal sealed class Session : IDisposable
{
    private readonly Settings _settings;
    private readonly List<(TrackKind Track, WasapiCaptureSource Source)> _sources = [];

    public Session(Settings settings)
    {
        _settings = settings;
        Engine = new CaptureEngine(TimeSpan.FromSeconds(settings.BufferSeconds));
        Engine.Start();
        if (settings.MicrophoneEnabled) Add(TrackKind.Microphone, settings.MicrophoneId);
        if (settings.SystemEnabled) Add(TrackKind.System, settings.SystemDeviceId);
    }

    public CaptureEngine Engine { get; }

    public SourceStatus StatusOf(TrackKind track) =>
        _sources.FirstOrDefault(s => s.Track == track).Source?.Status ?? new SourceStatus(SourceState.Stopped);

    public static string OutputDirectory(Settings settings) => ClipSaver.Directory(settings);

    /// <returns>A summary of the saved clip.</returns>
    public string Save()
    {
        using var snapshot = Engine.CreateSnapshot();

        var files = ClipSaver.Save(snapshot, _settings, DateTime.Now, new WindowsAudioEncoder());
        return $"Saved {snapshot.Duration.TotalSeconds:F1} s: {string.Join(" | ", files)}";
    }

    public void Dispose()
    {
        foreach ((_, WasapiCaptureSource source) in _sources) source.Dispose();
        Engine.Dispose();
    }

    private void Add(TrackKind track, string? deviceId)
    {
        var source = new WasapiCaptureSource(track, deviceId, Engine.Post);
        source.Start();
        _sources.Add((track, source));
    }
}
