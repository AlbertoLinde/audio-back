using AudioBack.Core.Audio;
using AudioBack.Core.Buffering;
using AudioBack.Core.Configuration;
using AudioBack.Core.Export;
using AudioBack.Core.Library;
using AudioBack.Windows.Encoding;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Xunit;

namespace AudioBack.Integration.Tests;

/// <summary>Exercises the real Windows codecs.</summary>
public sealed class EncoderTests(ITestOutputHelper output) : IDisposable
{
    private const int Frames = Internal.SampleRate * 10;
    private readonly string _directory = Directory.CreateTempSubdirectory("audioback-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static AudioSnapshot Tone(RollingBuffer buffer)
    {
        var mic = new short[Frames];
        var system = new short[Frames * 2];
        for (int i = 0; i < Frames; i++)
        {
            mic[i] = (short)(8000 * Math.Sin(2 * Math.PI * 440 * i / Internal.SampleRate));
            system[i * 2] = system[i * 2 + 1] = (short)(6000 * Math.Sin(2 * Math.PI * 1000 * i / Internal.SampleRate));
        }

        buffer.Write(TrackKind.Microphone, 0, mic);
        buffer.Write(TrackKind.System, 0, system);
        buffer.Commit(TrackKind.Microphone, Frames);
        buffer.Commit(TrackKind.System, Frames);
        return buffer.CreateSnapshot(Frames);
    }

    [Theory]
    [InlineData(AudioFileFormat.Mp3, 128, ExportTracks.Combined)]
    [InlineData(AudioFileFormat.Mp3, 320, ExportTracks.Combined)]
    [InlineData(AudioFileFormat.Mp3, 192, ExportTracks.Separate)]
    [InlineData(AudioFileFormat.Flac, 192, ExportTracks.Combined)]
    [InlineData(AudioFileFormat.Flac, 192, ExportTracks.Separate)]
    public void Encodes_clips_of_the_right_length(AudioFileFormat format, int kbps, ExportTracks tracks)
    {
        using var buffer = new RollingBuffer(Frames);
        using var snapshot = Tone(buffer);
        var settings = new Settings { OutputDirectory = _directory, Format = format, Mp3Kbps = kbps, Tracks = tracks };

        var files = ClipSaver.Save(snapshot, settings, DateTime.Now, new WindowsAudioEncoder());

        Assert.Equal(tracks == ExportTracks.Separate ? 2 : 1, files.Count);
        Assert.All(files, f => Assert.Equal(format.Extension(), Path.GetExtension(f)));
        // Nothing else is left behind.
        Assert.Equal(files.Count, Directory.GetFileSystemEntries(_directory).Length);

        var clips = ClipFiles.Recent(_directory, 5);
        Assert.Equal(files.Count, clips.Count);
        Assert.All(clips, c => Assert.InRange(c.Duration.TotalSeconds, 9.9, 10.15));
        foreach (string file in files) output.WriteLine($"{Path.GetFileName(file)}: {new FileInfo(file).Length / 1000} kB");
        if (format == AudioFileFormat.Mp3 && tracks == ExportTracks.Combined)
            Assert.InRange(new FileInfo(files[0]).Length, kbps * 1250 * 0.97, kbps * 1250 * 1.05);
    }

    [Fact]
    public async Task Flac_is_lossless()
    {
        using var buffer = new RollingBuffer(Frames);
        using var snapshot = Tone(buffer);
        var settings = new Settings { OutputDirectory = _directory, Format = AudioFileFormat.Wav };
        string original = ClipSaver.Save(snapshot, settings, DateTime.Now, null!)[0];

        string flac = Path.Combine(_directory, "a.flac");
        new WindowsAudioEncoder().Encode(original, flac, AudioFileFormat.Flac, 0, TestContext.Current.CancellationToken);

        string decoded = Path.Combine(_directory, "b.wav");
        using (var input = File.OpenRead(flac))
        using (var target = File.Create(decoded))
        {
            var profile = MediaEncodingProfile.CreateWav(AudioEncodingQuality.High);
            profile.Audio = AudioEncodingProperties.CreatePcm(48_000, 2, 16);
            var prepared = await new MediaTranscoder().PrepareStreamTranscodeAsync(input.AsRandomAccessStream(), target.AsRandomAccessStream(), profile);
            await prepared.TranscodeAsync();
        }

        Assert.Equal(Samples(original), Samples(decoded));
    }

    private static byte[] Samples(string wav)
    {
        byte[] bytes = File.ReadAllBytes(wav);
        int data = bytes.AsSpan().IndexOf("data"u8);
        return bytes.AsSpan(data + 8, BitConverter.ToInt32(bytes, data + 4)).ToArray();
    }
}
