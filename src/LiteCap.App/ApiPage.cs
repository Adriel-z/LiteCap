using System.Drawing;
using System.Windows.Forms;
using LiteCap.Core;

namespace LiteCap.App;

internal sealed class ApiPage : UserControl, IRefreshablePage
{
    private readonly MainForm _host;
    private readonly CheckBox _enableCheck;
    private readonly NumericUpDown _port;
    private readonly TextBox _keyBox, _cliBox, _curlBox;
    private readonly Label _statusLabel;
    private readonly LiteButton _applyBtn, _regenBtn, _copyKeyBtn;
    private bool _loading;

    public ApiPage(MainForm host)
    {
        _host = host;
        Dock = DockStyle.Fill; BackColor = Theme.Bg; Font = Theme.F(9.5f);
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoScroll = true, ColumnCount = 1, RowCount = 5,
            Padding = new Padding(26, 16, 26, 18), BackColor = Theme.Bg
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 5; i++) root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(root);
        root.Controls.Add(Ui.PageHeader("第三方接入", "本机 HTTP API、命令行 CLI 与 .NET 核心库，方便把截图 / 录屏接入自动化流程。", 64), 0, 0);

        // ---------------- API service card ----------------
        _enableCheck = new CheckBox
        {
            Text = "启用本机 HTTP API（仅绑定 127.0.0.1 回环地址，不向局域网开放）", AutoSize = true, BackColor = Color.Transparent,
            ForeColor = Theme.Text, Font = Theme.F(9.1f), UseMnemonic = false, Cursor = Cursors.Hand, Margin = new Padding(0, 3, 0, 3)
        };
        _port = Ui.Numeric(1024, 65535, 37621, 0, 1); _port.Width = 130; _port.Margin = new Padding(0, 4, 8, 4);
        _keyBox = Ui.TextBox("API Key"); _keyBox.ReadOnly = true; _keyBox.BackColor = Color.FromArgb(248, 250, 252); _keyBox.Font = Theme.Mono(9f); _keyBox.Dock = DockStyle.Fill; _keyBox.Margin = new Padding(0, 4, 8, 4);
        _copyKeyBtn = Ui.Button("复制", false, "", 60, 32); _copyKeyBtn.Margin = new Padding(0, 2, 6, 0);
        _regenBtn = Ui.Button("重新生成", false, "", 88, 32); _regenBtn.Margin = new Padding(0, 2, 0, 0);
        _copyKeyBtn.Click += (_, _) => CopyText(_keyBox.Text, "API Key 已复制");
        _regenBtn.Click += (_, _) => RegenerateKey();
        var keyButtons = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0) };
        keyButtons.Controls.Add(_copyKeyBtn); keyButtons.Controls.Add(_regenBtn);

        _applyBtn = Ui.Button("保存并应用", true, "", 112, 34); _applyBtn.Margin = new Padding(0, 2, 8, 0);
        _applyBtn.Click += (_, _) => ApplyApiSettings();
        var applyFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0) };
        applyFlow.Controls.Add(_applyBtn);
        _statusLabel = new Label
        {
            AutoSize = false, Dock = DockStyle.Fill, BackColor = Color.Transparent, ForeColor = Theme.Muted,
            Font = Theme.F(8.9f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false
        };

        var g = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 5, BackColor = Color.Transparent };
        g.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
        g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        g.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        foreach (var h in new[] { 30f, 32f, 38f, 42f, 44f }) g.RowStyles.Add(new RowStyle(SizeType.Absolute, h));
        var apiTitle = Title("本机 HTTP API"); g.Controls.Add(apiTitle, 0, 0); g.SetColumnSpan(apiTitle, 4);
        _enableCheck.Dock = DockStyle.Fill; g.Controls.Add(_enableCheck, 0, 1); g.SetColumnSpan(_enableCheck, 4);
        g.Controls.Add(Field("监听端口"), 0, 2);
        g.Controls.Add(_port, 1, 2);
        var portHint = Ui.Hint("只允许本机访问；如端口被占用可改为 1024–65535 的其它端口，或关闭 API。");
        portHint.Dock = DockStyle.Fill; portHint.AutoSize = false; portHint.TextAlign = ContentAlignment.MiddleLeft;
        g.Controls.Add(portHint, 2, 2); g.SetColumnSpan(portHint, 2);
        g.Controls.Add(Field("API Key"), 0, 3);
        g.Controls.Add(_keyBox, 1, 3); g.SetColumnSpan(_keyBox, 2);
        g.Controls.Add(keyButtons, 3, 3);
        g.Controls.Add(applyFlow, 0, 4); g.SetColumnSpan(applyFlow, 2);
        g.Controls.Add(_statusLabel, 2, 4); g.SetColumnSpan(_statusLabel, 2);
        var apiCard = new CardPanel { Dock = DockStyle.Fill, Height = 212, Padding = new Padding(18, 10, 18, 10), Margin = new Padding(0, 0, 0, 10) };
        apiCard.Controls.Add(g);
        root.Controls.Add(apiCard, 0, 1);

        // ---------------- CLI card ----------------
        _cliBox = CodeBox();
        _cliBox.Text = "LiteCap.Cli.exe screenshot --region primary --watermark none --output C:\\shots\\demo.png --json\r\n" +
                       "LiteCap.Cli.exe record --duration 10 --region primary --format mp4 --output C:\\shots\\demo.mp4 --json\r\n" +
                       "LiteCap.Cli.exe extract-watermark C:\\shots\\demo.png --json";
        var cliCard = new CardPanel { Dock = DockStyle.Fill, Height = 174, Padding = new Padding(18, 10, 18, 10), Margin = new Padding(0, 0, 0, 10) };
        var cliTitle = Title("命令行 CLI  ·  LiteCap.Cli.exe"); cliTitle.Dock = DockStyle.Top; cliTitle.Height = 30;
        var cliFooter = new Panel { Dock = DockStyle.Bottom, Height = 36, BackColor = Theme.Surface };
        var copyCli = Ui.Button("复制 CLI 示例", false, "\uE8C8", 124, 30); copyCli.Font = Theme.F(8.6f, FontStyle.Bold); copyCli.Location = new Point(0, 2);
        copyCli.Click += (_, _) => CopyText(_cliBox.Text, "CLI 示例已复制");
        var cliHint = Ui.Hint("返回 JSON，便于脚本、PowerShell、Python 或其它程序解析。");
        cliHint.AutoSize = false; cliHint.Location = new Point(136, 6); cliHint.Size = new Size(560, 24); cliHint.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
        cliFooter.Controls.Add(cliHint); cliFooter.Controls.Add(copyCli);
        cliCard.Controls.Add(_cliBox); cliCard.Controls.Add(cliFooter); cliCard.Controls.Add(cliTitle);
        root.Controls.Add(cliCard, 0, 2);

        // ---------------- HTTP sample card ----------------
        _curlBox = CodeBox();
        var httpCard = new CardPanel { Dock = DockStyle.Fill, Height = 202, Padding = new Padding(18, 10, 18, 10), Margin = new Padding(0, 0, 0, 10) };
        var httpTitle = Title("HTTP API 示例  ·  JSON 请求与响应"); httpTitle.Dock = DockStyle.Top; httpTitle.Height = 30;
        var httpFooter = new Panel { Dock = DockStyle.Bottom, Height = 36, BackColor = Theme.Surface };
        var copyCurl = Ui.Button("复制 curl 示例", false, "\uE8C8", 132, 30); copyCurl.Font = Theme.F(8.6f, FontStyle.Bold); copyCurl.Location = new Point(0, 2);
        copyCurl.Click += (_, _) => CopyText(_curlBox.Text, "curl 示例已复制");
        var httpHint = Ui.Hint("GET /api/v1/health  ·  GET /api/v1/presets  ·  POST /api/v1/screenshot  ·  POST /api/v1/recording/start | stop  ·  完整字段见用户手册。");
        httpHint.AutoSize = false; httpHint.Location = new Point(142, 6); httpHint.Size = new Size(620, 24); httpHint.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
        httpFooter.Controls.Add(httpHint); httpFooter.Controls.Add(copyCurl);
        httpCard.Controls.Add(_curlBox); httpCard.Controls.Add(httpFooter); httpCard.Controls.Add(httpTitle);
        root.Controls.Add(httpCard, 0, 3);

        // ---------------- Docs card ----------------
        var docsCard = new CardPanel { Dock = DockStyle.Fill, Height = 86, Padding = new Padding(16, 12, 16, 12), Margin = new Padding(0, 0, 0, 0), FillColor = Color.FromArgb(248, 250, 252) };
        var docsText = new Label
        {
            AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Text, Font = Theme.F(9f),
            Location = new Point(16, 14), Size = new Size(600, 52), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, UseMnemonic = false,
            Text = "二次开发与完整文档\r\n查看《用户手册兼开发指南》：包含所有 HTTP 端点与字段、CLI 参数与退出码、.NET Core 调用示例、PowerShell / Python 示例，以及水印与格式兼容性说明。"
        };
        var openDocs = Ui.Button("打开用户手册", true, "\uE8A5", 124, 34); openDocs.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        var openOut = Ui.Button("打开输出文件夹", false, "\uE838", 132, 34); openOut.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        openDocs.Click += (_, _) => _host.OpenDocsFile();
        openOut.Click += (_, _) => _host.OpenOutputFolder();
        docsCard.Resize += (_, _) =>
        {
            openOut.Location = new Point(docsCard.ClientSize.Width - 16 - openOut.Width, (docsCard.ClientSize.Height - openOut.Height) / 2);
            openDocs.Location = new Point(openOut.Left - 8 - openDocs.Width, openOut.Top);
            docsText.Width = Math.Max(180, openDocs.Left - 26);
        };
        docsCard.Controls.Add(docsText); docsCard.Controls.Add(openDocs); docsCard.Controls.Add(openOut);
        root.Controls.Add(docsCard, 0, 4);

        _port.ValueChanged += (_, _) => UpdateCodeSamples();
        _curlBox.TextChanged += (_, _) => { };
    }

    private static Label Title(string text) => new()
    {
        Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent,
        Font = Theme.F(11f, FontStyle.Bold), ForeColor = Theme.Text, UseMnemonic = false
    };

    private static Label Field(string text) => new()
    {
        Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent,
        Font = Theme.F(9f), ForeColor = Color.FromArgb(51, 65, 85), UseMnemonic = false
    };

    private static TextBox CodeBox() => new()
    {
        Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = false, ScrollBars = ScrollBars.Vertical,
        BackColor = Color.FromArgb(11, 18, 32), ForeColor = Color.FromArgb(215, 226, 240), BorderStyle = BorderStyle.None,
        Font = Theme.Mono(8.7f), TabStop = false
    };

    public void RefreshFromSettings()
    {
        _loading = true;
        try
        {
            var s = _host.Settings;
            _enableCheck.Checked = s.ApiEnabled;
            _port.Value = Math.Clamp(s.ApiPort, (int)_port.Minimum, (int)_port.Maximum);
            _keyBox.Text = s.ApiKey;
            _loading = false;
            UpdateStatus();
            UpdateCodeSamples();
        }
        finally { _loading = false; }
    }

    private void UpdateStatus(string? transientError = null)
    {
        if (transientError != null)
        {
            _statusLabel.Text = "● " + transientError;
            _statusLabel.ForeColor = Theme.Danger;
            return;
        }
        if (_host.ApiRunning)
        {
            _statusLabel.Text = $"● 运行中  http://127.0.0.1:{_host.ApiBoundPort}  ·  需要 X-API-Key";
            _statusLabel.ForeColor = Theme.Success;
        }
        else if (_host.Settings.ApiEnabled)
        {
            _statusLabel.Text = "● 启动失败：" + (_host.ApiLastError ?? "端口被占用");
            _statusLabel.ForeColor = Theme.Danger;
        }
        else
        {
            _statusLabel.Text = "○ 未启用（仍可使用 CLI 与 .NET 库）";
            _statusLabel.ForeColor = Theme.Muted;
        }
    }

    private void UpdateCodeSamples()
    {
        if (_loading) return;
        string key = _keyBox.Text.Trim();
        int port = (int)_port.Value;
        string url = $"http://127.0.0.1:{(_host.ApiRunning && _host.ApiBoundPort > 0 ? _host.ApiBoundPort : port)}";
        _curlBox.Text =
            "curl.exe -X POST " + url + "/api/v1/screenshot ^\r\n" +
            "  -H \"X-API-Key: " + key + "\" -H \"Content-Type: application/json\" ^\r\n" +
            "  -d \"{\\\"regionId\\\":\\\"primary\\\",\\\"watermarkId\\\":\\\"none\\\",\\\"format\\\":\\\"png\\\",\\\"save\\\":true}\"\r\n\r\n" +
            "# 录屏：POST " + url + "/api/v1/recording/start  →  POST " + url + "/api/v1/recording/stop\r\n" +
            "# 请求体示例：{\"regionId\":\"primary\",\"format\":\"mp4\",\"fps\":30,\"durationSeconds\":5}";
    }

    private void ApplyApiSettings()
    {
        if (_keyBox.Text.Trim().Length < 16) { UpdateStatus("API Key 至少需要 16 个字符。"); return; }
        if (_host.TryApplyApiSettings(_enableCheck.Checked, (int)_port.Value, _keyBox.Text.Trim(), out var error))
        {
            RefreshFromSettings();
            _host.ShowToast("API 设置已应用", _host.ApiRunning ? $"HTTP API 正在监听 127.0.0.1:{_host.ApiBoundPort}" : "本机 HTTP API 已关闭。", ToastKind.Success);
        }
        else
        {
            UpdateStatus(error);
        }
    }

    private void RegenerateKey()
    {
        var newKey = SettingsStore.GenerateApiKey();
        if (_host.TryApplyApiSettings(_enableCheck.Checked, (int)_port.Value, newKey, out var error))
        {
            RefreshFromSettings();
            _host.ShowToast("API Key 已重新生成", "旧密钥立即失效，请更新调用方配置。", ToastKind.Success);
        }
        else UpdateStatus(error);
    }

    private void CopyText(string text, string title)
    {
        try
        {
            Clipboard.SetText(text);
            _host.ShowToast(title, "内容已写入剪贴板。", ToastKind.Success);
        }
        catch (Exception ex) { _host.ShowToast("复制失败", ex.Message, ToastKind.Error); }
    }
}
