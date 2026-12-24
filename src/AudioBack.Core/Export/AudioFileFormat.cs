namespace AudioBack.Core.Export;

public enum AudioFileFormat
{
    Wav,
    Flac,
    Mp3,
}

/// <summary>Converts a finished 16-bit WAV file into a compressed format.</summary>
public interface IAudioEncoder
{
    void Encode(string wavPath, string outputPath, AudioFileFormat format, int mp3Kbps, CancellationToken cancellation = default);
}

public static class AudioFileFormats
{
    public static IReadOnlyList<int> Mp3Bitrates { get; } = [128, 192, 256, 320];

    public static string Extension(this AudioFileFormat format) => format switch
    {
        AudioFileFormat.Flac => ".flac",
        AudioFileFormat.Mp3 => ".mp3",
        _ => ".wav",
    };

    /// <summary>Approximate file size. FLAC depends on the content.</summary>
    public static long EstimateBytes(AudioFileFormat format, int mp3Kbps, ExportTracks tracks, double seconds)
    {
        int channels = tracks switch
        {
            ExportTracks.MicrophoneOnly => 1,
            ExportTracks.Separate => 3,
            _ => 2,
        };
        int files = tracks == ExportTracks.Separate ? 2 : 1;
        double pcm = seconds * 48_000 * 2 * channels;
        return (long)(format switch
        {
            AudioFileFormat.Mp3 => seconds * mp3Kbps * 125 * files,
            AudioFileFormat.Flac => pcm * 0.55,
            _ => pcm,
        });
    }
}
