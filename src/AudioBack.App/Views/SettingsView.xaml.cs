using AudioBack.Core;
using AudioBack.App.Services;
using AudioBack.Core.Audio;
using AudioBack.Core.Configuration;
using AudioBack.Core.Export;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.Storage.Pickers;
using Windows.System;

namespace AudioBack.App.Views;

public sealed partial class SettingsView : UserControl
{
    private static readonly int[] Presets = [15, 30, 60, 120, 300, 600, 900, 1800, 3600];
    private static readonly AudioFileFormat[] Formats = [AudioFileFormat.Mp3, AudioFileFormat.Flac, AudioFileFormat.Wav];

    private AudioService _audio = null!;
    private nint _window;
    private int _picked;
    private bool _custom;
    private bool _loading = true;
    private bool _waiting;

    public SettingsView()
    {
        InitializeComponent();
        KeyDown += OnKey;
    }

    /// <summary>Registers a shortcut, or returns false when it is taken.</summary>
    public Func<Hotkey, bool> TrySetHotkey { get; set; } = _ => false;

    public Action ReleaseHotkey { get; set; } = () => { };
    public event Action? SettingsChanged;

    public void Attach(AudioService audio, nint window)
    {
        _audio = audio;
        _window = window;
        _picked = audio.Settings.BufferSeconds;
        _custom = !Presets.Contains(_picked);
        if (_custom) Custom.Value = _picked / 60.0;

        foreach (int seconds in Presets.Append(0))
        {
            var button = new ToggleButton
            {
                Content = seconds == 0 ? Text.Get("Custom") : Text.Duration(TimeSpan.FromSeconds(seconds)),
                Tag = seconds,
                Margin = new Thickness(0, 0, 8, 8),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
            };
            button.Click += OnLength;
            Lengths.Children.Add(button);
        }

        Tracks.SelectedIndex = (int)audio.Settings.Tracks;
        Format.SelectedIndex = Array.IndexOf(Formats, audio.Settings.Format);
        foreach (int kbps in AudioFileFormats.Mp3Bitrates) Quality.Items.Add($"{kbps} kbps");
        Quality.SelectedIndex = AudioFileFormats.Mp3Bitrates.ToList().IndexOf(audio.Settings.Mp3Kbps);
        Theme.SelectedIndex = (int)audio.Settings.Theme;
        TraySwitch.IsOn = audio.Settings.MinimizeToTray;
        UpdatesSwitch.IsOn = audio.Settings.CheckForUpdates;
        VersionText.Text = Text.Get("InstalledVersion", AppInfo.Version);
        StartupSwitch.IsOn = Startup.IsEnabled;
        _loading = false;
        ShowBuffer();
        ShowShortcut();
        ShowFolder();
        ShowSize();
    }

    public Func<bool, Task<string>> CheckForUpdates { get; set; } = _ => Task.FromResult("");

    public void RefreshUpdates()
    {
        _loading = true;
        UpdatesSwitch.IsOn = _audio.Settings.CheckForUpdates;
        _loading = false;
    }

    private void OnUpdatesToggled(object sender, RoutedEventArgs e)
    {
        if (!_loading) _audio.Update(_audio.Settings with { CheckForUpdates = UpdatesSwitch.IsOn });
    }

    private async void OnCheckNow(object sender, RoutedEventArgs e)
    {
        UpdateNow.IsEnabled = false;
        VersionText.Text = await CheckForUpdates(true);
        UpdateNow.IsEnabled = true;
    }

    public void RefreshFolder() => ShowFolder();

    public void RefreshStartup()
    {
        _loading = true;
        StartupSwitch.IsOn = Startup.IsEnabled;
        _loading = false;
    }

