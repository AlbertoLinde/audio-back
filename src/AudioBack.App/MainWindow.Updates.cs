using System.Text.Json;
using AudioBack.App.Services;
using AudioBack.Core;
using AudioBack.Core.Updates;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Launcher = Windows.System.Launcher;

namespace AudioBack.App;

public sealed partial class MainWindow
{
    private DispatcherQueueTimer _updateTimer = null!;
    private Release? _update;

    // At startup, then once a day while the app stays open.
    private void StartUpdateChecks()
    {
        _updateTimer = DispatcherQueue.CreateTimer();
        _updateTimer.Interval = TimeSpan.FromDays(1);
        _updateTimer.Tick += (_, _) => _ = CheckForUpdatesAsync(manual: false);
        _updateTimer.Start();
        _ = CheckForUpdatesAsync(manual: false);
    }

    /// <returns>A line saying what was found, for a check the user asked for.</returns>
    private async Task<string> CheckForUpdatesAsync(bool manual)
    {
        // Nothing is sent before the first run has asked about it.
        if (!manual && (!_audio.Settings.CheckForUpdates || !_audio.Settings.OnboardingDone)) return "";

        Release? latest;
        try
        {
            latest = await UpdateCheck.LatestAsync();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            Log.Write(e);
            return Text.Get("UpdateFailed");
        }

        if (latest is null || latest.Version <= Version.Parse(AppInfo.Version))
            return Text.Get("UpdateNone", AppInfo.Version);

        bool announced = _update?.Version == latest.Version;
        _update = latest;
        string title = Text.Get("UpdateAvailable", AppInfo.Name, latest.Version.ToString(3));
        UpdateBar.Title = title;
        UpdateBar.IsOpen = true;
        if (!announced && !IsOnScreen) _shell.Notify(title, Text.Get("UpdateOpen"));
        return title;
    }

    private async void OnDownloadUpdate(object sender, RoutedEventArgs e)
    {
        if (_update is not null) await Launcher.LaunchUriAsync(_update.Page);
    }
}
