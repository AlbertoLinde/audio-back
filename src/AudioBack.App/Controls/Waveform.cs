using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace AudioBack.App.Controls;

/// <summary>The last 140 level peaks, about 12 seconds, as mirrored bars.</summary>
public sealed partial class Waveform : Canvas
{
    public const int Bars = 140;

    private readonly Rectangle[] _bars = new Rectangle[Bars];
    private readonly float[] _peaks = new float[Bars];
    private int _next;

    public Waveform()
    {
        for (int i = 0; i < Bars; i++) Children.Add(_bars[i] = new Rectangle());
        SizeChanged += (_, _) => Render();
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

    public void Push(float peak)
    {
        _peaks[_next] = peak;
        _next = (_next + 1) % Bars;
    }

    public void Render()
    {
        double step = ActualWidth / Bars, middle = ActualHeight / 2;
        if (step <= 0) return;
        for (int i = 0; i < Bars; i++)
        {
            double half = Math.Max(1, Math.Min(1, _peaks[(_next + i) % Bars]) * ActualHeight * 0.46);
            _bars[i].Width = step * 0.64;
            _bars[i].Height = half * 2;
            SetLeft(_bars[i], i * step + step * 0.18);
            SetTop(_bars[i], middle - half);
        }
    }
}
