using System.Text;

namespace BugBox.Core;

public static class IncidentExport
{
    public static string ToJson(IncidentDocument document) => JsonUtil.Serialize(document);

    public static string ToMarkdown(IncidentDocument document)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# BugBox incident");
        sb.AppendLine();
        sb.AppendLine($"- Captured at: {document.CapturedAt:O}");
        sb.AppendLine($"- Window: last {document.WindowSeconds} seconds");
        sb.AppendLine($"- OS: {document.Machine.Os}");
        sb.AppendLine($"- Processors: {document.Machine.ProcessorCount}");
        sb.AppendLine($"- Samples: {document.Summary.SampleCount}");
        sb.AppendLine($"- Peak CPU: {document.Summary.PeakCpuPercent:0.##}%");
        sb.AppendLine($"- Peak memory: {FormatBytes(document.Summary.PeakMemoryUsedBytes)}");
        sb.AppendLine($"- Events: {document.Summary.EventCount}");
        sb.AppendLine($"- Crashes: {document.Summary.CrashCount}");
        sb.AppendLine($"- Screen changes: {document.Summary.ScreenChangeCount}");
        sb.AppendLine();

        if (document.Redaction.Applied)
        {
            sb.AppendLine("## Privacy redaction");
            sb.AppendLine();
            sb.AppendLine("This export was redacted before it was written.");
            if (document.Redaction.Hits.Count == 0)
                sb.AppendLine("- No sensitive patterns were matched.");
            else
            {
                foreach (var hit in document.Redaction.Hits.OrderBy(h => h.Key))
                    sb.AppendLine($"- {hit.Key}: {hit.Value}");
            }
            sb.AppendLine();
        }

        sb.AppendLine("## Timeline");
        sb.AppendLine();
        sb.AppendLine("| Time (UTC) | CPU % | Memory used | Processes | Top process |");
        sb.AppendLine("| --- | ---: | ---: | ---: | --- |");
        foreach (var sample in document.Timeline)
        {
            sb.AppendLine($"| {sample.At:HH:mm:ss} | {sample.CpuPercent:0.##} | {FormatBytes(sample.MemoryUsedBytes)} | {sample.ProcessCount} | {Escape(sample.TopProcess)} |");
        }
        sb.AppendLine();

        var latest = document.Timeline.LastOrDefault();
        sb.AppendLine("## Processes at capture");
        sb.AppendLine();
        if (latest == null || latest.Processes.Count == 0)
        {
            sb.AppendLine("No process sample was available.");
        }
        else
        {
            sb.AppendLine("| PID | Name | CPU % | Working set | Path |");
            sb.AppendLine("| ---: | --- | ---: | ---: | --- |");
            foreach (var p in latest.Processes)
                sb.AppendLine($"| {p.Pid} | {Escape(p.Name)} | {p.CpuPercent:0.##} | {FormatBytes(p.WorkingSetBytes)} | {Escape(p.Path)} |");
        }
        sb.AppendLine();

        sb.AppendLine("## Process changes");
        sb.AppendLine();
        if (document.ProcessChanges.Count == 0)
            sb.AppendLine("No process start/exit was observed in the window.");
        else
        {
            foreach (var change in document.ProcessChanges)
                sb.AppendLine($"- {change.At:HH:mm:ss} {change.Kind} {Escape(change.Name)} (pid {change.Pid})");
        }
        sb.AppendLine();

        sb.AppendLine("## Windows events");
        sb.AppendLine();
        if (document.Events.Count == 0)
            sb.AppendLine("No matching Windows events were collected.");
        else
        {
            foreach (var ev in document.Events)
            {
                sb.AppendLine($"### {ev.At:O} [{ev.Log}/{ev.Level}] {Escape(ev.Source)} ({ev.EventId})");
                sb.AppendLine();
                sb.AppendLine("```");
                sb.AppendLine(ev.Message);
                sb.AppendLine("```");
                sb.AppendLine();
            }
        }

        sb.AppendLine("## Crashes");
        sb.AppendLine();
        if (document.Crashes.Count == 0)
            sb.AppendLine("No crash records were collected.");
        else
        {
            foreach (var crash in document.Crashes)
            {
                sb.AppendLine($"- {crash.At:O} **{Escape(crash.Kind)}** {Escape(crash.Application)}");
                sb.AppendLine($"  - {Escape(crash.Summary)}");
                if (!string.IsNullOrWhiteSpace(crash.Path))
                    sb.AppendLine($"  - Path: `{crash.Path}`");
            }
        }
        sb.AppendLine();

        sb.AppendLine("## Screen changes");
        sb.AppendLine();
        if (document.ScreenChanges.Count == 0)
            sb.AppendLine("Screen recording was off, unsupported, or no visual change was captured.");
        else
        {
            foreach (var frame in document.ScreenChanges)
            {
                sb.AppendLine($"- {frame.At:HH:mm:ss} {Escape(frame.ProcessName)} — {Escape(frame.WindowTitle)} ({frame.Width}x{frame.Height})");
                if (!string.IsNullOrWhiteSpace(frame.FileName))
                    sb.AppendLine($"  - Image: `{frame.FileName}`");
            }
        }
        sb.AppendLine();

