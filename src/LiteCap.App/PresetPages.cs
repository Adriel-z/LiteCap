using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using LiteCap.Core;

namespace LiteCap.App;

internal sealed class PresetListBox : ListBox
{
    public string ActiveId { get; set; } = "";
    public string ActiveLabel { get; set; } = "使用中";
    public Color AccentColor { get; set; } = Theme.Primary;
    public Color AccentSoft { get; set; } = Theme.PrimarySoft;
    public Func<object, string>? TitleSelector { get; set; }
    public Func<object, string>? SubtitleSelector { get; set; }
    public Func<object, string>? IdSelector { get; set; }

    public PresetListBox()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 58;
        BorderStyle = BorderStyle.None;
        BackColor = Color.White;
        ForeColor = Theme.Text;
        Font = Theme.F(9.8f);
        IntegralHeight = false;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var item = Items[e.Index]!;
        string id = IdSelector?.Invoke(item) ?? "";
        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        bool active = !string.IsNullOrEmpty(id) && string.Equals(id, ActiveId, StringComparison.OrdinalIgnoreCase);
        var row = new RectangleF(0, e.Bounds.Y + 1, Math.Max(10, e.Bounds.Width), e.Bounds.Height - 3);
        using (var path = Theme.RoundedRect(row, 10))
        {
            using var bg = new SolidBrush(selected ? AccentSoft : (e.Index % 2 == 0 ? Color.White : Color.FromArgb(249, 250, 252)));
            g.FillPath(bg, path);
            if (selected)
            {
                using var pen = new Pen(Color.FromArgb(85, AccentColor), 1.2f);
                g.DrawPath(pen, path);
            }
        }
        if (active)
        {
            using var bar = new SolidBrush(AccentColor);
            g.FillRectangle(bar, 4, e.Bounds.Y + 16, 3, e.Bounds.Height - 32);
        }
        string title = TitleSelector?.Invoke(item) ?? item.ToString() ?? "";
        string subtitle = SubtitleSelector?.Invoke(item) ?? "";
        using var titleFont = Theme.F(9.8f, FontStyle.Bold);
        using var subFont = Theme.F(8.4f);
        using var titleBrush = new SolidBrush(Theme.Text);
        using var subBrush = new SolidBrush(Theme.Muted);
        using var sf = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
        float rightPad = active ? 76 : 12;
        g.DrawString(title, titleFont, titleBrush, new RectangleF(16, e.Bounds.Y + 9, e.Bounds.Width - 28 - rightPad, 23), sf);
        g.DrawString(subtitle, subFont, subBrush, new RectangleF(16, e.Bounds.Y + 32, e.Bounds.Width - 28 - rightPad, 20), sf);
        if (active)
        {
            using var pillFont = Theme.F(8f, FontStyle.Bold);
            var size = g.MeasureString(ActiveLabel, pillFont);
            float pw = size.Width + 14, ph = 22;
            var pill = new RectangleF(e.Bounds.Right - pw - 10, e.Bounds.Y + (e.Bounds.Height - ph) / 2f, pw, ph);
            using var pp = Theme.RoundedRect(pill, 7);
            using var pb = new SolidBrush(AccentColor);
            g.FillPath(pb, pp);
            using var tb = new SolidBrush(Color.White);
            using var csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(ActiveLabel, pillFont, tb, pill, csf);
        }
    }
}

internal sealed class RegionPresetsPage : UserControl, IRefreshablePage
{
    private readonly MainForm _host;
    private readonly PresetListBox _list;
    private readonly RegionPreviewControl _preview;
    private readonly Label _infoTitle, _infoDetails;
    private readonly LiteButton _useBtn, _editBtn, _copyBtn, _deleteBtn, _newBtn, _pickBtn;
    private bool _loading;

