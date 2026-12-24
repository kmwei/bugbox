using BugBox.Core;

namespace BugBox.App;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly RecorderService _recorder;
    private readonly MainForm _mainForm;
    private readonly NotifyIcon _tray;
    private readonly NativeHotkey _hotkey;
    private bool _captureOpen;

    public TrayApplicationContext()
    {
        _recorder = new RecorderService();
        _recorder.Start();

        _mainForm = new MainForm(_recorder);
        _mainForm.CaptureRequested += BeginCapture;
        _mainForm.Show();

        _hotkey = new NativeHotkey();
        _hotkey.Pressed += () =>
        {
            if (_mainForm.IsHandleCreated)
                _mainForm.BeginInvoke(BeginCapture);
            else
                BeginCapture();
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("打开 BugBox", null, (_, _) => ShowMain());
        menu.Items.Add("捕获最近 60 秒", null, (_, _) => BeginCapture());
        menu.Items.Add("退出", null, (_, _) => Exit());

        _tray = new NotifyIcon
        {
            Text = "BugBox 正在记录",
            Icon = SystemIcons.Application,
            Visible = true,
            ContextMenuStrip = menu
        };
        _tray.DoubleClick += (_, _) => ShowMain();
    }

    private void ShowMain()
    {
        _mainForm.Show();
        _mainForm.WindowState = FormWindowState.Normal;
        _mainForm.Activate();
    }

    private void BeginCapture()
    {
        if (_captureOpen) return;
        _captureOpen = true;
        try
        {
            var preview = _recorder.CreatePreview();
            using var dialog = new PreviewForm(preview);
            var result = dialog.ShowDialog(_mainForm);
            if (result != DialogResult.OK)
                return;

            var frames = _recorder.ScreenCaptureEnabled
                ? _recorder.GetScreenFrames()
                : Array.Empty<ScreenFrame>();
            var exported = IncidentExport.WriteConfirmedExport(preview, frames);
            MessageBox.Show(
                _mainForm,
                "已导出到：\n" + exported.Directory,
                "BugBox",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(_mainForm, ex.Message, "BugBox 捕获失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _captureOpen = false;
        }
    }

    private void Exit()
    {
        _tray.Visible = false;
        _hotkey.Dispose();
        _recorder.Dispose();
        _mainForm.Dispose();
        _tray.Dispose();
        ExitThread();
    }
}
