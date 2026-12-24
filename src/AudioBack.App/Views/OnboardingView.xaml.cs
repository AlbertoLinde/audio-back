using AudioBack.App.Services;
using AudioBack.Core.Configuration;
using AudioBack.Core.Export;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Foundation;
using Windows.Storage.Pickers;
using Windows.System;
using Windows.UI.ViewManagement;

namespace AudioBack.App.Views;

/// <summary>First run: asks for the shortcut, the folder and whether to start with Windows.</summary>
public sealed partial class OnboardingView : UserControl
{
    private readonly bool _animate = new UISettings().AnimationsEnabled;
    private Hotkey _choice = Hotkey.Default;
    private Storyboard? _pulse;
    private string? _folder;

    public OnboardingView()
    {
        InitializeComponent();
        PreviewKeyDown += OnKey;
    }

    /// <summary>Registers a shortcut, or returns false when it is taken.</summary>
    public Func<Hotkey, bool> TrySetHotkey { get; set; } = _ => false;

    /// <summary>Owner of the folder picker.</summary>
    public nint WindowHandle { get; set; }

    /// <summary>The chosen shortcut, whether to start with Windows, and the folder (null for the default).</summary>
    public event Action<Hotkey, bool, string?, bool>? Finished;

    public void Begin(Settings settings)
    {
        _folder = settings.OutputDirectory;
        FolderText.Text = ClipSaver.Directory(settings);
        _choice = settings.Shortcut == Hotkey.None ? Hotkey.Default : settings.Shortcut;
        StartupCheck.IsChecked = Startup.IsEnabled;
        UpdatesCheck.IsChecked = settings.CheckForUpdates;
        Visibility = Visibility.Visible;
        ShowKeys();
        Accept.Loaded += (_, _) =>
        {
            Accept.Focus(FocusState.Programmatic);
            Enter();
        };
    }

    // The card slides in once and the frame around the keys keeps breathing while it listens.
    private void Enter()
    {
        if (!_animate) return;

        var entrance = new Storyboard();
        entrance.Children.Add(Animate(Card, "Opacity", 0, 1, 350));
        entrance.Children.Add(Animate(CardShift, "Y", 24, 0, 450, new CubicEase { EasingMode = EasingMode.EaseOut }));
        entrance.Begin();

        DoubleAnimation breathe = Animate(Pulse, "Opacity", 0.15, 1, 900, new SineEase { EasingMode = EasingMode.EaseInOut });
        breathe.AutoReverse = true;
        breathe.RepeatBehavior = RepeatBehavior.Forever;
        _pulse = new Storyboard();
        _pulse.Children.Add(breathe);
        _pulse.Begin();
    }

    // One key cap per key, popping in one after another.
    private void ShowKeys()
    {
        Keys.Children.Clear();
        for (int i = 0; i < _choice.Parts.Count; i++)
        {
            var transform = new ScaleTransform();
            var cap = new Border
            {
                Style = (Style)Resources["KeyCap"],
                RenderTransform = transform,
                RenderTransformOrigin = new Point(0.5, 0.5),
                Child = new TextBlock
                {
                    Text = _choice.Parts[i],
                    FontSize = 22,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                },
            };
            Keys.Children.Add(cap);
            if (!_animate) continue;

            var pop = new Storyboard { BeginTime = TimeSpan.FromMilliseconds(i * 70) };
            var bounce = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.7 };
            pop.Children.Add(Animate(transform, "ScaleX", 0.4, 1, 300, bounce));
            pop.Children.Add(Animate(transform, "ScaleY", 0.4, 1, 300, bounce));
            pop.Children.Add(Animate(cap, "Opacity", 0, 1, 180));
            cap.Opacity = 0;
            pop.Begin();
        }

        AutomationProperties.SetName(KeyHost, ShortcutInput.Describe(_choice));
    }

    private static DoubleAnimation Animate(DependencyObject target, string property, double from, double to, int milliseconds, EasingFunctionBase? easing = null)
    {
        var animation = new DoubleAnimation
        {
            From = from,
            To = to,
            Duration = TimeSpan.FromMilliseconds(milliseconds),
            EasingFunction = easing,
        };
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        return animation;
    }

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        // Tab, Enter, Space and Escape keep working for keyboard navigation.
        if (e.Key is VirtualKey.Tab or VirtualKey.Enter or VirtualKey.Space or VirtualKey.Escape) return;
        if (ShortcutInput.Read(e) is not { } shortcut) return;
        e.Handled = true;
        if (e.KeyStatus.WasKeyDown) return;
        if (!shortcut.IsValid)
        {
            ErrorText.Text = Text.Get("ShortcutInvalid");
            return;
        }

        _choice = shortcut;
        ErrorText.Text = "";
        ShowKeys();
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        if (TrySetHotkey(_choice)) Finish(_choice);
        else ErrorText.Text = Text.Get("ShortcutTaken");
    }

    private void OnSkip(object sender, RoutedEventArgs e)
    {
        TrySetHotkey(Hotkey.None);
        Finish(Hotkey.None);
    }

    private void Finish(Hotkey shortcut)
    {
        _pulse?.Stop();
        Visibility = Visibility.Collapsed;
        Finished?.Invoke(shortcut, StartupCheck.IsChecked == true, _folder, UpdatesCheck.IsChecked == true);
    }

    private async void OnChangeFolder(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WindowHandle);
        if (await picker.PickSingleFolderAsync() is not { } folder) return;
        _folder = folder.Path;
        FolderText.Text = folder.Path;
    }
}
