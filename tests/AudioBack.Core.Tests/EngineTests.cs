using AudioBack.Core.Audio;
using AudioBack.Core.Capture;
using Xunit;

namespace AudioBack.Core.Tests;

public class EngineTests
{
    private const int Second = Internal.SampleRate;
    private const long Ms = Internal.HnsPerSecond / 1000;

    private readonly VirtualClock _clock = new();

    private static float Tone(double _) => 0.25f;

    // Delivers 10 ms packets from each device as the virtual clock advances.
    private void Run(CaptureEngine engine, int milliseconds, params FakeDevice[] devices)
    {
        for (int i = 0; i < milliseconds / 10; i++)
        {
            _clock.NowHns += 10 * Ms;
            foreach (FakeDevice device in devices) engine.Post(device.Next(Tone));
            engine.Pump();
        }
    }

    private static int CountSilent(short[] samples) => samples.Count(s => Math.Abs((int)s) < 100);

    [Fact]
    public void Records_both_tracks_with_exact_duration()
    {
        using var engine = new CaptureEngine(TimeSpan.FromMinutes(1), _clock);
        var mic = new FakeDevice(TrackKind.Microphone, _clock);
        var system = new FakeDevice(TrackKind.System, _clock);
        Run(engine, 2000, mic, system);

        using var snapshot = engine.CreateSnapshot();
        Assert.InRange(snapshot.FrameCount, 2 * Second - 100, 2 * Second + 100);
        short[] samples = snapshot.Read(TrackKind.Microphone);
        Assert.All(samples.Skip(100).SkipLast(100), s => Assert.InRange(s, 8100, 8290));
    }

    [Fact]
    public void Idle_loopback_becomes_silence_of_the_right_length()
    {
        using var engine = new CaptureEngine(TimeSpan.FromMinutes(1), _clock);
        var mic = new FakeDevice(TrackKind.Microphone, _clock);
        var system = new FakeDevice(TrackKind.System, _clock);
        Run(engine, 1000, mic, system);
        Run(engine, 3000, mic);
        system.Skip(300);
        Run(engine, 1000, mic, system);

        using var snapshot = engine.CreateSnapshot();
        short[] left = snapshot.Read(TrackKind.System).Where((_, i) => i % 2 == 0).ToArray();
        Assert.InRange(snapshot.FrameCount, 5 * Second - 100, 5 * Second + 100);
        Assert.InRange(CountSilent(left), 3 * Second - 200, 3 * Second + 200);
        Assert.True(Math.Abs(left[^1000]) > 8000);
    }

    [Fact]
    public void Missing_packets_are_replaced_by_silence()
    {
        using var engine = new CaptureEngine(TimeSpan.FromMinutes(1), _clock);
        var mic = new FakeDevice(TrackKind.Microphone, _clock);
        Run(engine, 1000, mic);
        _clock.NowHns += 100 * Ms;
        mic.Skip(10);
        Run(engine, 1000, mic);

        using var snapshot = engine.CreateSnapshot();
        Assert.InRange(snapshot.FrameCount, 2.1 * Second - 100, 2.1 * Second + 100);
        Assert.InRange(CountSilent(snapshot.Read(TrackKind.Microphone)), 4700, 5000);
        Assert.Equal(1, engine.GetStatus().Microphone.Discontinuities);
        Assert.Equal(1, engine.GetStatus().Microphone.Resyncs);
    }

    [Fact]
    public void Reconnected_device_with_a_new_position_counter_stays_on_the_timeline()
    {
        using var engine = new CaptureEngine(TimeSpan.FromMinutes(1), _clock);
        Run(engine, 1000, new FakeDevice(TrackKind.Microphone, _clock));
        _clock.NowHns += 2000 * Ms;
        engine.Pump();
        Run(engine, 1000, new FakeDevice(TrackKind.Microphone, _clock, rate: 44_100));

        using var snapshot = engine.CreateSnapshot();
        Assert.InRange(snapshot.FrameCount, 4 * Second - 500, 4 * Second + 500);
        Assert.InRange(CountSilent(snapshot.Read(TrackKind.Microphone)), 2 * Second - 500, 2 * Second + 500);
    }

    [Fact]
    public void Pause_freezes_the_timeline()
    {
        using var engine = new CaptureEngine(TimeSpan.FromMinutes(1), _clock);
        var mic = new FakeDevice(TrackKind.Microphone, _clock);
        Run(engine, 1000, mic);
        engine.Pause();
        Run(engine, 30_000, mic);
        using (var paused = engine.CreateSnapshot())
            Assert.InRange(paused.FrameCount, Second - 100, Second + 100);

        engine.Resume();
        Run(engine, 1000, mic);
        using var snapshot = engine.CreateSnapshot();
        Assert.InRange(snapshot.FrameCount, 2 * Second - 500, 2 * Second + 500);
        Assert.True(CountSilent(snapshot.Read(TrackKind.Microphone)) < 500);
    }

