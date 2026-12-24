using AudioBack.Core.Audio;
using AudioBack.Core.Capture;
using AudioBack.Core.Configuration;
using AudioBack.Core.Export;
using AudioBack.Windows.Encoding;
using AudioBack.Windows.Wasapi;

namespace AudioBack.App.Services;

/// <summary>The running engine, its sources and the persisted settings.</summary>
public sealed class AudioService : IDisposable
{
    private readonly WasapiCaptureSource?[] _sources = new WasapiCaptureSource?[Internal.TrackCount];

    public AudioService()
    {
        Settings = Settings.Load(Settings.DefaultPath);
        Engine = new CaptureEngine(TimeSpan.FromSeconds(Settings.BufferSeconds));
        Engine.Start();
        foreach (TrackKind track in Enum.GetValues<TrackKind>()) Restart(track);
    }

    public Settings Settings { get; private set; }
    public CaptureEngine Engine { get; }

    public bool IsEnabled(TrackKind track) => track == TrackKind.Microphone ? Settings.MicrophoneEnabled : Settings.SystemEnabled;

    public string? DeviceId(TrackKind track) => track == TrackKind.Microphone ? Settings.MicrophoneId : Settings.SystemDeviceId;

    public SourceStatus StatusOf(TrackKind track) => _sources[(int)track]?.Status ?? new SourceStatus(SourceState.Stopped);

    public void Update(Settings settings)
    {
        Settings previous = Settings;
        Settings = settings;
        if (previous.BufferSeconds != settings.BufferSeconds)
            Engine.Capacity = TimeSpan.FromSeconds(settings.BufferSeconds);
        if (previous.MicrophoneEnabled != settings.MicrophoneEnabled || previous.MicrophoneId != settings.MicrophoneId)
            Restart(TrackKind.Microphone);
        if (previous.SystemEnabled != settings.SystemEnabled || previous.SystemDeviceId != settings.SystemDeviceId)
            Restart(TrackKind.System);

        try
        {
            settings.Save(Settings.DefaultPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write(e);
        }
    }

    public void Retry(TrackKind track) => Restart(track);

    public void TogglePause()
    {
        if (Engine.IsPaused) Engine.Resume();
        else Engine.Pause();
    }

    /// <summary>Snapshots now, then writes the files in the background.</summary>
    public async Task<IReadOnlyList<string>> SaveAsync()
    {
        var snapshot = Engine.CreateSnapshot();
        Settings settings = Settings;
        try
        {
            return await Task.Run(() => ClipSaver.Save(snapshot, settings, DateTime.Now, new WindowsAudioEncoder()));
        }
        finally
        {
            snapshot.Dispose();
        }
    }

    public void Dispose()
    {
        foreach (WasapiCaptureSource? source in _sources) source?.Dispose();
        Engine.Dispose();
    }

    private void Restart(TrackKind track)
    {
        _sources[(int)track]?.Dispose();
        _sources[(int)track] = null;
        if (!IsEnabled(track)) return;

        var source = new WasapiCaptureSource(track, DeviceId(track), Engine.Post);
        source.Start();
        _sources[(int)track] = source;
    }
}
