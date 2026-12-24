using System.Text;
using System.Text.Json.Nodes;

namespace BugBox.Core;

/// <summary>
/// Local stdio MCP server. Reads newline-delimited JSON-RPC from stdin and writes replies to stdout.
/// Supports the 2026-07-28 discover handshake and the older initialize handshake.
/// </summary>
public static class McpProtocol
{
    public const string ModernProtocolVersion = "2026-07-28";
    public const string LatestHandshakeVersion = "2025-11-25";
    public const string ProtocolVersion = LatestHandshakeVersion;

    public static readonly string[] HandshakeProtocolVersions =
    [
        "2024-11-05",
        "2025-03-26",
        "2025-06-18",
        "2025-11-25"
    ];

    public static readonly string[] SupportedProtocolVersions =
    [
        "2024-11-05",
        "2025-03-26",
        "2025-06-18",
        "2025-11-25",
        "2026-07-28"
    ];

    private const string ProtocolVersionMetaKey = "io.modelcontextprotocol/protocolVersion";
    private const string ServerInfoMetaKey = "io.modelcontextprotocol/serverInfo";
    private const int UnsupportedProtocolVersion = -32022;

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
        var paramsObj = obj["params"] as JsonObject;
        var modern = IsModernRequest(method, paramsObj);

        if (string.IsNullOrEmpty(method))
            return isNotification ? null : Error(id, -32600, "Missing method");

        try
        {
            if (modern && method != "initialize")
            {
                var requested = ReadProtocolVersion(paramsObj);
                if (!string.IsNullOrEmpty(requested) && requested != ModernProtocolVersion)
                    return isNotification ? null : UnsupportedVersion(id, requested);
            }

            return method switch
            {
                "initialize" => Result(id, InitializeResult(paramsObj)),
                "notifications/initialized" => null,
                "initialized" => null,
                "server/discover" => Result(id, DiscoverResult()),
                "ping" => Result(id, modern ? Complete() : new JsonObject()),
                "tools/list" => Result(id, ToolsList(modern)),
                "tools/call" => Result(id, ToolsCall(paramsObj, modern)),
                "resources/list" => Result(id, modern
                    ? Cacheable(new JsonObject { ["resources"] = new JsonArray() })
                    : new JsonObject { ["resources"] = new JsonArray() }),
                "prompts/list" => Result(id, modern
                    ? Cacheable(new JsonObject { ["prompts"] = new JsonArray() })
                    : new JsonObject { ["prompts"] = new JsonArray() }),
                _ => isNotification ? null : Error(id, -32601, "Method not found: " + method)
            };
        }
        catch (Exception ex)
        {
            return isNotification ? null : Error(id, -32000, ex.Message);
        }
    }

    private static bool IsModernRequest(string? method, JsonObject? paramsObj)
    {
        if (string.Equals(method, "server/discover", StringComparison.Ordinal))
            return true;
        var version = ReadProtocolVersion(paramsObj);
        return version == ModernProtocolVersion;
    }

    private static string? ReadProtocolVersion(JsonObject? paramsObj)
    {
        var meta = paramsObj?["_meta"] as JsonObject;
        return meta?[ProtocolVersionMetaKey]?.GetValue<string>();
    }

    private static JsonObject InitializeResult(JsonObject? paramsObj)
    {
        var requested = paramsObj?["protocolVersion"]?.GetValue<string>();
        var negotiated = HandshakeProtocolVersions.Contains(requested)
            ? requested!
            : LatestHandshakeVersion;

        return new JsonObject
        {
            ["protocolVersion"] = negotiated,
            ["capabilities"] = new JsonObject
            {
                ["tools"] = new JsonObject()
            },
            ["serverInfo"] = ServerInfo(),
            ["instructions"] = Instructions()
        };
    }

    private static JsonObject DiscoverResult() => new()
    {
        ["resultType"] = "complete",
        ["supportedVersions"] = new JsonArray(SupportedProtocolVersions.Select(v => (JsonNode)v).ToArray()),
        ["capabilities"] = new JsonObject
        {
            ["tools"] = new JsonObject()
        },
        ["_meta"] = new JsonObject
        {
            [ServerInfoMetaKey] = ServerInfo()
        },
        ["instructions"] = Instructions(),
        ["ttlMs"] = 0,
        ["cacheScope"] = "private"
    };

    private static JsonObject ToolsList(bool modern)
    {
        var result = new JsonObject
        {
            ["tools"] = new JsonArray
            {
                Tool("bugbox_status", "Show whether a local BugBox recorder is writing a buffer, and where captures are stored."),
                Tool("bugbox_recent_buffer", "Read the last ~60 seconds of process, CPU, and memory activity. Sensitive values are redacted."),
                Tool("bugbox_latest_capture", "Read the latest user-confirmed incident export as Markdown and JSON. Returns an error if nothing has been exported yet."),
                Tool("bugbox_list_captures", "List local incident export folders. Captures stay on this machine.")
            }
        };
        return modern ? Cacheable(result) : result;
    }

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

    private static JsonObject ToolsCall(JsonObject? paramsObj, bool modern)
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

        var result = new JsonObject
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
        if (modern)
            result["resultType"] = "complete";
        return result;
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

    private static JsonObject ServerInfo() => new()
    {
        ["name"] = "bugbox",
        ["version"] = "1.0.0"
    };

    private static string Instructions() =>
        "BugBox is a local diagnostic black box. Tools return the recent 60-second buffer and the latest exported capture from this machine. Data stays on disk.";

    private static JsonObject Complete() => new() { ["resultType"] = "complete" };

    private static JsonObject Cacheable(JsonObject result)
    {
        result["resultType"] = "complete";
        result["ttlMs"] = 0;
        result["cacheScope"] = "private";
        return result;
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

    private static JsonObject UnsupportedVersion(JsonNode? id, string requested) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id?.DeepClone(),
        ["error"] = new JsonObject
        {
            ["code"] = UnsupportedProtocolVersion,
            ["message"] = "Unsupported protocol version",
            ["data"] = new JsonObject
            {
                ["supported"] = new JsonArray(SupportedProtocolVersions.Select(v => (JsonNode)v).ToArray()),
                ["requested"] = requested
            }
        }
    };
}
