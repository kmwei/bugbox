namespace BugBox.App;

internal static class UiTheme
{
    public static readonly Color Canvas = Color.FromArgb(236, 241, 245);
    public static readonly Color Surface = Color.White;
    public static readonly Color Ink = Color.FromArgb(28, 36, 48);
    public static readonly Color Muted = Color.FromArgb(90, 102, 116);
    public static readonly Color Line = Color.FromArgb(214, 222, 230);
    public static readonly Color Header = Color.FromArgb(24, 30, 38);
    public static readonly Color Teal = Color.FromArgb(31, 111, 120);
    public static readonly Color TealDark = Color.FromArgb(22, 86, 94);
    public static readonly Color Amber = Color.FromArgb(212, 146, 58);
    public static readonly Color Danger = Color.FromArgb(176, 64, 64);
    public static readonly Color Start = Color.FromArgb(36, 140, 102);
    public static readonly Color Exit = Color.FromArgb(160, 92, 48);
    public static readonly Color Spike = Color.FromArgb(196, 112, 32);
    public static readonly Color Crash = Color.FromArgb(176, 64, 64);
    public static readonly Color Event = Color.FromArgb(62, 98, 168);
    public static readonly Color Capture = Color.FromArgb(31, 111, 120);

    public static Font TitleFont { get; } = new("Segoe UI Semibold", 16f);
    public static Font BodyFont { get; } = new("Segoe UI", 9.5f);
    public static Font SmallFont { get; } = new("Segoe UI", 8.5f);
    public static Font MonoFont { get; } = new("Consolas", 9.5f);

    public static void StylePrimaryButton(Button button)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.BackColor = Teal;
        button.ForeColor = Color.White;
        button.Cursor = Cursors.Hand;
        button.Padding = new Padding(12, 4, 12, 4);
        button.Height = 34;
        button.AutoSize = true;
    }

    public static void StyleSecondaryButton(Button button)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderColor = Line;
        button.FlatAppearance.BorderSize = 1;
        button.BackColor = Surface;
        button.ForeColor = Ink;
        button.Cursor = Cursors.Hand;
        button.Padding = new Padding(12, 4, 12, 4);
        button.Height = 34;
        button.AutoSize = true;
    }

    public static Color KindColor(string kind) => kind switch
    {
        "process-start" => Start,
        "process-exit" => Exit,
        "cpu-spike" => Spike,
        "crash" => Crash,
        "event" => Event,
        "captured-event" => Capture,
        _ => Muted
    };

    public static string KindLabel(string kind) => kind switch
    {
        "process-start" => "启动",
        "process-exit" => "退出",
        "cpu-spike" => "CPU",
        "crash" => "崩溃",
        "event" => "事件",
        "captured-event" => "捕获",
        _ => kind
    };
}