    [Fact]
    public void System_sleep_is_not_recorded_as_silence()
    {
        using var engine = new CaptureEngine(TimeSpan.FromMinutes(1), _clock);
        Run(engine, 2000, new FakeDevice(TrackKind.Microphone, _clock));
        _clock.NowHns += 3600L * Internal.HnsPerSecond;
        engine.Pump();
        Run(engine, 1000, new FakeDevice(TrackKind.Microphone, _clock));

        using var snapshot = engine.CreateSnapshot();
        Assert.InRange(snapshot.FrameCount, 2 * Second, 4 * Second);
    }

    [Fact]
    public void Full_queue_drops_and_counts_packets()
    {
        using var engine = new CaptureEngine(TimeSpan.FromMinutes(1), _clock);
        var mic = new FakeDevice(TrackKind.Microphone, _clock);
        for (int i = 0; i < 600; i++) engine.Post(mic.Next(Tone));
        Assert.Equal(88, engine.GetStatus().DroppedPackets);
    }

    [Fact]
    public void Snapshot_memory_is_bounded()
    {
        using var engine = new CaptureEngine(TimeSpan.FromSeconds(15), _clock) { SnapshotBudgetBytes = 200_000 };
        var mic = new FakeDevice(TrackKind.Microphone, _clock);
        Run(engine, 1500, mic);
        using var first = engine.CreateSnapshot();
        Run(engine, 30_000, mic);
        using var second = engine.CreateSnapshot();
        Run(engine, 30_000, mic);

        Assert.Throws<InvalidOperationException>(() => engine.CreateSnapshot());
    }

    /// <summary>
    /// One click per second of real time on both devices, whose clocks disagree by 250 ppm
    /// (900 ms per hour) and whose timestamps jitter. After an hour the clicks must still line up.
    /// </summary>
    [Fact]
    public void Relative_drift_stays_below_20_ms_after_60_minutes()
    {
        using var engine = new CaptureEngine(TimeSpan.FromSeconds(30), _clock);
        var mic = new FakeDevice(TrackKind.Microphone, _clock, ppm: 150);
        var system = new FakeDevice(TrackKind.System, _clock, ppm: -100, rate: 44_100);
        var random = new Random(7);
        long start = _clock.NowHns;

        static float Click(double t) => t % 1.0 is >= 0.5 and < 0.501 ? 0.8f : 0f;

        for (int i = 0; i < 360_000; i++)
        {
            _clock.NowHns = start + (i + 1) * 10 * Ms;
            foreach (FakeDevice device in new[] { mic, system })
            {
                while (device.TimeOf(device.Position + device.PacketFrames) <= (i + 1) * 0.010)
                    engine.Post(device.Next(Click, random.Next(-5000, 5000)));
            }

            engine.Pump();
        }

        using var snapshot = engine.CreateSnapshot();
        List<long> micClicks = Onsets(snapshot.Read(TrackKind.Microphone), 1, snapshot.StartFrame);
        List<long> systemClicks = Onsets(snapshot.Read(TrackKind.System), 2, snapshot.StartFrame);

        Assert.True(micClicks.Count >= 28 && systemClicks.Count >= 28);
        foreach (long click in micClicks.Skip(1).SkipLast(1))
        {
            long other = systemClicks.MinBy(c => Math.Abs(c - click));
            Assert.InRange(Math.Abs(other - click), 0, Second * 20 / 1000);
            long expected = (long)(Math.Floor((double)click / Second) * Second) + Second / 2;
            Assert.InRange(Math.Abs(click - expected), 0, Second * 20 / 1000);
        }

        Assert.InRange(engine.GetStatus().Microphone.DriftPpm, 130, 170);
        Assert.InRange(engine.GetStatus().System.DriftPpm, -120, -80);
        Assert.Equal(0, engine.GetStatus().Microphone.Resyncs + engine.GetStatus().System.Resyncs);
    }

    private static List<long> Onsets(short[] samples, int channels, long start)
    {
        var onsets = new List<long>();
        for (int f = 0; f < samples.Length / channels; f++)
        {
            if (samples[f * channels] < 8000) continue;
            onsets.Add(start + f);
            f += Second / 2;
        }

        return onsets;
    }
}
