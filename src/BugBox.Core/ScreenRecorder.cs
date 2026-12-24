using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace BugBox.Core;

public interface IScreenRecorder
{
    bool IsSupported { get; }
    ScreenFrame? CaptureIfChanged();
}

public sealed class ScreenRecorder : IScreenRecorder
{
    private string? _lastHash;

    public bool IsSupported => OperatingSystem.IsWindows();

    public ScreenFrame? CaptureIfChanged()
    {
        if (!OperatingSystem.IsWindows())
            return null;
        return CaptureWindows();
    }

    [SupportedOSPlatform("windows")]
    private ScreenFrame? CaptureWindows()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            return null;

        if (!TryGetVisibleRect(hwnd, out var rect))
            return null;

        var width = Math.Max(0, rect.Right - rect.Left);
        var height = Math.Max(0, rect.Bottom - rect.Top);
        if (width < 8 || height < 8)
            return null;

        var title = GetWindowTitle(hwnd);
        var processName = GetProcessName(hwnd);

        using var bitmap = new Bitmap(width, height);
        using (var g = Graphics.FromImage(bitmap))
        {
            var hdc = g.GetHdc();
            var printed = PrintWindow(hwnd, hdc, 2);
            g.ReleaseHdc(hdc);
            if (!printed)
                g.CopyFromScreen(rect.Left, rect.Top, 0, 0, new Size(width, height));
        }

        using var scaled = Scale(bitmap, 960);
        using var ms = new MemoryStream();
        scaled.Save(ms, ImageFormat.Jpeg);
        var bytes = ms.ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        if (hash == _lastHash)
            return null;
        _lastHash = hash;

        return new ScreenFrame
        {
            At = DateTimeOffset.UtcNow,
            WindowTitle = title,
            ProcessName = processName,
            Width = scaled.Width,
            Height = scaled.Height,
            Sha256 = hash,
            JpegBytes = bytes
        };
    }

    [SupportedOSPlatform("windows")]
    private static Bitmap Scale(Bitmap source, int maxWidth)
    {
        if (source.Width <= maxWidth)
            return (Bitmap)source.Clone();
        var height = Math.Max(1, source.Height * maxWidth / source.Width);
        var dest = new Bitmap(maxWidth, height);
        using var g = Graphics.FromImage(dest);
        g.DrawImage(source, 0, 0, maxWidth, height);
        return dest;
    }

    private static string GetWindowTitle(IntPtr hwnd)
    {
        var length = GetWindowTextLength(hwnd);
        if (length <= 0) return "";
        var buffer = new char[length + 1];
        _ = GetWindowText(hwnd, buffer, buffer.Length);
        return new string(buffer).TrimEnd('\0');
    }

    private static string GetProcessName(IntPtr hwnd)
    {
        _ = GetWindowThreadProcessId(hwnd, out var pid);
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch
        {
            return "";
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

    [SupportedOSPlatform("windows")]
    private static bool TryGetVisibleRect(IntPtr hwnd, out RECT rect)
    {
        var size = Marshal.SizeOf<RECT>();
        if (DwmGetWindowAttribute(hwnd, 9, out rect, size) == 0 &&
            rect.Right - rect.Left >= 8 &&
            rect.Bottom - rect.Top >= 8)
        {
            return true;
        }

        return GetWindowRect(hwnd, out rect);
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, char[] lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
}
