using System.Runtime.InteropServices;

namespace BugBox.App;

internal sealed class NativeHotkey : NativeWindow, IDisposable
{
    public const int HotkeyId = 0xB0B0;
    private const int WmHotkey = 0x0312;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint VkB = 0x42;

    public event Action? Pressed;

    public NativeHotkey()
    {
        CreateHandle(new CreateParams());
        if (!RegisterHotKey(Handle, HotkeyId, ModControl | ModShift, VkB))
            throw new InvalidOperationException("Could not register Ctrl+Shift+B. Another app may already use that hotkey.");
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam.ToInt32() == HotkeyId)
            Pressed?.Invoke();
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        UnregisterHotKey(Handle, HotkeyId);
        DestroyHandle();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
