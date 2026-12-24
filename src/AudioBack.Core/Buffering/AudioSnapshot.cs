using AudioBack.Core.Audio;

namespace AudioBack.Core.Buffering;

/// <summary>An immutable view of both tracks over an exact frame range.</summary>
public sealed class AudioSnapshot : IDisposable
{
    private AudioBlock?[][]? _tracks;

    internal AudioSnapshot(long startFrame, long frameCount, AudioBlock?[][] tracks)
    {
        StartFrame = startFrame;
        FrameCount = frameCount;
        _tracks = tracks;
    }

    public long StartFrame { get; }
    public long FrameCount { get; }
    public TimeSpan Duration => TimeSpan.FromSeconds((double)FrameCount / Internal.SampleRate);

    /// <summary>Copies interleaved samples starting at an offset from the snapshot start. Gaps read as silence.</summary>
    /// <returns>Frames copied.</returns>
    public int Read(TrackKind track, long offset, Span<short> destination)
    {
        AudioBlock?[][] tracks = _tracks ?? throw new ObjectDisposedException(nameof(AudioSnapshot));
        ArgumentOutOfRangeException.ThrowIfNegative(offset);

        int channels = Internal.Channels(track);
        int total = (int)Math.Clamp(FrameCount - offset, 0, destination.Length / channels);
        long firstBlock = StartFrame / BlockPool.BlockFrames;
        long frame = StartFrame + offset;

        for (int done = 0; done < total;)
        {
            int within = (int)(frame % BlockPool.BlockFrames);
            int count = Math.Min(BlockPool.BlockFrames - within, total - done);
            Span<short> target = destination.Slice(done * channels, count * channels);
            AudioBlock? block = tracks[(int)track][frame / BlockPool.BlockFrames - firstBlock];

            if (block is null) target.Clear();
            else block.Samples.AsSpan(within * channels, target.Length).CopyTo(target);

            done += count;
            frame += count;
        }

        return total;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _tracks, null) is not { } tracks) return;
        foreach (AudioBlock?[] track in tracks)
            foreach (AudioBlock? block in track)
                block?.Release();
    }
}
