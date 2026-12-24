using AudioBack.Core.Audio;
using AudioBack.Core.Buffering;
using Xunit;

namespace AudioBack.Core.Tests;

public class RollingBufferTests
{
    private const int Second = Internal.SampleRate;

    // Every frame carries a value derived from its absolute position.
    private static short Value(long frame) => (short)(frame % 30_011 + 1);

    private static void Fill(RollingBuffer buffer, long from, long to)
    {
        var chunk = new short[480];
        for (long frame = from; frame < to; frame += chunk.Length)
        {
            int count = (int)Math.Min(chunk.Length, to - frame);
            for (int i = 0; i < count; i++) chunk[i] = Value(frame + i);
            buffer.Write(TrackKind.Microphone, frame, chunk.AsSpan(0, count));
            buffer.Commit(TrackKind.Microphone, frame + count);
        }
    }

    private static void AssertContent(AudioSnapshot snapshot)
    {
        short[] samples = snapshot.Read(TrackKind.Microphone);
        for (int i = 0; i < samples.Length; i++)
            Assert.Equal(Value(snapshot.StartFrame + i), samples[i]);
    }

    [Fact]
    public void Wraparound_keeps_exactly_the_newest_frames()
    {
        using var buffer = new RollingBuffer(3 * Second);
        Fill(buffer, 0, 10 * Second + 123);

        using var snapshot = buffer.CreateSnapshot(buffer.EndFrame);
        Assert.Equal(3 * Second, snapshot.FrameCount);
        Assert.Equal(7 * Second + 123, snapshot.StartFrame);
        AssertContent(snapshot);
        Assert.True(buffer.AllocatedBytes <= 4 * Second * 2);
    }

    [Fact]
    public void Partial_blocks_report_the_real_duration()
    {
        using var buffer = new RollingBuffer(10 * Second);
        Fill(buffer, 0, Second + 17);

        using var snapshot = buffer.CreateSnapshot(buffer.EndFrame);
        Assert.Equal(Second + 17, snapshot.FrameCount);
        AssertContent(snapshot);
    }

    [Fact]
    public void Silence_allocates_nothing_and_reads_as_zero()
    {
        using var buffer = new RollingBuffer(10 * Second);
        buffer.Commit(TrackKind.System, 5 * Second);

        using var snapshot = buffer.CreateSnapshot(buffer.EndFrame);
        Assert.Equal(0, buffer.AllocatedBytes);
        Assert.All(snapshot.Read(TrackKind.System), s => Assert.Equal(0, s));
    }

    [Fact]
    public void Committed_audio_cannot_be_overwritten()
    {
        using var buffer = new RollingBuffer(10 * Second);
        Fill(buffer, 0, 1000);
        buffer.Write(TrackKind.Microphone, 0, new short[1000]);

        using var snapshot = buffer.CreateSnapshot(1000);
        AssertContent(snapshot);
    }

    [Fact]
    public void Snapshot_survives_wraparound_clear_and_reuse_of_the_pool()
    {
        using var buffer = new RollingBuffer(2 * Second);
        Fill(buffer, 0, 2 * Second + 100);
        var first = buffer.CreateSnapshot(buffer.EndFrame);
        var second = buffer.CreateSnapshot(buffer.EndFrame);

        Fill(buffer, 2 * Second + 100, 20 * Second);
        buffer.Clear();
        Fill(buffer, 20 * Second, 25 * Second);

        AssertContent(first);
        first.Dispose();
        AssertContent(second);
        second.Dispose();
        second.Dispose();
    }

    [Fact]
    public void All_memory_is_released()
    {
        var pool = new BlockPool();
        var buffer = new RollingBuffer(2 * Second, pool);
        Fill(buffer, 0, 5 * Second + 7);
        var snapshots = Enumerable.Range(0, 5).Select(_ => buffer.CreateSnapshot(buffer.EndFrame)).ToList();
        buffer.Dispose();
        Assert.True(pool.LiveBytes > 0);

        snapshots.ForEach(s => s.Dispose());
        Assert.Equal(0, pool.LiveBytes);
    }

    [Fact]
    public void Shrinking_keeps_recent_audio_and_growing_does_not_revive_old_audio()
    {
        using var buffer = new RollingBuffer(8 * Second);
        Fill(buffer, 0, 8 * Second);

        buffer.CapacityFrames = 2 * Second;
        buffer.CapacityFrames = 8 * Second;
        Assert.Equal(2 * Second, buffer.BufferedFrames);

        Fill(buffer, 8 * Second, 9 * Second);
        using var snapshot = buffer.CreateSnapshot(buffer.EndFrame);
        Assert.Equal(3 * Second, snapshot.FrameCount);
        AssertContent(snapshot);
    }

    [Fact]
    public async Task Snapshots_taken_while_writing_are_consistent()
    {
        using var buffer = new RollingBuffer(2 * Second);
        Task writer = Task.Run(() => Fill(buffer, 0, 200 * Second), TestContext.Current.CancellationToken);
        do
        {
            using var snapshot = buffer.CreateSnapshot(buffer.EndFrame);
            AssertContent(snapshot);
        }
        while (!writer.IsCompleted);

        await writer;
    }
}
