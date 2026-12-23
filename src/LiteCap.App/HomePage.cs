using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using LiteCap.Core;

namespace LiteCap.App;

internal interface IRefreshablePage
{
    void RefreshFromSettings();
}

internal sealed class HomePage : UserControl, IRefreshablePage
{
    private readonly MainForm _host;
    private readonly QuickActionTile _shotTile = new(), _recTile = new();
    private readonly CheckBox _autoSave, _autoCopy, _cursor;
    private readonly ComboBox _regionCombo, _watermarkCombo;
    private readonly Label _regionInfo, _watermarkInfo, _outputHint, _latestPath, _placeholder;
    private readonly PictureBox _preview;
    private readonly LiteButton _copyBtn, _saveBtn, _exportBtn;
    private readonly ContextMenuStrip _exportMenu = new();
    private readonly ComboEntry _noWatermark = new("", "不使用水印");
    private bool _syncing;

    private sealed class ComboEntry
    {
        public string Id { get; }
        private readonly string _text;
        public ComboEntry(string id, string text) { Id = id; _text = text; }
        public override string ToString() => _text;
    }

    public HomePage(MainForm host)
    {
        _host = host;
        Dock = DockStyle.Fill;
        BackColor = Theme.Bg;
        AutoScroll = true;
        Font = Theme.F(9.5f);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoScroll = true, ColumnCount = 1, RowCount = 5,
            Padding = new Padding(26, 16, 26, 20), BackColor = Theme.Bg
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 5; i++) root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles[4] = new RowStyle(SizeType.Absolute, 64f);
        Controls.Add(root);

        // Header
        root.Controls.Add(Ui.PageHeader("快捷操作", "一键捕获，原生画质；当前区域、形状与水印预设会自动应用。"), 0, 0);

