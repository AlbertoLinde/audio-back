using AudioBack.App.Services;
using AudioBack.Core.Export;
using AudioBack.Core.Library;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AudioBack.App.ViewModels;

public sealed record ClipRow(string Path, string Name, string Length, string When);

public enum CaptureState
{
    Listening,
    Paused,
    Unavailable,
    Off,
}

public sealed partial class MainViewModel(AudioService audio) : ObservableObject
{
    private CaptureState _state;
    private string _title = "", _subtitle = "", _buffer = "", _memory = "", _saveLabel = "", _pauseLabel = "", _notice = "";
    private IReadOnlyList<ClipRow> _recent = [];
    private bool _saving;

    public SourceViewModel Microphone { get; } = new(audio, Core.Audio.TrackKind.Microphone);
    public SourceViewModel System { get; } = new(audio, Core.Audio.TrackKind.System);

    public CaptureState State { get => _state; private set => SetProperty(ref _state, value); }
    public string Title { get => _title; private set => SetProperty(ref _title, value); }
    public string Subtitle { get => _subtitle; private set => SetProperty(ref _subtitle, value); }
    public string Buffer { get => _buffer; private set => SetProperty(ref _buffer, value); }
    public string Memory { get => _memory; private set => SetProperty(ref _memory, value); }
    public string SaveLabel { get => _saveLabel; private set => SetProperty(ref _saveLabel, value); }
    public string PauseLabel { get => _pauseLabel; private set => SetProperty(ref _pauseLabel, value); }
    public string Notice { get => _notice; set => SetProperty(ref _notice, value); }
    public IReadOnlyList<ClipRow> Recent { get => _recent; private set => SetProperty(ref _recent, value); }
    public bool CanSave => !_saving;

    public void RefreshStatus()
    {
        var status = audio.Engine.GetStatus();
        bool anyOn = Microphone.Enabled || System.Enabled;
        State = status.Paused ? CaptureState.Paused
            : !anyOn ? CaptureState.Off
            : Microphone.Lost || System.Lost ? CaptureState.Unavailable
            : CaptureState.Listening;

        string length = Text.Duration(status.Capacity);
        Title = Text.Get("Title" + State);
        Subtitle = Text.Get("Subtitle" + State, length);
        PauseLabel = Text.Get(status.Paused ? "Start" : "Pause");
        Buffer = status.Buffered >= status.Capacity - TimeSpan.FromSeconds(1)
            ? length
            : Text.Get("BufferOf", Text.Clock(status.Buffered), length);
        Memory = $"{status.BufferBytes / 1e6:0.#} MB";
        SaveLabel = Text.Get("SaveLast", status.Buffered >= status.Capacity - TimeSpan.FromSeconds(1) ? length : Text.Clock(status.Buffered));
    }

    public void RefreshClips()
    {
        Recent = ClipFiles.Recent(ClipSaver.Directory(audio.Settings), 3)
            .Select(c => new ClipRow(c.Path, c.Name, Text.Clock(c.Duration), Text.When(c.Created)))
            .ToList();
    }

    /// <returns>Title and body to show as a notification.</returns>
    public async Task<(string Title, string Body)?> SaveAsync()
    {
        if (_saving) return null;
        _saving = true;
        OnPropertyChanged(nameof(CanSave));
        try
        {
            var files = await audio.SaveAsync();
            RefreshClips();
            Notice = Text.Get("Saved", Path.GetFileName(files[0]));
            return (Text.Get("SavedTitle"), string.Join(Environment.NewLine, files.Select(Path.GetFileName)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or global::System.Runtime.InteropServices.COMException)
        {
            Log.Write(e);
            Notice = Text.Get("SaveFailed", e.Message);
            return (Text.Get("SaveFailedTitle"), e.Message);
        }
        finally
        {
            _saving = false;
            OnPropertyChanged(nameof(CanSave));
        }
    }
}
