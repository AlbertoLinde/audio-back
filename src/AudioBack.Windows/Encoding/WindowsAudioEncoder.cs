using AudioBack.Core.Export;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;

namespace AudioBack.Windows.Encoding;

/// <summary>MP3 and FLAC through the codecs that ship with Windows.</summary>
public sealed class WindowsAudioEncoder : IAudioEncoder
{
    public void Encode(string wavPath, string outputPath, AudioFileFormat format, int mp3Kbps, CancellationToken cancellation = default) =>
        EncodeAsync(wavPath, outputPath, format, mp3Kbps, cancellation).GetAwaiter().GetResult();

    private static async Task EncodeAsync(string wavPath, string outputPath, AudioFileFormat format, int mp3Kbps, CancellationToken cancellation)
    {
        uint channels = ReadChannels(wavPath);
        MediaEncodingProfile profile;
        if (format == AudioFileFormat.Mp3)
        {
            profile = MediaEncodingProfile.CreateMp3(AudioEncodingQuality.High);
            profile.Audio = AudioEncodingProperties.CreateMp3(48_000, channels, (uint)mp3Kbps * 1000);
        }
        else if (format == AudioFileFormat.Flac)
        {
            profile = MediaEncodingProfile.CreateFlac(AudioEncodingQuality.High);
            profile.Audio = AudioEncodingProperties.CreateFlac(48_000, channels, 16);
        }
        else
        {
            throw new ArgumentException("WAV files need no encoding.", nameof(format));
        }

        using var input = new FileStream(wavPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var output = new FileStream(outputPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        using var source = input.AsRandomAccessStream();
        using var destination = output.AsRandomAccessStream();

        var transcoder = new MediaTranscoder();
        PrepareTranscodeResult prepared = await transcoder.PrepareStreamTranscodeAsync(source, destination, profile);
        if (!prepared.CanTranscode)
            throw new InvalidOperationException($"Windows cannot encode {format} on this PC ({prepared.FailureReason}).");
        await prepared.TranscodeAsync().AsTask(cancellation);
    }

    private static uint ReadChannels(string wavPath)
    {
        using var reader = new BinaryReader(File.OpenRead(wavPath));
        reader.BaseStream.Position = 22;
        return (uint)reader.ReadInt16();
    }
}
