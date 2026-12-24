using BugBox.Core;

namespace BugBox.App;

internal sealed class HistoryChart : Control
{
    private List<HistoryPoint> _points = new();
    private string _title = "CPU";
    private string _unit = "%";
    private Color _line = UiTheme.Teal;
    private Func<HistoryPoint, double> _value = point => point.CpuPercent;
    private bool _autoScale;

    public HistoryChart()
    {
        DoubleBuffered = true;
        BackColor = UiTheme.Surface;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public void Configure(string title, string unit, Color line, Func<HistoryPoint, double> value, bool autoScale = false)
    {
        _title = title;
        _unit = unit;
        _line = line;
        _value = value;
        _autoScale = autoScale;
        Invalidate();
    }

    public void SetPoints(IReadOnlyList<HistoryPoint> points)
    {
        _points = points.ToList();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(UiTheme.Surface);

        using var titleBrush = new SolidBrush(UiTheme.Ink);
        using var mutedBrush = new SolidBrush(UiTheme.Muted);
        g.DrawString(_title, UiTheme.BodyFont, titleBrush, 14, 10);

        var latest = _points.Count == 0 ? 0 : _value(_points[^1]);
        var latestText = latest.ToString("0.0") + " " + _unit;
        var latestSize = g.MeasureString(latestText, UiTheme.BodyFont);
        g.DrawString(latestText, UiTheme.BodyFont, titleBrush, Width - latestSize.Width - 14, 10);

        var plot = new Rectangle(14, 36, Math.Max(10, Width - 28), Math.Max(10, Height - 52));
        using var gridPen = new Pen(UiTheme.Line);
        for (var i = 0; i <= 4; i++)
        {
            var y = plot.Top + plot.Height * i / 4;
            g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
        }

        if (_points.Count < 2)
        {
            g.DrawString("等待采样…", UiTheme.SmallFont, mutedBrush, plot.Left, plot.Top + 8);
            return;
        }

        var min = 0.0;
        var max = Math.Max(100, _points.Max(_value));
        if (_autoScale)
        {
            min = _points.Min(_value);
            max = _points.Max(_value);
            var pad = Math.Max(1.0, (max - min) * 0.35);
            min = Math.Max(0, min - pad);
            max += pad;
        }
        if (max <= min)
            max = min + 1;

        PointF Map(int index)
        {
            var x = plot.Left + (plot.Width * index / (float)(_points.Count - 1));
            var value = Math.Clamp(_value(_points[index]), min, max);
            var y = plot.Bottom - (float)((value - min) / (max - min) * plot.Height);
            return new PointF(x, y);
        }

        var line = Enumerable.Range(0, _points.Count).Select(Map).ToArray();
        var fill = new PointF[line.Length + 2];
        fill[0] = new PointF(line[0].X, plot.Bottom);
        Array.Copy(line, 0, fill, 1, line.Length);
        fill[^1] = new PointF(line[^1].X, plot.Bottom);

        using var fillBrush = new SolidBrush(Color.FromArgb(48, _line));
        using var linePen = new Pen(_line, 2f);
        g.FillPolygon(fillBrush, fill);
        g.DrawLines(linePen, line);

        var start = _points[0].At.ToLocalTime().ToString("HH:mm:ss");
        var end = _points[^1].At.ToLocalTime().ToString("HH:mm:ss");
        g.DrawString(start, UiTheme.SmallFont, mutedBrush, plot.Left, plot.Bottom + 4);
        var endSize = g.MeasureString(end, UiTheme.SmallFont);
        g.DrawString(end, UiTheme.SmallFont, mutedBrush, plot.Right - endSize.Width, plot.Bottom + 4);
    }
}