    private void OnStartupToggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        Startup.Set(StartupSwitch.IsOn);
        RefreshStartup();
    }

    private static double Megabytes(int seconds) => Math.Round(seconds * (double)Internal.BytesPerSecond / 1e6, 1);

    private void ShowBuffer()
    {
        int current = _audio.Settings.BufferSeconds;
        foreach (ToggleButton button in Lengths.Children.Cast<ToggleButton>())
        {
            int seconds = (int)button.Tag;
            button.IsChecked = _custom ? seconds == 0 : seconds == _picked;
        }

        Custom.Visibility = _custom ? Visibility.Visible : Visibility.Collapsed;
        bool same = _picked == current;
        Estimate.Text = Text.Get(same ? "EstimateCurrent" : "Estimate", Text.Duration(TimeSpan.FromSeconds(_picked)), Megabytes(_picked));
        long free = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes - GC.GetGCMemoryInfo().MemoryLoadBytes;
        Compare.Text = (long)(Megabytes(_picked) * 2e6) > free ? Text.Get("LowMemory")
            : same ? Text.Get("CurrentBuffer")
            : Text.Get("Now", Text.Duration(TimeSpan.FromSeconds(current)), Megabytes(current));
        Apply.IsEnabled = !same;
    }

    private void OnLength(object sender, RoutedEventArgs e)
    {
        int seconds = (int)((ToggleButton)sender).Tag;
        _custom = seconds == 0;
        _picked = _custom ? CustomSeconds() : seconds;
        ShowBuffer();
    }

    private int CustomSeconds() => double.IsNaN(Custom.Value)
        ? _audio.Settings.BufferSeconds
        : (int)Math.Clamp(Math.Round(Custom.Value * 60), Settings.MinimumBuffer.TotalSeconds, Settings.MaximumBuffer.TotalSeconds);

    private void OnCustomChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_loading || !_custom) return;
        _picked = CustomSeconds();
        ShowBuffer();
    }

    private void OnApply(object sender, RoutedEventArgs e)
    {
        Save(_audio.Settings with { BufferSeconds = _picked });
        ShowSize();
        ShowBuffer();
    }

    private void OnClear(object sender, RoutedEventArgs e) => _audio.Engine.Clear();

    private void Save(Settings settings)
    {
        _audio.Update(settings);
        SettingsChanged?.Invoke();
    }

    private void ShowShortcut()
    {
        ShortcutText.Text = _waiting ? Text.Get("ShortcutPrompt") : ShortcutInput.Describe(_audio.Settings.Shortcut);
        RemoveShortcut.IsEnabled = !_waiting && _audio.Settings.Shortcut != Hotkey.None;
        ChangeShortcut.Content = Text.Get(_waiting ? "Cancel" : "Change");
    }

    private void OnChangeShortcut(object sender, RoutedEventArgs e)
    {
        ShortcutError.Text = "";
        if (_waiting) StopWaiting(_audio.Settings.Shortcut);
        else
        {
            _waiting = true;
            // Otherwise pressing the current shortcut would save instead of being read.
            ReleaseHotkey();
            ShowShortcut();
        }
    }

    private void OnRemoveShortcut(object sender, RoutedEventArgs e) => StopWaiting(Hotkey.None);

    public void RefreshShortcut() => ShowShortcut();

    public void CancelShortcutCapture()
    {
        if (_waiting) StopWaiting(_audio.Settings.Shortcut);
    }

    private void StopWaiting(Hotkey shortcut)
    {
        _waiting = false;
        if (!TrySetHotkey(shortcut))
        {
            ShortcutError.Text = Text.Get("ShortcutTaken");
            TrySetHotkey(_audio.Settings.Shortcut);
        }
        else if (shortcut != _audio.Settings.Shortcut)
        {
            Save(_audio.Settings with { Shortcut = shortcut });
        }

        ShowShortcut();
    }

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        if (!_waiting) return;
        e.Handled = true;
        if (e.Key == VirtualKey.Escape)
        {
            StopWaiting(_audio.Settings.Shortcut);
            return;
        }

        if (ShortcutInput.Read(e) is not { } shortcut) return;
        if (shortcut.IsValid) StopWaiting(shortcut);
        else ShortcutError.Text = Text.Get("ShortcutInvalid");
    }


    private void ShowFolder() => Folder.Text = ClipSaver.Directory(_audio.Settings);

    private async void OnChangeFolder(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, _window);
        if (await picker.PickSingleFolderAsync() is not { } folder) return;
        Save(_audio.Settings with { OutputDirectory = folder.Path });
        ShowFolder();
        ShowSize();
    }

    private void OnTracksChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        Save(_audio.Settings with { Tracks = (ExportTracks)Tracks.SelectedIndex });
        ShowSize();
    }

    private void OnFormatChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        Save(_audio.Settings with { Format = Formats[Format.SelectedIndex] });
        ShowSize();
    }

    private void OnQualityChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        Save(_audio.Settings with { Mp3Kbps = AudioFileFormats.Mp3Bitrates[Quality.SelectedIndex] });
        ShowSize();
    }

    private void ShowSize()
    {
        Settings s = _audio.Settings;
        Quality.Visibility = s.Format == AudioFileFormat.Mp3 ? Visibility.Visible : Visibility.Collapsed;
        double megabytes = AudioFileFormats.EstimateBytes(s.Format, s.Mp3Kbps, s.Tracks, s.BufferSeconds) / 1e6;
        SizeNote.Text = Text.Get("SizeEstimate", Text.Duration(TimeSpan.FromSeconds(s.BufferSeconds)), Math.Round(megabytes, 1));
    }

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading) Save(_audio.Settings with { Theme = (AppTheme)Theme.SelectedIndex });
    }

    private void OnTrayToggled(object sender, RoutedEventArgs e)
    {
        if (!_loading) Save(_audio.Settings with { MinimizeToTray = TraySwitch.IsOn });
    }
}
