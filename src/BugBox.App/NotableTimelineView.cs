using BugBox.Core;

namespace BugBox.App;

internal sealed class NotableTimelineView : Control
{
    private List<NotableEvent> _items = new();
    private int _scroll;

    public NotableTimelineView()
    {
        DoubleBuffered = true;
        BackColor = UiTheme.Surface;
        TabStop = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        Focus();
    }

    public void SetItems(IReadOnlyList<NotableEvent> items)
    {
        _items = items.ToList();
        _scroll = Math.Clamp(_scroll, 0, MaxScroll());
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        _scroll = Math.Clamp(_scroll - Math.Sign(e.Delta) * 48, 0, MaxScroll());
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.Clear(UiTheme.Surface);
        using var titleBrush = new SolidBrush(UiTheme.Ink);
        using var mutedBrush = new SolidBrush(UiTheme.Muted);
        g.DrawString("重要事件时间线", UiTheme.BodyFont, titleBrush, 14, 10);
        g.DrawString(_items.Count + " 条", UiTheme.SmallFont, mutedBrush, Width - 64, 12);

        if (_items.Count == 0)
        {
            g.DrawString("最近缓冲里还没有进程变化、CPU 升高、崩溃或捕获事件。", UiTheme.SmallFont, mutedBrush, 14, 42);
            return;
        }

        var top = 38 - _scroll;
        const int rowHeight = 46;
        var axisX = 28;
        using var axisPen = new Pen(UiTheme.Line, 2);
        g.DrawLine(axisPen, axisX, 40, axisX, Height - 8);

        g.SetClip(new Rectangle(0, 36, Width, Height - 36));
        for (var i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            var y = top + i * rowHeight;
            if (y > Height || y + rowHeight < 36)
                continue;

            var color = UiTheme.KindColor(item.Kind);
            using var dot = new SolidBrush(color);
            g.FillEllipse(dot, axisX - 6, y + 8, 12, 12);

            using var chip = new SolidBrush(Color.FromArgb(28, color));
            var chipRect = new Rectangle(44, y + 4, 48, 20);
            g.FillRectangle(chip, chipRect);
            using var chipText = new SolidBrush(color);
            g.DrawString(UiTheme.KindLabel(item.Kind), UiTheme.SmallFont, chipText, 50, y + 6);

            g.DrawString(item.At.ToLocalTime().ToString("HH:mm:ss"), UiTheme.SmallFont, mutedBrush, 100, y + 6);
            g.DrawString(item.Title, UiTheme.BodyFont, titleBrush, 168, y + 4);
            if (!string.IsNullOrWhiteSpace(item.Detail))
                g.DrawString(item.Detail, UiTheme.SmallFont, mutedBrush, 168, y + 24);
        }
        g.ResetClip();
    }

    private int MaxScroll()
    {
        var content = 38 + _items.Count * 46;
        return Math.Max(0, content - Height);
    }
}
