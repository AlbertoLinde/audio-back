using System.Diagnostics;
using AudioBack.Core.Audio;
using AudioBack.Core.Buffering;
using AudioBack.Core.Capture;
using AudioBack.Windows.Devices;
using AudioBack.Windows.Wasapi;
using Xunit;

namespace AudioBack.Integration.Tests;

/// <summary>These need real audio endpoints and are skipped where there are none.</summary>
public class HardwareTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(TrackKind.Microphone)]
    [InlineData(TrackKind.System)]
    public void Default_device_opens(TrackKind track)
    {
        Assert.SkipUnless(AudioDevices.List(track).Count > 0, "No audio endpoint.");

        using var engine = new CaptureEngine(TimeSpan.FromMinutes(1));
        engine.Start();
        using var source = new WasapiCaptureSource(track, null, engine.Post);
        source.Start();
        Thread.Sleep(1500);

        Assert.Equal(SourceState.Capturing, source.Status.State);
        output.WriteLine($"{source.Status.DeviceName}: {source.Status.Format}");
        // An idle loopback delivers nothing, yet the timeline must still advance.
        Assert.InRange(engine.GetStatus().Buffered.TotalSeconds, 0.7, 1.7);
    }

    [Fact]
    public void Snapshot_of_a_full_60_minute_buffer_takes_under_100_ms()
    {
        const int seconds = 3600;
        Assert.SkipUnless(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes > 4L << 30, "Needs about 1 GB of free memory.");

        using var buffer = new RollingBuffer(seconds * (long)Internal.SampleRate);
        var mic = new short[Internal.SampleRate];
        var system = new short[Internal.SampleRate * 2];
        Array.Fill(mic, (short)1);
        Array.Fill(system, (short)1);
        for (long s = 0; s < seconds; s++)
        {
            buffer.Write(TrackKind.Microphone, s * Internal.SampleRate, mic);
            buffer.Write(TrackKind.System, s * Internal.SampleRate, system);
            buffer.Commit(TrackKind.Microphone, (s + 1) * Internal.SampleRate);
            buffer.Commit(TrackKind.System, (s + 1) * Internal.SampleRate);
        }

        // Unaligned end, so the open blocks have to be copied.
        var watch = Stopwatch.StartNew();
        using var snapshot = buffer.CreateSnapshot(buffer.EndFrame - 1234);
        watch.Stop();

        output.WriteLine($"Snapshot: {watch.Elapsed.TotalMilliseconds:F2} ms, buffer {buffer.AllocatedBytes / 1e9:F2} GB");
        Assert.True(watch.ElapsedMilliseconds < 100);
    }
}
