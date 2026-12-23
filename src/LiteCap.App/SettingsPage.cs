using System.Drawing;
using System.Windows.Forms;
using LiteCap.Core;

namespace LiteCap.App;

internal sealed class SettingsPage : UserControl, IRefreshablePage
{
    private readonly MainForm _host;
    private readonly TextBox _outputDir, _shotPrefix, _recPrefix, _timestampFormat;
    private readonly ComboBox _shotFormat, _recordFormat, _fps, _quality, _countdown;
    private readonly Label _namePreview, _errorLabel;
    private readonly Panel _matteSwatch;
    private readonly HotkeyBox _shotHotkey, _recordHotkey;
    private readonly CheckBox _cursor, _closeToTray;
    private readonly LiteButton _saveBtn, _revertBtn;
    private string _matteColor = "#101828";
    private bool _loading;

    private sealed class QualityOption
    {
        public int Crf { get; }
        private readonly string _label;
        public QualityOption(int crf, string label) { Crf = crf; _label = label; }
        public override string ToString() => _label;
    }

    public SettingsPage(MainForm host)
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
        root.Controls.Add(Ui.PageHeader("设置", "调整保存格式、录制质量、全局热键与窗口行为；修改后点击「保存设置」生效。", 64), 0, 0);

        // ---------- Card 1: Save and naming ----------
        _outputDir = Ui.TextBox("截图与录屏输出根目录");
        _shotFormat = Ui.ComboBox();
        foreach (var f in ImageFormats.All) _shotFormat.Items.Add(f.Label);
        _recordFormat = Ui.ComboBox();
        foreach (var f in RecordingFormats.All) _recordFormat.Items.Add(f.Label);
        _shotPrefix = Ui.TextBox("shot"); _recPrefix = Ui.TextBox("rec");
        _timestampFormat = Ui.TextBox("yyyyMMdd_HHmmss");
        _namePreview = new Label
        {
            Dock = DockStyle.Fill, AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Muted,
            Font = Theme.Mono(8.6f), TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false
        };
        var browse = Ui.Button("浏览…", false, "", 70, 32);
        var openOut = Ui.Button("打开", false, "", 64, 32);
        browse.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog { Description = "选择截图与录屏输出目录", ShowNewFolderButton = true };
            if (Directory.Exists(_outputDir.Text)) dlg.SelectedPath = _outputDir.Text;
            if (dlg.ShowDialog(this) == DialogResult.OK) _outputDir.Text = dlg.SelectedPath;
        };
        openOut.Click += (_, _) => _host.OpenOutputFolder();
        var outputButtons = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0) };
        browse.Margin = new Padding(0, 2, 4, 0); openOut.Margin = new Padding(0, 2, 0, 0);
        outputButtons.Controls.Add(browse); outputButtons.Controls.Add(openOut);

        var g1 = NewGrid(6, new[] { 30f, 40f, 40f, 40f, 40f, 30f });
        var c1 = NewCard(g1, 236);
        g1.Controls.Add(TitleLabel("保存与命名"), 0, 0); g1.SetColumnSpan(g1.GetControlFromPosition(0, 0)!, 4);
        g1.Controls.Add(F("输出文件夹"), 0, 1);
        _outputDir.Dock = DockStyle.Fill; _outputDir.Margin = new Padding(0, 4, 8, 6);
        g1.Controls.Add(_outputDir, 1, 1); g1.SetColumnSpan(_outputDir, 2);
        g1.Controls.Add(outputButtons, 3, 1);
        g1.Controls.Add(F("截图格式"), 0, 2); g1.Controls.Add(Combo(_shotFormat), 1, 2);
        g1.Controls.Add(F("录屏格式"), 2, 2); g1.Controls.Add(Combo(_recordFormat), 3, 2);
        g1.Controls.Add(F("截图前缀"), 0, 3); g1.Controls.Add(TextField(_shotPrefix), 1, 3);
        g1.Controls.Add(F("录屏前缀"), 2, 3); g1.Controls.Add(TextField(_recPrefix), 3, 3);
        g1.Controls.Add(F("时间戳格式"), 0, 4); g1.Controls.Add(TextField(_timestampFormat), 1, 4);
        g1.Controls.Add(F("文件名预览"), 2, 4); g1.Controls.Add(_namePreview, 3, 4);
        var namingNote = Ui.Hint("默认生成 shot_20261223_171530.png / rec_20261223_171530.mp4；同一秒重复保存时自动追加 _2、_3。");
        namingNote.Dock = DockStyle.Fill; namingNote.TextAlign = ContentAlignment.MiddleLeft;
        g1.Controls.Add(namingNote, 0, 5); g1.SetColumnSpan(namingNote, 4);
        root.Controls.Add(c1, 0, 1);

        // ---------- Card 2: Capture and recording ----------
        _fps = Ui.ComboBox();
        foreach (var f in new[] { 15, 24, 30, 60 }) _fps.Items.Add(f + " fps");
        _quality = Ui.ComboBox();
        _quality.Items.AddRange(new object[]
        {
            new QualityOption(16, "极致 · CRF 16（文件更大）"),
            new QualityOption(18, "高保真 · CRF 18（推荐默认）"),
            new QualityOption(22, "均衡 · CRF 22"),
            new QualityOption(26, "小体积 · CRF 26")
        });
        _countdown = Ui.ComboBox();
        _countdown.Items.AddRange(new object[] { "不等待", "3 秒", "5 秒" });
        _cursor = new CheckBox { Text = "包含鼠标指针（截图与录屏）", AutoSize = true, BackColor = Color.Transparent, ForeColor = Theme.Text, Font = Theme.F(9.1f), UseMnemonic = false, Cursor = Cursors.Hand };
        _matteSwatch = new Panel { Width = 30, Height = 26, BackColor = Color.FromArgb(16, 24, 40), BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 3, 8, 0) };
        var matteBtn = Ui.Button("选择底色…", false, "", 112, 32);
        matteBtn.Click += (_, _) =>
        {
            using var dlg = new ColorDialog { FullOpen = true, Color = ParseColorOr(_matteColor, Color.FromArgb(16, 24, 40)) };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                _matteColor = $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
                _matteSwatch.BackColor = dlg.Color;
            }
        };
        var matteFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0) };
        matteBtn.Margin = new Padding(0, 2, 0, 0);
        matteFlow.Controls.Add(_matteSwatch); matteFlow.Controls.Add(matteBtn);

        var g2 = NewGrid(5, new[] { 30f, 40f, 40f, 34f, 34f });
        var c2 = NewCard(g2, 196);
        var title2 = TitleLabel("录制与捕获"); g2.Controls.Add(title2, 0, 0); g2.SetColumnSpan(title2, 4);
        g2.Controls.Add(F("录制帧率"), 0, 1); g2.Controls.Add(Combo(_fps), 1, 1);
        g2.Controls.Add(F("清晰度（CRF）"), 2, 1); g2.Controls.Add(Combo(_quality), 3, 1);
        g2.Controls.Add(F("截图倒计时"), 0, 2); g2.Controls.Add(Combo(_countdown), 1, 2);
        g2.Controls.Add(F("形状外部底色"), 2, 2); g2.Controls.Add(matteFlow, 3, 2);
        var qualityNote = Ui.Hint("默认以预设区域的原生物理像素逐帧录制、不缩放，H.264 CRF 18 高保真编码；可另选 60 fps。形状遮罩录成 MP4/MKV/MOV 时外部填充此处底色；PNG / WebM / GIF 支持透明。");
        qualityNote.Dock = DockStyle.Fill; qualityNote.AutoSize = false;
        g2.Controls.Add(qualityNote, 0, 3); g2.SetColumnSpan(qualityNote, 4);
        _cursor.Dock = DockStyle.Fill;
        g2.Controls.Add(_cursor, 0, 4); g2.SetColumnSpan(_cursor, 4);
        root.Controls.Add(c2, 0, 2);

        // ---------- Card 3: Hotkeys and behaviour ----------
        _shotHotkey = new HotkeyBox(); _recordHotkey = new HotkeyBox();
        _closeToTray = new CheckBox { Text = "关闭主窗口时最小化到系统托盘（推荐：保持热键与托盘服务继续运行）", AutoSize = true, BackColor = Color.Transparent, ForeColor = Theme.Text, Font = Theme.F(9.1f), UseMnemonic = false, Cursor = Cursors.Hand };
        var g3 = NewGrid(4, new[] { 30f, 42f, 32f, 32f });
        var c3 = NewCard(g3, 160);
        var title3 = TitleLabel("全局热键与窗口行为"); g3.Controls.Add(title3, 0, 0); g3.SetColumnSpan(title3, 4);
        g3.Controls.Add(F("截图热键"), 0, 1); g3.Controls.Add(_shotHotkey, 1, 1);
        g3.Controls.Add(F("录屏 / 停止热键"), 2, 1); g3.Controls.Add(_recordHotkey, 3, 1);
        var hotkeyNote = Ui.Hint("点击热键框后直接按下组合键（如 Ctrl+Alt+S；Backspace / Delete 清空）；若被其他程序占用，保存时会提示并保留原热键。");
        hotkeyNote.Dock = DockStyle.Fill; hotkeyNote.AutoSize = false;
        g3.Controls.Add(hotkeyNote, 0, 2); g3.SetColumnSpan(hotkeyNote, 4);
        _closeToTray.Dock = DockStyle.Fill;
        g3.Controls.Add(_closeToTray, 0, 3); g3.SetColumnSpan(_closeToTray, 4);
        root.Controls.Add(c3, 0, 3);

        // ---------- Footer / save bar ----------
        var footer = new Panel { Dock = DockStyle.Fill, Height = 54, BackColor = Theme.Bg, Margin = new Padding(0, 4, 0, 0) };
        _errorLabel = new Label { AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Danger, Font = Theme.F(8.8f), Location = new Point(0, 15), Size = new Size(560, 28), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, UseMnemonic = false };
        _revertBtn = Ui.Button("放弃修改", false, "", 106, 38); _revertBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right; _revertBtn.Location = new Point(620, 6);
        _saveBtn = Ui.Button("保存设置", true, "\uE74E", 122, 38); _saveBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right; _saveBtn.Location = new Point(736, 6);
        footer.Resize += (_, _) =>
        {
            _saveBtn.Left = footer.ClientSize.Width - _saveBtn.Width;
            _revertBtn.Left = _saveBtn.Left - _revertBtn.Width - 8;
            _errorLabel.Width = Math.Max(100, _revertBtn.Left - 10);
        };
        _revertBtn.Click += (_, _) => RefreshFromSettings();
        _saveBtn.Click += (_, _) => SaveClick();
        footer.Controls.Add(_errorLabel); footer.Controls.Add(_revertBtn); footer.Controls.Add(_saveBtn);
        root.Controls.Add(footer, 0, 4);

        foreach (var c in new[] { _shotFormat, _recordFormat })
            c.SelectedIndexChanged += (_, _) => UpdateNamePreview();
        foreach (var t in new[] { _shotPrefix, _recPrefix, _timestampFormat })
            t.TextChanged += (_, _) => UpdateNamePreview();
    }

    private static TableLayoutPanel NewGrid(int rows, float[] heights)
    {
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = rows, BackColor = Color.Transparent };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 98));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 106));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        foreach (var h in heights) grid.RowStyles.Add(new RowStyle(SizeType.Absolute, h));
        return grid;
    }

    private static CardPanel NewCard(TableLayoutPanel grid, int height)
    {
        var card = new CardPanel { Dock = DockStyle.Fill, Height = height, Padding = new Padding(18, 10, 18, 10), Margin = new Padding(0, 0, 0, 10) };
        card.Controls.Add(grid);
        return card;
    }

    private static Label TitleLabel(string text) => new()
    {
        Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent,
        Font = Theme.F(11f, FontStyle.Bold), ForeColor = Theme.Text
    };

    private static Label F(string text) => new()
    {
        Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent,
        Font = Theme.F(9f), ForeColor = Color.FromArgb(51, 65, 85), Margin = new Padding(0), UseMnemonic = false
    };

    private static Control TextField(TextBox box) { box.Dock = DockStyle.Fill; box.Margin = new Padding(0, 4, 10, 6); return box; }
    private static Control Combo(ComboBox box) { box.Dock = DockStyle.Fill; box.Margin = new Padding(0, 4, 10, 6); return box; }

    private static Color ParseColorOr(string text, Color fallback)
    {
        try { return ColorTranslator.FromHtml(text); } catch { return fallback; }
    }

    private void UpdateNamePreview()
    {
        if (_loading || _namePreview == null) return;
        try
        {
            string ts = _timestampFormat.Text.Trim();
            try { _ = DateTime.Now.ToString(ts); } catch { ts = "yyyyMMdd_HHmmss"; }
            string shotBase = FileNaming.BuildBaseName(DateTime.Now, ts, _shotPrefix.Text);
            string recBase = FileNaming.BuildBaseName(DateTime.Now, ts, _recPrefix.Text);
            string sf = ImageFormats.All[Math.Clamp(_shotFormat.SelectedIndex, 0, ImageFormats.All.Length - 1)].Extension;
            string rf = RecordingFormats.All[Math.Clamp(_recordFormat.SelectedIndex, 0, RecordingFormats.All.Length - 1)].Extension;
            _namePreview.Text = $"{shotBase}.{sf}   /   {recBase}.{rf}";
        }
        catch { _namePreview.Text = "命名格式无效，将回退为默认时间戳"; }
    }

    public void RefreshFromSettings()
    {
        _loading = true;
        try
        {
            var s = _host.Settings;
            _outputDir.Text = s.OutputDirectory;
            _shotFormat.SelectedIndex = Math.Max(0, Array.FindIndex(ImageFormats.All, f => f.Key == s.ScreenshotFormat));
            _recordFormat.SelectedIndex = Math.Max(0, Array.FindIndex(RecordingFormats.All, f => f.Key == s.RecordingFormat));
            _shotPrefix.Text = s.ScreenshotPrefix;
            _recPrefix.Text = s.RecordingPrefix;
            _timestampFormat.Text = s.TimestampFormat;
            _matteColor = s.ShapeMatteColor;
            _matteSwatch.BackColor = ParseColorOr(_matteColor, Color.FromArgb(16, 24, 40));
            _cursor.Checked = s.IncludeCursor;
            _closeToTray.Checked = s.CloseToTray;
            _shotHotkey.SetGesture(s.ScreenshotHotkey);
            _recordHotkey.SetGesture(s.RecordingHotkey);

            _fps.Items.Clear();
            var fpsValues = new List<int> { 15, 24, 30, 60 };
            if (!fpsValues.Contains(s.RecordFps)) fpsValues.Add(s.RecordFps);
            fpsValues.Sort();
            int fpsIndex = 0;
            for (int i = 0; i < fpsValues.Count; i++)
            {
                _fps.Items.Add(fpsValues[i] + " fps");
                if (fpsValues[i] == s.RecordFps) fpsIndex = i;
            }
            _fps.SelectedIndex = fpsIndex;

            _quality.Items.Clear();
            _quality.Items.AddRange(new object[]
            {
                new QualityOption(16, "极致 · CRF 16（文件更大）"),
                new QualityOption(18, "高保真 · CRF 18（推荐默认）"),
                new QualityOption(22, "均衡 · CRF 22"),
                new QualityOption(26, "小体积 · CRF 26")
            });
            int qIndex = -1;
            for (int i = 0; i < _quality.Items.Count; i++) if (((QualityOption)_quality.Items[i]!).Crf == s.RecordCrf) { qIndex = i; break; }
            if (qIndex < 0) { _quality.Items.Add(new QualityOption(s.RecordCrf, $"自定义 · CRF {s.RecordCrf}")); qIndex = _quality.Items.Count - 1; }
            _quality.SelectedIndex = qIndex;

            _countdown.Items.Clear();
            var secValues = new List<int> { 0, 3, 5 };
            if (!secValues.Contains(s.ScreenshotCountdownSeconds)) secValues.Add(s.ScreenshotCountdownSeconds);
            secValues.Sort();
            int secIndex = 0;
            for (int i = 0; i < secValues.Count; i++)
            {
                _countdown.Items.Add(secValues[i] == 0 ? "不等待" : secValues[i] + " 秒");
                if (secValues[i] == s.ScreenshotCountdownSeconds) secIndex = i;
            }
            _countdown.SelectedIndex = secIndex;
            _errorLabel.Text = "";
        }
        finally { _loading = false; }
        UpdateNamePreview();
    }

    private void ShowError(string message) => _errorLabel.Text = message;

    private void SaveClick()
    {
        if (string.IsNullOrWhiteSpace(_outputDir.Text)) { ShowError("输出文件夹不能为空。"); return; }
        try { _ = Path.GetFullPath(_outputDir.Text.Trim()); }
        catch (Exception ex) { ShowError("输出文件夹路径无效：" + ex.Message); return; }
        if (_shotHotkey.Gesture == null) { ShowError("截图热键为空或无效，请在热键框中重新按下组合键。"); return; }
        if (_recordHotkey.Gesture == null) { ShowError("录屏热键为空或无效，请在热键框中重新按下组合键。"); return; }
        if (_shotHotkey.Gesture.Value.Equals(_recordHotkey.Gesture.Value)) { ShowError("截图热键与录屏热键不能相同，请修改其中一个。"); return; }
        var ts = _timestampFormat.Text.Trim();
        try { _ = DateTime.Now.ToString(ts); }
        catch { ShowError("时间戳格式无效，请使用 .NET 日期格式，例如 yyyyMMdd_HHmmss。"); return; }

        int fps = 30;
        if (_fps.SelectedItem != null) int.TryParse(_fps.SelectedItem.ToString()!.Split(' ')[0], out fps);
        int crf = (_quality.SelectedItem as QualityOption)?.Crf ?? 18;
        int countdown = 0;
        if (_countdown.SelectedItem is string cs)
        {
            if (cs.StartsWith("3")) countdown = 3;
            else if (cs.StartsWith("5")) countdown = 5;
            else if (int.TryParse(cs.Split(' ')[0], out var parsed)) countdown = parsed;
        }

        var candidate = SettingsStore.Clone(_host.Settings);
        candidate.OutputDirectory = _outputDir.Text.Trim();
        candidate.ScreenshotFormat = ImageFormats.All[Math.Clamp(_shotFormat.SelectedIndex, 0, ImageFormats.All.Length - 1)].Key;
        candidate.RecordingFormat = RecordingFormats.All[Math.Clamp(_recordFormat.SelectedIndex, 0, RecordingFormats.All.Length - 1)].Key;
        candidate.ScreenshotPrefix = _shotPrefix.Text.Trim();
        candidate.RecordingPrefix = _recPrefix.Text.Trim();
        candidate.TimestampFormat = ts;
        candidate.RecordFps = fps;
        candidate.RecordCrf = crf;
        candidate.ScreenshotCountdownSeconds = countdown;
        candidate.ShapeMatteColor = _matteColor;
        candidate.IncludeCursor = _cursor.Checked;
        candidate.CloseToTray = _closeToTray.Checked;
        candidate.ScreenshotHotkey = _shotHotkey.Gesture!.Value.Format();
        candidate.RecordingHotkey = _recordHotkey.Gesture!.Value.Format();

        if (!_host.TrySaveGeneralSettings(candidate, out var error))
        {
            ShowError(error);
            return;
        }
        _errorLabel.Text = "";
        _host.ShowToast("设置已保存", "输出位置、格式、热键与捕获选项已更新。", ToastKind.Success);
    }
}
