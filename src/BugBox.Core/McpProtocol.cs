using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BugBox.Core;

/// <summary>
/// Local stdio MCP server. Reads newline-delimited JSON-RPC from stdin and writes replies to stdout.
/// </summary>
public static class McpProtocol
{
    public const string ProtocolVersion = "2024-11-05";

    public static async Task RunStdioAsync(CancellationToken cancellationToken = default)
    {
        using var stdin = Console.OpenStandardInput();
        using var stdout = Console.OpenStandardOutput();
        using var reader = new StreamReader(stdin, Encoding.UTF8);
        await using var writer = new StreamWriter(stdout, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };

        while (!cancellationToken.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line == null)
                break;
            if (string.IsNullOrWhiteSpace(line))
                continue;

            JsonNode? response;
            try
            {
                var request = JsonNode.Parse(line);
                response = Handle(request);
            }
            catch (Exception ex)
            {
                response = Error(null, -32700, "Parse error: " + ex.Message);
            }

            if (response != null)
                await writer.WriteLineAsync(response.ToJsonString()).ConfigureAwait(false);
        }
    }

    public static JsonNode? Handle(JsonNode? request)
    {
        if (request is not JsonObject obj)
            return Error(null, -32600, "Invalid request");

        var method = obj["method"]?.GetValue<string>();
        var id = obj["id"];
        var isNotification = id is null;

        if (string.IsNullOrEmpty(method))
            return isNotification ? null : Error(id, -32600, "Missing method");

        try
        {
            return method switch
            {
                "initialize" => Result(id, InitializeResult()),
                "notifications/initialized" => null,
                "initialized" => null,
                "ping" => Result(id, new JsonObject()),
                "tools/list" => Result(id, ToolsList()),
                "tools/call" => Result(id, ToolsCall(obj["params"] as JsonObject)),
                "resources/list" => Result(id, new JsonObject { ["resources"] = new JsonArray() }),
                "prompts/list" => Result(id, new JsonObject { ["prompts"] = new JsonArray() }),
                _ => isNotification ? null : Error(id, -32601, "Method not found: " + method)
            };
        }
        catch (Exception ex)
        {
            return isNotification ? null : Error(id, -32000, ex.Message);
        }
    }

    private static JsonObject InitializeResult() => new()
    {
        ["protocolVersion"] = ProtocolVersion,
        ["capabilities"] = new JsonObject
        {
            ["tools"] = new JsonObject()
        },
        ["serverInfo"] = new JsonObject
        {
            ["name"] = "bugbox",
            ["version"] = "1.0.0"
        },
        ["instructions"] = "BugBox is a local diagnostic black box. Tools return the recent 60-second buffer and the latest exported capture from this machine. Data stays on disk."
    };

    private static JsonObject ToolsList() => new()
    {
        ["tools"] = new JsonArray
        {
            Tool("bugbox_status", "Show whether a local BugBox recorder is writing a buffer, and where captures are stored."),
            Tool("bugbox_recent_buffer", "Read the last ~60 seconds of process, CPU, and memory activity. Sensitive values are redacted."),
            Tool("bugbox_latest_capture", "Read the latest user-confirmed incident export as Markdown and JSON. Returns an error if nothing has been exported yet."),
            Tool("bugbox_list_captures", "List local incident export folders. Captures stay on this machine.")
        }
    };

    private static JsonObject Tool(string name, string description) => new()
    {
        ["name"] = name,
        ["description"] = description,
        ["inputSchema"] = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject(),
            ["additionalProperties"] = false
        }
    };

    private static JsonObject ToolsCall(JsonObject? paramsObj)
    {
        var name = paramsObj?["name"]?.GetValue<string>() ?? "";
        var text = name switch
        {
            "bugbox_status" => StatusText(),
            "bugbox_recent_buffer" => RecentBufferText(),
            "bugbox_latest_capture" => LatestCaptureText(),
            "bugbox_list_captures" => ListCapturesText(),
            _ => throw new InvalidOperationException("Unknown tool: " + name)
        };

        return new JsonObject
        {
            ["content"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "text",
                    ["text"] = text
                }
            },
            ["isError"] = false
        };
    }

    private static string StatusText()
    {
        var snapshot = RecorderService.TryLoadPersistedSnapshot();
        var latest = IncidentExport.TryLoadLatestCapture();
        var status = new JsonObject
        {
            ["dataDirectory"] = BugBoxPaths.DataDirectory,
            ["recording"] = snapshot?.Recording ?? false,
            ["bufferRecordedAt"] = snapshot?.RecordedAt.ToString("O"),
            ["sampleCount"] = snapshot?.Samples.Count ?? 0,
            ["screenCaptureEnabled"] = snapshot?.ScreenCaptureEnabled ?? false,
            ["latestCaptureAt"] = latest?.CapturedAt.ToString("O"),
            ["captureCount"] = IncidentExport.ListCaptureDirectories().Count
        };
        return status.ToJsonString(JsonUtil.Options);
    }

    private static string RecentBufferText()
    {
        var snapshot = RecorderService.TryLoadPersistedSnapshot();
        if (snapshot == null)
            return "No recent buffer is available. Start BugBox so it can record the last 60 seconds.";
        var redacted = Redactor.RedactSnapshot(snapshot, out _);
        return JsonUtil.Serialize(redacted);
    }

    private static string LatestCaptureText()
    {
        var dirs = IncidentExport.ListCaptureDirectories();
        if (dirs.Count == 0)
            return "No exported capture yet. Press Ctrl+Shift+B in BugBox, review the redaction preview, then confirm export.";

        var dir = dirs[0];
        if (File.Exists(BugBoxPaths.LatestCapturePointerPath))
        {
            var pointed = File.ReadAllText(BugBoxPaths.LatestCapturePointerPath).Trim();
            if (Directory.Exists(pointed))
                dir = pointed;
        }

        var mdPath = Path.Combine(dir, "incident.md");
        var jsonPath = Path.Combine(dir, "incident.json");
        var md = File.Exists(mdPath) ? File.ReadAllText(mdPath) : "";
        var json = File.Exists(jsonPath) ? File.ReadAllText(jsonPath) : "";
        return "# Latest BugBox capture\n\nDirectory: `" + dir + "`\n\n" + md + "\n\n## JSON\n\n```json\n" + json + "\n```\n";
    }

    private static string ListCapturesText()
    {
        var dirs = IncidentExport.ListCaptureDirectories();
        if (dirs.Count == 0)
            return "No captures have been exported.";
        return string.Join("\n", dirs);
    }

    private static JsonObject Result(JsonNode? id, JsonNode result) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id?.DeepClone(),
        ["result"] = result
    };

    private static JsonObject Error(JsonNode? id, int code, string message) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id?.DeepClone(),
        ["error"] = new JsonObject
        {
            ["code"] = code,
            ["message"] = message
        }
    };
}
