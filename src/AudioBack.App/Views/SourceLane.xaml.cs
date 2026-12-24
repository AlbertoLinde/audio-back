using AudioBack.App.ViewModels;
using AudioBack.Core.Audio;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace AudioBack.App.Views;

public sealed partial class SourceLane : UserControl
{
    private const string MicrophonePath = "M9 2a2.5 2.5 0 0 1 2.5 2.5v4a2.5 2.5 0 0 1 -5 0v-4A2.5 2.5 0 0 1 9 2zM4 8.5a5 5 0 0 0 10 0M9 13.5V16";
    private const string SpeakerPath = "M3 7v4h2.5L9 14V4L5.5 7zM11.5 6.5a3.5 3.5 0 0 1 0 5M13.5 4.2a6.5 6.5 0 0 1 0 9.6";

    public SourceLane() => InitializeComponent();

    public SourceViewModel Model { get; private set; } = null!;

    public void Attach(SourceViewModel model)
    {
        Model = model;
        NameText.Text = model.Name;
        Icon.Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), model.Track == TrackKind.Microphone ? MicrophonePath : SpeakerPath);
        AutomationProperties.SetName(Switch, model.Name);
        AutomationProperties.SetName(Devices, model.Name);
        Wave.Label = model.Name;
        ApplyColors();
        ActualThemeChanged += (_, _) => ApplyColors();
        Bindings.Update();
        Devices.SelectedItem = model.Selected;
        Devices.SelectionChanged += (_, _) => model.Selected = Devices.SelectedItem as DeviceChoice;
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SourceViewModel.Selected)) Devices.SelectedItem = model.Selected;
        };
    }

    public void Refresh(bool paused, bool visible)
    {
        Wave.Push(Model.Refresh(paused));
        Wave.Running = visible;
        if (!visible) return;
        Retry.Visibility = Model.Lost ? Visibility.Visible : Visibility.Collapsed;
        Wave.Opacity = Model.Message.Length > 0 ? 0 : paused ? 0.4 : 1;
        MeterFill.Height = Model.Meter * 0.96;
    }

    // Theme brushes are looked up again when the theme changes.
    private void ApplyColors()
    {
        var probe = (Model.Track == TrackKind.Microphone ? AccentProbe : SystemProbe).Background;
        Wave.Fill = probe;
        MeterFill.Background = probe;
        Icon.Stroke = probe;
    }


    private void OnRetry(object sender, RoutedEventArgs e) => Model.Retry();
}
