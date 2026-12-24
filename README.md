# BugBox

本地 Windows「电脑崩溃黑匣子」。在后台保留最近约 60 秒的本机活动；出问题时按热键，得到一份可供 AI 阅读的诊断包。

A local Windows “computer crash black box”. BugBox keeps the last ~60 seconds of activity on **your** machine. When something goes wrong, press a hotkey and export a diagnostic package an AI can read.

BugBox 只记录你自己的电脑。没有服务器，没有 LLM API，不上传。导出文件留在磁盘上，直到你自己决定是否分享。

---

## 它做什么 / What it does

1. **后台记录最近 60 秒**  
   大约每秒采样一次进程列表、CPU、内存，以及相对上次采样的进程启动/退出。短于采样间隔的进程可能被漏掉。当前实现不使用 ETW。  
   Continuously samples process, CPU, and memory changes for about 60 seconds. Process start/exit detection polls about once per second, so a process that starts and exits between samples can be missed. ETW is not used.

2. **收集 Windows 事件与崩溃信息**  
   捕获时读取 System / Application 事件日志、应用程序错误，以及本机崩溃转储 / WER 报告的元数据（不复制 dump 内容）。  
   On capture, reads Windows event logs and application crash metadata.

3. **可选记录当前应用的屏幕变化**  
   默认关闭。仅保存在本机。  
   Optional foreground-window screen changes. **Off by default. Local only.**

4. **导出 Markdown + JSON，并先预览脱敏**  
   热键或按钮会立刻冻结当时的缓冲区和截图，然后打开预览：用户名、用户主目录、邮箱、令牌和常见密钥会被替换。截图会显示在预览里，可拖动遮盖敏感区域。确认导出不会重新截屏，也不会重新采样现场。截图必须单独确认后才会写入导出。  
   Pressing the hotkey freezes the incident scene, including screenshots and the recent buffer. Export Markdown and JSON only after you review the privacy redaction preview. Screenshots are shown for review, can be covered, and are written only after a separate confirmation. Confirming export does not take a new screenshot or resample the scene.

5. **MCP 接口**  
   Cursor、Claude 等 MCP 客户端可以读取最近缓冲区和最新一次已确认的捕获。  
   An MCP stdio server lets local AI tools read the recent buffer and the latest capture. The server speaks newline-delimited JSON-RPC on stdio, the `initialize` handshake through `2025-11-25`, and `server/discover` for `2026-07-28`. This handshake was checked with the official Python MCP SDK 2.4.1 in `legacy`, `auto`, and `2026-07-28` modes: the client initialized and called the existing tools.

---

## 运行 / How to run

需要 Windows 10/11 和 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)（`8.0.100` 或更新的 8.0 功能带）。桌面程序目标为 `net8.0-windows`。

Requires Windows 10/11 and the .NET 8 SDK.

```powershell
cd BugBox
dotnet restore
dotnet build
dotnet run --project src/BugBox.App
```

启动后：

- 托盘图标表示正在后台记录。
- 主窗口显示记录状态和最近时间线。
- 屏幕记录默认关闭，可在窗口里打开。

### 热键 / Hotkey

**Ctrl+Shift+B**

按下后会立刻冻结最近约 60 秒的现场（含截图和缓冲区），先显示脱敏预览。只有你点「确认导出」后，才会写入：

`%LOCALAPPDATA%\BugBox\captures\<timestamp>\incident.md`  
`%LOCALAPPDATA%\BugBox\captures\<timestamp>\incident.json`

The same capture flow is available from the window button and the tray menu.

### 命令行（便于调试） / CLI

```powershell
dotnet run --project src/BugBox.Cli -- record --seconds 10
dotnet run --project src/BugBox.Cli -- preview
dotnet run --project src/BugBox.Cli -- capture
dotnet run --project src/BugBox.Cli -- status
```

`preview` 只显示脱敏结果，不写导出文件。`capture` 会先冻结现场并预览，再询问是否导出。截图默认不写入；需要同时给出 `--confirm-screenshots`，或在交互提示里单独确认。

在非 Windows 系统上，CLI 仍可记录进程/CPU/内存并测试导出与脱敏；事件日志、崩溃转储、全局热键和屏幕捕获不可用。

---

## 隐私 / Privacy

- 只记录本机。
- 不包含键盘记录、凭据收集或远程上传。
- 屏幕记录默认关闭。
- 导出前必须经过脱敏预览。预览默认显示脱敏后的 Markdown / JSON；可在本机查看原文，但写入磁盘的是脱敏版本。
- 热键按下时冻结现场。之后的新采样和新截图不会进入这次导出。
- 截图会在预览中显示。你可以拖动遮盖敏感区域。未单独确认时，截图不会写入导出目录。
- 会尝试去掉：当前用户名、用户主目录路径、`C:\Users\...` / `/home/...`、邮箱、Bearer token、常见 API key、`password=` / `token=` 一类字段。文本脱敏不会自动识别截图像素里的内容。
- MCP 返回的缓冲区也会脱敏。已导出的捕获文件本身已经是确认后的脱敏版本。
- 最近缓冲区大约每 5 秒写入一次 `buffer-snapshot.json`，界面仍按采样刷新。

BugBox records the current user’s machine only. There is no stealth mode, keylogging, credential harvesting, or remote upload. Export stays on disk until you choose to share it.

---

## MCP 客户端如何连接 / Connect an MCP client

先运行一次 BugBox 桌面程序（或 CLI `record`），让它把缓冲区写到本机数据目录。然后让 MCP 客户端启动 stdio 服务器：

```powershell
dotnet run --project src/BugBox.Mcp
```

或发布后使用 `bugbox-mcp.exe`。

Cursor 示例（`mcp.json`）：

```json
{
  "mcpServers": {
    "bugbox": {
      "command": "dotnet",
      "args": ["run", "--project", "C:/path/to/BugBox/src/BugBox.Mcp", "--no-build"]
    }
  }
}
```

Claude Desktop 示例：

```json
{
  "mcpServers": {
    "bugbox": {
      "command": "C:/path/to/bugbox-mcp.exe"
    }
  }
}
```

工具 / Tools:

| Tool | 作用 |
| --- | --- |
| `bugbox_status` | 记录是否在写缓冲区、捕获数量、数据目录 |
| `bugbox_recent_buffer` | 最近约 60 秒的进程 / CPU / 内存（脱敏） |
| `bugbox_latest_capture` | 最新一次**已确认导出**的 Markdown + JSON |
| `bugbox_list_captures` | 列出本机捕获目录 |

如果设置了 `BUGBOX_DATA_DIR`，桌面程序、CLI 和 MCP 必须使用同一个目录。

---

## 测试 / Tests

```powershell
dotnet test
```

覆盖环形缓冲区、导出格式、脱敏、热键冻结、截图确认，以及 MCP 握手。

---

## 数据位置 / Data location

默认：`%LOCALAPPDATA%\BugBox\`

- `buffer-snapshot.json` — 最近缓冲区，供界面和 MCP 读取
- `settings.json` — 例如屏幕记录开关
- `captures\` — 你确认后的导出

---

## 许可 / License

MIT