        sb.AppendLine("## Notes");
        sb.AppendLine();
        if (document.Notes.Count == 0)
            sb.AppendLine("None.");
        else
        {
            foreach (var note in document.Notes)
                sb.AppendLine($"- {note}");
        }

        return sb.ToString();
    }

    public static RedactionPreview BuildPreview(IncidentDocument original)
    {
        var redacted = Redactor.RedactDocument(original, out var report);
        return new RedactionPreview
        {
            Original = original,
            Redacted = redacted,
            OriginalMarkdown = ToMarkdown(CloneUnredacted(original)),
            Markdown = ToMarkdown(redacted),
            Json = ToJson(redacted),
            Report = report
        };
    }

    public static ExportResult WriteConfirmedExport(
        RedactionPreview preview,
        IReadOnlyList<ScreenFrame>? frames = null,
        ScreenshotExportDecision? screenshots = null)
    {
        var stamp = preview.Redacted.CapturedAt.UtcDateTime.ToString("yyyyMMdd-HHmmss");
        var dir = Path.Combine(BugBoxPaths.CapturesDirectory, stamp);
        Directory.CreateDirectory(dir);

        var includeScreenshots = screenshots?.Confirmed == true && frames != null && frames.Count > 0;
        if (includeScreenshots)
        {
            Directory.CreateDirectory(Path.Combine(dir, "screens"));
            var index = 1;
            foreach (var frame in frames!)
            {
                screenshots!.CoversBySha256.TryGetValue(frame.Sha256, out var covers);
                var prepared = ImageRedactor.ApplyCovers(frame, covers);
                var name = $"screens/{index:000}.jpg";
                File.WriteAllBytes(Path.Combine(dir, name), prepared.JpegBytes);
                var info = preview.Redacted.ScreenChanges.FirstOrDefault(s =>
                    string.Equals(s.Sha256, frame.Sha256, StringComparison.OrdinalIgnoreCase) && s.FileName == null);
                if (info != null)
                {
                    info.FileName = name;
                    info.Sha256 = prepared.Sha256;
                    info.Width = prepared.Width;
                    info.Height = prepared.Height;
                }
                index++;
            }
            preview.Redacted.Notes.Add("Screenshots were reviewed and confirmed before they were written.");
            preview.Markdown = ToMarkdown(preview.Redacted);
            preview.Json = ToJson(preview.Redacted);
        }
        else if (frames != null && frames.Count > 0)
        {
            foreach (var info in preview.Redacted.ScreenChanges)
                info.FileName = null;
            preview.Redacted.Notes.Add("Screenshots were frozen with this incident but were not written because they were not separately confirmed.");
            preview.Redacted.Summary.ScreenChangeCount = preview.Redacted.ScreenChanges.Count;
            preview.Markdown = ToMarkdown(preview.Redacted);
            preview.Json = ToJson(preview.Redacted);
        }

        var markdownPath = Path.Combine(dir, "incident.md");
        var jsonPath = Path.Combine(dir, "incident.json");
        File.WriteAllText(markdownPath, preview.Markdown);
        File.WriteAllText(jsonPath, preview.Json);
        File.WriteAllText(BugBoxPaths.LatestCapturePointerPath, dir);

        return new ExportResult
        {
            Directory = dir,
            MarkdownPath = markdownPath,
            JsonPath = jsonPath
        };
    }

    public static IncidentDocument? TryLoadLatestCapture()
    {
        try
        {
            if (!File.Exists(BugBoxPaths.LatestCapturePointerPath))
                return null;
            var dir = File.ReadAllText(BugBoxPaths.LatestCapturePointerPath).Trim();
            var jsonPath = Path.Combine(dir, "incident.json");
            if (!File.Exists(jsonPath))
                return null;
            return JsonUtil.Deserialize<IncidentDocument>(File.ReadAllText(jsonPath));
        }
        catch
        {
            return null;
        }
    }

    public static IReadOnlyList<string> ListCaptureDirectories()
    {
        if (!Directory.Exists(BugBoxPaths.CapturesDirectory))
            return Array.Empty<string>();
        return Directory.GetDirectories(BugBoxPaths.CapturesDirectory)
            .OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static IncidentDocument CloneUnredacted(IncidentDocument source)
    {
        var clone = JsonUtil.Deserialize<IncidentDocument>(JsonUtil.Serialize(source)) ?? source;
        clone.Redaction = new RedactionReport { Applied = false };
        return clone;
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "0 B";
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return $"{value:0.##} {units[unit]}";
    }

    private static string Escape(string? value) =>
        (value ?? "").Replace("|", "\\|").Replace("\n", " ");
}
