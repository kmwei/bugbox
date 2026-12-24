using BugBox.Core;

namespace BugBox.App;

internal sealed class MainForm : Form
{
    private readonly RecorderService _recorder;
    private readonly Label _status;
    private readonly Label _cpuValue;
    private readonly Label _memoryValue;
    private readonly Label _processValue;
    private readonly Label _sampleValue;
    private readonly CheckBox _screenToggle;
    private readonly HistoryChart _cpuChart;
    private readonly HistoryChart _memoryChart;
    private readonly NotableTimelineView _notable;
    private readonly ListView _samples;
    private readonly System.Windows.Forms.Timer _uiTimer;
    private readonly System.Windows.Forms.Timer _diagTimer;
    private List<EventRecordInfo> _events = new();
    private List<CrashRecord> _crashes = new();
    private int _diagBusy;

    public MainForm(RecorderService recorder)
    {
        _recorder = recorder;
        Text = "BugBox — 本地崩溃黑匣子";
        Width = 1280;
        Height = 840;
        MinimumSize = new Size(1080, 720);
        StartPosition = FormStartPosition.CenterScreen;
        Font = UiTheme.BodyFont;
        BackColor = UiTheme.Canvas;
        Icon = AppAssets.AppIcon;

        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 78,
            BackColor = UiTheme.Header,
            Padding = new Padding(18, 12, 18, 12)
        };
        var logo = new PictureBox
        {
            Image = AppAssets.Logo,
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(52, 52),
            Location = new Point(18, 13)
        };
        var title = new Label
        {
            Text = "BugBox",
            Font = UiTheme.TitleFont,
            ForeColor = Color.White,
            AutoSize = true,
            Location = new Point(82, 12)
        };
        var subtitle = new Label
        {
            Text = "本地崩溃黑匣子 · 只记录这台电脑",
            Font = UiTheme.SmallFont,
            ForeColor = Color.FromArgb(186, 196, 206),
            AutoSize = true,
            Location = new Point(84, 42)
        };
        _status = new Label
        {
            Text = "正在启动记录…",
            Font = UiTheme.SmallFont,
            ForeColor = Color.FromArgb(168, 214, 196),
            AutoSize = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        header.Controls.Add(logo);
        header.Controls.Add(title);
        header.Controls.Add(subtitle);
        header.Controls.Add(_status);
        header.Resize += (_, _) =>
        {
            _status.Location = new Point(header.Width - _status.Width - 20, 30);
        };

        var toolbar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 56,
            BackColor = UiTheme.Surface,
            Padding = new Padding(16, 10, 16, 10)
        };
        var captureButton = new Button { Text = "冻结最近 60 秒  Ctrl+Shift+B" };
        UiTheme.StylePrimaryButton(captureButton);
        captureButton.Click += (_, _) => CaptureRequested?.Invoke();

