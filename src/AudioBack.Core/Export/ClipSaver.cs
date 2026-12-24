using AudioBack.Core.Buffering;
using AudioBack.Core.Configuration;

namespace AudioBack.Core.Export;

/// <summary>Instant replay naming, default folder and output format.</summary>
public static class ClipSaver
{
    public static string Directory(Settings settings) => settings.OutputDirectory
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), AppInfo.Name);

    /// <returns>The files written. Existing files are never replaced.</returns>
    public static IReadOnlyList<string> Save(
        AudioSnapshot snapshot,
        Settings settings,
        DateTime now,
        IAudioEncoder encoder,
        CancellationToken cancellation = default)
    {
        string directory = Directory(settings);
        string stem = $"Replay {now:yyyy-MM-dd HH.mm.ss}";
        string name = stem;
        for (int n = 2; System.IO.Directory.Exists(directory) && System.IO.Directory.EnumerateFiles(directory, name + "*").Any(); n++)
            name = $"{stem} ({n})";

        if (settings.Format == AudioFileFormat.Wav)
            return WavExporter.Export(snapshot, directory, name, settings.Tracks, cancellation: cancellation);

        // Encode inside a private folder so a failure never leaves half-written clips.
        string work = Path.Combine(directory, $".{Guid.NewGuid():N}.partial");
        var written = new List<string>();
        try
        {
            var encoded = new List<string>();
            foreach (string wav in WavExporter.Export(snapshot, work, name, settings.Tracks, cancellation: cancellation))
            {
                string output = Path.ChangeExtension(wav, settings.Format.Extension());
                encoder.Encode(wav, output, settings.Format, settings.Mp3Kbps, cancellation);
                encoded.Add(output);
            }

            foreach (string file in encoded)
            {
                string final = Path.Combine(directory, Path.GetFileName(file));
                File.Move(file, final, overwrite: false);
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
            if (System.IO.Directory.Exists(work)) System.IO.Directory.Delete(work, recursive: true);
        }
    }
}
