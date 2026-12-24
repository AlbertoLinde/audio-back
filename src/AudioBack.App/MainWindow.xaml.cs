using AudioBack.App.Services;
using AudioBack.App.ViewModels;
using AudioBack.Core;
using AudioBack.Core.Configuration;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace AudioBack.App;

public sealed partial class MainWindow : Window
{
    private const int Width = 1080, Height = 780;

    private readonly AudioService _audio = new();
    private readonly MainViewModel _model;
    private readonly NativeShell _shell;
    private readonly DispatcherQueueTimer _timer;
    private readonly RegisteredWaitHandle _activation;
    private readonly nint _handle;
    private int _ticks;

    public MainWindow()
    {
        InitializeComponent();
        _handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        _model = new MainViewModel(_audio);

        Title = AppInfo.Name;
        AppName.Text = AppInfo.Name;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico"));
        double scale = GetDpiForWindow(_handle) / 96.0;
        AppWindow.Resize(new SizeInt32((int)(Width * scale), (int)(Height * scale)));

        _shell = new NativeShell(_handle) { Menu = TrayMenu };
        _shell.Activated += Show;
        _shell.HotkeyPressed += Save;

        Dashboard.Attach(_audio, _model);
        Dashboard.SaveRequested += Save;
        SettingsPage.TrySetHotkey = _shell.SetHotkey;
        SettingsPage.ReleaseHotkey = _shell.ClearHotkey;
        SettingsPage.Attach(_audio, _handle);
        SettingsPage.SettingsChanged += ApplySettings;
        SettingsPage.CheckForUpdates = CheckForUpdatesAsync;
        ApplySettings();
        Root.ActualThemeChanged += (_, _) => ApplyCaptionColors();
        if (!_audio.Settings.OnboardingDone) StartOnboarding();
        else if (!_shell.SetHotkey(_audio.Settings.Shortcut)) _model.Notice = Text.Get("ShortcutTaken");

        RefreshDevices();
        _model.RefreshClips();
        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(33);
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        StartUpdateChecks();

        _activation = ThreadPool.RegisterWaitForSingleObject(Program.ActivationRequested,
            (_, _) => DispatcherQueue.TryEnqueue(Show), null, Timeout.Infinite, false);
        AppWindow.Changed += OnWindowChanged;
        Closed += OnClosed;
    }

    /// <summary>Launch at sign-in: capture without showing a window.</summary>
    public void StartInBackground()
    {
        // The first run still needs an answer.
        if (!_audio.Settings.OnboardingDone) Activate();
        else if (!_audio.Settings.MinimizeToTray && AppWindow.Presenter is OverlappedPresenter presenter)
        {
            Activate();
            presenter.Minimize();
        }
    }

    private void StartOnboarding()
    {
        // Nothing behind the overlay can be reached until a choice is made.
        NavListen.IsEnabled = NavSettings.IsEnabled = false;
        Dashboard.Visibility = Visibility.Collapsed;
        Onboarding.TrySetHotkey = _shell.SetHotkey;
        Onboarding.WindowHandle = _handle;
        Onboarding.Finished += (shortcut, startWithWindows, folder, updates) =>
        {
            _audio.Update(_audio.Settings with { OutputDirectory = folder, CheckForUpdates = updates });
            SettingsPage.RefreshUpdates();
            _ = CheckForUpdatesAsync(manual: false);
            SettingsPage.RefreshFolder();
            _model.RefreshClips();
            Services.Startup.Set(startWithWindows);
            SettingsPage.RefreshStartup();
            _audio.Update(_audio.Settings with { Shortcut = shortcut, OnboardingDone = true });
            SettingsPage.RefreshShortcut();
            NavListen.IsEnabled = NavSettings.IsEnabled = true;
            Navigate(settings: false);
        };
        Onboarding.Begin(_audio.Settings);
    }

    private bool IsOnScreen => AppWindow.IsVisible
        && AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized };

    private void Refresh()
    {
        _ticks++;
        bool visible = IsOnScreen;
        _model.RefreshStatus();
        Dashboard.Refresh(visible && Dashboard.Visibility == Visibility.Visible);

        if (_ticks % 30 != 0) return;
        string key = _model.State switch
        {
            CaptureState.Listening => "TrayListening",
            CaptureState.Unavailable => "TrayUnavailable",
            _ => "TrayPaused",
        };
        string icon = _model.State switch
        {
            CaptureState.Listening => "app",
            CaptureState.Unavailable => "unavailable",
            _ => "paused",
        };
        _shell.Update(icon, Text.Get(key, AppInfo.Name));
        if (visible && _ticks % 90 == 0)
        {
            RefreshDevices();
            _model.RefreshClips();
        }
    }

    private void RefreshDevices()
    {
        try
        {
            _model.Microphone.RefreshDevices();
            _model.System.RefreshDevices();
        }
        catch (System.Runtime.InteropServices.COMException e)
        {
            Log.Write(e);
        }
    }

    private async void Save()
    {
        if (await _model.SaveAsync() is { } result && !IsOnScreen) _shell.Notify(result.Title, result.Body);
    }

    private IReadOnlyList<TrayMenuItem> TrayMenu() =>
    [
        new(_model.Title),
        new(Text.Get("TrayLevels", _model.Microphone.Level, _model.System.Level)),
        new(""),
        new(_model.PauseLabel, _audio.TogglePause),
        new(Text.Get("TraySave"), Save),
        new(Text.Get("TrayClear"), _audio.Engine.Clear),
        new(Text.Get("TrayOpen", AppInfo.Name), Show),
        new(""),
        new(Text.Get("TrayQuit"), Close),
    ];

    private void Show()
    {
        AppWindow.Show();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
            presenter.Restore();
        Activate();
        SetForegroundWindow(_handle);
    }

    private void OnWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (_audio.Settings.MinimizeToTray && sender.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized })
        {
            SettingsPage.CancelShortcutCapture();
            sender.Hide();
        }
    }

    private void ApplySettings()
    {
        Root.RequestedTheme = _audio.Settings.Theme switch
        {
            AppTheme.Light => ElementTheme.Light,
            AppTheme.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        ApplyCaptionColors();
        _model.RefreshClips();
    }

    private void ApplyCaptionColors()
    {
        bool dark = Root.ActualTheme == ElementTheme.Dark;
        var bar = AppWindow.TitleBar;
        bar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
        bar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
        bar.ButtonForegroundColor = dark ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black;
    }

    private void OnListen(object sender, RoutedEventArgs e) => Navigate(settings: false);

    private void OnSettings(object sender, RoutedEventArgs e) => Navigate(settings: true);

    private void Navigate(bool settings)
    {
        if (!settings) SettingsPage.CancelShortcutCapture();
        NavListen.IsChecked = !settings;
        NavSettings.IsChecked = settings;
        Dashboard.Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
        SettingsPage.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        _timer.Stop();
        _updateTimer.Stop();
        _activation.Unregister(null);
        AppWindow.Changed -= OnWindowChanged;
        Dashboard.StopPlayback();
        _shell.Dispose();
        _audio.Dispose();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetDpiForWindow(nint window);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint window);
}
