# BugBox

<p align="center">
  <img src="assets/bugbox-logo.png" alt="BugBox logo" width="96" height="96">
</p>

本地 Windows「电脑崩溃黑匣子」。在后台保留最近约 60 秒的本机活动；出问题时按热键，得到一份可供 AI 阅读的诊断包。

A local Windows “computer crash black box”. BugBox keeps the last ~60 seconds of activity on **your** machine. When something goes wrong, press a hotkey and export a diagnostic package an AI can read.

BugBox 只记录你自己的电脑。没有服务器，没有 LLM API，不上传。导出文件留在磁盘上，直到你自己决定是否分享。

---

## 界面与演示 / Interface and demo

主窗口显示记录状态、CPU / 内存历史图，以及最近缓冲区里的重要事件时间线（进程启动和退出、CPU 升高、崩溃、已捕获的屏幕变化）。热键 **Ctrl+Shift+B** 会立刻冻结现场，并打开脱敏预览；截图可拖动遮盖，确认后才写入导出。

The main window shows recording status, CPU and memory history for the recent buffer, and a timeline of notable events: process starts and exits, CPU spikes, crashes, and captured screen changes. **Ctrl+Shift+B** freezes the scene and opens the redaction preview. Screenshots can be covered, and they are written only after a separate confirmation.

下面的截图和演示都来自本机真实运行。演示窗口只显示专门准备的 BugBox demo 内容；导出路径里的本机账户名已替换为 `%LOCALAPPDATA%`。

These screenshots and the demo were captured from a real run on this machine. The demo window shows only a prepared BugBox demo surface. The local account name in the export path was replaced with `%LOCALAPPDATA%`.

![BugBox 主窗口：CPU 与内存历史、重要事件时间线](docs/media/bugbox-main.png)

![开启屏幕记录后的主窗口](docs/media/bugbox-recording.png)

![冻结后的脱敏预览](docs/media/bugbox-preview.png)

![预览中拖动遮盖截图](docs/media/bugbox-screenshot-cover.png)

![确认导出后的结果](docs/media/bugbox-exported.png)

演示（约 26 秒）：记录、热键冻结、脱敏预览、截图遮盖、确认导出。  
Demo, about 26 seconds: recording, hotkey freeze, redaction preview, screenshot cover, and export.

![BugBox 演示](docs/media/bugbox-demo.gif)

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

需要 Windows 10/11。从源码运行时还需要 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)（`8.0.100` 或更新的 8.0 功能带）。桌面程序目标为 `net8.0-windows`。

Requires Windows 10/11. Running from source also needs the .NET 8 SDK.

免安装包：下载 GitHub Release 里的 `BugBox-win-x64.zip`，解压后运行 `BugBox.exe`。同一目录里的 `bugbox-mcp.exe` 是 MCP 服务器；命令行在 `cli\bugbox.exe`。这个包自带运行时，不需要先安装 SDK。

Portable build: download `BugBox-win-x64.zip` from the GitHub Release, unzip it, and run `BugBox.exe`. `bugbox-mcp.exe` in the same folder is the MCP server, and the command-line tool is `cli\bugbox.exe`. The zip includes the runtime, so the SDK does not need to be installed.

```powershell
cd BugBox
dotnet restore
dotnet build
dotnet run --project src/BugBox.App
```

本地打免安装包 / Build the portable zip locally:

```powershell
./scripts/publish-portable.ps1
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

覆盖环形缓冲区、导出格式、脱敏、热键冻结、截图确认、CPU / 内存历史与重要事件时间线，以及 MCP 握手。

Covers the ring buffer, export format, redaction, hotkey freeze, screenshot confirmation, CPU and memory history, the notable-event timeline, and the MCP handshake.

---

## 数据位置 / Data location

默认：`%LOCALAPPDATA%\BugBox\`

- `buffer-snapshot.json` — 最近缓冲区，供界面和 MCP 读取
- `settings.json` — 例如屏幕记录开关
- `captures\` — 你确认后的导出

---

## 许可 / License

MIT
