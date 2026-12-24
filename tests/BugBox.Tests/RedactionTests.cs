using BugBox.Core;

namespace BugBox.Tests;

public class RedactionTests
{
    [Fact]
    public void Redacts_user_name_home_path_email_and_tokens()
    {
        var report = new RedactionReport();
        var user = Environment.UserName;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var input = $"user={user}; home={home}; mail=alice@example.com; Authorization: Bearer abc.def.ghi; api_key=super-secret; token sk-abcdefghijklmnop";

        var redacted = Redactor.Redact(input, report);

        Assert.DoesNotContain(user, redacted, StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(home))
            Assert.DoesNotContain(home, redacted, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("alice@example.com", redacted, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("super-secret", redacted);
        Assert.DoesNotContain("sk-abcdefghijklmnop", redacted);
        Assert.Contains("[REDACTED_", redacted);
        Assert.True(report.Hits.Count > 0);
    }

    [Fact]
    public void Redacts_windows_and_unix_home_paths_even_for_other_users()
    {
        var report = new RedactionReport();
        var redacted = Redactor.Redact(@"open C:\Users\Ada\Documents\a.txt and /home/bob/.ssh/id_rsa", report);
        Assert.DoesNotContain(@"C:\Users\Ada", redacted, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/home/bob", redacted);
        Assert.Contains("[REDACTED_USER]", redacted);
    }

    [Fact]
    public void Document_redaction_marks_the_export_as_applied()
    {
        var doc = SampleIncident();
        doc.Notes.Add("logged in as " + Environment.UserName);
        var redacted = Redactor.RedactDocument(doc, out var report);
        Assert.True(redacted.Redaction.Applied);
        Assert.DoesNotContain(Environment.UserName, string.Join("\n", redacted.Notes), StringComparison.OrdinalIgnoreCase);
        Assert.True(report.Applied);
    }

    internal static IncidentDocument SampleIncident()
    {
        var at = new DateTimeOffset(2026, 12, 24, 7, 0, 0, TimeSpan.Zero);
        return new IncidentDocument
        {
            CapturedAt = at,
            WindowSeconds = 60,
            Machine = new MachineInfo { Os = "test", ProcessorCount = 4, Runtime = "8.0" },
            Summary = new IncidentSummary
            {
                WindowStart = at.AddSeconds(-2),
                WindowEnd = at,
                SampleCount = 2,
                PeakCpuPercent = 12.5,
                PeakMemoryUsedBytes = 1024 * 1024 * 512,
                EventCount = 1,
                CrashCount = 1,
                ScreenChangeCount = 0
            },
            Timeline =
            {
                new TimelineSample
                {
                    At = at.AddSeconds(-1),
                    CpuPercent = 10,
                    MemoryUsedBytes = 1000,
                    MemoryTotalBytes = 2000,
                    ProcessCount = 3,
                    TopProcess = "editor",
                    Processes =
                    {
                        new ProcessMetric { Pid = 10, Name = "editor", CpuPercent = 10, WorkingSetBytes = 1000, Path = "/opt/editor" }
                    }
                },
                new TimelineSample
                {
                    At = at,
                    CpuPercent = 12.5,
                    MemoryUsedBytes = 1100,
                    MemoryTotalBytes = 2000,
                    ProcessCount = 3,
                    TopProcess = "editor",
                    Processes =
                    {
                        new ProcessMetric { Pid = 10, Name = "editor", CpuPercent = 12.5, WorkingSetBytes = 1100, Path = "/opt/editor" }
                    }
                }
            },
            Events =
            {
                new EventRecordInfo
                {
                    At = at,
                    Log = "Application",
                    Level = "Error",
                    Source = "Application Error",
                    EventId = 1000,
                    Message = "faulting module"
                }
            },
            Crashes =
            {
                new CrashRecord
                {
                    At = at,
                    Kind = "Application Error",
                    Application = "editor.exe",
                    Summary = "stopped working"
                }
            },
            Notes = { "sample" }
        };
    }
}
