namespace BugBox.Core;

public sealed class HistoryPoint
{
    public DateTimeOffset At { get; set; }
    public double CpuPercent { get; set; }
    public double MemoryPercent { get; set; }
    public long MemoryUsedBytes { get; set; }
    public long MemoryTotalBytes { get; set; }
}

public sealed class NotableEvent
{
    public DateTimeOffset At { get; set; }
    public string Kind { get; set; } = "";
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
}

public static class IncidentTimeline
{
    public const double SpikeAbsolutePercent = 40;
    public const double SpikeDeltaPercent = 20;

    public static List<HistoryPoint> BuildHistory(IReadOnlyList<TimelineSample> samples)
    {
        var points = new List<HistoryPoint>(samples.Count);
        foreach (var sample in samples)
        {
            var memoryPercent = sample.MemoryTotalBytes <= 0
                ? 0
                : sample.MemoryUsedBytes * 100.0 / sample.MemoryTotalBytes;
            points.Add(new HistoryPoint
            {
                At = sample.At,
                CpuPercent = sample.CpuPercent,
                MemoryPercent = Math.Clamp(memoryPercent, 0, 100),
                MemoryUsedBytes = sample.MemoryUsedBytes,
                MemoryTotalBytes = sample.MemoryTotalBytes
            });
        }
        return points;
    }

    public static List<NotableEvent> Build(
        BufferSnapshot buffer,
        IEnumerable<EventRecordInfo>? events = null,
        IEnumerable<CrashRecord>? crashes = null)
    {
        var items = new List<NotableEvent>();

        foreach (var change in buffer.ProcessChanges)
        {
            var started = string.Equals(change.Kind, "started", StringComparison.OrdinalIgnoreCase);
            items.Add(new NotableEvent
            {
                At = change.At,
                Kind = started ? "process-start" : "process-exit",
                Title = (started ? "进程启动 " : "进程退出 ") + change.Name,
                Detail = "pid " + change.Pid
            });
        }

        foreach (var frame in buffer.ScreenChanges)
        {
            items.Add(new NotableEvent
            {
                At = frame.At,
                Kind = "captured-event",
                Title = "捕获屏幕 " + frame.ProcessName,
                Detail = frame.WindowTitle
            });
        }

        TimelineSample? previous = null;
        foreach (var sample in buffer.Samples)
        {
            var jumped = previous != null && sample.CpuPercent - previous.CpuPercent >= SpikeDeltaPercent;
            var crossed = sample.CpuPercent >= SpikeAbsolutePercent &&
                          (previous == null || previous.CpuPercent < SpikeAbsolutePercent);
            if (jumped || crossed)
            {
                items.Add(new NotableEvent
                {
                    At = sample.At,
                    Kind = "cpu-spike",
                    Title = "CPU 升高 " + sample.CpuPercent.ToString("0.0") + "%",
                    Detail = string.IsNullOrWhiteSpace(sample.TopProcess) ? "" : sample.TopProcess
                });
            }
            previous = sample;
        }

        if (crashes != null)
        {
            foreach (var crash in crashes)
            {
                items.Add(new NotableEvent
                {
                    At = crash.At,
                    Kind = "crash",
                    Title = "崩溃 " + crash.Application,
                    Detail = crash.Kind
                });
            }
        }

        if (events != null)
        {
            foreach (var ev in events)
            {
                items.Add(new NotableEvent
                {
                    At = ev.At,
                    Kind = "event",
                    Title = ev.Level + " " + ev.Source,
                    Detail = ev.Log + " / " + ev.EventId
                });
            }
        }

        return items
            .OrderByDescending(item => item.At)
            .ThenBy(item => item.Kind, StringComparer.Ordinal)
            .ToList();
    }

    public static List<NotableEvent> Build(IncidentDocument document) =>
        Build(
            new BufferSnapshot
            {
                Samples = document.Timeline,
                ProcessChanges = document.ProcessChanges,
                ScreenChanges = document.ScreenChanges
            },
            document.Events,
            document.Crashes);
}
