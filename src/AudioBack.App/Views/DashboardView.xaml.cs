using AudioBack.App.Services;
using AudioBack.App.ViewModels;
using AudioBack.Core.Export;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.System;

namespace AudioBack.App.Views;

public sealed partial class DashboardView : UserControl
{
    private AudioService _audio = null!;
    private MediaPlayer? _player;
    private string? _playing;

    public DashboardView() => InitializeComponent();

    public MainViewModel Model { get; private set; } = null!;

    public event Action? SaveRequested;

    public void Attach(AudioService audio, MainViewModel model)
    {
        _audio = audio;
        Model = model;
        MicLane.Attach(model.Microphone);
        SystemLane.Attach(model.System);
        Bindings.Update();
    }

    public void Refresh(bool visible)
    {
        bool paused = _audio.Engine.IsPaused;
        MicLane.Refresh(paused, visible);
        SystemLane.Refresh(paused, visible);
        if (!visible) return;

        Brush color = (Model.State switch
        {
            CaptureState.Listening => AccentProbe,
            CaptureState.Unavailable => WarnProbe,
            _ => SubProbe,
        }).Background;
        Dot.Stroke = color;
        Dot.Fill = Model.State is CaptureState.Listening or CaptureState.Unavailable ? color : null;
        ShortcutText.Text = string.Join(" + ", _audio.Settings.Shortcut.Parts);
        NoClips.Visibility = Model.Recent.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public void StopPlayback()
    {
        _player?.Dispose();
        _player = null;
        _playing = null;
    }

    private void OnPause(object sender, RoutedEventArgs e) => _audio.TogglePause();

    private void OnSave(object sender, RoutedEventArgs e) => SaveRequested?.Invoke();

    // A second click on the same clip stops it.
    private void OnPlay(object sender, RoutedEventArgs e)
    {
        var path = (string)((Button)sender).Tag;
        bool stop = _playing == path && _player?.PlaybackSession.PlaybackState == MediaPlaybackState.Playing;
        StopPlayback();
        if (stop || !File.Exists(path)) return;
        _playing = path;
        _player = new MediaPlayer { Source = MediaSource.CreateFromUri(new Uri(path)) };
        _player.Play();
    }

    private async void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        string directory = ClipSaver.Directory(_audio.Settings);
        try
        {
            Directory.CreateDirectory(directory);
            await Launcher.LaunchFolderPathAsync(directory);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Model.Notice = Text.Get("SaveFailed", error.Message);
        }
    }
}