        var openFolder = new Button { Text = "打开导出目录" };
        UiTheme.StyleSecondaryButton(openFolder);
        openFolder.Click += (_, _) =>
        {
            Directory.CreateDirectory(BugBoxPaths.CapturesDirectory);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = BugBoxPaths.CapturesDirectory,
                UseShellExecute = true
            });
        };

        _screenToggle = new CheckBox
        {
            AutoSize = true,
            Text = "记录当前应用的屏幕变化（默认关闭，仅本地）",
            Checked = _recorder.ScreenCaptureEnabled,
            Enabled = _recorder.ScreenCaptureSupported,
            ForeColor = UiTheme.Ink,
            Margin = new Padding(12, 8, 0, 0)
        };
        _screenToggle.CheckedChanged += (_, _) =>
        {
            _recorder.ScreenCaptureEnabled = _screenToggle.Checked;
        };

        var tools = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            WrapContents = false
        };
        tools.Controls.Add(captureButton);
        tools.Controls.Add(openFolder);
        tools.Controls.Add(_screenToggle);
        toolbar.Controls.Add(tools);

        var metrics = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 86,
            ColumnCount = 4,
            Padding = new Padding(12, 10, 12, 4),
            BackColor = UiTheme.Canvas
        };
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        _cpuValue = AddMetric(metrics, 0, "CPU");
        _memoryValue = AddMetric(metrics, 1, "内存");
        _processValue = AddMetric(metrics, 2, "进程");
        _sampleValue = AddMetric(metrics, 3, "缓冲样本");

        var charts = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 188,
            ColumnCount = 2,
            Padding = new Padding(12, 6, 12, 6),
            BackColor = UiTheme.Canvas
        };
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _cpuChart = new HistoryChart { Dock = DockStyle.Fill, Margin = new Padding(4) };
        _memoryChart = new HistoryChart { Dock = DockStyle.Fill, Margin = new Padding(4) };
        _cpuChart.Configure("CPU 历史", "%", UiTheme.Teal, point => point.CpuPercent);
        _memoryChart.Configure("内存历史", "%", UiTheme.Amber, point => point.MemoryPercent, autoScale: true);
        charts.Controls.Add(_cpuChart, 0, 0);
        charts.Controls.Add(_memoryChart, 1, 0);

        var split = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = UiTheme.Canvas,
            Padding = new Padding(12, 4, 12, 12)
        };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        _notable = new NotableTimelineView { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 6, 0) };
        _samples = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            BorderStyle = BorderStyle.None,
            BackColor = UiTheme.Surface,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            Margin = new Padding(6, 0, 0, 0)
        };
        _samples.Columns.Add("时间", 80);
        _samples.Columns.Add("CPU %", 64);
        _samples.Columns.Add("内存", 90);
        _samples.Columns.Add("最高 CPU 进程", 180);
        split.Controls.Add(_notable, 0, 0);
        split.Controls.Add(_samples, 1, 0);

        Controls.Add(split);
        Controls.Add(charts);
        Controls.Add(metrics);
        Controls.Add(toolbar);
        Controls.Add(header);

        _uiTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _uiTimer.Tick += (_, _) => RefreshTimeline();
        _uiTimer.Start();

        _diagTimer = new System.Windows.Forms.Timer { Interval = 8000 };
        _diagTimer.Tick += (_, _) => RefreshDiagnostics();
        _diagTimer.Start();
        Shown += (_, _) => RefreshDiagnostics();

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
        var history = IncidentTimeline.BuildHistory(buffer.Samples);
        var windowStart = buffer.Samples.FirstOrDefault()?.At ?? DateTimeOffset.UtcNow.AddSeconds(-buffer.WindowSeconds);
        var events = _events.Where(item => item.At >= windowStart).ToList();
        var crashes = _crashes.Where(item => item.At >= windowStart).ToList();
        var notable = IncidentTimeline.Build(buffer, events, crashes);

        _status.Text = _recorder.IsRecording
            ? $"正在记录最近 {buffer.WindowSeconds} 秒  ·  热键 Ctrl+Shift+B  ·  屏幕记录：{(buffer.ScreenCaptureEnabled ? "开" : "关")}"
            : "记录已停止";
        _status.Location = new Point(Math.Max(320, ClientSize.Width - _status.Width - 28), 30);

        _cpuValue.Text = (last?.CpuPercent ?? 0).ToString("0.0") + "%";
        _memoryValue.Text = last == null ? "—" : FormatBytes(last.MemoryUsedBytes);
        _processValue.Text = (last?.ProcessCount ?? 0).ToString();
        _sampleValue.Text = buffer.Samples.Count.ToString();

        _cpuChart.SetPoints(history);
        _memoryChart.SetPoints(history);
        _notable.SetItems(notable);

        _samples.BeginUpdate();
        _samples.Items.Clear();
        foreach (var sample in buffer.Samples.AsEnumerable().Reverse().Take(60))
        {
            var item = new ListViewItem(sample.At.ToLocalTime().ToString("HH:mm:ss"));
            item.SubItems.Add(sample.CpuPercent.ToString("0.0"));
            item.SubItems.Add(FormatBytes(sample.MemoryUsedBytes));
            item.SubItems.Add(sample.TopProcess ?? "");
            _samples.Items.Add(item);
        }
        _samples.EndUpdate();
    }

    private void RefreshDiagnostics()
    {
        if (Interlocked.Exchange(ref _diagBusy, 1) == 1)
            return;

        var lookback = TimeSpan.FromSeconds(_recorder.WindowSeconds) + TimeSpan.FromMinutes(2);
        Task.Run(() =>
        {
            var notes = new List<string>();
            try
            {
                var events = DiagnosticCollectors.CollectEvents(lookback, notes);
                var crashes = DiagnosticCollectors.CollectCrashes(lookback, notes);
                BeginInvoke(() =>
                {
                    _events = events;
                    _crashes = crashes;
                    RefreshTimeline();
                    Interlocked.Exchange(ref _diagBusy, 0);
                });
            }
            catch
            {
                Interlocked.Exchange(ref _diagBusy, 0);
            }
        });
    }

    private static Label AddMetric(TableLayoutPanel host, int column, string caption)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(4),
            BackColor = UiTheme.Surface,
            Padding = new Padding(14, 10, 14, 8)
        };
        var label = new Label
        {
            Text = caption,
            Dock = DockStyle.Top,
            Height = 20,
            ForeColor = UiTheme.Muted,
            Font = UiTheme.SmallFont
        };
        var value = new Label
        {
            Text = "—",
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.Ink,
            Font = new Font("Segoe UI Semibold", 16f)
        };
        card.Controls.Add(value);
        card.Controls.Add(label);
        host.Controls.Add(card, column, 0);
        return value;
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
