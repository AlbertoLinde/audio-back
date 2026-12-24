using AudioBack.Core.Audio;
using AudioBack.Core.Buffering;
using AudioBack.Core.Configuration;
using AudioBack.Core.Export;
using Xunit;

namespace AudioBack.Core.Tests;

public sealed class ExportTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("audioback-").FullName;
    private readonly RollingBuffer _buffer = new(Internal.SampleRate * 10);

    public void Dispose()
    {
        _buffer.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    private AudioSnapshot Snapshot(short mic, short system, int frames = 1000)
    {
        _buffer.Write(TrackKind.Microphone, 0, Enumerable.Repeat(mic, frames).ToArray());
        _buffer.Write(TrackKind.System, 0, Enumerable.Repeat(system, frames * 2).ToArray());
        _buffer.Commit(TrackKind.Microphone, frames);
        _buffer.Commit(TrackKind.System, frames);
        return _buffer.CreateSnapshot(frames);
    }

    private static (int Channels, int Rate, int Bits, short[] Samples) ReadWav(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        Assert.Equal("RIFF"u8.ToArray(), reader.ReadBytes(4));
        Assert.Equal(new FileInfo(path).Length - 8, reader.ReadUInt32());
        Assert.Equal("WAVEfmt "u8.ToArray(), reader.ReadBytes(8));
        reader.ReadInt32();
        Assert.Equal(1, reader.ReadInt16());
        int channels = reader.ReadInt16();
        int rate = reader.ReadInt32();
        reader.ReadInt32();
        reader.ReadInt16();
        int bits = reader.ReadInt16();
        Assert.Equal("data"u8.ToArray(), reader.ReadBytes(4));
        var samples = new short[reader.ReadUInt32() / 2];
        for (int i = 0; i < samples.Length; i++) samples[i] = reader.ReadInt16();
        return (channels, rate, bits, samples);
    }

    [Fact]
    public void Combined_export_mixes_both_tracks()
    {
        using var snapshot = Snapshot(1000, 2000);
        var wav = ReadWav(Assert.Single(WavExporter.Export(snapshot, _directory, "clip")));

        Assert.Equal((2, 48_000, 16), (wav.Channels, wav.Rate, wav.Bits));
        Assert.Equal(2000, wav.Samples.Length);
        Assert.All(wav.Samples, s => Assert.Equal(3000, s));
    }

    [Fact]
    public void Loud_mix_is_scaled_instead_of_clipped()
    {
        using var snapshot = Snapshot(30_000, 30_000);
        var wav = ReadWav(WavExporter.Export(snapshot, _directory, "loud")[0]);

        Assert.All(wav.Samples, s => Assert.InRange(s, 32_760, short.MaxValue));
    }

    [Fact]
    public void Separate_export_writes_mono_microphone_and_stereo_system()
    {
        using var snapshot = Snapshot(1000, 2000);
        var files = WavExporter.Export(snapshot, _directory, "clip", ExportTracks.Separate);

        Assert.Equal(2, files.Count);
        Assert.Equal((1, 1000), (ReadWav(files[0]).Channels, ReadWav(files[0]).Samples.Length));
        Assert.Equal((2, 2000), (ReadWav(files[1]).Channels, ReadWav(files[1]).Samples.Length));
    }

    [Fact]
    public void Existing_files_are_not_replaced()
    {
        using var snapshot = Snapshot(1, 1);
        string path = Path.Combine(_directory, "clip.wav");
        File.WriteAllText(path, "keep");

        Assert.Throws<IOException>(() => WavExporter.Export(snapshot, _directory, "clip"));
        Assert.Equal("keep", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(_directory));
    }

    [Fact]
    public void Cancelled_export_leaves_no_files()
    {
        using var snapshot = Snapshot(1, 1, 200_000);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            WavExporter.Export(snapshot, _directory, "clip", cancellation: cancellation.Token));
        Assert.Empty(Directory.GetFiles(_directory));
    }

    [Fact]
    public void Invalid_output_directory_fails_cleanly()
    {
        using var snapshot = Snapshot(1, 1);
        string file = Path.Combine(_directory, "not-a-folder");
        File.WriteAllText(file, "");

        Assert.Throws<IOException>(() => WavExporter.Export(snapshot, file, "clip"));
    }

    [Fact]
    public void Settings_round_trip_and_survive_corruption()
    {
        string path = Path.Combine(_directory, "settings.json");
        var settings = new Settings { BufferSeconds = 600, SystemEnabled = false, MicrophoneId = "abc", Tracks = ExportTracks.Separate };
        settings.Save(path);
        Assert.Equal(settings, Settings.Load(path));

        File.WriteAllText(path, "{ not json");
        Assert.Equal(new Settings(), Settings.Load(path));
    }

    [Fact]
    public void Decodes_common_pcm_formats()
    {
        var output = new float[1];
        SampleConverter.Decode(new byte[] { 0, 0x40 }, new(48_000, 1, SampleEncoding.Pcm16), 1, output, 1);
        Assert.Equal(0.5f, output[0]);
        SampleConverter.Decode(new byte[] { 0, 0, 0xC0 }, new(48_000, 1, SampleEncoding.Pcm24), 1, output, 1);
        Assert.Equal(-0.5f, output[0]);
        SampleConverter.Decode(new byte[] { 0, 0, 0, 0x40 }, new(48_000, 1, SampleEncoding.Pcm32), 1, output, 1);
        Assert.Equal(0.5f, output[0]);
        SampleConverter.Decode(BitConverter.GetBytes(0.25f), new(48_000, 1, SampleEncoding.Float32), 1, output, 1);
        Assert.Equal(0.25f, output[0]);
    }
}
