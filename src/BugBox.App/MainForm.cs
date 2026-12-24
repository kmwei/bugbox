using BugBox.Core;

namespace BugBox.App;

internal sealed class MainForm : Form
{
    private readonly RecorderService _recorder;
    private readonly Label _status;
    private readonly CheckBox _screenToggle;
    private readonly ListView _timeline;
    private readonly Button _captureButton;
    private readonly System.Windows.Forms.Timer _uiTimer;

    public MainForm(RecorderService recorder)
    {
        _recorder = recorder;
        Text = "BugBox — 本地崩溃黑匣子";
        Width = 860;
        Height = 560;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);

        _status = new Label
        {
            Dock = DockStyle.Top,
            Height = 48,
            Padding = new Padding(12, 10, 12, 0),
            Text = "正在启动记录…"
        };

        var top = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 44,
            Padding = new Padding(12, 6, 12, 6),
            WrapContents = false
        };

        _screenToggle = new CheckBox
        {
            AutoSize = true,
            Text = "记录当前应用的屏幕变化（默认关闭，仅本地）",
            Checked = _recorder.ScreenCaptureEnabled,
            Enabled = _recorder.ScreenCaptureSupported
        };
        _screenToggle.CheckedChanged += (_, _) =>
        {
            _recorder.ScreenCaptureEnabled = _screenToggle.Checked;
        };

        _captureButton = new Button
        {
            Text = "捕获最近 60 秒 (Ctrl+Shift+B)",
            AutoSize = true
        };
        _captureButton.Click += (_, _) => CaptureRequested?.Invoke();

        var openFolder = new Button { Text = "打开导出目录", AutoSize = true };
        openFolder.Click += (_, _) =>
        {
            Directory.CreateDirectory(BugBoxPaths.CapturesDirectory);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = BugBoxPaths.CapturesDirectory,
                UseShellExecute = true
            });
        };

        top.Controls.Add(_screenToggle);
        top.Controls.Add(_captureButton);
        top.Controls.Add(openFolder);

        _timeline = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true
        };
        _timeline.Columns.Add("时间", 100);
        _timeline.Columns.Add("CPU %", 80);
        _timeline.Columns.Add("内存", 120);
        _timeline.Columns.Add("进程数", 80);
        _timeline.Columns.Add("最高 CPU 进程", 220);
        _timeline.Columns.Add("启动/退出", 200);

        Controls.Add(_timeline);
        Controls.Add(top);
        Controls.Add(_status);

        _uiTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _uiTimer.Tick += (_, _) => RefreshTimeline();
        _uiTimer.Start();

        FormClosing += (_, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
        };
    }

    public event Action? CaptureRequested;

    public void RefreshTimeline()
    {
        if (IsDisposed) return;
        var buffer = _recorder.GetBuffer();
        var last = buffer.Samples.LastOrDefault();
        _status.Text = _recorder.IsRecording
            ? $"正在记录最近 {buffer.WindowSeconds} 秒    样本 {buffer.Samples.Count}    CPU {(last?.CpuPercent ?? 0):0.0}%    热键 Ctrl+Shift+B    屏幕记录：{(buffer.ScreenCaptureEnabled ? "开" : "关")}"
            : "记录已停止";

        _timeline.BeginUpdate();
        _timeline.Items.Clear();
        var changesBySecond = buffer.ProcessChanges
            .GroupBy(c => c.At.ToLocalTime().ToString("HH:mm:ss"))
            .ToDictionary(g => g.Key, g => string.Join(", ", g.Select(c => c.Kind + " " + c.Name)));

        foreach (var sample in buffer.Samples.AsEnumerable().Reverse().Take(60))
        {
            var time = sample.At.ToLocalTime().ToString("HH:mm:ss");
            var item = new ListViewItem(time);
            item.SubItems.Add(sample.CpuPercent.ToString("0.0"));
            item.SubItems.Add(FormatBytes(sample.MemoryUsedBytes));
            item.SubItems.Add(sample.ProcessCount.ToString());
            item.SubItems.Add(sample.TopProcess ?? "");
            item.SubItems.Add(changesBySecond.GetValueOrDefault(time, ""));
            _timeline.Items.Add(item);
        }
        _timeline.EndUpdate();
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "0 B";
        double value = bytes;
        string[] units = ["B", "KB", "MB", "GB"];
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return $"{value:0.0} {units[unit]}";
    }
}
