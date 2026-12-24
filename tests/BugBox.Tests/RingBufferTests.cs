using BugBox.Core;

namespace BugBox.Tests;

public class RingBufferTests
{
    [Fact]
    public void Keeps_only_items_inside_the_window()
    {
        var buffer = new TimedRingBuffer<string>(TimeSpan.FromSeconds(60));
        var t0 = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        buffer.Add(t0, "old");
        buffer.Add(t0.AddSeconds(30), "mid");
        buffer.Add(t0.AddSeconds(61), "new");

        var snapshot = buffer.Snapshot(t0.AddSeconds(61));
        Assert.Equal(new[] { "mid", "new" }, snapshot);
    }

    [Fact]
    public void Snapshot_is_a_copy_and_does_not_mutate_later_adds()
    {
        var buffer = new TimedRingBuffer<int>(TimeSpan.FromSeconds(60));
        var now = DateTimeOffset.UtcNow;
        buffer.Add(now, 1);
        var first = buffer.Snapshot(now);
        buffer.Add(now.AddSeconds(1), 2);
        Assert.Equal(new[] { 1 }, first);
        Assert.Equal(new[] { 1, 2 }, buffer.Snapshot(now.AddSeconds(1)));
    }

    [Fact]
    public void Rejects_a_non_positive_window()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TimedRingBuffer<int>(TimeSpan.Zero));
    }
}
