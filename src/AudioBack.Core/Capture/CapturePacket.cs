using System.Buffers;
using AudioBack.Core.Audio;

namespace AudioBack.Core.Capture;

[Flags]
public enum PacketFlags
{
    None = 0,
    Discontinuity = 1,
    Silent = 2,
    TimestampError = 4,
}

/// <summary>One capture packet in the device's native format. Owns a pooled byte array.</summary>
public sealed class CapturePacket : IDisposable
{
    private byte[]? _data;

    private CapturePacket(TrackKind track, CaptureFormat format, int frames, byte[] data, long devicePosition, long qpcHns, PacketFlags flags)
    {
        Track = track;
        Format = format;
        Frames = frames;
        _data = data;
        DevicePosition = devicePosition;
        QpcHns = qpcHns;
        Flags = flags;
    }

    public TrackKind Track { get; }
    public CaptureFormat Format { get; }
    public int Frames { get; }

    /// <summary>Device position of the first frame, in device frames.</summary>
    public long DevicePosition { get; }

    /// <summary>Performance counter time of the first frame, in 100 ns units.</summary>
    public long QpcHns { get; }

    public PacketFlags Flags { get; }

    public ReadOnlySpan<byte> Data => _data.AsSpan(0, Frames * Format.BytesPerFrame);

    /// <summary>Rents storage for a packet. Fill it through <paramref name="buffer"/>.</summary>
    public static CapturePacket Rent(TrackKind track, CaptureFormat format, int frames, long devicePosition, long qpcHns, PacketFlags flags, out byte[] buffer)
    {
        int bytes = frames * format.BytesPerFrame;
        buffer = ArrayPool<byte>.Shared.Rent(bytes);
        if (flags.HasFlag(PacketFlags.Silent))
            Array.Clear(buffer, 0, bytes);
        return new CapturePacket(track, format, frames, buffer, devicePosition, qpcHns, flags);
    }

    public void Dispose()
    {
        if (_data is { } data)
        {
            _data = null;
            ArrayPool<byte>.Shared.Return(data);
        }
    }
}
