using System.Text;
using AudioBack.Core.Audio;
using AudioBack.Core.Buffering;

namespace AudioBack.Core.Export;

public enum ExportTracks
{
    Combined,
    MicrophoneOnly,
    SystemOnly,
    Separate,
}

/// <summary>16-bit, 48 kHz WAV export.</summary>
public static class WavExporter
{
    private const int ChunkFrames = 9600;
    private const int HeaderBytes = 44;

    /// <summary>Writes a snapshot to one file, or two for <see cref="ExportTracks.Separate"/>.</summary>
    /// <returns>The files written. Existing files are never replaced.</returns>
    public static IReadOnlyList<string> Export(
        AudioSnapshot snapshot,
        string directory,
        string name,
        ExportTracks tracks = ExportTracks.Combined,
        IProgress<double>? progress = null,
        CancellationToken cancellation = default)
    {
        if (snapshot.FrameCount == 0) throw new InvalidOperationException("There is no audio to save yet.");
        if (snapshot.FrameCount * 4 > uint.MaxValue - HeaderBytes) throw new InvalidOperationException("The clip is too long for a WAV file.");
        Directory.CreateDirectory(directory);

        (string Suffix, TrackKind? Only)[] outputs = tracks switch
        {
            ExportTracks.Combined => [("", null)],
            ExportTracks.MicrophoneOnly => [("", TrackKind.Microphone)],
            ExportTracks.SystemOnly => [("", TrackKind.System)],
            _ => [(" (microphone)", TrackKind.Microphone), (" (system)", TrackKind.System)],
        };

        var written = new List<string>();
        var temporary = new List<(string Temp, string Final)>();
        try
        {
            for (int i = 0; i < outputs.Length; i++)
            {
                string final = Path.Combine(directory, name + outputs[i].Suffix + ".wav");
                if (File.Exists(final)) throw new IOException($"The file already exists: {final}");

                string temp = Path.Combine(directory, $".{Guid.NewGuid():N}.partial");
                temporary.Add((temp, final));
                int index = i;
                var step = progress is null ? null : new Relay(p => progress.Report((index + p) / outputs.Length));
                WriteFile(snapshot, temp, outputs[i].Only, step, cancellation);
            }

            foreach ((string temp, string final) in temporary)
            {
                File.Move(temp, final, overwrite: false);
                written.Add(final);
            }

            return written;
        }
        catch
        {
            foreach (string file in written) File.Delete(file);
            throw;
        }
        finally
        {
            foreach ((string temp, _) in temporary) File.Delete(temp);
        }
    }

    private static void WriteFile(AudioSnapshot snapshot, string path, TrackKind? only, IProgress<double>? progress, CancellationToken cancellation)
    {
        int channels = only is { } kind ? Internal.Channels(kind) : 2;
        // Scale the whole mix down when its peak would clip, instead of clipping.
        float gain = only is null ? MixGain(snapshot, cancellation) : 1f;

        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16);
        using var writer = new BinaryWriter(stream, Encoding.ASCII);
        WriteHeader(writer, channels, (uint)(snapshot.FrameCount * channels * 2));

        var mic = new short[ChunkFrames];
        var system = new short[ChunkFrames * 2];
        var mix = new short[ChunkFrames * 2];
        var bytes = new byte[ChunkFrames * channels * 2];

        for (long offset = 0; offset < snapshot.FrameCount; offset += ChunkFrames)
        {
            cancellation.ThrowIfCancellationRequested();
            int frames;
            ReadOnlySpan<short> samples;
            if (only == TrackKind.Microphone)
            {
                frames = snapshot.Read(TrackKind.Microphone, offset, mic);
                samples = mic.AsSpan(0, frames);
            }
            else if (only == TrackKind.System)
            {
                frames = snapshot.Read(TrackKind.System, offset, system);
                samples = system.AsSpan(0, frames * 2);
            }
            else
            {
                frames = snapshot.Read(TrackKind.Microphone, offset, mic);
                snapshot.Read(TrackKind.System, offset, system);
                for (int i = 0; i < frames * 2; i++)
                    mix[i] = (short)Math.Clamp(MathF.Round((system[i] + mic[i / 2]) * gain), short.MinValue, short.MaxValue);
                samples = mix.AsSpan(0, frames * 2);
            }

            System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples).CopyTo(bytes);
            writer.Write(bytes, 0, samples.Length * 2);
            progress?.Report((double)(offset + frames) / snapshot.FrameCount);
        }
    }

    private static float MixGain(AudioSnapshot snapshot, CancellationToken cancellation)
    {
        var mic = new short[ChunkFrames];
        var system = new short[ChunkFrames * 2];
        int peak = 0;
        for (long offset = 0; offset < snapshot.FrameCount; offset += ChunkFrames)
        {
            cancellation.ThrowIfCancellationRequested();
            int frames = snapshot.Read(TrackKind.Microphone, offset, mic);
            snapshot.Read(TrackKind.System, offset, system);
            for (int i = 0; i < frames * 2; i++)
                peak = Math.Max(peak, Math.Abs(system[i] + mic[i / 2]));
        }

        return peak > short.MaxValue ? (float)short.MaxValue / peak : 1f;
    }

    private static void WriteHeader(BinaryWriter writer, int channels, uint dataBytes)
    {
        writer.Write("RIFF"u8);
        writer.Write(dataBytes + HeaderBytes - 8);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)channels);
        writer.Write(Internal.SampleRate);
        writer.Write(Internal.SampleRate * channels * 2);
        writer.Write((short)(channels * 2));
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(dataBytes);
    }

    private sealed class Relay(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
