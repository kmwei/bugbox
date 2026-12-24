using BugBox.Core;

return await CliApp.RunAsync(args);

internal static class CliApp
{
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintHelp();
            return 0;
        }

        try
        {
            return args[0] switch
            {
                "record" => await RecordAsync(args),
                "preview" => Preview(args),
                "capture" => Capture(args),
                "status" => Status(),
                "mcp" => await McpAsync(),
                _ => Unknown(args[0])
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
            BugBox CLI — local 60-second diagnostic black box

            Usage:
              bugbox record [--seconds N]     Record process/CPU/memory into the local buffer
              bugbox preview                  Show the redaction preview. Does not write an export
              bugbox capture [--yes] [--confirm-screenshots]
                                              Preview, then export after confirmation.
                                              Screenshots are omitted unless --confirm-screenshots is also set.
              bugbox status                   Show buffer and capture status
              bugbox mcp                      Run the stdio MCP server

            Data directory: set BUGBOX_DATA_DIR, otherwise LocalAppData/BugBox
            Hotkey on the Windows app: Ctrl+Shift+B
            """);
    }

    private static int Unknown(string command)
    {
        Console.Error.WriteLine("Unknown command: " + command);
        PrintHelp();
        return 1;
    }

    private static async Task<int> RecordAsync(string[] args)
    {
        var seconds = ReadInt(args, "--seconds", 0);
        using var recorder = new RecorderService();
        recorder.Start();
        Console.WriteLine($"Recording. Data: {BugBoxPaths.DataDirectory}");
        Console.WriteLine("Press Ctrl+C to stop.");

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        if (seconds > 0)
            cts.CancelAfter(TimeSpan.FromSeconds(seconds));

        try
        {
            while (!cts.IsCancellationRequested)
            {
                var buffer = recorder.GetBuffer();
                var last = buffer.Samples.LastOrDefault();
                if (last != null)
                {
                    Console.Write($"\r samples={buffer.Samples.Count,3} cpu={last.CpuPercent,6:0.0}% mem={last.MemoryUsedBytes / (1024 * 1024),6} MB top={last.TopProcess,-20}");
                }
                await Task.Delay(500, cts.Token);
            }
        }
        catch (TaskCanceledException)
        {
            // Normal stop.
        }

        Console.WriteLine();
        recorder.PersistSnapshot();
        recorder.Stop();
        Console.WriteLine("Stopped.");
        return 0;
    }

    private static int Preview(string[] args)
    {
        using var recorder = LoadRecorderForCapture();
        var scene = recorder.FreezeScene();
        var preview = recorder.CreatePreview(scene);
        PrintPreview(preview, scene, showOriginal: args.Contains("--original"));
        Console.WriteLine();
        Console.WriteLine("Preview only. Nothing was written.");
        return 0;
    }

    private static int Capture(string[] args)
    {
        using var recorder = LoadRecorderForCapture();
        var scene = recorder.FreezeScene();
        var preview = recorder.CreatePreview(scene);
        PrintPreview(preview, scene, showOriginal: false);

        var confirmed = args.Contains("--yes") || args.Contains("-y");
        if (!confirmed)
        {
            Console.Write("Export the redacted Markdown and JSON to disk? [y/N] ");
            var answer = Console.ReadLine();
            confirmed = string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase);
        }

        if (!confirmed)
        {
            Console.WriteLine("Cancelled. Nothing was written.");
            return 0;
        }

        var screenshotDecision = ScreenshotExportDecision.Omit;
        if (scene.Frames.Count > 0)
        {
            var screensConfirmed = args.Contains("--confirm-screenshots");
            if (!args.Contains("--yes") && !args.Contains("-y"))
            {
                Console.Write($"This frozen scene has {scene.Frames.Count} screenshot(s). Write them into the export? [y/N] ");
                var screenAnswer = Console.ReadLine();
                screensConfirmed = string.Equals(screenAnswer, "y", StringComparison.OrdinalIgnoreCase)
                                   || string.Equals(screenAnswer, "yes", StringComparison.OrdinalIgnoreCase);
            }

            if (screensConfirmed)
                screenshotDecision = ScreenshotExportDecision.Include();
            else
                Console.WriteLine("Screenshots were not confirmed and will not be written.");
        }

        var result = IncidentExport.WriteConfirmedExport(preview, scene.Frames, screenshotDecision);
        Console.WriteLine("Wrote:");
        Console.WriteLine("  " + result.MarkdownPath);
        Console.WriteLine("  " + result.JsonPath);
        return 0;
    }

    private static int Status()
    {
        var snapshot = RecorderService.TryLoadPersistedSnapshot();
        Console.WriteLine("Data directory: " + BugBoxPaths.DataDirectory);
        if (snapshot == null)
        {
            Console.WriteLine("No buffer snapshot yet.");
        }
        else
        {
            Console.WriteLine($"Buffer recorded at: {snapshot.RecordedAt:O}");
            Console.WriteLine($"Recording flag: {snapshot.Recording}");
            Console.WriteLine($"Samples: {snapshot.Samples.Count}");
            Console.WriteLine($"Screen capture: {snapshot.ScreenCaptureEnabled}");
        }

        var captures = IncidentExport.ListCaptureDirectories();
        Console.WriteLine("Captures: " + captures.Count);
        foreach (var dir in captures.Take(5))
            Console.WriteLine("  " + dir);
        return 0;
    }

    private static async Task<int> McpAsync()
    {
        await McpProtocol.RunStdioAsync();
        return 0;
    }

    private static RecorderService LoadRecorderForCapture()
    {
        var recorder = new RecorderService();
        var snapshot = RecorderService.TryLoadPersistedSnapshot();
        if (snapshot != null && snapshot.Samples.Count > 0)
        {
            recorder.ImportSnapshot(snapshot);
            return recorder;
        }

        recorder.Start();
        Thread.Sleep(1500);
        recorder.Stop();
        return recorder;
    }

    private static void PrintPreview(RedactionPreview preview, FrozenScene scene, bool showOriginal)
    {
        Console.WriteLine("=== Redaction preview (review before export) ===");
        Console.WriteLine("Frozen at: " + scene.FrozenAt.ToString("O"));
        Console.WriteLine("Screenshots in frozen scene: " + scene.Frames.Count);
        if (preview.Report.Hits.Count == 0)
            Console.WriteLine("No sensitive patterns matched.");
        else
        {
            foreach (var hit in preview.Report.Hits.OrderBy(h => h.Key))
                Console.WriteLine($"  {hit.Key}: {hit.Value}");
        }
        Console.WriteLine();
        Console.WriteLine("--- Markdown (redacted) ---");
        Console.WriteLine(preview.Markdown);
        Console.WriteLine("--- JSON (redacted) ---");
        Console.WriteLine(preview.Json);
        if (showOriginal)
        {
            Console.WriteLine("--- Markdown (original, local review only) ---");
            Console.WriteLine(preview.OriginalMarkdown);
        }
    }

    private static int ReadInt(string[] args, string name, int fallback)
    {
        var index = Array.IndexOf(args, name);
        if (index >= 0 && index + 1 < args.Length && int.TryParse(args[index + 1], out var value))
            return value;
        return fallback;
    }
}
