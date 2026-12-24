using System.Text;

namespace AudioBack.Core.Library;

public sealed record ClipFile(string Path, string Name, TimeSpan Duration, DateTime Created);

public static class ClipFiles
{
    /// <summary>The newest readable WAV files in a folder.</summary>
    public static IReadOnlyList<ClipFile> Recent(string directory, int count)
    {
        try
        {
            if (!Directory.Exists(directory)) return [];
            return new DirectoryInfo(directory).GetFiles("*.wav")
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
            using var reader = new BinaryReader(file.OpenRead(), Encoding.ASCII);
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("RIFF"u8)) return null;
            reader.ReadInt32();
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("WAVE"u8)) return null;

            int bytesPerSecond = 0;
            while (reader.BaseStream.Position + 8 <= reader.BaseStream.Length)
            {
                string id = Encoding.ASCII.GetString(reader.ReadBytes(4));
                uint size = reader.ReadUInt32();
                long next = reader.BaseStream.Position + size + (size & 1);
                if (id == "fmt ")
                {
                    reader.ReadInt64();
                    bytesPerSecond = reader.ReadInt32();
                }
                else if (id == "data" && bytesPerSecond > 0)
                {
                    return new ClipFile(file.FullName, System.IO.Path.GetFileNameWithoutExtension(file.Name),
                        TimeSpan.FromSeconds((double)size / bytesPerSecond), file.LastWriteTime);
                }

                reader.BaseStream.Position = next;
            }

            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
