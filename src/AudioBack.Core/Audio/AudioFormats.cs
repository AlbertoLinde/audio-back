using System.Buffers.Binary;

namespace AudioBack.Core.Audio;

public enum TrackKind
{
    Microphone = 0,
    System = 1,
}

/// <summary>The fixed internal representation: 48 kHz signed 16-bit, mono mic, stereo system.</summary>
public static class Internal
{
    public const int SampleRate = 48_000;
    public const int TrackCount = 2;
    public const long HnsPerSecond = 10_000_000;

    public static int Channels(TrackKind kind) => kind == TrackKind.Microphone ? 1 : 2;

    public const int BytesPerSecond = SampleRate * 2 * 3;
}

public enum SampleEncoding
{
    Pcm8,
    Pcm16,
    Pcm24,
    Pcm32,
    Float32,
}

/// <summary>Native format of a capture stream.</summary>
public sealed record CaptureFormat(int SampleRate, int Channels, SampleEncoding Encoding)
{
    public int BytesPerSample => Encoding switch
    {
        SampleEncoding.Pcm8 => 1,
        SampleEncoding.Pcm16 => 2,
        SampleEncoding.Pcm24 => 3,
        _ => 4,
    };

    public int BytesPerFrame => BytesPerSample * Channels;

    public override string ToString() => $"{SampleRate} Hz, {Channels} ch, {Encoding}";
}

public static class SampleConverter
{
    private const float Minus3Db = 0.70710677f;

    /// <summary>Decodes interleaved native PCM into interleaved float with 1 or 2 channels.</summary>
    public static void Decode(ReadOnlySpan<byte> source, CaptureFormat format, int frames, Span<float> destination, int outChannels)
    {
        int bps = format.BytesPerSample;
        int inChannels = format.Channels;
        Span<float> frame = inChannels <= 32 ? stackalloc float[inChannels] : new float[inChannels];

        for (int f = 0; f < frames; f++)
        {
            int offset = f * format.BytesPerFrame;
            for (int c = 0; c < inChannels; c++)
                frame[c] = ReadSample(source[(offset + c * bps)..], format.Encoding);

            if (outChannels == 1)
            {
                float sum = 0;
                for (int c = 0; c < inChannels; c++) sum += frame[c];
                destination[f] = sum / inChannels;
            }
            else
            {
                Downmix(frame, out destination[f * 2], out destination[f * 2 + 1]);
            }
        }
    }

    // Assumes the standard Windows channel order: FL FR FC LFE BL BR SL SR.
    private static void Downmix(ReadOnlySpan<float> frame, out float left, out float right)
    {
        int n = frame.Length;
        if (n == 1)
        {
            left = right = frame[0];
            return;
        }

        left = frame[0];
        right = frame[1];
        if (n == 4)
        {
            left += Minus3Db * frame[2];
            right += Minus3Db * frame[3];
        }
        else if (n >= 6)
        {
            left += Minus3Db * (frame[2] + frame[4]);
            right += Minus3Db * (frame[2] + frame[5]);
            if (n >= 8)
            {
                left += Minus3Db * frame[6];
                right += Minus3Db * frame[7];
            }
        }
    }

    private static float ReadSample(ReadOnlySpan<byte> s, SampleEncoding encoding) => encoding switch
    {
        SampleEncoding.Pcm8 => (s[0] - 128) / 128f,
        SampleEncoding.Pcm16 => BinaryPrimitives.ReadInt16LittleEndian(s) / 32768f,
        SampleEncoding.Pcm24 => ((s[0] << 8 | s[1] << 16 | s[2] << 24) >> 8) / 8388608f,
        SampleEncoding.Pcm32 => BinaryPrimitives.ReadInt32LittleEndian(s) / 2147483648f,
        _ => BinaryPrimitives.ReadSingleLittleEndian(s),
    };

    public static short ToPcm16(float value)
    {
        if (float.IsNaN(value)) return 0;
        return (short)Math.Clamp(MathF.Round(value * 32768f), short.MinValue, short.MaxValue);
    }
}
