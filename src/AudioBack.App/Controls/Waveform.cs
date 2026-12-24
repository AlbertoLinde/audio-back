using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI.ViewManagement;

namespace AudioBack.App.Controls;

/// <summary>About 12 seconds of level peaks as mirrored bars, scrolling every frame.</summary>
public sealed partial class Waveform : Canvas
{
    private const int Bars = 140;
    private static readonly TimeSpan BarTime = TimeSpan.FromMilliseconds(84);

    // One bar more than fits: it slides in from the right.
    private readonly Rectangle[] _bars = new Rectangle[Bars + 1];
    private readonly float[] _peaks = new float[Bars + 1];
    private readonly Canvas _strip = new();
    private readonly TranslateTransform _scroll = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly bool _animate = new UISettings().AnimationsEnabled;
    private TimeSpan _barStart;
    private float _pending, _last;
    private int _next;
    private bool _running, _dirty = true;

    public Waveform()
    {
        for (int i = 0; i < _bars.Length; i++) _strip.Children.Add(_bars[i] = new Rectangle());
        _strip.RenderTransform = _scroll;
        Children.Add(_strip);
        SizeChanged += (_, _) =>
        {
            Clip = new RectangleGeometry { Rect = new Rect(0, 0, ActualWidth, ActualHeight) };
            _dirty = true;
            Render();
        };
        Unloaded += (_, _) => Running = false;
    }

    public Brush? Fill
    {
        get => _bars[0].Fill;
        set { foreach (Rectangle bar in _bars) bar.Fill = value; }
    }

    public string Label
    {
        set => AutomationProperties.SetName(this, value);
    }

    /// <summary>Redraws with the screen while true. History is kept either way.</summary>
    public bool Running
    {
        get => _running;
        set
        {
            if (_running == value) return;
            _running = value;
            if (value) CompositionTarget.Rendering += OnRendering;
            else CompositionTarget.Rendering -= OnRendering;
        }
    }

    public void Push(float peak)
    {
        _pending = Math.Max(_pending, peak);
        _last = peak;
        Advance();
    }

    private void OnRendering(object? sender, object e)
    {
        Advance();
        Render();
    }

    // Bars follow the clock, so uneven timer ticks do not show.
    private void Advance()
    {
        TimeSpan now = _clock.Elapsed;
        if (now - _barStart > BarTime * _peaks.Length) _barStart = now - BarTime * _peaks.Length;
        while (now - _barStart >= BarTime)
        {
            _peaks[_next] = _pending;
            _next = (_next + 1) % _peaks.Length;
            _pending = _last;
            _barStart += BarTime;
            _dirty = true;
        }
    }

    private void Render()
    {
        double step = ActualWidth / Bars, middle = ActualHeight / 2;
        if (step <= 0) return;
        _scroll.X = _animate ? -step * Math.Clamp((_clock.Elapsed - _barStart) / BarTime, 0, 1) : 0;
        if (!_dirty) return;
        _dirty = false;
        for (int i = 0; i < _bars.Length; i++)
        {
            double half = Math.Max(1, Math.Min(1, _peaks[(_next + i) % _peaks.Length]) * ActualHeight * 0.46);
            _bars[i].Width = step * 0.64;
            _bars[i].Height = half * 2;
            SetLeft(_bars[i], i * step + step * 0.18);
            SetTop(_bars[i], middle - half);
        }
    }
}
