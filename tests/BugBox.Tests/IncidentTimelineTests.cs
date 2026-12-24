using BugBox.Core;

namespace BugBox.Tests;

public class IncidentTimelineTests
{
    [Fact]
    public void History_maps_cpu_and_memory_percent()
    {
        var at = new DateTimeOffset(2026, 12, 24, 8, 0, 0, TimeSpan.Zero);
        var history = IncidentTimeline.BuildHistory(
        [
            new TimelineSample
            {
                At = at,
                CpuPercent = 12.5,
                MemoryUsedBytes = 50,
                MemoryTotalBytes = 200
            }
        ]);

        Assert.Single(history);
        Assert.Equal(12.5, history[0].CpuPercent);
        Assert.Equal(25, history[0].MemoryPercent);
        Assert.Equal(50, history[0].MemoryUsedBytes);
    }

    [Fact]
    public void Timeline_includes_process_changes_cpu_spikes_crashes_and_events()
    {
        var at = new DateTimeOffset(2026, 12, 24, 8, 0, 0, TimeSpan.Zero);
        var buffer = new BufferSnapshot
        {
            Samples =
            {
                new TimelineSample { At = at, CpuPercent = 10, TopProcess = "editor" },
                new TimelineSample { At = at.AddSeconds(1), CpuPercent = 18, TopProcess = "editor" },
                new TimelineSample { At = at.AddSeconds(2), CpuPercent = 46, TopProcess = "compiler" }
            },
            ProcessChanges =
            {
                new ProcessChange { At = at.AddSeconds(1), Kind = "started", Name = "compiler", Pid = 42 },
                new ProcessChange { At = at.AddSeconds(2), Kind = "exited", Name = "helper", Pid = 7 }
            },
            ScreenChanges =
            {
                new ScreenFrameInfo
                {
                    At = at.AddSeconds(1),
                    ProcessName = "notepad",
                    WindowTitle = "BugBox demo"
                }
            }
        };

        var items = IncidentTimeline.Build(
            buffer,
            [
                new EventRecordInfo
                {
                    At = at.AddSeconds(2),
                    Log = "Application",
                    Level = "Error",
                    Source = "Application Error",
                    EventId = 1000
                }
            ],
            [
                new CrashRecord
                {
                    At = at.AddSeconds(2),
                    Kind = "Application Error",
                    Application = "editor.exe"
                }
            ]);

        Assert.Contains(items, item => item.Kind == "process-start" && item.Title.Contains("compiler"));
        Assert.Contains(items, item => item.Kind == "process-exit" && item.Title.Contains("helper"));
        Assert.Contains(items, item => item.Kind == "cpu-spike" && item.Detail == "compiler");
        Assert.Contains(items, item => item.Kind == "crash" && item.Title.Contains("editor.exe"));
        Assert.Contains(items, item => item.Kind == "event" && item.Title.Contains("Application Error"));
        Assert.Contains(items, item => item.Kind == "captured-event" && item.Title.Contains("notepad"));
        Assert.Equal(items.OrderByDescending(item => item.At).Select(item => item.At), items.Select(item => item.At));
    }

    [Fact]
    public void Frozen_document_timeline_includes_captured_screen_events()
    {
        var at = new DateTimeOffset(2026, 12, 24, 8, 0, 0, TimeSpan.Zero);
        var document = new IncidentDocument
        {
            ScreenChanges =
            {
                new ScreenFrameInfo
                {
                    At = at,
                    ProcessName = "python",
                    WindowTitle = "BugBox demo"
                }
            }
        };

        var items = IncidentTimeline.Build(document);
        Assert.Contains(items, item => item.Kind == "captured-event" && item.Title.Contains("python") && item.Detail == "BugBox demo");
    }

    [Fact]
    public void Cpu_spike_is_not_repeated_while_usage_stays_high()
    {
        var at = new DateTimeOffset(2026, 12, 24, 8, 0, 0, TimeSpan.Zero);
        var buffer = new BufferSnapshot
        {
            Samples =
            {
                new TimelineSample { At = at, CpuPercent = 12 },
                new TimelineSample { At = at.AddSeconds(1), CpuPercent = 55 },
                new TimelineSample { At = at.AddSeconds(2), CpuPercent = 58 }
            }
        };

        var spikes = IncidentTimeline.Build(buffer).Where(item => item.Kind == "cpu-spike").ToList();
        Assert.Single(spikes);
        Assert.Equal(at.AddSeconds(1), spikes[0].At);
    }
}
