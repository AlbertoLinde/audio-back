using System.Runtime.InteropServices;
using AudioBack.Core.Audio;
using AudioBack.Core.Buffering;
using AudioBack.Core.Capture;

namespace AudioBack.Core.Tests;

internal sealed class VirtualClock : IClock
{
    public long NowHns { get; set; } = 1_000 * Internal.HnsPerSecond;
}

/// <summary>Synthetic capture device whose sample clock may run fast or slow.</summary>
internal sealed class FakeDevice(TrackKind track, VirtualClock clock, double ppm = 0, int rate = 48_000)
{
    private readonly long _start = clock.NowHns;
    private long _position;

    public CaptureFormat Format { get; } = new(rate, Internal.Channels(track), SampleEncoding.Float32);

    public double ActualRate => Format.SampleRate * (1 + ppm / 1e6);

    public int PacketFrames => Format.SampleRate / 100;

    /// <summary>Real time, in seconds since creation, at which a device frame is captured.</summary>
    public double TimeOf(long frame) => frame / ActualRate;

    public long Position => _position;

    /// <summary>Builds the next 10 ms packet. The signal is a function of real time.</summary>
    public CapturePacket Next(Func<double, float> signal, long timestampJitterHns = 0, PacketFlags flags = PacketFlags.None)
    {
        int frames = PacketFrames;
        long qpc = _start + (long)(TimeOf(_position) * Internal.HnsPerSecond) + timestampJitterHns;
        var packet = CapturePacket.Rent(track, Format, frames, _position, qpc, flags, out byte[] bytes);
        Span<float> samples = MemoryMarshal.Cast<byte, float>(bytes.AsSpan(0, frames * Format.BytesPerFrame));
        for (int f = 0; f < frames; f++)
        {
            float value = signal(TimeOf(_position + f));
            samples.Slice(f * Format.Channels, Format.Channels).Fill(value);
        }

        _position += frames;
        return packet;
    }

    /// <summary>The device keeps counting but delivers nothing, like an idle loopback.</summary>
    public void Skip(int packets) => _position += (long)packets * PacketFrames;
}

internal static class Snapshots
{
    public static short[] Read(this AudioSnapshot snapshot, TrackKind track)
    {
        var samples = new short[snapshot.FrameCount * Internal.Channels(track)];
        snapshot.Read(track, 0, samples);
        return samples;
    }
}
