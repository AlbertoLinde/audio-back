using System.Runtime.InteropServices;
using AudioBack.Core.Audio;

namespace AudioBack.Windows.Wasapi;

internal static class WaveFormat
{
    private const ushort Pcm = 1;
    private const ushort IeeeFloat = 3;
    private const ushort Extensible = 0xFFFE;

    /// <summary>Reads a native WAVEFORMATEX or WAVEFORMATEXTENSIBLE.</summary>
    public static CaptureFormat Parse(nint pointer)
    {
        ushort tag = (ushort)Marshal.ReadInt16(pointer, 0);
        int channels = Marshal.ReadInt16(pointer, 2);
        int rate = Marshal.ReadInt32(pointer, 4);
        int bits = Marshal.ReadInt16(pointer, 14);

        // The subformat GUID starts with the classic format tag.
        if (tag == Extensible) tag = (ushort)Marshal.ReadInt16(pointer, 24);

        SampleEncoding encoding = (tag, bits) switch
        {
            (IeeeFloat, 32) => SampleEncoding.Float32,
            (Pcm, 8) => SampleEncoding.Pcm8,
            (Pcm, 16) => SampleEncoding.Pcm16,
            (Pcm, 24) => SampleEncoding.Pcm24,
            (Pcm, 32) => SampleEncoding.Pcm32,
            _ => throw new NotSupportedException($"Unsupported device format (tag {tag}, {bits} bits)."),
        };

        return new CaptureFormat(rate, channels, encoding);
    }
}
