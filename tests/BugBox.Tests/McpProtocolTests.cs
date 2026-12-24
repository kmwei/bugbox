using System.Text.Json.Nodes;
using BugBox.Core;

namespace BugBox.Tests;

public class McpProtocolTests
{
    [Fact]
    public void Initialize_advertises_tools()
    {
        var request = JsonNode.Parse("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2024-11-05","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""");
        var response = McpProtocol.Handle(request) as JsonObject;
        Assert.NotNull(response);
        Assert.Equal("bugbox", response!["result"]!["serverInfo"]!["name"]!.GetValue<string>());
        Assert.Equal("2024-11-05", response["result"]!["protocolVersion"]!.GetValue<string>());
        Assert.NotNull(response["result"]!["capabilities"]!["tools"]);
    }

    [Fact]
    public void Initialize_echoes_a_supported_handshake_version()
    {
        var request = JsonNode.Parse("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-11-25","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""");
        var response = McpProtocol.Handle(request) as JsonObject;
        Assert.Equal("2025-11-25", response!["result"]!["protocolVersion"]!.GetValue<string>());
    }

    [Fact]
    public void Discover_advertises_the_current_protocol()
    {
        var request = JsonNode.Parse("""{"jsonrpc":"2.0","id":"discover-1","method":"server/discover","params":{"_meta":{"io.modelcontextprotocol/protocolVersion":"2026-07-28","io.modelcontextprotocol/clientInfo":{"name":"test","version":"1"},"io.modelcontextprotocol/clientCapabilities":{}}}}""");
        var response = McpProtocol.Handle(request) as JsonObject;
        Assert.Equal("complete", response!["result"]!["resultType"]!.GetValue<string>());
        var versions = response["result"]!["supportedVersions"]!.AsArray().Select(v => v!.GetValue<string>()).ToList();
        Assert.Contains("2026-07-28", versions);
        Assert.Equal("bugbox", response["result"]!["_meta"]!["io.modelcontextprotocol/serverInfo"]!["name"]!.GetValue<string>());
    }

    [Fact]
    public void Modern_tools_list_includes_cache_fields()
    {
        var request = JsonNode.Parse("""{"jsonrpc":"2.0","id":2,"method":"tools/list","params":{"_meta":{"io.modelcontextprotocol/protocolVersion":"2026-07-28","io.modelcontextprotocol/clientCapabilities":{}}}}""");
        var response = McpProtocol.Handle(request) as JsonObject;
        Assert.Equal("complete", response!["result"]!["resultType"]!.GetValue<string>());
        Assert.Equal(0, response["result"]!["ttlMs"]!.GetValue<int>());
        Assert.Equal("private", response["result"]!["cacheScope"]!.GetValue<string>());
        var tools = response["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToList();
        Assert.Contains("bugbox_status", tools);
    }

    [Fact]
    public void Tools_list_includes_buffer_and_latest_capture()
    {
        var request = JsonNode.Parse("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
        var response = McpProtocol.Handle(request) as JsonObject;
        var tools = response!["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToList();
        Assert.Contains("bugbox_recent_buffer", tools);
        Assert.Contains("bugbox_latest_capture", tools);
        Assert.Contains("bugbox_status", tools);
    }

    [Fact]
    public void Recent_buffer_tool_reads_local_snapshot()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "bugbox-mcp-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("BUGBOX_DATA_DIR", dataDir);
        try
        {
            var snapshot = new BufferSnapshot
            {
                RecordedAt = DateTimeOffset.UtcNow,
                Recording = true,
                Samples =
                {
                    new TimelineSample
                    {
                        At = DateTimeOffset.UtcNow,
                        CpuPercent = 3,
                        TopProcess = "notepad",
                        ProcessCount = 1
                    }
                }
            };
            JsonUtil.WriteAtomic(BugBoxPaths.BufferSnapshotPath, JsonUtil.Serialize(snapshot));

            var request = JsonNode.Parse("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"bugbox_recent_buffer","arguments":{}}}""");
            var response = McpProtocol.Handle(request) as JsonObject;
            var text = response!["result"]!["content"]![0]!["text"]!.GetValue<string>();
            Assert.Contains("notepad", text);
        }
        finally
        {
            Environment.SetEnvironmentVariable("BUGBOX_DATA_DIR", null);
            if (Directory.Exists(dataDir))
                Directory.Delete(dataDir, recursive: true);
        }
    }
}