    public RegionPresetsPage(MainForm host)
    {
        _host = host;
        Dock = DockStyle.Fill; BackColor = Theme.Bg; Font = Theme.F(9.5f); Padding = new Padding(26, 16, 26, 18);
        var header = Ui.PageHeader("区域预设", "预先定义截图 / 录屏区域与形状：矩形、圆角矩形、椭圆以及自由套索形状。", 70);
        _pickBtn = Ui.Button("屏幕框选新建", false, "\uE7A8", 130, 36);
        _newBtn = Ui.Button("新建预设", true, "\uE710", 112, 36);
        PlaceHeaderButtons(header, _newBtn, _pickBtn);
        _pickBtn.Click += async (_, _) => await _host.PickRegionAndCreatePresetAsync();
        _newBtn.Click += (_, _) => _host.EditRegion(null);

        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Theme.Bg };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var listCard = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 7, 0), Padding = new Padding(14, 14, 14, 12) };
        _list = new PresetListBox
        {
            Dock = DockStyle.Fill, TitleSelector = o => ((RegionPreset)o).Name,
            SubtitleSelector = o => ((RegionPreset)o).Summary, IdSelector = o => ((RegionPreset)o).Id
        };
        _list.SelectedIndexChanged += (_, _) => { if (!_loading) { UpdateSelectionUi(); } };
        _list.DoubleClick += (_, _) => EditSelected();
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, BackColor = Theme.Surface, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
        _useBtn = SmallButton("设为当前", true); _editBtn = SmallButton("编辑", false, "\uE70F"); _copyBtn = SmallButton("复制", false, "\uE8C8"); _deleteBtn = SmallButton("删除", false, "\uE74D");
        _useBtn.Click += (_, _) => UseSelected();
        _editBtn.Click += (_, _) => EditSelected();
        _copyBtn.Click += (_, _) => DuplicateSelected();
        _deleteBtn.Click += (_, _) => DeleteSelected();
        bar.Controls.Add(_useBtn); bar.Controls.Add(_editBtn); bar.Controls.Add(_copyBtn); bar.Controls.Add(_deleteBtn);
        listCard.Controls.Add(_list); listCard.Controls.Add(bar);
        body.Controls.Add(listCard, 0, 0);

        var previewCard = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(7, 4, 0, 0), Padding = new Padding(16, 13, 16, 14) };
        var pg = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Surface };
        pg.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        pg.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        pg.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));
        var title = Ui.Label("形状预览", 11f, FontStyle.Bold); title.Dock = DockStyle.Fill; pg.Controls.Add(title, 0, 0);
        _preview = new RegionPreviewControl { Dock = DockStyle.Fill }; pg.Controls.Add(_preview, 0, 1);
        var info = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(0, 8, 0, 0) };
        _infoTitle = Ui.Label("", 10.3f, FontStyle.Bold); _infoTitle.Location = new Point(0, 6);
        _infoDetails = Ui.Label("", 8.8f, FontStyle.Regular, Theme.Muted); _infoDetails.AutoSize = false; _infoDetails.Location = new Point(0, 32); _infoDetails.Size = new Size(350, 48); _infoDetails.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        info.Controls.Add(_infoDetails); info.Controls.Add(_infoTitle);
        pg.Controls.Add(info, 0, 2);
        previewCard.Controls.Add(pg);
        body.Controls.Add(previewCard, 1, 0);

        Controls.Add(body);
        Controls.Add(header);
    }

    internal static void PlaceHeaderButtons(Panel header, params Control[] rightToLeft)
    {
        foreach (var b in rightToLeft)
        {
            b.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            header.Controls.Add(b);
            b.BringToFront();
        }
        void Place()
        {
            int right = header.ClientSize.Width;
            foreach (var b in rightToLeft)
            {
                right -= b.Width;
                b.Location = new Point(Math.Max(0, right), 18);
                right -= 8;
            }
        }
        header.Resize += (_, _) => Place();
        header.HandleCreated += (_, _) => Place();
        Place();
    }

    internal static LiteButton SmallButton(string text, bool primary = false, string? icon = null)
    {
        var b = Ui.Button(text, primary, icon, 82, 32);
        b.Font = Theme.F(8.6f, FontStyle.Bold);
        b.Margin = new Padding(0, 0, 6, 0);
        return b;
    }

    public RegionPreset? Selected => _list.SelectedItem as RegionPreset ?? _host.Settings.FindRegion(_host.Settings.ActiveRegionId);

    public void RefreshFromSettings()
    {
        _loading = true;
        try
        {
            string? previousId = (Selected)?.Id;
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var r in _host.Settings.Regions) _list.Items.Add(r);
            _list.ActiveId = _host.Settings.ActiveRegionId;
            _list.EndUpdate();
            int index = -1;
            for (int i = 0; i < _list.Items.Count; i++)
                if (((RegionPreset)_list.Items[i]!).Id == previousId) { index = i; break; }
            if (index < 0)
                for (int i = 0; i < _list.Items.Count; i++)
                    if (((RegionPreset)_list.Items[i]!).Id == _host.Settings.ActiveRegionId) { index = i; break; }
            if (index < 0 && _list.Items.Count > 0) index = 0;
            _list.SelectedIndex = index;
        }
        finally { _loading = false; }
        UpdateSelectionUi();
    }

    private void UpdateSelectionUi()
    {
        var sel = _list.SelectedItem as RegionPreset;
        _preview.Preset = sel;
        if (sel == null)
        {
            _infoTitle.Text = "未选择区域";
            _infoDetails.Text = "在左侧选择一个预设，或点击「新建预设」。";
        }
        else
        {
            _infoTitle.Text = sel.Name;
            string extra = sel.Shape == RegionShape.RoundedRectangle ? $"  ·  圆角 {sel.CornerRadius:0} px"
                : sel.Shape == RegionShape.Freeform ? $"  ·  {sel.Points.Count} 个轮廓点" : "";
            _infoDetails.Text = $"{sel.ShapeLabel}{extra}\r\n坐标 ({sel.X}, {sel.Y})  ·  尺寸 {sel.Width} × {sel.Height} px";
        }
        bool any = sel != null;
        bool isActive = any && sel!.Id == _host.Settings.ActiveRegionId;
        _useBtn.Enabled = any && !isActive;
        _editBtn.Enabled = _copyBtn.Enabled = _deleteBtn.Enabled = any;
    }

    private void UseSelected()
    {
        if (Selected is { } r) _host.SetActiveRegion(r.Id);
    }

    private void EditSelected()
    {
        var r = _list.SelectedItem as RegionPreset;
        if (r != null) _host.EditRegion(r);
    }

    private void DuplicateSelected()
    {
        var r = _list.SelectedItem as RegionPreset;
        if (r == null) return;
        var copy = r.Clone();
        copy.Id = Guid.NewGuid().ToString("N")[..8];
        copy.Name = r.Name + " 副本";
        _host.Settings.Regions.Add(copy);
        _host.Settings.ActiveRegionId = copy.Id;
        _host.PersistCurrentSettings();
    }

    private void DeleteSelected()
    {
        var r = _list.SelectedItem as RegionPreset;
        if (r == null) return;
        if (_host.Settings.Regions.Count <= 1)
        {
            MessageBox.Show(this, "至少需要保留一个区域预设。", "LiteCap", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (MessageBox.Show(this, $"确定删除区域预设「{r.Name}」吗？", "删除区域预设", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        var s = _host.Settings;
        s.Regions.RemoveAll(x => x.Id == r.Id);
        if (s.ActiveRegionId == r.Id) s.ActiveRegionId = s.Regions[0].Id;
        _host.PersistCurrentSettings();
    }
}

internal sealed class WatermarkPresetsPage : UserControl, IRefreshablePage
{
    private readonly MainForm _host;
    private readonly PresetListBox _list;
    private readonly WatermarkPreviewControl _preview;
    private readonly CheckBox _enableCheck;
    private readonly Label _summary, _note;
    private readonly LiteButton _newBtn, _editBtn, _copyBtn, _deleteBtn;
    private bool _loading;

    public WatermarkPresetsPage(MainForm host)
    {
        _host = host;
        Dock = DockStyle.Fill; BackColor = Theme.Bg; Font = Theme.F(9.5f); Padding = new Padding(26, 16, 26, 18);
        var header = Ui.PageHeader("水印预设", "提前配置文字、图案、时间与隐匿水印；支持斜向平铺，一键应用到截图和录屏。", 70);
        _newBtn = Ui.Button("新建水印", true, "\uE710", 112, 36);
        RegionPresetsPage.PlaceHeaderButtons(header, _newBtn);
        _newBtn.Click += (_, _) => _host.EditWatermark(null);

        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Theme.Bg };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var listCard = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 7, 0), Padding = new Padding(14, 12, 14, 12) };
        var top = new Panel { Dock = DockStyle.Top, Height = 35, BackColor = Theme.Surface };
        var listTitle = Ui.Label("水印列表", 11f, FontStyle.Bold); listTitle.Location = new Point(2, 4);
        _enableCheck = new CheckBox
        {
            Text = "启用所选水印", AutoSize = true, BackColor = Color.Transparent, ForeColor = Theme.Primary,
            Font = Theme.F(8.9f, FontStyle.Bold), Anchor = AnchorStyles.Top | AnchorStyles.Left, UseMnemonic = false, Cursor = Cursors.Hand
        };
        _enableCheck.Location = new Point(180, 4);
        top.Resize += (_, _) => _enableCheck.Location = new Point(Math.Max(100, top.ClientSize.Width - _enableCheck.Width - 2), 4);
        _enableCheck.CheckedChanged += (_, _) => OnEnableChanged();
        top.Controls.Add(_enableCheck); top.Controls.Add(listTitle);

        _list = new PresetListBox
        {
            Dock = DockStyle.Fill, AccentColor = Color.FromArgb(13, 148, 136), AccentSoft = Color.FromArgb(240, 253, 250),
            TitleSelector = o => ((WatermarkPreset)o).Name,
            SubtitleSelector = o => ((WatermarkPreset)o).Summary,
            IdSelector = o => ((WatermarkPreset)o).Id
        };
        _list.SelectedIndexChanged += (_, _) => { if (!_loading) UpdateSelectionUi(); };
        _list.DoubleClick += (_, _) => EditSelected();
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, BackColor = Theme.Surface, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
        _editBtn = RegionPresetsPage.SmallButton("编辑", false, "\uE70F");
        _copyBtn = RegionPresetsPage.SmallButton("复制", false, "\uE8C8");
        _deleteBtn = RegionPresetsPage.SmallButton("删除", false, "\uE74D");
        _editBtn.Click += (_, _) => EditSelected();
        _copyBtn.Click += (_, _) => DuplicateSelected();
        _deleteBtn.Click += (_, _) => DeleteSelected();
        bar.Controls.Add(_editBtn); bar.Controls.Add(_copyBtn); bar.Controls.Add(_deleteBtn);
        listCard.Controls.Add(_list); listCard.Controls.Add(bar); listCard.Controls.Add(top);
        body.Controls.Add(listCard, 0, 0);

        var previewCard = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(7, 4, 0, 0), Padding = new Padding(16, 13, 16, 14) };
        var title = Ui.Label("水印预览", 11f, FontStyle.Bold); title.Location = new Point(16, 14);
        _preview = new WatermarkPreviewControl { Location = new Point(16, 44), Size = new Size(320, 180) };
        _summary = new Label
        {
            AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Text, Font = Theme.F(9.2f),
            Location = new Point(16, 236), Size = new Size(320, 90), UseMnemonic = false
        };
        _note = new Label
        {
            AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Muted, Font = Theme.F(8.5f),
            Location = new Point(16, 332), Size = new Size(320, 140), UseMnemonic = false,
            Text = "填写方式：\r\n· 在左侧选择预设后，勾选「启用所选水印」即应用到截图与录屏；取消勾选或在上方「水印」下拉框选择「不使用水印」即可关闭。\r\n· 文字、时间、图案水印可叠加；文字可改为斜向平铺。\r\n· 隐匿水印不显示在画面上：无损截图写入像素 LSB，录屏写入容器元数据。"
        };
        void LayoutPreview()
        {
            int pw = Math.Max(120, previewCard.ClientSize.Width - 32);
            int ph = Math.Max(68, (int)Math.Round(pw * 9f / 16f));
            _preview.SetBounds(16, 44, pw, ph);
            int summaryTop = 44 + ph + 12;
            _summary.SetBounds(16, summaryTop, pw, 92);
            int noteTop = summaryTop + 96;
            _note.SetBounds(16, noteTop, pw, Math.Max(80, previewCard.ClientSize.Height - noteTop - 14));
        }
        previewCard.Resize += (_, _) => LayoutPreview();
        previewCard.Controls.Add(_note); previewCard.Controls.Add(_summary); previewCard.Controls.Add(_preview); previewCard.Controls.Add(title);
        LayoutPreview();
        body.Controls.Add(previewCard, 1, 0);

        Controls.Add(body);
        Controls.Add(header);
    }

    public WatermarkPreset? Selected => _list.SelectedItem as WatermarkPreset;

    public void RefreshFromSettings()
    {
        _loading = true;
        try
        {
            string? previousId = Selected?.Id;
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var w in _host.Settings.Watermarks) _list.Items.Add(w);
            _list.ActiveId = _host.Settings.ActiveWatermarkId;
            _list.EndUpdate();
            int index = -1;
            if (previousId != null)
                for (int i = 0; i < _list.Items.Count; i++)
                    if (((WatermarkPreset)_list.Items[i]!).Id == previousId) { index = i; break; }
            if (index < 0)
                for (int i = 0; i < _list.Items.Count; i++)
                    if (((WatermarkPreset)_list.Items[i]!).Id == _host.Settings.ActiveWatermarkId) { index = i; break; }
            if (index < 0 && _list.Items.Count > 0) index = 0;
            _list.SelectedIndex = index;
        }
        finally { _loading = false; }
        UpdateSelectionUi();
    }

    private void UpdateSelectionUi()
    {
        var sel = Selected;
        _loading = true;
        _enableCheck.Enabled = sel != null;
        _enableCheck.Checked = sel != null && sel.Id == _host.Settings.ActiveWatermarkId;
        _loading = false;
        _preview.SetPreset(sel, AppContext.BaseDirectory);
        _summary.Text = sel == null ? "未选择水印预设。" :
            $"当前选择：{sel.Name}\r\n类型：{sel.Summary}\r\n" +
            (sel.Hidden && string.IsNullOrWhiteSpace(sel.HiddenPayload) ? "注意：已启用隐匿水印，但内容为空，保存前请编辑填写。" : "") +
            (sel.HasImage ? "\r\n图案： " + (Path.IsPathRooted(sel.ImagePath) ? sel.ImagePath : "程序目录\\" + sel.ImagePath) : "");
        _editBtn.Enabled = _copyBtn.Enabled = _deleteBtn.Enabled = sel != null;
    }

    private void OnEnableChanged()
    {
        if (_loading) return;
        var sel = Selected;
        if (sel == null) return;
        if (_enableCheck.Checked) _host.SetActiveWatermark(sel.Id);
        else if (sel.Id == _host.Settings.ActiveWatermarkId) _host.SetActiveWatermark("");
        else RefreshFromSettings();
    }

    private void EditSelected()
    {
        var w = Selected;
        if (w != null) _host.EditWatermark(w);
    }

    private void DuplicateSelected()
    {
        var w = Selected;
        if (w == null) return;
        var copy = w.Clone();
        copy.Id = Guid.NewGuid().ToString("N")[..8];
        copy.Name = w.Name + " 副本";
        _host.Settings.Watermarks.Add(copy);
        _host.PersistCurrentSettings();
    }

    private void DeleteSelected()
    {
        var w = Selected;
        if (w == null) return;
        if (_host.Settings.Watermarks.Count <= 1)
        {
            MessageBox.Show(this, "至少需要保留一个水印预设。你可以取消启用或选择「不使用水印」。", "LiteCap", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (MessageBox.Show(this, $"确定删除水印预设「{w.Name}」吗？", "删除水印预设", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        var s = _host.Settings;
        s.Watermarks.RemoveAll(x => x.Id == w.Id);
        if (s.ActiveWatermarkId == w.Id) s.ActiveWatermarkId = "";
        _host.PersistCurrentSettings();
    }
}
