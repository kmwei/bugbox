using System.Text.Json.Serialization;

namespace BugBox.Core;

public sealed class ProcessMetric
{
    public int Pid { get; set; }
    public string Name { get; set; } = "";
    public double CpuPercent { get; set; }
    public long WorkingSetBytes { get; set; }
    public string? Path { get; set; }
}

public sealed class TimelineSample
{
    public DateTimeOffset At { get; set; }
    public double CpuPercent { get; set; }
    public long MemoryUsedBytes { get; set; }
    public long MemoryTotalBytes { get; set; }
    public int ProcessCount { get; set; }
    public string? TopProcess { get; set; }
    public List<ProcessMetric> Processes { get; set; } = new();
}

public sealed class ProcessChange
{
    public DateTimeOffset At { get; set; }
    public string Kind { get; set; } = "";
    public int Pid { get; set; }
    public string Name { get; set; } = "";
}

public sealed class EventRecordInfo
{
    public DateTimeOffset At { get; set; }
    public string Log { get; set; } = "";
    public string Level { get; set; } = "";
    public string Source { get; set; } = "";
    public int EventId { get; set; }
    public string Message { get; set; } = "";
}

public sealed class CrashRecord
{
    public DateTimeOffset At { get; set; }
    public string Kind { get; set; } = "";
    public string Application { get; set; } = "";
    public string Summary { get; set; } = "";
    public string? Path { get; set; }
}

public sealed class ScreenFrame
{
    public DateTimeOffset At { get; set; }
    public string WindowTitle { get; set; } = "";
    public string ProcessName { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public string Sha256 { get; set; } = "";
    public string? FileName { get; set; }

    [JsonIgnore]
    public byte[] JpegBytes { get; set; } = Array.Empty<byte>();
}

public sealed class ScreenFrameInfo
{
    public DateTimeOffset At { get; set; }
    public string WindowTitle { get; set; } = "";
    public string ProcessName { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public string Sha256 { get; set; } = "";
    public string? FileName { get; set; }
}

public sealed class BufferSnapshot
{
    public int SchemaVersion { get; set; } = 1;
    public DateTimeOffset RecordedAt { get; set; }
    public int WindowSeconds { get; set; } = 60;
    public bool Recording { get; set; }
    public bool ScreenCaptureEnabled { get; set; }
    public List<TimelineSample> Samples { get; set; } = new();
    public List<ProcessChange> ProcessChanges { get; set; } = new();
    public List<ScreenFrameInfo> ScreenChanges { get; set; } = new();
    public List<string> Notes { get; set; } = new();
}

public sealed class MachineInfo
{
    public string Os { get; set; } = "";
    public int ProcessorCount { get; set; }
    public string Runtime { get; set; } = "";
}

public sealed class IncidentSummary
{
    public DateTimeOffset WindowStart { get; set; }
    public DateTimeOffset WindowEnd { get; set; }
    public int SampleCount { get; set; }
    public double PeakCpuPercent { get; set; }
    public long PeakMemoryUsedBytes { get; set; }
    public int EventCount { get; set; }
    public int CrashCount { get; set; }
    public int ScreenChangeCount { get; set; }
}

public sealed class RedactionReport
{
    public bool Applied { get; set; }
    public Dictionary<string, int> Hits { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class IncidentDocument
{
    public int SchemaVersion { get; set; } = 1;
    public string Product { get; set; } = "BugBox";
    public DateTimeOffset CapturedAt { get; set; }
    public int WindowSeconds { get; set; } = 60;
    public MachineInfo Machine { get; set; } = new();
    public IncidentSummary Summary { get; set; } = new();
    public List<TimelineSample> Timeline { get; set; } = new();
    public List<ProcessChange> ProcessChanges { get; set; } = new();
    public List<EventRecordInfo> Events { get; set; } = new();
    public List<CrashRecord> Crashes { get; set; } = new();
    public List<ScreenFrameInfo> ScreenChanges { get; set; } = new();
    public List<string> Notes { get; set; } = new();
    public RedactionReport Redaction { get; set; } = new();
}

public sealed class RedactionPreview
{
    public IncidentDocument Original { get; set; } = new();
    public IncidentDocument Redacted { get; set; } = new();
    public string Markdown { get; set; } = "";
    public string Json { get; set; } = "";
    public string OriginalMarkdown { get; set; } = "";
    public RedactionReport Report { get; set; } = new();
}

public sealed class ExportResult
{
    public string Directory { get; set; } = "";
    public string MarkdownPath { get; set; } = "";
    public string JsonPath { get; set; } = "";
}

public sealed class BugBoxSettings
{
    public bool ScreenCaptureEnabled { get; set; }
    public int WindowSeconds { get; set; } = 60;
    public int SampleIntervalMs { get; set; } = 1000;
    public int PersistIntervalMs { get; set; } = 5000;
}

public sealed class CoverRect
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}

public sealed class FrozenScene
{
    public DateTimeOffset FrozenAt { get; set; }
    public BufferSnapshot Buffer { get; set; } = new();
    public IncidentDocument Document { get; set; } = new();
    public List<ScreenFrame> Frames { get; set; } = new();
}

public sealed class ScreenshotExportDecision
{
    public bool Confirmed { get; set; }
    public Dictionary<string, List<CoverRect>> CoversBySha256 { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static ScreenshotExportDecision Omit { get; } = new() { Confirmed = false };

    public static ScreenshotExportDecision Include(IReadOnlyDictionary<string, List<CoverRect>>? covers = null)
    {
        var decision = new ScreenshotExportDecision { Confirmed = true };
        if (covers == null)
            return decision;
        foreach (var kv in covers)
            decision.CoversBySha256[kv.Key] = kv.Value.Select(CloneCover).ToList();
        return decision;
    }

    private static CoverRect CloneCover(CoverRect cover) => new()
    {
        X = cover.X,
        Y = cover.Y,
        Width = cover.Width,
        Height = cover.Height
    };
}
