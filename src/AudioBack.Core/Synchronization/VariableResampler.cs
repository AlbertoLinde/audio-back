namespace AudioBack.Core.Synchronization;

/// <summary>
/// Windowed-sinc resampler whose ratio can change on every call, used both for sample rate
/// conversion and for clock drift correction.
/// </summary>
internal sealed class VariableResampler
{
    private const int HalfTaps = 16;
    private const int Taps = HalfTaps * 2;
    private const int Phases = 512;

    private readonly int _channels;
    private readonly float[] _table;
    private float[] _history = new float[8192];
    private int _historyFrames;
    private double _position;

    public VariableResampler(int channels, double nominalStep)
    {
        _channels = channels;
        // When downsampling the filter has to cut at the output Nyquist frequency.
        double cutoff = nominalStep > 1.001 ? 0.95 / nominalStep : 1.0;
        _table = BuildTable(cutoff);
        Reset();
    }

    /// <summary>Input frames that have been pushed but not yet passed by the read position.</summary>
    public double PendingInputFrames => _historyFrames - _position;

    public void Reset()
    {
        // Prime with silence so the first output sample aligns with the first input sample.
        _historyFrames = HalfTaps - 1;
        Array.Clear(_history, 0, _historyFrames * _channels);
        _position = _historyFrames;
    }

    /// <param name="input">Interleaved input frames.</param>
    /// <param name="step">Input frames consumed per output frame.</param>
    /// <param name="output">Receives interleaved output frames.</param>
    public void Process(ReadOnlySpan<float> input, double step, List<float> output)
    {
        Append(input);

        while (_position + HalfTaps < _historyFrames)
        {
            int index = (int)_position;
            double phase = (_position - index) * Phases;
            int p = (int)phase;
            float blend = (float)(phase - p);
            int first = index - HalfTaps + 1;

            for (int c = 0; c < _channels; c++)
            {
                float a = 0, b = 0;
                for (int t = 0; t < Taps; t++)
                {
                    float s = _history[(first + t) * _channels + c];
                    a += s * _table[p * Taps + t];
                    b += s * _table[(p + 1) * Taps + t];
                }

                output.Add(a + (b - a) * blend);
            }

            _position += step;
        }

        Compact();
    }

    /// <summary>Pushes silence so that every real input frame is emitted.</summary>
    public void Flush(double step, List<float> output)
    {
        Span<float> silence = stackalloc float[HalfTaps * 2];
        silence.Clear();
        Process(silence[..(HalfTaps * _channels)], step, output);
    }

    private void Append(ReadOnlySpan<float> input)
    {
        int needed = _historyFrames * _channels + input.Length;
        if (needed > _history.Length)
            Array.Resize(ref _history, Math.Max(needed, _history.Length * 2));
        input.CopyTo(_history.AsSpan(_historyFrames * _channels));
        _historyFrames += input.Length / _channels;
    }

    private void Compact()
    {
        int drop = Math.Min((int)_position - HalfTaps + 1, _historyFrames);
        if (drop <= 0) return;
        Array.Copy(_history, drop * _channels, _history, 0, (_historyFrames - drop) * _channels);
        _historyFrames -= drop;
        _position -= drop;
    }

    private static float[] BuildTable(double cutoff)
    {
        var table = new float[(Phases + 1) * Taps];
        for (int p = 0; p <= Phases; p++)
        {
            double fraction = (double)p / Phases;
            double sum = 0;
            for (int t = 0; t < Taps; t++)
            {
                double x = t - (HalfTaps - 1) - fraction;
                double sinc = Math.Abs(x) < 1e-9 ? cutoff : Math.Sin(Math.PI * cutoff * x) / (Math.PI * x);
                double w = x / HalfTaps;
                double window = Math.Abs(w) >= 1 ? 0 : 0.42 + 0.5 * Math.Cos(Math.PI * w) + 0.08 * Math.Cos(2 * Math.PI * w);
                double value = sinc * window;
                table[p * Taps + t] = (float)value;
                sum += value;
            }

            for (int t = 0; t < Taps; t++)
                table[p * Taps + t] = (float)(table[p * Taps + t] / sum);
        }

        return table;
    }
}
