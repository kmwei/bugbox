using BugBox.Core;

namespace BugBox.App;

internal sealed class PreviewForm : Form
{
    private readonly RedactionPreview _preview;
    private readonly TextBox _view;
    private readonly CheckBox _showOriginal;

    public PreviewForm(RedactionPreview preview)
    {
        _preview = preview;
        Text = "导出前请检查脱敏预览";
        Width = 920;
        Height = 680;
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9.5f);

        var hits = preview.Report.Hits.Count == 0
            ? "未匹配到用户名、路径或令牌等敏感模式。仍请快速浏览一遍。"
            : "已替换：" + string.Join("，", preview.Report.Hits.Select(h => $"{h.Key} × {h.Value}"));

        var header = new Label
        {
            Dock = DockStyle.Top,
            Height = 64,
            Padding = new Padding(12, 10, 12, 0),
            Text = "下面是即将写入磁盘的脱敏内容。确认前不会导出，也不会上传。\n" + hits
        };

        var tabs = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 40,
            Padding = new Padding(12, 4, 12, 4)
        };
        var markdownTab = new Button { Text = "Markdown", AutoSize = true };
        var jsonTab = new Button { Text = "JSON", AutoSize = true };
        _showOriginal = new CheckBox { Text = "显示未脱敏原文（仅本机查看）", AutoSize = true };
        markdownTab.Click += (_, _) => ShowMarkdown();
        jsonTab.Click += (_, _) => ShowJson();
        _showOriginal.CheckedChanged += (_, _) => ShowMarkdown();
        tabs.Controls.Add(markdownTab);
        tabs.Controls.Add(jsonTab);
        tabs.Controls.Add(_showOriginal);

        _view = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ScrollBars = ScrollBars.Both,
            ReadOnly = true,
            Font = new Font("Consolas", 9.5f),
            WordWrap = false
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(12, 8, 12, 8)
        };
        var export = new Button { Text = "确认导出", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "取消", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(export);
        buttons.Controls.Add(cancel);

        Controls.Add(_view);
        Controls.Add(buttons);
        Controls.Add(tabs);
        Controls.Add(header);

        AcceptButton = export;
        CancelButton = cancel;
        ShowMarkdown();
    }

    private void ShowMarkdown()
    {
        _view.Text = _showOriginal.Checked ? _preview.OriginalMarkdown : _preview.Markdown;
    }

    private void ShowJson()
    {
        _view.Text = _showOriginal.Checked
            ? JsonUtil.Serialize(_preview.Original)
            : _preview.Json;
    }
}
