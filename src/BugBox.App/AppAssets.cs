namespace BugBox.App;

internal static class AppAssets
{
    private static Image? _logo;
    private static Icon? _icon;

    public static Image Logo
    {
        get
        {
            if (_logo != null)
                return _logo;
            var path = Path.Combine(AppContext.BaseDirectory, "bugbox-logo.png");
            if (File.Exists(path))
            {
                using var stream = File.OpenRead(path);
                _logo = new Bitmap(stream);
                return _logo;
            }

            var fallback = new Bitmap(64, 64);
            using var g = Graphics.FromImage(fallback);
            g.Clear(UiTheme.Header);
            using var brush = new SolidBrush(UiTheme.Teal);
            g.FillRectangle(brush, 14, 18, 36, 28);
            _logo = fallback;
            return _logo;
        }
    }

    public static Icon AppIcon
    {
        get
        {
            if (_icon != null)
                return _icon;
            var path = Path.Combine(AppContext.BaseDirectory, "bugbox.ico");
            if (File.Exists(path))
            {
                _icon = new Icon(path);
                return _icon;
            }

            _icon = Icon.FromHandle(((Bitmap)Logo).GetHicon());
            return _icon;
        }
    }
}
