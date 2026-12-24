using System.Collections.Concurrent;
using AudioBack.Core.Audio;

namespace AudioBack.Core.Buffering;

/// <summary>A reference counted piece of one track. It goes back to the pool when unused.</summary>
internal sealed class AudioBlock
{
    private readonly BlockPool _pool;
    private int _references = 1;

    internal AudioBlock(BlockPool pool, short[] samples)
    {
        _pool = pool;
        Samples = samples;
    }

    public short[] Samples { get; private set; }

    public AudioBlock AddReference()
    {
        if (Interlocked.Increment(ref _references) <= 1)
            throw new InvalidOperationException("The block was already released.");
        return this;
    }

    public void Release()
    {
        int left = Interlocked.Decrement(ref _references);
        if (left < 0) throw new InvalidOperationException("The block was released twice.");
        if (left > 0) return;

        short[] samples = Samples;
        Samples = [];
        _pool.Return(samples);
    }
}

public sealed class BlockPool
{
    public const int BlockFrames = Internal.SampleRate;
    private const int MaxIdlePerSize = 8;

    private readonly ConcurrentBag<short[]> _mono = [];
    private readonly ConcurrentBag<short[]> _stereo = [];
    private long _liveBytes;

    /// <summary>Bytes held by the rolling buffer and by snapshots.</summary>
    public long LiveBytes => Interlocked.Read(ref _liveBytes);

    internal AudioBlock Rent(int channels)
    {
        var bag = channels == 1 ? _mono : _stereo;
        if (bag.TryTake(out short[]? samples)) Array.Clear(samples);
        else samples = new short[BlockFrames * channels];

        Interlocked.Add(ref _liveBytes, samples.Length * sizeof(short));
        return new AudioBlock(this, samples);
    }

    internal void Return(short[] samples)
    {
        Interlocked.Add(ref _liveBytes, -samples.Length * sizeof(short));
        var bag = samples.Length == BlockFrames ? _mono : _stereo;
        if (bag.Count < MaxIdlePerSize) bag.Add(samples);
    }
}
