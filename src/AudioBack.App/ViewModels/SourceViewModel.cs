using AudioBack.App.Services;
using AudioBack.Core.Audio;
using AudioBack.Windows.Devices;
using AudioBack.Windows.Wasapi;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AudioBack.App.ViewModels;

public sealed record DeviceChoice(string? Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>One capture lane of the dashboard.</summary>
public sealed partial class SourceViewModel(AudioService audio, TrackKind track) : ObservableObject
{
    private IReadOnlyList<DeviceChoice> _devices = [];
    private DeviceChoice? _selected;
    private string _message = "";
    private string _level = "–";
    private double _meter;
    private double _db = -60;
    private bool _lost;
    private bool _refreshing;

    public TrackKind Track { get; } = track;
    public string Name { get; } = Text.Get(track == TrackKind.Microphone ? "Microphone" : "SystemAudio");

    public bool Enabled
    {
        get => audio.IsEnabled(Track);
        set
        {
            if (value == Enabled) return;
            audio.Update(Track == TrackKind.Microphone
                ? audio.Settings with { MicrophoneEnabled = value }
                : audio.Settings with { SystemEnabled = value });
            OnPropertyChanged();
        }
    }

    public IReadOnlyList<DeviceChoice> Devices { get => _devices; private set => SetProperty(ref _devices, value); }

    public DeviceChoice? Selected
    {
        get => _selected;
        set
        {
            // The list control clears its selection while the items are being replaced.
            if (_refreshing || value is null || !SetProperty(ref _selected, value)) return;
            if (value.Id == audio.DeviceId(Track)) return;
            audio.Update(Track == TrackKind.Microphone
                ? audio.Settings with { MicrophoneId = value.Id }
                : audio.Settings with { SystemDeviceId = value.Id });
        }
    }

    public string Message { get => _message; private set => SetProperty(ref _message, value); }
    public string Level { get => _level; private set => SetProperty(ref _level, value); }
    public double Meter { get => _meter; private set => SetProperty(ref _meter, value); }
    public bool Lost { get => _lost; private set => SetProperty(ref _lost, value); }

    public void Retry() => audio.Retry(Track);

    public void RefreshDevices()
    {
        IReadOnlyList<AudioDevice> found = AudioDevices.List(Track);
        string? defaultName = found.FirstOrDefault(d => d.IsDefault)?.Name;
        List<DeviceChoice> choices =
        [
            new(null, defaultName is null ? Text.Get("DefaultDeviceNone") : Text.Get("DefaultDevice", defaultName)),
            .. found.Select(d => new DeviceChoice(d.Id, d.Name)),
        ];

        string? wanted = audio.DeviceId(Track);
        if (wanted is not null && found.All(d => d.Id != wanted))
            choices.Add(new(wanted, Text.Get("DisconnectedDevice")));
        if (choices.SequenceEqual(Devices)) return;

        _refreshing = true;
        Devices = choices;
        _selected = choices.First(c => c.Id == wanted);
        _refreshing = false;
        OnPropertyChanged(nameof(Selected));
    }

    /// <returns>The peak to draw.</returns>
    public float Refresh(bool paused)
    {
        float peak = audio.Engine.TakePeak(Track);
        SourceStatus status = audio.StatusOf(Track);
        Lost = Enabled && status.State == SourceState.Unavailable;
        Message = !Enabled ? Text.Get("SourceOff") : Lost ? status.Message ?? "" : "";

        bool live = Enabled && !paused && status.State == SourceState.Capturing;
        // Rises at once and falls at about 45 dB per second.
        _db = Math.Max(Math.Max(-60, 20 * Math.Log10(Math.Max(peak, 1e-6))), _db - 1.5);
        Meter = live ? Math.Clamp((_db + 60) / 60 * 100, 0, 100) : 0;
        Level = live ? Math.Round(_db).ToString("0") : "–";
        return live ? peak : 0;
    }
}
