using BugBox.Core;

namespace BugBox.Tests;

public class ExportFormatTests
{
    [Fact]
    public void Markdown_contains_the_incident_sections()
    {
        var markdown = IncidentExport.ToMarkdown(RedactionTests.SampleIncident());
        Assert.Contains("# BugBox incident", markdown);
        Assert.Contains("## Timeline", markdown);
        Assert.Contains("## Processes at capture", markdown);
        Assert.Contains("## Windows events", markdown);
        Assert.Contains("## Crashes", markdown);
        Assert.Contains("## Screen changes", markdown);
        Assert.Contains("editor", markdown);
        Assert.Contains("Application Error", markdown);
    }

    [Fact]
    public void Json_round_trips_schema_and_timeline()
    {
        var json = IncidentExport.ToJson(RedactionTests.SampleIncident());
        Assert.Contains("\"schemaVersion\": 1", json);
        Assert.Contains("\"product\": \"BugBox\"", json);
        var loaded = JsonUtil.Deserialize<IncidentDocument>(json);
        Assert.NotNull(loaded);
        Assert.Equal(2, loaded!.Timeline.Count);
        Assert.Equal("editor", loaded.Timeline[0].TopProcess);
        Assert.Equal(1000, loaded.Events[0].EventId);
    }

    [Fact]
    public void Preview_does_not_write_files_until_export_is_confirmed()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "bugbox-test-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("BUGBOX_DATA_DIR", dataDir);
        try
        {
            var preview = IncidentExport.BuildPreview(RedactionTests.SampleIncident());
            Assert.Contains("## Privacy redaction", preview.Markdown);
            Assert.False(Directory.Exists(Path.Combine(dataDir, "captures")) &&
                         Directory.GetDirectories(Path.Combine(dataDir, "captures")).Length > 0);

            var result = IncidentExport.WriteConfirmedExport(preview);
            Assert.True(File.Exists(result.MarkdownPath));
            Assert.True(File.Exists(result.JsonPath));
            var written = File.ReadAllText(result.MarkdownPath);
            Assert.Contains("# BugBox incident", written);
            var json = JsonUtil.Deserialize<IncidentDocument>(File.ReadAllText(result.JsonPath));
            Assert.NotNull(json);
            Assert.True(json!.Redaction.Applied);
        }
        finally
        {
            Environment.SetEnvironmentVariable("BUGBOX_DATA_DIR", null);
            if (Directory.Exists(dataDir))
                Directory.Delete(dataDir, recursive: true);
        }
    }
}
