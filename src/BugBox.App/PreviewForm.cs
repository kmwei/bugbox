using BugBox.Core;

namespace BugBox.App;

internal sealed class PreviewForm : Form
{
    private readonly RedactionPreview _preview;
    private readonly FrozenScene _scene;
    private readonly TextBox _view;
    private readonly CheckBox _showOriginal;
    private readonly CheckBox _confirmScreenshots;
    private readonly PictureBox _picture;
    private readonly ListBox _frameList;
    private readonly Label _screenHint;
    private readonly Panel _screensHost;
    private readonly Dictionary<string, List<CoverRect>> _covers = new(StringComparer.OrdinalIgnoreCase);
    private Point? _dragStart;
    private Rectangle _dragRect;
    private int _frameIndex;
    private Button? _markdownTab;
    private Button? _jsonTab;
    private Button? _screensTab;

    public PreviewForm(RedactionPreview preview, FrozenScene scene)
    {
        _preview = preview;
        _scene = scene;
        Text = "导出前请检查脱敏预览";
        Width = 1040;
        Height = 760;
        StartPosition = FormStartPosition.CenterParent;
        Font = UiTheme.BodyFont;
        BackColor = UiTheme.Canvas;
        Icon = AppAssets.AppIcon;

        var hits = preview.Report.Hits.Count == 0
            ? "未匹配到用户名、路径或令牌等敏感模式。仍请快速浏览一遍。"
            : "已替换：" + string.Join("，", preview.Report.Hits.Select(h => $"{h.Key} × {h.Value}"));

        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 92,
            BackColor = UiTheme.Header,
            Padding = new Padding(16, 12, 16, 10)
        };
        var logo = new PictureBox
        {
            Image = AppAssets.Logo,
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(44, 44),
            Location = new Point(16, 22)
        };
        var title = new Label
        {
            Text = "现场已冻结  " + scene.FrozenAt.ToLocalTime().ToString("HH:mm:ss"),
            Font = new Font("Segoe UI Semibold", 13f),
            ForeColor = Color.White,
            AutoSize = true,
            Location = new Point(72, 14)
        };
        var hint = new Label
        {
            Text = "下面是即将写入磁盘的脱敏内容。确认前不会导出，也不会上传。\n" + hits,
            ForeColor = Color.FromArgb(196, 206, 214),
            AutoSize = true,
            Location = new Point(72, 40)
        };
        header.Controls.Add(logo);
        header.Controls.Add(title);
        header.Controls.Add(hint);

