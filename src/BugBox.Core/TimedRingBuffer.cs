namespace BugBox.Core;

/// <summary>
/// Keeps only items whose timestamps fall inside a sliding time window.
/// </summary>
public sealed class TimedRingBuffer<T>
{
    private readonly TimeSpan _window;
    private readonly List<(DateTimeOffset At, T Item)> _items = new();
    private readonly object _gate = new();

    public TimedRingBuffer(TimeSpan window)
    {
        if (window <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(window));
        _window = window;
    }

    public TimeSpan Window => _window;

    public int Count
    {
        get
        {
            lock (_gate)
            {
                PruneUnlocked(DateTimeOffset.UtcNow);
                return _items.Count;
            }
        }
    }

    public void Add(DateTimeOffset at, T item)
    {
        lock (_gate)
        {
            _items.Add((at, item));
            PruneUnlocked(at);
        }
    }

    public IReadOnlyList<T> Snapshot(DateTimeOffset? now = null)
    {
        lock (_gate)
        {
            PruneUnlocked(now ?? DateTimeOffset.UtcNow);
            return _items.Select(x => x.Item).ToList();
        }
    }

    public DateTimeOffset? LatestAt()
    {
        lock (_gate)
        {
            return _items.Count == 0 ? null : _items[^1].At;
        }
    }

    public void Clear()
    {
        lock (_gate) _items.Clear();
    }

    private void PruneUnlocked(DateTimeOffset now)
    {
        var cutoff = now - _window;
        var remove = 0;
        while (remove < _items.Count && _items[remove].At < cutoff)
            remove++;
        if (remove > 0)
            _items.RemoveRange(0, remove);
    }
}
