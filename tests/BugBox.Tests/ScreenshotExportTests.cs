using System.Drawing;
using System.Drawing.Imaging;
using BugBox.Core;

namespace BugBox.Tests;

public class ScreenshotExportTests
{
    [Fact]
    public void Screenshots_are_not_written_until_separately_confirmed()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "bugbox-shots-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("BUGBOX_DATA_DIR", dataDir);
        try
        {
            var frame = SolidFrame(Color.Red);
            var preview = IncidentExport.BuildPreview(IncidentWithScreen(frame));

            var omitted = IncidentExport.WriteConfirmedExport(preview, [frame]);
            Assert.True(File.Exists(omitted.MarkdownPath));
            Assert.False(Directory.Exists(Path.Combine(omitted.Directory, "screens")));
            Assert.Contains("were not written because they were not separately confirmed", File.ReadAllText(omitted.MarkdownPath));

            var preview2 = IncidentExport.BuildPreview(IncidentWithScreen(frame));
            var confirmed = IncidentExport.WriteConfirmedExport(
                preview2,
                [frame],
                ScreenshotExportDecision.Include());
            var written = Path.Combine(confirmed.Directory, "screens", "001.jpg");
            Assert.True(File.Exists(written));
            Assert.Contains("Screenshots were reviewed and confirmed", File.ReadAllText(confirmed.MarkdownPath));
        }
        finally
        {
            Environment.SetEnvironmentVariable("BUGBOX_DATA_DIR", null);
            if (Directory.Exists(dataDir))
                Directory.Delete(dataDir, recursive: true);
        }
    }

    [Fact]
    public void Confirmed_export_applies_cover_rectangles_before_writing()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "bugbox-cover-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("BUGBOX_DATA_DIR", dataDir);
        try
        {
            var frame = SolidFrame(Color.Red);
            var preview = IncidentExport.BuildPreview(IncidentWithScreen(frame));
            var decision = ScreenshotExportDecision.Include(new Dictionary<string, List<CoverRect>>
            {
                [frame.Sha256] =
                [
                    new CoverRect { X = 0, Y = 0, Width = 12, Height = 12 }
                ]
            });

            var exported = IncidentExport.WriteConfirmedExport(preview, [frame], decision);
            var written = Path.Combine(exported.Directory, "screens", "001.jpg");
            using var image = new Bitmap(written);
            var covered = image.GetPixel(2, 2);
            var open = image.GetPixel(30, 20);
            Assert.True(covered.R < 40 && covered.G < 40 && covered.B < 40);
            Assert.True(open.R > 180);
        }
        finally
        {
            Environment.SetEnvironmentVariable("BUGBOX_DATA_DIR", null);
            if (Directory.Exists(dataDir))
                Directory.Delete(dataDir, recursive: true);
        }
    }

    private static IncidentDocument IncidentWithScreen(ScreenFrame frame)
    {
        var doc = RedactionTests.SampleIncident();
        doc.ScreenChanges.Add(new ScreenFrameInfo
        {
            At = frame.At,
            WindowTitle = frame.WindowTitle,
            ProcessName = frame.ProcessName,
            Width = frame.Width,
            Height = frame.Height,
            Sha256 = frame.Sha256
        });
        doc.Summary.ScreenChangeCount = 1;
        return doc;
    }

    private static ScreenFrame SolidFrame(Color color)
    {
        using var bitmap = new Bitmap(40, 24);
        using (var g = Graphics.FromImage(bitmap))
            g.Clear(color);
        using var ms = new MemoryStream();
        bitmap.Save(ms, ImageFormat.Jpeg);
        var bytes = ms.ToArray();
        return new ScreenFrame
        {
            At = DateTimeOffset.UtcNow,
            WindowTitle = "secret window",
            ProcessName = "editor",
            Width = 40,
            Height = 24,
            Sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)),
            JpegBytes = bytes
        };
    }
}
