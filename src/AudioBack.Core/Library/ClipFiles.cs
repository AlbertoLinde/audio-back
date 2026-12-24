using System.Buffers.Binary;
using System.Text;

namespace AudioBack.Core.Library;

public sealed record ClipFile(string Path, string Name, TimeSpan Duration, DateTime Created);

public static class ClipFiles
{
    private static readonly string[] Extensions = [".wav", ".flac", ".mp3"];

    /// <summary>The newest readable clips in a folder.</summary>
    public static IReadOnlyList<ClipFile> Recent(string directory, int count)
    {
        try
        {
            if (!Directory.Exists(directory)) return [];
            return new DirectoryInfo(directory).GetFiles()
                .Where(f => Extensions.Contains(f.Extension.ToLowerInvariant()))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(Read)
                .OfType<ClipFile>()
                .Take(count)
                .ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static ClipFile? Read(FileInfo file)
    {
        try
        {
            using var stream = file.OpenRead();
            double? seconds = file.Extension.ToLowerInvariant() switch
            {
                ".wav" => WavSeconds(stream),
                ".flac" => FlacSeconds(stream),
                _ => Mp3Seconds(stream),
            };

            return seconds is { } s
                ? new ClipFile(file.FullName, System.IO.Path.GetFileNameWithoutExtension(file.Name), TimeSpan.FromSeconds(s), file.LastWriteTime)
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static double? WavSeconds(Stream stream)
    {
        using var reader = new BinaryReader(stream, Encoding.ASCII);
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("RIFF"u8)) return null;
        reader.ReadInt32();
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("WAVE"u8)) return null;

        int bytesPerSecond = 0;
        while (stream.Position + 8 <= stream.Length)
        {
            string id = Encoding.ASCII.GetString(reader.ReadBytes(4));
            uint size = reader.ReadUInt32();
            long next = stream.Position + size + (size & 1);
            if (id == "fmt ")
            {
                reader.ReadInt64();
                bytesPerSecond = reader.ReadInt32();
            }
            else if (id == "data" && bytesPerSecond > 0)
            {
                return (double)size / bytesPerSecond;
            }

            stream.Position = next;
        }

        return null;
    }

    // STREAMINFO is always the first metadata block.
    private static double? FlacSeconds(Stream stream)
    {
        Span<byte> header = stackalloc byte[42];
        if (stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length) return null;
        if (!header[..4].SequenceEqual("fLaC"u8)) return null;

        ulong packed = BinaryPrimitives.ReadUInt64BigEndian(header[18..]);
        int rate = (int)(packed >> 44);
        long samples = (long)(packed & 0xF_FFFF_FFFF);
        return rate > 0 ? (double)samples / rate : null;
    }

    // Constant bitrate MPEG-1 layer III, which is what the app writes.
    private static double? Mp3Seconds(Stream stream)
    {
        ReadOnlySpan<int> bitrates = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0];
        Span<byte> head = stackalloc byte[10];
        if (stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) < head.Length) return null;

        long start = head[..3].SequenceEqual("ID3"u8)
            ? 10 + (head[6] << 21 | head[7] << 14 | head[8] << 7 | head[9])
            : 0;
        stream.Position = start;
        var buffer = new byte[4096];
        int read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        for (int i = 0; i + 4 <= read; i++)
        {
            if (buffer[i] != 0xFF || (buffer[i + 1] & 0xFE) != 0xFA) continue;
            int kbps = bitrates[buffer[i + 2] >> 4];
            if (kbps != 0) return (stream.Length - start - i) * 8.0 / (kbps * 1000);
        }

        return null;
    }
}
