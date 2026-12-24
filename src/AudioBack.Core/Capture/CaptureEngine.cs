using System.Diagnostics;
using System.Threading.Channels;
using AudioBack.Core.Audio;
using AudioBack.Core.Buffering;
using AudioBack.Core.Synchronization;

namespace AudioBack.Core.Capture;

/// <summary>Monotonic clock in 100 ns units, on the same base as WASAPI packet timestamps.</summary>
public interface IClock
{
    long NowHns { get; }
}

public sealed class PerformanceClock : IClock
{
    public long NowHns => (long)((Int128)Stopwatch.GetTimestamp() * Internal.HnsPerSecond / Stopwatch.Frequency);
}

public sealed record EngineStatus(
    bool Paused,
    TimeSpan Buffered,
    TimeSpan Capacity,
    long BufferBytes,
    long RetainedBytes,
    long DroppedPackets,
    TrackStats Microphone,
    TrackStats System);

/// <summary>
/// Owns the shared timeline. Capture threads post packets into a bounded queue; a single
/// worker synchronizes them into the rolling buffer.
/// </summary>
public sealed class CaptureEngine : IDisposable
{
    private const int QueueLength = 512;
    private const long ActiveWindowHns = Internal.HnsPerSecond / 5;
    private const long IdleAfterHns = Internal.HnsPerSecond / 2;
    private const long SilenceHoldbackHns = Internal.HnsPerSecond / 2;
    private const long SuspendGapHns = 5 * Internal.HnsPerSecond;

    private readonly IClock _clock;
    private readonly object _gate = new();
    private readonly Channel<CapturePacket> _queue =
        Channel.CreateBounded<CapturePacket>(new BoundedChannelOptions(QueueLength) { SingleReader = false });
    private readonly TrackSynchronizer[] _tracks;
    private readonly long[] _lastPacketHns = [long.MinValue / 2, long.MinValue / 2];
    private readonly CancellationTokenSource _stop = new();

    private Thread? _worker;
    private long _originHns;
    private long _pausedAtHns;
    private long _resumedAtHns;
    private long _lastTickHns;
    private long _dropped;
    private bool _paused;

    public CaptureEngine(TimeSpan capacity, IClock? clock = null)
    {
        _clock = clock ?? new PerformanceClock();
        Buffer = new RollingBuffer(ToFrames(capacity));
        _tracks = [new(TrackKind.Microphone, Buffer), new(TrackKind.System, Buffer)];
        _originHns = _resumedAtHns = _lastTickHns = _clock.NowHns;
    }

    public RollingBuffer Buffer { get; }

    public bool IsPaused { get { lock (_gate) return _paused; } }

    /// <summary>Snapshots are refused once they would keep more than this beyond the live buffer.</summary>
    public long SnapshotBudgetBytes { get; set; } = 1L << 30;

    public TimeSpan Capacity
    {
        get => ToTime(Buffer.CapacityFrames);
        set { lock (_gate) Buffer.CapacityFrames = ToFrames(value); }
    }

    /// <summary>Queues a packet without blocking. Safe to call from a capture thread.</summary>
    public void Post(CapturePacket packet)
    {
        if (!_queue.Writer.TryWrite(packet))
        {
            Interlocked.Increment(ref _dropped);
            packet.Dispose();
        }
    }

    public void Start()
    {
        if (_worker is not null) return;
        _worker = new Thread(Run) { IsBackground = true, Name = "Audio processing", Priority = ThreadPriority.AboveNormal };
        _worker.Start();
    }

    /// <summary>Processes queued packets and fills idle tracks. The worker calls this continuously.</summary>
    public void Pump()
    {
        lock (_gate)
        {
            Drain();
            Tick();
        }
    }

    public void Pause()
    {
        lock (_gate)
        {
            if (_paused) return;
            Drain();
            Tick();
            long now = _clock.NowHns;
            long end = CurrentEnd(now);
            foreach (TrackSynchronizer track in _tracks)
            {
                track.Stop(end);
                track.AdvanceTo(end);
            }

            _paused = true;
            _pausedAtHns = now;
        }
    }

