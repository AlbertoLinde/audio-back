using AudioBack.Core.Audio;
using AudioBack.Core.Buffering;
using AudioBack.Core.Capture;

namespace AudioBack.Core.Synchronization;

public sealed record TrackStats(
    long Packets,
    long Discontinuities,
    long TimestampErrors,
    long Resyncs,
    long InsertedSilenceFrames,
    long DroppedOverlapFrames,
    double DriftPpm,
    double PhaseErrorMs,
    float Peak);

/// <summary>
/// Places the packets of one source on the shared timeline. The device clock is measured
/// against the performance counter and the stream is resampled to follow it.
/// </summary>
internal sealed class TrackSynchronizer
{
    private const double GapThresholdFrames = Internal.SampleRate * 0.030;
    private const double LossThresholdFrames = Internal.SampleRate * 0.002;
    private const double CorrectionTimeSeconds = 4.0;
    private const double MaxCorrection = 0.002;
    private const double MaxDeviceDeviation = 0.005;
    private const long RateBaselineHns = 3 * Internal.HnsPerSecond;

    private readonly TrackKind _track;
    private readonly RollingBuffer _buffer;
    private readonly int _channels;
    private readonly List<float> _output = new(16_384);
    private float[] _decoded = new float[8192];
    private short[] _pcm = new short[16_384];

    private VariableResampler? _resampler;
    private CaptureFormat? _format;
    private bool _streaming;
    private long _cursor;
    private double _phaseError;
    private double _measuredRate;
    private long _anchorPosition;
    private long _anchorQpc;
    private long _expectedPosition;
    private long _lastQpc;

    private long _packets, _discontinuities, _timestampErrors, _resyncs, _inserted, _dropped;
    private float _peak;

    public TrackSynchronizer(TrackKind track, RollingBuffer buffer)
    {
        _track = track;
        _buffer = buffer;
        _channels = Internal.Channels(track);
    }

    /// <summary>Timeline frame up to which this track has been written.</summary>
    public long Cursor => _cursor;

    public TrackStats Stats => new(
        _packets, _discontinuities, _timestampErrors, _resyncs, _inserted, _dropped,
        _format is null || _measuredRate == 0 ? 0 : (_measuredRate / _format.SampleRate - 1) * 1e6,
        _phaseError / Internal.SampleRate * 1000,
        _peak);

    /// <summary>Reads and resets the level of the audio written since the last call.</summary>
    public float TakePeak()
    {
        float peak = _peak;
        _peak = 0;
        return peak;
    }

    /// <param name="packet">The captured packet.</param>
    /// <param name="timelineFrame">Timeline position of its first frame, derived from its timestamp.</param>
    public void Process(CapturePacket packet, double timelineFrame)
    {
        if (packet.Frames <= 0) return;
        _packets++;

        CaptureFormat format = packet.Format;
        if (_resampler is null || _format != format)
        {
            Stop();
            _format = format;
            _resampler = new VariableResampler(_channels, (double)format.SampleRate / Internal.SampleRate);
            _measuredRate = format.SampleRate;
        }

        bool timestampBad = packet.Flags.HasFlag(PacketFlags.TimestampError);
        if (timestampBad) _timestampErrors++;

        int frames = packet.Frames;
        if (_decoded.Length < frames * _channels) _decoded = new float[frames * _channels];
        Span<float> input = _decoded.AsSpan(0, frames * _channels);
        if (packet.Flags.HasFlag(PacketFlags.Silent)) input.Clear();
        else SampleConverter.Decode(packet.Data, format, frames, input, _channels);

        bool contiguous = _streaming && packet.DevicePosition == _expectedPosition;
        if (_streaming && (!contiguous || packet.Flags.HasFlag(PacketFlags.Discontinuity)))
            _discontinuities++;

        int skip = 0;
        if (!_streaming)
        {
            skip = Start(packet, timelineFrame, frames);
        }
        else if (!timestampBad)
        {
            double step = NominalStep;
            double predicted = _cursor + _resampler.PendingInputFrames / step;
            double error = timelineFrame - predicted;
            bool timestampReset = packet.QpcHns < _lastQpc;

            if (timestampReset || Math.Abs(error) > GapThresholdFrames || (!contiguous && Math.Abs(error) > LossThresholdFrames))
            {
                _resyncs++;
                Stop(timelineFrame);
                skip = Start(packet, timelineFrame, frames);
            }
            else
            {
                _phaseError += 0.05 * (error - _phaseError);
                UpdateRate(packet, contiguous);
            }
        }

        _expectedPosition = packet.DevicePosition + frames;
        _lastQpc = packet.QpcHns;
        if (skip >= frames) return;

        double correction = Math.Clamp(_phaseError / Internal.SampleRate / CorrectionTimeSeconds, -MaxCorrection, MaxCorrection);
        _output.Clear();
        _resampler.Process(input[(skip * _channels)..], NominalStep / (1 + correction), _output);
        Emit(long.MaxValue);
    }

