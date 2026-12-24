using BugBox.Core;

namespace BugBox.Tests;

public class IncidentFreezeTests
{
    [Fact]
    public void Freeze_keeps_the_buffer_and_screenshots_from_hotkey_time()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "bugbox-freeze-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("BUGBOX_DATA_DIR", dataDir);
        var screens = new FakeScreenRecorder();
        try
        {
            using var recorder = new RecorderService(
                new BugBoxSettings
                {
                    ScreenCaptureEnabled = true,
                    WindowSeconds = 60,
                    SampleIntervalMs = 250,
                    PersistIntervalMs = 5000
                },
                screens);
            recorder.ScreenCaptureEnabled = true;
            recorder.Start();
            WaitUntil(() => recorder.GetBuffer().Samples.Count >= 2 && recorder.GetScreenFrames().Count >= 1, TimeSpan.FromSeconds(5));

            var frozen = recorder.FreezeScene();
            var frozenSampleCount = frozen.Document.Timeline.Count;
            var frozenHashes = frozen.Frames.Select(f => f.Sha256).ToList();
            var frozenCapturedAt = frozen.Document.CapturedAt;
            Assert.True(frozenSampleCount >= 2);
            Assert.NotEmpty(frozenHashes);

            WaitUntil(() => recorder.GetBuffer().Samples.Count > frozenSampleCount &&
                            recorder.GetScreenFrames().Count > frozenHashes.Count,
                TimeSpan.FromSeconds(5));

            Assert.Equal(frozenSampleCount, frozen.Document.Timeline.Count);
            Assert.Equal(frozenHashes, frozen.Frames.Select(f => f.Sha256).ToList());
            Assert.Equal(frozenCapturedAt, frozen.Document.CapturedAt);
            Assert.True(recorder.GetBuffer().Samples.Count > frozen.Buffer.Samples.Count);
            Assert.True(recorder.GetScreenFrames().Count > frozen.Frames.Count);
        }
        finally
        {
            Environment.SetEnvironmentVariable("BUGBOX_DATA_DIR", null);
            if (Directory.Exists(dataDir))
                Directory.Delete(dataDir, recursive: true);
        }
    }

    [Fact]
    public void Confirmed_export_writes_the_frozen_screenshots_without_taking_new_ones()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "bugbox-freeze-export-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("BUGBOX_DATA_DIR", dataDir);
        var screens = new FakeScreenRecorder();
        try
        {
            using var recorder = new RecorderService(
                new BugBoxSettings
                {
                    ScreenCaptureEnabled = true,
                    WindowSeconds = 60,
                    SampleIntervalMs = 250,
                    PersistIntervalMs = 5000
                },
                screens);
            recorder.ScreenCaptureEnabled = true;
            recorder.Start();
            WaitUntil(() => recorder.GetScreenFrames().Count >= 1, TimeSpan.FromSeconds(5));

            var frozen = recorder.FreezeScene();
            var preview = recorder.CreatePreview(frozen);
            var capturesAtFreeze = screens.CaptureCount;
            var frozenBytes = frozen.Frames.Select(f => Convert.ToHexString(f.JpegBytes)).ToList();

            WaitUntil(() => screens.CaptureCount > capturesAtFreeze, TimeSpan.FromSeconds(5));

            var omitted = IncidentExport.WriteConfirmedExport(preview, frozen.Frames, ScreenshotExportDecision.Omit);
            Assert.False(Directory.Exists(Path.Combine(omitted.Directory, "screens")));

            var previewForScreens = recorder.CreatePreview(frozen);
            var exported = IncidentExport.WriteConfirmedExport(
                previewForScreens,
                frozen.Frames,
                ScreenshotExportDecision.Include());
            var written = Directory.GetFiles(Path.Combine(exported.Directory, "screens"), "*.jpg")
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .Select(p => Convert.ToHexString(File.ReadAllBytes(p)))
                .ToList();
            Assert.Equal(frozenBytes, written);
            Assert.True(screens.CaptureCount > capturesAtFreeze);
        }
        finally
        {
            Environment.SetEnvironmentVariable("BUGBOX_DATA_DIR", null);
            if (Directory.Exists(dataDir))
                Directory.Delete(dataDir, recursive: true);
        }
    }

    [Fact]
    public void Snapshot_persist_interval_defaults_to_five_seconds()
    {
        var settings = new BugBoxSettings();
        Assert.Equal(5000, settings.PersistIntervalMs);
        Assert.Equal(1000, settings.SampleIntervalMs);
    }

    private static void WaitUntil(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
                return;
            Thread.Sleep(50);
        }

        Assert.True(condition(), "Timed out waiting for recorder state.");
    }

    private sealed class FakeScreenRecorder : IScreenRecorder
    {
        private int _n;
        public int CaptureCount => _n;
        public bool IsSupported => true;

        public ScreenFrame? CaptureIfChanged()
        {
            var n = Interlocked.Increment(ref _n);
            var bytes = new byte[] { (byte)n, 2, 3, 4, 5, 6, 7, 8 };
            return new ScreenFrame
            {
                At = DateTimeOffset.UtcNow,
                WindowTitle = "fake-" + n,
                ProcessName = "fake",
                Width = 16,
                Height = 16,
                Sha256 = n.ToString("000"),
                JpegBytes = bytes
            };
        }
    }
}