        // Two large action tiles
        var tiles = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Height = 162, Margin = new Padding(0, 4, 0, 12), BackColor = Color.Transparent };
        tiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        tiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        tiles.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _shotTile.Dock = DockStyle.Fill;
        _shotTile.Margin = new Padding(0, 0, 7, 0);
        _shotTile.CameraIcon = true;
        _shotTile.Title = "一键截图";
        _shotTile.HintText = "点击捕获  →";
        _shotTile.AccentColor = Theme.Primary;
        _shotTile.SoftColor = Theme.PrimarySoft;
        _shotTile.SoftHoverColor = Theme.PrimarySoftHover;
        _shotTile.Subtitle = "捕获当前预设区域，自动套用形状、水印并复制。";
        _shotTile.AccessibleName = "一键截图";
        _shotTile.Click += async (_, _) => await _host.CaptureScreenshotFromUiAsync();

        _recTile.Dock = DockStyle.Fill;
        _recTile.Margin = new Padding(7, 0, 0, 0);
        _recTile.CameraIcon = false;
        _recTile.Title = "一键录屏";
        _recTile.HintText = "点击开始录制  →";
        _recTile.AccentColor = Color.FromArgb(225, 29, 72);
        _recTile.SoftColor = Color.FromArgb(255, 241, 242);
        _recTile.SoftHoverColor = Color.FromArgb(255, 228, 230);
        _recTile.Subtitle = "原生分辨率 · 高保真录制，支持 MP4 / GIF 等格式。";
        _recTile.AccessibleName = "一键录屏";
        _recTile.Click += async (_, _) => await _host.ToggleRecordingFromUiAsync();
        tiles.Controls.Add(_shotTile, 0, 0);
        tiles.Controls.Add(_recTile, 1, 0);
        root.Controls.Add(tiles, 0, 1);

        // Quick options strip
        var optionsCard = new CardPanel { Dock = DockStyle.Fill, Height = 50, Padding = new Padding(16, 8, 12, 8), Margin = new Padding(0, 0, 0, 12) };
        var optionsFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent };
        var optTitle = new Label { Text = "快速选项", AutoSize = true, ForeColor = Theme.Muted, Font = Theme.F(8.9f, FontStyle.Bold), BackColor = Color.Transparent, Margin = new Padding(0, 6, 18, 0) };
        _autoSave = MakeCheck("自动保存截图");
        _autoCopy = MakeCheck("复制到剪贴板");
        _cursor = MakeCheck("包含鼠标指针");
        _autoSave.Margin = new Padding(0, 2, 22, 0);
        _autoCopy.Margin = new Padding(0, 2, 22, 0);
        _cursor.Margin = new Padding(0, 2, 0, 0);
        _autoSave.CheckedChanged += (_, _) => OnQuickOptionChanged();
        _autoCopy.CheckedChanged += (_, _) => OnQuickOptionChanged();
        _cursor.CheckedChanged += (_, _) => OnQuickOptionChanged();
        optionsFlow.Controls.Add(optTitle);
        optionsFlow.Controls.Add(_autoSave);
        optionsFlow.Controls.Add(_autoCopy);
        optionsFlow.Controls.Add(_cursor);
        optionsCard.Controls.Add(optionsFlow);
        root.Controls.Add(optionsCard, 0, 2);

        // Presets + latest screenshot
        var middle = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Height = 292, Margin = new Padding(0, 0, 0, 12), BackColor = Color.Transparent };
        middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        middle.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var configCard = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 7, 0), Padding = new Padding(18, 12, 18, 12) };
        var configGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 5, BackColor = Theme.Surface };
        configGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 48));
        configGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        configGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 106));
        configGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        configGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        configGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        configGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        configGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        var cfgTitle = Ui.Label("当前捕获配置", 11f, FontStyle.Bold); cfgTitle.Dock = DockStyle.Fill;
        configGrid.Controls.Add(cfgTitle, 0, 0); configGrid.SetColumnSpan(cfgTitle, 3);

        configGrid.Controls.Add(MiddleLabel("区域"), 0, 1);
        _regionCombo = Ui.ComboBox(); _regionCombo.Dock = DockStyle.Fill; _regionCombo.Margin = new Padding(0, 4, 8, 4);
        _regionCombo.SelectedIndexChanged += (_, _) => OnRegionComboChanged();
        configGrid.Controls.Add(_regionCombo, 1, 1);
        var pickRegion = Ui.Button("框选新区域", false, "", 104, 33);
        pickRegion.Dock = DockStyle.Fill; pickRegion.Margin = new Padding(0, 3, 0, 3); pickRegion.Font = Theme.F(8.7f, FontStyle.Bold);
        pickRegion.Click += async (_, _) => await _host.PickRegionAndCreatePresetAsync();
        configGrid.Controls.Add(pickRegion, 2, 1);

        configGrid.Controls.Add(MiddleLabel("水印"), 0, 2);
        _watermarkCombo = Ui.ComboBox(); _watermarkCombo.Dock = DockStyle.Fill; _watermarkCombo.Margin = new Padding(0, 4, 8, 4);
        _watermarkCombo.SelectedIndexChanged += (_, _) => OnWatermarkComboChanged();
        configGrid.Controls.Add(_watermarkCombo, 1, 2);
        var editWatermark = Ui.Button("编辑水印", false, "", 104, 33);
        editWatermark.Dock = DockStyle.Fill; editWatermark.Margin = new Padding(0, 3, 0, 3); editWatermark.Font = Theme.F(8.7f, FontStyle.Bold);
        editWatermark.Click += (_, _) => { var current = _host.Settings.FindWatermark(_host.Settings.ActiveWatermarkId); _host.EditWatermark(current); };
        configGrid.Controls.Add(editWatermark, 2, 2);

        _regionInfo = Ui.Label("", 8.8f, FontStyle.Regular, Theme.Muted);
        _regionInfo.AutoSize = false; _regionInfo.Dock = DockStyle.Fill; _regionInfo.Margin = new Padding(0, 4, 0, 2);
        configGrid.Controls.Add(_regionInfo, 0, 3); configGrid.SetColumnSpan(_regionInfo, 3);
        _watermarkInfo = Ui.Label("", 8.8f, FontStyle.Regular, Theme.Muted);
        _watermarkInfo.AutoSize = false; _watermarkInfo.Dock = DockStyle.Fill; _watermarkInfo.Margin = new Padding(0, 0, 0, 0);
        _watermarkInfo.Visible = false;
        configGrid.Controls.Add(_watermarkInfo, 0, 4); configGrid.SetColumnSpan(_watermarkInfo, 3);
        _outputHint = Ui.Label("", 8.6f, FontStyle.Regular, Theme.Muted);
        _outputHint.AutoSize = false; _outputHint.Dock = DockStyle.Fill; _outputHint.Margin = new Padding(0);
        configGrid.Controls.Add(_outputHint, 0, 4); configGrid.SetColumnSpan(_outputHint, 3);
        configCard.Controls.Add(configGrid);
        middle.Controls.Add(configCard, 0, 0);

        var latestCard = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(7, 0, 0, 0), Padding = new Padding(16, 12, 16, 10) };
        var latestTitle = Ui.Label("最近截图", 11f, FontStyle.Bold);
        latestTitle.Location = new Point(16, 13);
        var latestBadge = new PillLabel { Text = "本次会话", FillColor = Theme.PrimarySoft, TextColor = Theme.Primary, Location = new Point(90, 10), Anchor = AnchorStyles.Left | AnchorStyles.Top };
        _preview = new PictureBox { Location = new Point(16, 43), Size = new Size(336, 140), BackColor = Color.FromArgb(15, 23, 42), SizeMode = PictureBoxSizeMode.Zoom, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        _placeholder = new Label
        {
            Text = "还没有截图\r\n按 " + host.Settings.ScreenshotHotkey + " 或点击「一键截图」开始",
            AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, BackColor = Color.FromArgb(15, 23, 42),
            ForeColor = Color.FromArgb(170, 203, 213, 225), Font = Theme.F(9.2f), Location = new Point(16, 43),
            Size = new Size(336, 140), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, UseMnemonic = false
        };
        _latestPath = new Label { AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Muted, Font = Theme.F(8.2f), Location = new Point(17, 188), Size = new Size(336, 19), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, UseMnemonic = false, AutoEllipsis = true, Text = "保存位置：图片\\LiteCap\\Screenshots" };
        var latestButtons = new FlowLayoutPanel { Location = new Point(11, 212), Size = new Size(346, 38), BackColor = Color.Transparent, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        _copyBtn = SmallButton("复制", "\uE8C8"); _copyBtn.Click += (_, _) => _host.CopyLatestScreenshot();
        _saveBtn = SmallButton("保存…", "\uE74E"); _saveBtn.Click += (_, _) => _host.SaveLatestWithDialog();
        _exportBtn = SmallButton("导出…", ""); _exportBtn.Click += (_, _) => ShowExportMenu();
        foreach (var f in ImageFormats.All)
        {
            var item = new ToolStripMenuItem(f.Label) { Tag = f.Key };
            item.Click += (_, _) => _host.ExportLatestScreenshot(f.Key);
            _exportMenu.Items.Add(item);
        }
        latestButtons.Controls.Add(_copyBtn); latestButtons.Controls.Add(_saveBtn); latestButtons.Controls.Add(_exportBtn);
        latestCard.Controls.Add(latestButtons); latestCard.Controls.Add(_latestPath); latestCard.Controls.Add(_placeholder);
        latestCard.Controls.Add(_preview); latestCard.Controls.Add(latestBadge); latestCard.Controls.Add(latestTitle);
        _preview.BringToFront(); _placeholder.BringToFront(); latestBadge.BringToFront(); latestTitle.BringToFront();
        middle.Controls.Add(latestCard, 1, 0);
        root.Controls.Add(middle, 0, 3);

        var tipCard = new CardPanel { Dock = DockStyle.None, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Height = 58, Padding = new Padding(16, 10, 16, 10), Margin = new Padding(0, 0, 0, 0), FillColor = Color.FromArgb(248, 250, 252) };
        var tip = new Label
        {
            Dock = DockStyle.Fill, AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Muted,
            Font = Theme.F(8.7f), UseMnemonic = false,
            Text = "工作方式：截图前会短暂隐藏 LiteCap 自身窗口，再按当前区域 / 形状 / 水印捕获；录屏期间主界面与提示条也会避开录制区域。按 F2、点击屏幕上的录制停止条，或使用托盘菜单可结束录制。"
        };
        tipCard.Controls.Add(tip);
        root.Controls.Add(tipCard, 0, 4);

    }

    private static LiteButton SmallButton(string text, string glyph)
    {
        var b = Ui.Button(text, false, glyph, 96, 32);
        b.Font = Theme.F(8.7f, FontStyle.Bold);
        b.Margin = new Padding(5, 0, 0, 0);
        return b;
    }

    private static Label MiddleLabel(string text) => new()
    {
        Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent,
        ForeColor = Theme.Muted, Font = Theme.F(9f)
    };

    private static CheckBox MakeCheck(string text) => new()
    {
        Text = text, AutoSize = true, BackColor = Color.Transparent, ForeColor = Theme.Text, Font = Theme.F(9.1f),
        UseMnemonic = false, Cursor = Cursors.Hand
    };

    private void ShowExportMenu()
    {
        _exportMenu.Show(_exportBtn, new Point(0, _exportBtn.Height + 2));
    }

    private void OnQuickOptionChanged()
    {
        if (_syncing) return;
        _host.Settings.AutoSaveScreenshot = _autoSave.Checked;
        _host.Settings.CopyAfterScreenshot = _autoCopy.Checked;
        _host.Settings.IncludeCursor = _cursor.Checked;
        _host.PersistCurrentSettings();
    }

    private void OnRegionComboChanged()
    {
        if (_syncing || _regionCombo.SelectedItem is not ComboEntry e || e.Id.Length == 0) return;
        _host.SetActiveRegion(e.Id);
    }

    private void OnWatermarkComboChanged()
    {
        if (_syncing || _watermarkCombo.SelectedItem is not ComboEntry e) return;
        _host.SetActiveWatermark(e.Id);
    }

    public void RefreshFromSettings()
    {
        _syncing = true;
        try
        {
            var s = _host.Settings;
            _regionCombo.Items.Clear();
            int regionIndex = 0, i = 0;
            foreach (var r in s.Regions)
            {
                var entry = new ComboEntry(r.Id, $"{r.Name}  ·  {r.ShapeLabel}");
                _regionCombo.Items.Add(entry);
                if (r.Id == s.ActiveRegionId) regionIndex = i;
                i++;
            }
            if (_regionCombo.Items.Count > 0) _regionCombo.SelectedIndex = regionIndex;

            _watermarkCombo.Items.Clear();
            _watermarkCombo.Items.Add(_noWatermark);
            int wmIndex = 0; i = 1;
            foreach (var w in s.Watermarks)
            {
                var entry = new ComboEntry(w.Id, w.Name);
                _watermarkCombo.Items.Add(entry);
                if (w.Id == s.ActiveWatermarkId) wmIndex = i;
                i++;
            }
            _watermarkCombo.SelectedIndex = wmIndex;

            _autoSave.Checked = s.AutoSaveScreenshot;
            _autoCopy.Checked = s.CopyAfterScreenshot;
            _cursor.Checked = s.IncludeCursor;

            var active = s.FindRegion(s.ActiveRegionId) ?? s.Regions.FirstOrDefault();
            if (active != null)
            {
                _regionInfo.Text = $"{active.Name}  ·  {active.ShapeLabel}  ·  {active.Width} × {active.Height} px\r\n坐标 ({active.X}, {active.Y})，原点位于虚拟桌面左上角。";
                _shotTile.Subtitle = $"捕获「{active.Name}」，套用形状、水印并复制到剪贴板。";
            }
            var wm = s.FindWatermark(s.ActiveWatermarkId);
            _watermarkCombo.Tag = wm?.Id;
            _watermarkInfo.Text = wm == null ? "当前不使用水印。" : $"当前水印：{wm.Name}  ·  {wm.Summary}";
            _outputHint.Text = $"截图输出：{s.ScreenshotFormat.ToUpperInvariant()}  ·  {(s.AutoSaveScreenshot ? "自动保存" : "手动保存")}  ·  {(s.CopyAfterScreenshot ? "自动复制" : "不自动复制")}  ·  输出目录 {Ui.Elide(s.OutputDirectory, 36)}";
            _shotTile.Hotkey = s.ScreenshotHotkey;
            _recTile.Hotkey = s.RecordingHotkey;
            _shotTile.Title = "一键截图";
            _placeholder.Text = "还没有截图\r\n按 " + s.ScreenshotHotkey + " 或点击「一键截图」开始";
            if (_host.LatestDraft == null)
            {
                ClearPreviewImage();
                _placeholder.Visible = true;
                _latestPath.Text = $"保存位置：{s.ScreenshotDirectory}";
            }
            _copyBtn.Enabled = _saveBtn.Enabled = _exportBtn.Enabled = _host.LatestDraft != null;
            UpdatePreviewFromDraft();
            SetRecordingState(_host.IsRecording, _host.RecordingElapsed);
        }
        finally { _syncing = false; }
    }

    private void ClearPreviewImage()
    {
        var old = _preview.Image;
        _preview.Image = null;
        old?.Dispose();
    }

    private void UpdatePreviewFromDraft()
    {
        if (_host.LatestDraft == null)
        {
            _placeholder.Visible = true;
            return;
        }
        var draft = _host.LatestDraft;
        try
        {
            var previous = _preview.Image;
            _preview.Image = new Bitmap(draft.Image);
            previous?.Dispose();
            _placeholder.Visible = false;
            _latestPath.Text = _host.LatestSavedPath ?? "尚未自动保存 · 可点击下方「保存…」";
        }
        catch { _placeholder.Visible = true; }
    }

    public void SetRecordingState(bool recording, TimeSpan elapsed)
    {
        var s = _host.Settings;
        _recTile.RecordingState = recording;
        _recTile.Title = recording ? "停止录屏" : "一键录屏";
        _recTile.Subtitle = recording
            ? $"正在录制 {FormatElapsed(elapsed)} · 主窗口已隐藏 · 按 {s.RecordingHotkey} 或点击录制条停止"
            : $"原生分辨率 {s.RecordFps} fps · 高保真 CRF {s.RecordCrf} · 输出 {s.RecordingFormat.ToUpperInvariant()}";
        _recTile.HintText = recording ? "点击或按热键停止并保存  ■" : "点击开始录制  →";
        _recTile.Hotkey = s.RecordingHotkey;
        _shotTile.Hotkey = s.ScreenshotHotkey;
        _shotTile.Title = "一键截图";
        _shotTile.HintText = "点击捕获  →";
        bool busy = _host.IsUiBusy;
        _shotTile.Enabled = !recording && !busy;
        _recTile.Enabled = !busy;
        _recTile.Invalidate();
        _shotTile.Invalidate();
    }

    private static string FormatElapsed(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"mm\:ss");
}