    /// <summary>Writes what is still inside the resampler and forgets the stream position.</summary>
    public void Stop(double limitFrame = long.MaxValue)
    {
        if (_streaming && _resampler is not null)
        {
            _output.Clear();
            _resampler.Flush(NominalStep, _output);
            Emit(limitFrame >= long.MaxValue ? long.MaxValue : (long)Math.Round(limitFrame));
        }

        _streaming = false;
        _resampler?.Reset();
        _phaseError = 0;
    }

    /// <summary>Marks the track as silent up to a timeline position.</summary>
    public void AdvanceTo(long frame)
    {
        if (frame <= _cursor) return;
        _inserted += frame - _cursor;
        _cursor = frame;
        _buffer.Commit(_track, _cursor);
    }

    private double NominalStep => _measuredRate / Internal.SampleRate;

    /// <returns>Input frames to discard because that part of the timeline is already written.</returns>
    private int Start(CapturePacket packet, double timelineFrame, int frames)
    {
        _streaming = true;
        _anchorPosition = packet.DevicePosition;
        _anchorQpc = packet.QpcHns;
        _phaseError = 0;
        _resampler!.Reset();

        long target = (long)Math.Round(timelineFrame);
        if (target >= _cursor)
        {
            _inserted += target - _cursor;
            _cursor = target;
            _buffer.Commit(_track, _cursor);
            return 0;
        }

        int skip = (int)Math.Min(frames, Math.Ceiling((_cursor - target) * NominalStep));
        _dropped += _cursor - target;
        return skip;
    }

    // A long baseline averages out the jitter of individual timestamps.
    private void UpdateRate(CapturePacket packet, bool contiguous)
    {
        if (!contiguous)
        {
            _anchorPosition = packet.DevicePosition;
            _anchorQpc = packet.QpcHns;
            return;
        }

        long elapsed = packet.QpcHns - _anchorQpc;
        if (elapsed < RateBaselineHns) return;

        double rate = (packet.DevicePosition - _anchorPosition) * (double)Internal.HnsPerSecond / elapsed;
        if (Math.Abs(rate / _format!.SampleRate - 1) <= MaxDeviceDeviation)
            _measuredRate = rate;
    }

    private void Emit(long limitFrame)
    {
        int frames = _output.Count / _channels;
        frames = (int)Math.Clamp(limitFrame - _cursor, 0, frames);
        if (frames == 0) return;

        int samples = frames * _channels;
        if (_pcm.Length < samples) _pcm = new short[samples * 2];
        for (int i = 0; i < samples; i++)
        {
            float v = _output[i];
            _peak = Math.Max(_peak, Math.Abs(v));
            _pcm[i] = SampleConverter.ToPcm16(v);
        }

        _buffer.Write(_track, _cursor, _pcm.AsSpan(0, samples));
        _cursor += frames;
        _buffer.Commit(_track, _cursor);
    }
}
