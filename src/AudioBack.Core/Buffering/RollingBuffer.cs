using AudioBack.Core.Audio;

namespace AudioBack.Core.Buffering;

/// <summary>
/// Retains the newest audio of both tracks on a shared frame timeline, in fixed-size blocks.
/// A block that has never received non-zero audio is not allocated.
/// </summary>
public sealed class RollingBuffer : IDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<long, AudioBlock>[] _blocks = [new(), new()];
    private readonly long[] _committed = new long[Internal.TrackCount];
    private long _capacity;
    private long _floor;
    private long _end;
    private long _firstBlock;

    public RollingBuffer(long capacityFrames, BlockPool? pool = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacityFrames);
        _capacity = capacityFrames;
        Pool = pool ?? new BlockPool();
    }

    public BlockPool Pool { get; }

    public long CapacityFrames
    {
        get { lock (_gate) return _capacity; }
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            lock (_gate)
            {
                // Audio that was already discarded cannot come back when the capacity grows.
                _floor = Start;
                _capacity = value;
                Trim();
            }
        }
    }

    public long EndFrame { get { lock (_gate) return _end; } }

    public long StartFrame { get { lock (_gate) return Start; } }

    public long BufferedFrames { get { lock (_gate) return _end - Start; } }

    /// <summary>Audio payload currently allocated by this buffer, excluding snapshot copies.</summary>
    public long AllocatedBytes
    {
        get
        {
            lock (_gate)
                return (_blocks[0].Count + _blocks[1].Count * 2L) * BlockPool.BlockFrames * sizeof(short);
        }
    }

    private long Start => Math.Max(_floor, _end - _capacity);

    /// <summary>Writes audio. Frames before the committed position are immutable and are ignored.</summary>
    public void Write(TrackKind track, long frame, ReadOnlySpan<short> samples)
    {
        int t = (int)track;
        int channels = Internal.Channels(track);
        lock (_gate)
        {
            long skip = Math.Max(_committed[t], Start) - frame;
            if (skip > 0)
            {
                if (skip * channels >= samples.Length) return;
                samples = samples[(int)(skip * channels)..];
                frame += skip;
            }

            while (!samples.IsEmpty)
            {
                long index = frame / BlockPool.BlockFrames;
                int offset = (int)(frame % BlockPool.BlockFrames);
                int count = Math.Min(BlockPool.BlockFrames - offset, samples.Length / channels);
                ReadOnlySpan<short> chunk = samples[..(count * channels)];

                if (!_blocks[t].TryGetValue(index, out AudioBlock? block) && chunk.ContainsAnyExcept((short)0))
                    _blocks[t][index] = block = Pool.Rent(channels);
                if (block is not null)
                    chunk.CopyTo(block.Samples.AsSpan(offset * channels));

                samples = samples[chunk.Length..];
                frame += count;
            }
        }
    }

    /// <summary>Publishes a track up to a frame: everything before it is final.</summary>
    public void Commit(TrackKind track, long frame)
    {
        lock (_gate)
        {
            int t = (int)track;
            if (frame <= _committed[t]) return;
            _committed[t] = frame;
            if (frame > _end)
            {
                _end = frame;
                Trim();
            }
        }
    }

    /// <summary>Forgets all retained audio. Snapshots are not affected.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _floor = _end;
            ReleaseAll();
            _firstBlock = _end / BlockPool.BlockFrames;
        }
    }

    public AudioSnapshot CreateSnapshot(long endFrame)
    {
        lock (_gate)
        {
            long end = Math.Max(endFrame, _floor);
            long start = Math.Min(end, Math.Max(_floor, end - _capacity));
            long first = start / BlockPool.BlockFrames;
            long last = end == start ? first - 1 : (end - 1) / BlockPool.BlockFrames;
            var tracks = new AudioBlock?[Internal.TrackCount][];

            for (int t = 0; t < Internal.TrackCount; t++)
            {
                tracks[t] = new AudioBlock?[last - first + 1];
                for (long index = first; index <= last; index++)
                {
                    if (!_blocks[t].TryGetValue(index, out AudioBlock? block)) continue;

                    long blockEnd = (index + 1) * BlockPool.BlockFrames;
                    if (blockEnd <= _committed[t])
                    {
                        tracks[t][index - first] = block.AddReference();
                    }
                    else
                    {
                        // Still being written: take a private copy.
                        AudioBlock copy = Pool.Rent(Internal.Channels((TrackKind)t));
                        block.Samples.CopyTo(copy.Samples, 0);
                        tracks[t][index - first] = copy;
                    }
                }
            }

            return new AudioSnapshot(start, end - start, tracks);
        }
    }

    public void Dispose()
    {
        lock (_gate) ReleaseAll();
    }

    private void Trim()
    {
        long keepFrom = Start / BlockPool.BlockFrames;
        for (; _firstBlock < keepFrom; _firstBlock++)
        {
            foreach (var track in _blocks)
            {
                if (track.Remove(_firstBlock, out AudioBlock? block))
                    block.Release();
            }
        }
    }

    private void ReleaseAll()
    {
        foreach (var track in _blocks)
        {
            foreach (AudioBlock block in track.Values) block.Release();
            track.Clear();
        }
    }
}