    public void Resume()
    {
        lock (_gate)
        {
            if (!_paused) return;
            Drain();
            long now = _clock.NowHns;
            // Keep the timeline frozen: the pause does not become silence.
            _originHns = now - FramesToHns(Buffer.EndFrame);
            _resumedAtHns = _lastTickHns = now;
            _paused = false;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            Drain();
            Buffer.Clear();
        }
    }

    /// <summary>Captures the current buffer without interrupting recording.</summary>
    /// <exception cref="InvalidOperationException">Earlier snapshots retain too much memory.</exception>
    public AudioSnapshot CreateSnapshot()
    {
        lock (_gate)
        {
            Drain();
            Tick();
            if (Buffer.Pool.LiveBytes - Buffer.AllocatedBytes > SnapshotBudgetBytes)
                throw new InvalidOperationException("Too much audio is held by unsaved snapshots. Save or discard one first.");
            return Buffer.CreateSnapshot(_paused ? Buffer.EndFrame : CurrentEnd(_clock.NowHns));
        }
    }

    public EngineStatus GetStatus()
    {
        lock (_gate)
        {
            return new EngineStatus(
                _paused,
                ToTime(Buffer.BufferedFrames),
                ToTime(Buffer.CapacityFrames),
                Buffer.AllocatedBytes,
                Buffer.Pool.LiveBytes,
                Interlocked.Read(ref _dropped),
                _tracks[0].Stats,
                _tracks[1].Stats);
        }
    }

    /// <summary>Peak level (0 to 1 and above) since the previous call.</summary>
    public float TakePeak(TrackKind track)
    {
        lock (_gate) return _tracks[(int)track].TakePeak();
    }

    public void Dispose()
    {
        _stop.Cancel();
        _worker?.Join();
        _worker = null;
        lock (_gate)
        {
            while (_queue.Reader.TryRead(out CapturePacket? packet)) packet.Dispose();
            Buffer.Dispose();
        }

        _stop.Dispose();
    }

    private void Run()
    {
        while (!_stop.IsCancellationRequested)
        {
            Pump();
            _stop.Token.WaitHandle.WaitOne(20);
        }
    }

    private void Drain()
    {
        while (_queue.Reader.TryRead(out CapturePacket? packet))
        {
            using (packet)
            {
                if (_paused || packet.QpcHns < _resumedAtHns && !packet.Flags.HasFlag(PacketFlags.TimestampError))
                    continue;

                int t = (int)packet.Track;
                _lastPacketHns[t] = _clock.NowHns;
                double frame = (packet.QpcHns - _originHns) * (double)Internal.SampleRate / Internal.HnsPerSecond;
                _tracks[t].Process(packet, frame);
            }
        }
    }

    private void Tick()
    {
        if (_paused) return;
        long now = _clock.NowHns;

        // The process did not run for a long time (system sleep): treat it as a pause.
        if (now - _lastTickHns > SuspendGapHns)
        {
            _originHns += now - _lastTickHns;
            foreach (TrackSynchronizer track in _tracks) track.Stop();
        }

        _lastTickHns = now;
        long silentUpTo = ToFrame(now - SilenceHoldbackHns);
        for (int t = 0; t < _tracks.Length; t++)
        {
            if (now - _lastPacketHns[t] <= IdleAfterHns) continue;
            _tracks[t].Stop();
            _tracks[t].AdvanceTo(silentUpTo);
        }
    }

    // The newest position that every delivering source has reached; silent sources follow them.
    private long CurrentEnd(long now)
    {
        long end = long.MaxValue;
        for (int t = 0; t < _tracks.Length; t++)
        {
            if (now - _lastPacketHns[t] <= ActiveWindowHns)
                end = Math.Min(end, _tracks[t].Cursor);
        }

        return end != long.MaxValue ? end : Math.Max(Buffer.EndFrame, ToFrame(now));
    }

    private long ToFrame(long qpcHns) =>
        Math.Max(0, (long)((Int128)(qpcHns - _originHns) * Internal.SampleRate / Internal.HnsPerSecond));

    private static long FramesToHns(long frames) => (long)((Int128)frames * Internal.HnsPerSecond / Internal.SampleRate);

    private static long ToFrames(TimeSpan time) => (long)Math.Round(time.TotalSeconds * Internal.SampleRate);

    private static TimeSpan ToTime(long frames) => TimeSpan.FromSeconds((double)frames / Internal.SampleRate);
}
