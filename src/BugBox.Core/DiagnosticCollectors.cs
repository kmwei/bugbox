using System.Diagnostics;
using System.Runtime.Versioning;

namespace BugBox.Core;

public static class DiagnosticCollectors
{
    public static List<EventRecordInfo> CollectEvents(TimeSpan lookback, List<string> notes)
    {
        var events = new List<EventRecordInfo>();
        if (!OperatingSystem.IsWindows())
        {
            notes.Add("Windows event logs are collected only when BugBox runs on Windows.");
            return events;
        }

        CollectEventsWindows(lookback, notes, events);
        return events;
    }

    public static List<CrashRecord> CollectCrashes(TimeSpan lookback, List<string> notes)
    {
        var crashes = new List<CrashRecord>();
        if (!OperatingSystem.IsWindows())
        {
            notes.Add("Windows crash dumps and WER reports are collected only when BugBox runs on Windows.");
            return crashes;
        }

        CollectCrashesWindows(lookback, notes, crashes);
        return crashes;
    }

    [SupportedOSPlatform("windows")]
    private static void CollectEventsWindows(TimeSpan lookback, List<string> notes, List<EventRecordInfo> events)
    {
        var since = DateTime.Now - lookback;
        foreach (var logName in new[] { "System", "Application" })
        {
            try
            {
                using var log = new EventLog(logName);
                var entries = log.Entries;
                var taken = 0;
                for (var i = entries.Count - 1; i >= 0 && taken < 120; i--)
                {
                    EventLogEntry entry;
                    try { entry = entries[i]; }
                    catch { continue; }

                    if (entry.TimeGenerated < since)
                        break;

                    if (entry.EntryType is not (EventLogEntryType.Error or EventLogEntryType.Warning or EventLogEntryType.FailureAudit))
                        continue;

                    events.Add(new EventRecordInfo
                    {
                        At = new DateTimeOffset(entry.TimeGenerated),
                        Log = logName,
                        Level = entry.EntryType.ToString(),
                        Source = entry.Source ?? "",
                        EventId = entry.InstanceId > int.MaxValue ? 0 : (int)(entry.InstanceId & 0xFFFF),
                        Message = Truncate(entry.Message, 2000)
                    });
                    taken++;
                }
            }
            catch (Exception ex)
            {
                notes.Add($"Could not read {logName} event log: {ex.Message}");
            }
        }

        events.Sort((a, b) => a.At.CompareTo(b.At));
    }

    [SupportedOSPlatform("windows")]
    private static void CollectCrashesWindows(TimeSpan lookback, List<string> notes, List<CrashRecord> crashes)
    {
        var since = DateTime.Now - lookback;
        try
        {
            using var log = new EventLog("Application");
            var entries = log.Entries;
            for (var i = entries.Count - 1; i >= 0 && crashes.Count < 40; i--)
            {
                EventLogEntry entry;
                try { entry = entries[i]; }
                catch { continue; }
                if (entry.TimeGenerated < since)
                    break;

                var source = entry.Source ?? "";
                var interesting =
                    source.Contains("Application Error", StringComparison.OrdinalIgnoreCase) ||
                    source.Contains(".NET Runtime", StringComparison.OrdinalIgnoreCase) ||
                    source.Contains("Windows Error Reporting", StringComparison.OrdinalIgnoreCase) ||
                    source.Contains("Application Hang", StringComparison.OrdinalIgnoreCase);
                if (!interesting)
                    continue;

                crashes.Add(new CrashRecord
                {
                    At = new DateTimeOffset(entry.TimeGenerated),
                    Kind = source,
                    Application = FirstLine(entry.Message),
                    Summary = Truncate(entry.Message, 2000)
                });
            }
        }
        catch (Exception ex)
        {
            notes.Add($"Could not read application crash events: {ex.Message}");
        }

        ScanDumpFolder(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CrashDumps"), lookback, crashes, notes);

        var wer = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Microsoft", "Windows", "WER", "ReportArchive");
        ScanWerFolder(wer, lookback, crashes, notes);
    }

    private static void ScanDumpFolder(string folder, TimeSpan lookback, List<CrashRecord> crashes, List<string> notes)
    {
        try
        {
            if (!Directory.Exists(folder))
                return;
            var cutoff = DateTime.UtcNow - lookback - TimeSpan.FromHours(24);
            foreach (var file in Directory.EnumerateFiles(folder, "*.dmp"))
            {
                var info = new FileInfo(file);
                if (info.LastWriteTimeUtc < cutoff)
                    continue;
                crashes.Add(new CrashRecord
                {
                    At = info.LastWriteTimeUtc,
                    Kind = "crash-dump",
                    Application = Path.GetFileNameWithoutExtension(info.Name),
                    Summary = $"Local crash dump ({info.Length} bytes). Contents are not copied into the export.",
                    Path = info.FullName
                });
            }
        }
        catch (Exception ex)
        {
            notes.Add($"Could not scan crash dumps: {ex.Message}");
        }
    }

    private static void ScanWerFolder(string folder, TimeSpan lookback, List<CrashRecord> crashes, List<string> notes)
    {
        try
        {
            if (!Directory.Exists(folder))
                return;
            var cutoff = DateTime.UtcNow - lookback - TimeSpan.FromHours(24);
            foreach (var dir in Directory.EnumerateDirectories(folder))
            {
                var info = new DirectoryInfo(dir);
                if (info.LastWriteTimeUtc < cutoff)
                    continue;
                crashes.Add(new CrashRecord
                {
                    At = info.LastWriteTimeUtc,
                    Kind = "wer-report",
                    Application = info.Name,
                    Summary = "Windows Error Reporting archive folder found on this machine.",
                    Path = info.FullName
                });
            }
        }
        catch (Exception ex)
        {
            notes.Add($"Could not scan WER reports: {ex.Message}");
        }
    }

    private static string Truncate(string? text, int max)
    {
        if (string.IsNullOrEmpty(text)) return "";
        text = text.Replace("\r\n", "\n");
        return text.Length <= max ? text : text[..max] + "…";
    }

    private static string FirstLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var line = text.Replace("\r\n", "\n").Split('\n')[0];
        return Truncate(line, 200);
    }
}