        var notable = IncidentTimeline.Build(scene.Document);
        var timelineBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 36,
            BackColor = UiTheme.Surface,
            Padding = new Padding(16, 8, 16, 6)
        };
        var timelineText = notable.Count == 0
            ? "这次冻结的现场没有重要事件。"
            : "冻结现场的重要事件：" + string.Join("  ·  ", notable.Take(4).Select(item => item.At.ToLocalTime().ToString("HH:mm:ss") + " " + item.Title));
        timelineBar.Controls.Add(new Label
        {
            Text = timelineText,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.Ink,
            AutoEllipsis = true
        });

        var tabs = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 48,
            Padding = new Padding(12, 8, 12, 6),
            BackColor = UiTheme.Canvas
        };
        _markdownTab = new Button { Text = "Markdown" };
        _jsonTab = new Button { Text = "JSON" };
        _screensTab = new Button { Text = "截图" };
        UiTheme.StyleSecondaryButton(_markdownTab);
        UiTheme.StyleSecondaryButton(_jsonTab);
        UiTheme.StyleSecondaryButton(_screensTab);
        _showOriginal = new CheckBox
        {
            Text = "显示未脱敏原文（仅本机查看）",
            AutoSize = true,
            Margin = new Padding(12, 8, 0, 0)
        };
        _markdownTab.Click += (_, _) => ShowMarkdown();
        _jsonTab.Click += (_, _) => ShowJson();
        _screensTab.Click += (_, _) => ShowScreens();
        _showOriginal.CheckedChanged += (_, _) =>
        {
            if (_view is { Visible: true }) ShowMarkdown();
        };
        tabs.Controls.Add(_markdownTab);
        tabs.Controls.Add(_jsonTab);
        tabs.Controls.Add(_screensTab);
        tabs.Controls.Add(_showOriginal);

        _view = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ScrollBars = ScrollBars.Both,
            ReadOnly = true,
            Font = UiTheme.MonoFont,
            WordWrap = false,
            BorderStyle = BorderStyle.None,
            BackColor = UiTheme.Surface
        };

        _screensHost = new Panel { Dock = DockStyle.Fill, Visible = false, Name = "screensHost", BackColor = UiTheme.Surface };
        _frameList = new ListBox
        {
            Dock = DockStyle.Left,
            Width = 280,
            BorderStyle = BorderStyle.None,
            BackColor = Color.FromArgb(246, 248, 250)
        };
        _frameList.SelectedIndexChanged += (_, _) =>
        {
            _frameIndex = Math.Max(0, _frameList.SelectedIndex);
            LoadCurrentFrame();
        };

        var screenRight = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface };
        _screenHint = new Label
        {
            Dock = DockStyle.Top,
            Height = 48,
            Padding = new Padding(12, 10, 12, 0),
            Text = scene.Frames.Count == 0
                ? "这次冻结的现场没有截图。"
                : "拖动鼠标遮盖敏感区域。截图只有在你单独确认后才会写入导出。"
        };
        _confirmScreenshots = new CheckBox
        {
            Dock = DockStyle.Bottom,
            Height = 36,
            Padding = new Padding(12, 8, 12, 0),
            Text = "我已查看这些截图，确认将（已遮盖的）截图写入本次导出",
            Enabled = scene.Frames.Count > 0,
            Checked = false
        };
        var undo = new Button { Text = "撤销上一处遮盖", Dock = DockStyle.Bottom, Height = 34 };
        UiTheme.StyleSecondaryButton(undo);
        undo.Dock = DockStyle.Bottom;
        undo.Click += (_, _) => UndoCover();

        _picture = new PictureBox
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.FromArgb(28, 32, 38)
        };
        _picture.MouseDown += PictureOnMouseDown;
        _picture.MouseMove += PictureOnMouseMove;
        _picture.MouseUp += PictureOnMouseUp;
        _picture.Paint += PictureOnPaint;

        screenRight.Controls.Add(_picture);
        screenRight.Controls.Add(undo);
        screenRight.Controls.Add(_confirmScreenshots);
        screenRight.Controls.Add(_screenHint);
        _screensHost.Controls.Add(screenRight);
        _screensHost.Controls.Add(_frameList);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 56,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(12, 10, 12, 10),
            BackColor = UiTheme.Surface
        };
        var export = new Button { Text = "确认导出", DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel };
        UiTheme.StylePrimaryButton(export);
        UiTheme.StyleSecondaryButton(cancel);
        buttons.Controls.Add(export);
        buttons.Controls.Add(cancel);

        Controls.Add(_view);
        Controls.Add(_screensHost);
        Controls.Add(buttons);
        Controls.Add(tabs);
        Controls.Add(timelineBar);
        Controls.Add(header);

        AcceptButton = export;
        CancelButton = cancel;

        foreach (var frame in scene.Frames)
            _frameList.Items.Add($"{frame.At.ToLocalTime():HH:mm:ss} {frame.ProcessName} {frame.WindowTitle}");
        if (_frameList.Items.Count > 0)
            _frameList.SelectedIndex = 0;

        ShowMarkdown();
    }

    public ScreenshotExportDecision ScreenshotDecision =>
        _confirmScreenshots.Checked
            ? ScreenshotExportDecision.Include(_covers)
            : ScreenshotExportDecision.Omit;

    public bool ScreenshotsConfirmed => _confirmScreenshots.Checked;

    private void HighlightTab(Button? active)
    {
        foreach (var tab in new[] { _markdownTab, _jsonTab, _screensTab })
        {
            if (tab == null) continue;
            var on = tab == active;
            tab.BackColor = on ? UiTheme.Teal : UiTheme.Surface;
            tab.ForeColor = on ? Color.White : UiTheme.Ink;
        }
    }

    private void ShowMarkdown()
    {
        _screensHost.Visible = false;
        _view.Visible = true;
        _view.Text = _showOriginal.Checked ? _preview.OriginalMarkdown : _preview.Markdown;
        _view.HideSelection = true;
        _view.Select(0, 0);
        _view.BringToFront();
        HighlightTab(_markdownTab);
        _markdownTab?.Focus();
    }

    private void ShowJson()
    {
        _screensHost.Visible = false;
        _view.Visible = true;
        _view.Text = _showOriginal.Checked
            ? JsonUtil.Serialize(_preview.Original)
            : _preview.Json;
        _view.HideSelection = true;
        _view.Select(0, 0);
        _view.BringToFront();
        HighlightTab(_jsonTab);
        _jsonTab?.Focus();
    }

    private void ShowScreens()
    {
        _view.Visible = false;
        _screensHost.Visible = true;
        _screensHost.BringToFront();
        HighlightTab(_screensTab);
        LoadCurrentFrame();
    }

    private ScreenFrame? CurrentFrame =>
        _frameIndex >= 0 && _frameIndex < _scene.Frames.Count ? _scene.Frames[_frameIndex] : null;

    private void LoadCurrentFrame()
    {
        var frame = CurrentFrame;
        _picture.Image?.Dispose();
        _picture.Image = null;
        if (frame == null || frame.JpegBytes.Length == 0)
            return;
        using var ms = new MemoryStream(frame.JpegBytes);
        using var image = Image.FromStream(ms);
        _picture.Image = new Bitmap(image);
        _picture.Invalidate();
    }

    private void PictureOnMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || CurrentFrame == null)
            return;
        _dragStart = e.Location;
        _dragRect = Rectangle.Empty;
    }

    private void PictureOnMouseMove(object? sender, MouseEventArgs e)
    {
        if (_dragStart == null)
            return;
        _dragRect = NormalizeRect(_dragStart.Value, e.Location);
        _picture.Invalidate();
    }

    private void PictureOnMouseUp(object? sender, MouseEventArgs e)
    {
        if (_dragStart == null || CurrentFrame == null)
            return;
        var display = NormalizeRect(_dragStart.Value, e.Location);
        _dragStart = null;
        _dragRect = Rectangle.Empty;
        if (display.Width < 4 || display.Height < 4)
        {
            _picture.Invalidate();
            return;
        }

        if (!TryMapToImage(display, out var imageRect))
            return;

        var frame = CurrentFrame;
        if (frame == null)
            return;
        if (!_covers.TryGetValue(frame.Sha256, out var list))
        {
            list = new List<CoverRect>();
            _covers[frame.Sha256] = list;
        }
        list.Add(new CoverRect
        {
            X = imageRect.X,
            Y = imageRect.Y,
            Width = imageRect.Width,
            Height = imageRect.Height
        });
        _picture.Invalidate();
    }

    private void PictureOnPaint(object? sender, PaintEventArgs e)
    {
        using var brush = new SolidBrush(Color.FromArgb(220, Color.Black));
        using var pen = new Pen(Color.Orange, 1);
        var frame = CurrentFrame;
        if (frame != null && _covers.TryGetValue(frame.Sha256, out var covers))
        {
            foreach (var cover in covers)
            {
                if (!TryMapToDisplay(cover, out var display))
                    continue;
                e.Graphics.FillRectangle(brush, display);
                e.Graphics.DrawRectangle(pen, display);
            }
        }

        if (_dragRect.Width > 0 && _dragRect.Height > 0)
            e.Graphics.DrawRectangle(Pens.Orange, _dragRect);
    }

    private void UndoCover()
    {
        var frame = CurrentFrame;
        if (frame == null)
            return;
        if (_covers.TryGetValue(frame.Sha256, out var list) && list.Count > 0)
            list.RemoveAt(list.Count - 1);
        _picture.Invalidate();
    }

    private bool TryMapToImage(Rectangle display, out Rectangle imageRect)
    {
        imageRect = Rectangle.Empty;
        if (_picture.Image == null)
            return false;
        var dest = GetImageDisplayRectangle();
        if (dest.Width <= 0 || dest.Height <= 0)
            return false;
        var x = (int)Math.Round((display.X - dest.X) * (_picture.Image.Width / (double)dest.Width));
        var y = (int)Math.Round((display.Y - dest.Y) * (_picture.Image.Height / (double)dest.Height));
        var w = (int)Math.Round(display.Width * (_picture.Image.Width / (double)dest.Width));
        var h = (int)Math.Round(display.Height * (_picture.Image.Height / (double)dest.Height));
        imageRect = new Rectangle(x, y, w, h);
        return true;
    }

    private bool TryMapToDisplay(CoverRect cover, out Rectangle display)
    {
        display = Rectangle.Empty;
        if (_picture.Image == null)
            return false;
        var dest = GetImageDisplayRectangle();
        if (dest.Width <= 0 || dest.Height <= 0)
            return false;
        var x = dest.X + (int)Math.Round(cover.X * (dest.Width / (double)_picture.Image.Width));
        var y = dest.Y + (int)Math.Round(cover.Y * (dest.Height / (double)_picture.Image.Height));
        var w = (int)Math.Round(cover.Width * (dest.Width / (double)_picture.Image.Width));
        var h = (int)Math.Round(cover.Height * (dest.Height / (double)_picture.Image.Height));
        display = new Rectangle(x, y, w, h);
        return true;
    }

    private Rectangle GetImageDisplayRectangle()
    {
        if (_picture.Image == null)
            return Rectangle.Empty;
        var image = _picture.Image;
        var box = _picture.ClientRectangle;
        var ratio = Math.Min(box.Width / (double)image.Width, box.Height / (double)image.Height);
        var width = (int)Math.Round(image.Width * ratio);
        var height = (int)Math.Round(image.Height * ratio);
        var x = box.X + (box.Width - width) / 2;
        var y = box.Y + (box.Height - height) / 2;
        return new Rectangle(x, y, width, height);
    }

    private static Rectangle NormalizeRect(Point a, Point b)
    {
        var x = Math.Min(a.X, b.X);
        var y = Math.Min(a.Y, b.Y);
        return new Rectangle(x, y, Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _picture.Image?.Dispose();
        base.Dispose(disposing);
    }
}
