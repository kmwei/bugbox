using BugBox.Core;

// MCP hosts speak JSON-RPC on stdout. Keep diagnostics on stderr only.
try
{
    await McpProtocol.RunStdioAsync();
}
catch (Exception ex)
{
    Console.Error.WriteLine("bugbox-mcp failed: " + ex.Message);
    return 1;
}

return 0;
