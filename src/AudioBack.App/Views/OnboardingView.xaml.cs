using AudioBack.App.Services;
using AudioBack.Core.Configuration;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace AudioBack.App.Views;

/// <summary>First run: asks which keys should save a replay, or whether to have none.</summary>
public sealed partial class OnboardingView : UserControl
{
    private Hotkey _choice = Hotkey.Default;

    public OnboardingView()
    {
        InitializeComponent();
        PreviewKeyDown += OnKey;
    }

    /// <summary>Registers a shortcut, or returns false when it is taken.</summary>
    public Func<Hotkey, bool> TrySetHotkey { get; set; } = _ => false;

    /// <summary>The chosen shortcut and whether to start with Windows.</summary>
    public event Action<Hotkey, bool>? Finished;

    public void Begin(Hotkey current)
    {
        _choice = current == Hotkey.None ? Hotkey.Default : current;
        Visibility = Visibility.Visible;
        ShortcutText.Text = ShortcutInput.Describe(_choice);
        StartupCheck.IsChecked = Startup.IsEnabled;
        Accept.Loaded += (_, _) => Accept.Focus(FocusState.Programmatic);
    }

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        // Tab, Enter, Space and Escape keep working for keyboard navigation.
        if (e.Key is VirtualKey.Tab or VirtualKey.Enter or VirtualKey.Space or VirtualKey.Escape) return;
        if (ShortcutInput.Read(e) is not { } shortcut) return;
        e.Handled = true;
        if (!shortcut.IsValid)
        {
            ErrorText.Text = Text.Get("ShortcutInvalid");
            return;
        }

        _choice = shortcut;
        ErrorText.Text = "";
        ShortcutText.Text = ShortcutInput.Describe(shortcut);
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
        Visibility = Visibility.Collapsed;
        Finished?.Invoke(shortcut, StartupCheck.IsChecked == true);
    }
}
