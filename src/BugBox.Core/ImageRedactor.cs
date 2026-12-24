using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace BugBox.Core;

public static class ImageRedactor
{
    public static ScreenFrame ApplyCovers(ScreenFrame frame, IReadOnlyList<CoverRect>? covers)
    {
        var clone = Clone(frame);
        if (covers == null || covers.Count == 0 || clone.JpegBytes.Length == 0)
            return clone;
        if (!OperatingSystem.IsWindows())
            return clone;
        return ApplyCoversWindows(clone, covers);
    }

    public static ScreenFrame Clone(ScreenFrame frame) => new()
    {
        At = frame.At,
        WindowTitle = frame.WindowTitle,
        ProcessName = frame.ProcessName,
        Width = frame.Width,
        Height = frame.Height,
        Sha256 = frame.Sha256,
        FileName = frame.FileName,
        JpegBytes = frame.JpegBytes.ToArray()
    };

    [SupportedOSPlatform("windows")]
    private static ScreenFrame ApplyCoversWindows(ScreenFrame frame, IReadOnlyList<CoverRect> covers)
    {
        using var input = new MemoryStream(frame.JpegBytes);
        using var source = new Bitmap(input);
        using var canvas = new Bitmap(source.Width, source.Height);
        using (var g = Graphics.FromImage(canvas))
        {
            g.DrawImage(source, 0, 0, source.Width, source.Height);
            using var brush = new SolidBrush(Color.Black);
            foreach (var cover in covers)
            {
                var rect = Normalize(cover, canvas.Width, canvas.Height);
                if (rect.Width <= 0 || rect.Height <= 0)
                    continue;
                g.FillRectangle(brush, rect);
            }
        }

        using var output = new MemoryStream();
        canvas.Save(output, ImageFormat.Jpeg);
        var bytes = output.ToArray();
        frame.JpegBytes = bytes;
        frame.Width = canvas.Width;
        frame.Height = canvas.Height;
        frame.Sha256 = Convert.ToHexString(SHA256.HashData(bytes));
        return frame;
    }

    private static Rectangle Normalize(CoverRect cover, int width, int height)
    {
        var x = Math.Clamp(cover.X, 0, Math.Max(0, width - 1));
        var y = Math.Clamp(cover.Y, 0, Math.Max(0, height - 1));
        var right = Math.Clamp(cover.X + Math.Max(0, cover.Width), 0, width);
        var bottom = Math.Clamp(cover.Y + Math.Max(0, cover.Height), 0, height);
        return new Rectangle(x, y, Math.Max(0, right - x), Math.Max(0, bottom - y));
    }
}
