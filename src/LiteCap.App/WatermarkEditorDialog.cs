using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using LiteCap.Core;

namespace LiteCap.App;

internal sealed class WatermarkEditorDialog : Form
{
    private readonly MainForm _host;
    private readonly string _id;
    private readonly TableLayoutPanel _grid;
    private readonly Panel _leftScroll;
    private readonly WatermarkPreviewControl _preview;
    private readonly Label _previewSummary;
    private readonly Label _error;
    private readonly System.Windows.Forms.Timer _previewTimer;

    private readonly TextBox _name, _text, _textColor, _timeFormat, _imagePath, _hiddenPayload;
    private readonly NumericUpDown _textSize, _textOpacity, _tileAngle, _tileSpacing, _timeSize, _imageScale, _imageOpacity;
    private readonly ComboBox _textPosition, _timePosition, _imagePosition;
    private readonly CheckBox _tileText, _showTime, _tileImage, _hidden;
    private readonly Panel _colorSwatch;
    private int _row;
    private bool _loading;
    private bool _built;

    public WatermarkPreset? Result { get; private set; }

    public WatermarkEditorDialog(MainForm host, WatermarkPreset? existing)
    {
        _host = host;
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = existing == null ? "新建水印预设" : "编辑水印预设";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true; MinimizeBox = false; ShowInTaskbar = false;
        MinimumSize = new Size(560, 360);
        ClientSize = new Size(1000, 800);
        BackColor = Theme.Bg;
        Font = Theme.F(9.5f);
        Icon = host.Icon;

        var working = existing?.Clone() ?? new WatermarkPreset { Id = Guid.NewGuid().ToString("N")[..8], Name = host.NextWatermarkName(), Text = "内部资料 · 仅供审阅", FontSize = 26f, Opacity = 0.86f };
        _id = working.Id;

        var header = new Panel { Dock = DockStyle.Top, Height = 70, BackColor = Color.Transparent };
        var title = Ui.Label(existing == null ? "新建水印预设" : "编辑水印预设", 15.5f, FontStyle.Bold);
        title.Location = new Point(24, 16);
        var sub = Ui.Label("可同时叠加文字、图案、时间与隐匿水印；右侧为示例画面的实时预览。", 8.7f, FontStyle.Regular, Theme.Muted);
        sub.Location = new Point(26, 44);
        header.Controls.Add(sub); header.Controls.Add(title);

        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(20, 0, 20, 8), BackColor = Theme.Bg };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 362));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _leftScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, Margin = new Padding(0, 0, 14, 0) };
        var card = new CardPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(18, 14, 18, 16), Margin = new Padding(0) };
        _grid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, BackColor = Color.Transparent };
        _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
        _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.Controls.Add(_grid);
        _leftScroll.Controls.Add(card);
        body.Controls.Add(_leftScroll, 0, 0);

        var previewCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(16), Margin = new Padding(0), AutoScroll = true };
        var previewTitle = Ui.Label("实时预览", 11f, FontStyle.Bold);
        previewTitle.Location = new Point(16, 15);
        _preview = new WatermarkPreviewControl { Location = new Point(16, 42), Size = new Size(316, 178) };
        _previewSummary = new Label
        {
            AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Muted, Font = Theme.F(8.7f),
            Location = new Point(16, 232), Size = new Size(316, 76), UseMnemonic = false
        };
        var tipTitle = Ui.Label("叠加建议", 9.5f, FontStyle.Bold);
        tipTitle.Location = new Point(16, 324);
        var tip = new Label
        {
            AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Muted, Font = Theme.F(8.7f),
            Location = new Point(16, 352), Size = new Size(316, 255), UseMnemonic = false,
            Text = "· 文字与时间可单独设置位置，透明底更方便叠放在画面上。\r\n\r\n· 图案水印支持 PNG / JPG / BMP 等图片，可设置缩放与透明度。\r\n\r\n· 隐匿水印不改变画面：PNG / BMP / TIFF 截图以像素 LSB 写入；MP4 / MKV / MOV / WebM 写入容器元数据。"
        };
        previewCard.Controls.Add(tip); previewCard.Controls.Add(tipTitle); previewCard.Controls.Add(_previewSummary); previewCard.Controls.Add(_preview); previewCard.Controls.Add(previewTitle);
        body.Controls.Add(previewCard, 1, 0);

        // Construct fields
        _name = Ui.TextBox("给水印起个容易识别的名字");
        _text = Ui.TextBox("留空则不显示文字水印");
        _textSize = Ui.Numeric(6, 300, 28, 0, 1);
        _textSize.Width = 96;
        _textOpacity = Ui.Numeric(0, 100, 85, 0, 1);
        _textOpacity.Width = 90;
        _textOpacity.Minimum = 0; _textOpacity.Maximum = 100;
        _textColor = Ui.TextBox("#FFFFFF"); _textColor.Width = 92;
        _colorSwatch = new Panel { Width = 30, Height = 25, BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 5, 6, 0) };
        _textPosition = Ui.ComboBox();
        foreach (var p in WatermarkPositions.All) _textPosition.Items.Add(WatermarkPositions.Label(p));
        _tileText = Check("平铺文字（斜向重复铺满画面）");
        _tileAngle = Ui.Numeric(-90, 90, -25, 0, 1); _tileAngle.Width = 96;
        _tileSpacing = Ui.Numeric(30, 1200, 190, 0, 5); _tileSpacing.Width = 96;

        _showTime = Check("显示时间水印");
        _timeFormat = Ui.TextBox("yyyy-MM-dd HH:mm:ss");
        _timeSize = Ui.Numeric(6, 300, 22, 0, 1); _timeSize.Width = 96;
        _timePosition = Ui.ComboBox();
        foreach (var p in WatermarkPositions.All) _timePosition.Items.Add(WatermarkPositions.Label(p));

        _imagePath = Ui.TextBox("图片路径，例如 assets\\logo.png（留空不启用）");
        _imageScale = Ui.Numeric(2, 500, 35, 0, 1); _imageScale.Width = 96;
        _imageOpacity = Ui.Numeric(0, 100, 88, 0, 1); _imageOpacity.Width = 90;
        _imagePosition = Ui.ComboBox();
        foreach (var p in WatermarkPositions.All) _imagePosition.Items.Add(WatermarkPositions.Label(p));
        _tileImage = Check("平铺图案（按间距重复）");

        _hidden = Check("启用隐匿水印（写入文件，不改变可见画面）");
        _hiddenPayload = Ui.TextBox("例如：内部资料 · 禁止外传");
        _hiddenPayload.Multiline = true;
        _hiddenPayload.Height = 54;
        _hiddenPayload.ScrollBars = ScrollBars.Vertical;
        _hiddenPayload.AcceptsReturn = true;

        BuildFields(working);
        _previewTimer = new System.Windows.Forms.Timer { Interval = 140 };
        _previewTimer.Tick += (_, _) => { _previewTimer.Stop(); UpdatePreview(); };

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 66, BackColor = Theme.Bg, Padding = new Padding(24, 0, 20, 0) };
        _error = new Label
        {
            AutoSize = false, Dock = DockStyle.Fill, BackColor = Color.Transparent, ForeColor = Theme.Danger,
            Font = Theme.F(8.8f), TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false
        };
        var cancel = Ui.Button("取消", false, "", 94, 38);
        cancel.Margin = new Padding(8, 14, 0, 0);
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        var save = Ui.Button("保存水印", true, "\uE74E", 118, 38);
        save.Margin = new Padding(0, 14, 0, 0);
        save.Click += (_, _) => SaveAndClose();
        var footerButtons = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, Width = 232, Height = 60, BackColor = Theme.Bg,
            FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Padding = new Padding(0, 0, 0, 0)
        };
        footerButtons.Controls.Add(cancel);
        footerButtons.Controls.Add(save);
        footer.Controls.Add(_error);
        footer.Controls.Add(footerButtons);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(header);
        AcceptButton = save;
        CancelButton = cancel;

        _loading = true;
        _name.Text = working.Name;
        _text.Text = working.Text;
        _textSize.Value = Math.Clamp((decimal)working.FontSize, _textSize.Minimum, _textSize.Maximum);
        _textOpacity.Value = Math.Clamp((decimal)(working.Opacity * 100f), 0, 100);
        _textColor.Text = working.Color;
        _textPosition.SelectedIndex = Array.IndexOf(WatermarkPositions.All, working.TextPosition);
        _tileText.Checked = working.TileText;
        _tileAngle.Value = Math.Clamp((decimal)working.TileAngle, _tileAngle.Minimum, _tileAngle.Maximum);
        _tileSpacing.Value = Math.Clamp((decimal)working.TileSpacing, _tileSpacing.Minimum, _tileSpacing.Maximum);
        _showTime.Checked = working.ShowTime;
        _timeFormat.Text = working.TimeFormat;
        _timeSize.Value = Math.Clamp((decimal)working.TimeFontSize, _timeSize.Minimum, _timeSize.Maximum);
        _timePosition.SelectedIndex = Array.IndexOf(WatermarkPositions.All, working.TimePosition);
        _imagePath.Text = working.ImagePath;
        _imageScale.Value = Math.Clamp((decimal)(working.ImageScale * 100f), _imageScale.Minimum, _imageScale.Maximum);
        _imageOpacity.Value = Math.Clamp((decimal)(working.ImageOpacity * 100f), 0, 100);
        _imagePosition.SelectedIndex = Array.IndexOf(WatermarkPositions.All, working.ImagePosition);
        _tileImage.Checked = working.TileImage;
        _hidden.Checked = working.Hidden;
        _hiddenPayload.Text = working.HiddenPayload;
        _loading = false;
        _built = true;
        WireEvents();
        UpdateEnabledStates();
        UpdatePreview();
    }

    private static CheckBox Check(string text) => new()
    {
        Text = text, AutoSize = true, BackColor = Color.Transparent, ForeColor = Theme.Text,
        Font = Theme.F(9.2f), Margin = new Padding(0, 5, 0, 8), UseMnemonic = false
    };

    private void EnsureRow()
    {
        _grid.RowCount = _row + 1;
        _grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
    }

    private void AddFull(Control c, Padding margin)
    {
        EnsureRow();
        c.Margin = margin;
        c.Dock = DockStyle.Fill;
        _grid.Controls.Add(c, 0, _row);
        _grid.SetColumnSpan(c, 2);
        _row++;
    }

    private void AddRow(string label, Control field)
    {
        EnsureRow();
        var l = new Label
        {
            Text = label, AutoSize = true, BackColor = Color.Transparent, ForeColor = Color.FromArgb(51, 65, 85),
            Font = Theme.F(9.1f), Margin = new Padding(0, 7, 8, 8)
        };
        field.Dock = DockStyle.Fill;
        _grid.Controls.Add(l, 0, _row);
        _grid.Controls.Add(field, 1, _row);
        _row++;
    }

    private void Section(string title)
    {
        EnsureRow();
        var l = Ui.Label(title, 10.3f, FontStyle.Bold, Theme.Primary);
        l.Margin = new Padding(0, _row == 0 ? 0 : 12, 0, 5);
        _grid.Controls.Add(l, 0, _row);
        _grid.SetColumnSpan(l, 2);
        _row++;
    }

    private Control Inline(params Control[] controls)
    {
        var flow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight, WrapContents = true, AutoSize = true,
            BackColor = Color.Transparent, Margin = new Padding(0, 2, 0, 4)
        };
        foreach (var c in controls)
        {
            c.Margin = new Padding(0, 2, 8, 0);
            flow.Controls.Add(c);
        }
        return flow;
    }

    private Control ColorInline()
    {
        var pick = new LiteButton
        {
            Text = "调色板…", Width = 82, Height = 30, Font = Theme.F(8.7f, FontStyle.Regular),
            FillColor = Color.White, HoverColor = Color.FromArgb(248, 250, 252), PressedColor = Color.FromArgb(241, 245, 249),
            TextColor = Theme.Text, BorderColor = Theme.InputBorder, CornerRadius = 7, Margin = new Padding(0, 2, 0, 0)
        };
        pick.Click += (_, _) =>
        {
            using var dlg = new ColorDialog { FullOpen = true, Color = ParseColorOrDefault(_textColor.Text) };
            if (dlg.ShowDialog(this) == DialogResult.OK)
                _textColor.Text = $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
        };
        var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0, 2, 0, 4) };
        _textColor.Margin = new Padding(0, 3, 6, 0);
        _textColor.Height = 27;
        flow.Controls.Add(_colorSwatch); flow.Controls.Add(_textColor); flow.Controls.Add(pick);
        return flow;
    }

    private Control ImageInline()
    {
        var pick = new LiteButton
        {
            Text = "浏览…", Width = 74, Height = 30, Font = Theme.F(8.7f, FontStyle.Regular),
            FillColor = Color.White, HoverColor = Color.FromArgb(248, 250, 252), PressedColor = Color.FromArgb(241, 245, 249),
            TextColor = Theme.Text, BorderColor = Theme.InputBorder, CornerRadius = 7, Margin = new Padding(0, 2, 0, 0)
        };
        pick.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog
            {
                Title = "选择图案水印图片", Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.webp|所有文件|*.*",
                CheckFileExists = true
            };
            if (dlg.ShowDialog(this) == DialogResult.OK) _imagePath.Text = dlg.FileName;
        };
        var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0, 2, 0, 4) };
        _imagePath.Width = 330; _imagePath.Margin = new Padding(0, 3, 8, 0); _imagePath.Height = 27;
        flow.Controls.Add(_imagePath); flow.Controls.Add(pick);
        return flow;
    }

    private Control SquareInline(params Control[] controls)
    {
        var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, 4) };
        foreach (var c in controls)
        {
            c.Margin = new Padding(0, 3, 6, 0);
            flow.Controls.Add(c);
        }
        return flow;
    }

    private static Control InlineUnit(string label, Control input)
    {
        var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0) };
        input.Margin = new Padding(0, 2, 4, 0);
        flow.Controls.Add(input);
        flow.Controls.Add(new Label { Text = label, AutoSize = true, BackColor = Color.Transparent, ForeColor = Theme.Muted, Font = Theme.F(8.8f), Margin = new Padding(0, 8, 14, 0) });
        return flow;
    }

    private void BuildFields(WatermarkPreset working)
    {
        Section("基本");
        AddRow("预设名称", _name);

        Section("文字水印");
        AddRow("文字内容", _text);
        AddRow("字号", InlineUnit("px", _textSize));
        AddRow("不透明度", InlineUnit("%", _textOpacity));
        AddRow("文字颜色", ColorInline());
        AddRow("文字位置", _textPosition);
        AddRow("平铺", _tileText);
        AddRow("平铺角度 / 间距", SquareInline(InlineUnit("°", _tileAngle), InlineUnit("px", _tileSpacing)));

        Section("时间水印");
        AddRow("显示时间", _showTime);
        AddRow("时间格式", _timeFormat);
        AddRow("时间字号", InlineUnit("px", _timeSize));
        AddRow("时间位置", _timePosition);
        AddFull(new Label
        {
            Text = "常见格式：yyyy-MM-dd HH:mm:ss、yyyy/MM/dd HH:mm、HH:mm:ss", AutoSize = true, BackColor = Color.Transparent,
            ForeColor = Theme.Muted, Font = Theme.F(8.4f), Margin = new Padding(0, 0, 0, 4)
        }, new Padding(92, 0, 0, 4));

        Section("图案水印");
        AddRow("图片文件", ImageInline());
        AddRow("缩放 / 不透明度", SquareInline(InlineUnit("%", _imageScale), InlineUnit("%", _imageOpacity)));
        AddRow("图案位置", _imagePosition);
        AddRow("平铺", _tileImage);

        Section("隐匿水印");
        AddRow("启用", _hidden);
        AddRow("水印内容", _hiddenPayload);
        AddFull(new Label
        {
            Text = "隐匿水印不显示在画面上：PNG / BMP / TIFF 截图使用 RGB 最低位写入；MP4 / MKV / MOV / WebM 录屏写入容器 comment 元数据。有损压缩、缩放或重编码会破坏像素级隐匿水印；容器元数据在重新封装或转码后可能丢失。",
            AutoSize = true, MaximumSize = new Size(470, 0), BackColor = Color.Transparent, ForeColor = Theme.Muted,
            Font = Theme.F(8.3f), Margin = new Padding(0, 2, 0, 6)
        }, new Padding(0, 0, 0, 0));
    }

    private void WireEvents()
    {
        foreach (var t in new[] { _name, _text, _textColor, _timeFormat, _imagePath, _hiddenPayload })
            t.TextChanged += (_, _) => OnFieldChanged();
        foreach (var n in new[] { _textSize, _textOpacity, _tileAngle, _tileSpacing, _timeSize, _imageScale, _imageOpacity })
            n.ValueChanged += (_, _) => OnFieldChanged();
        foreach (var c in new[] { _textPosition, _timePosition, _imagePosition })
            c.SelectedIndexChanged += (_, _) => OnFieldChanged();
        foreach (var cb in new[] { _tileText, _showTime, _tileImage, _hidden })
            cb.CheckedChanged += (_, _) => OnFieldChanged();
        _name.TextChanged += (_, _) => { _error.Visible = false; };
    }

    private void OnFieldChanged()
    {
        if (_loading) return;
        if (_built)
        {
            UpdateEnabledStates();
            _previewTimer.Stop();
            _previewTimer.Start();
        }
    }

    private void UpdateEnabledStates()
    {
        _tileAngle.Enabled = _tileText.Checked;
        _tileSpacing.Enabled = _tileText.Checked;
        _textPosition.Enabled = _text.Text.Length > 0 && !_tileText.Checked;
        _textSize.Enabled = _text.Text.Length > 0;
        _textOpacity.Enabled = _text.Text.Length > 0 || _showTime.Checked;
        _timeFormat.Enabled = _showTime.Checked;
        _timeSize.Enabled = _showTime.Checked;
        _timePosition.Enabled = _showTime.Checked;
        _imageScale.Enabled = true;
        _imageOpacity.Enabled = true;
        _imagePosition.Enabled = !_tileImage.Checked;
        _tileImage.Enabled = true;
        _hiddenPayload.Enabled = _hidden.Checked;
        _colorSwatch.BackColor = ParseColorOrDefault(_textColor.Text);
    }

    private static Color ParseColorOrDefault(string text)
    {
        try { return ColorTranslator.FromHtml(text.Trim()); }
        catch { return Color.White; }
    }

    private WatermarkPreset BuildPresetFromFields()
    {
        string color = SettingsStore.TryNormalizeColor(_textColor.Text, out var hex) ? hex : "#FFFFFF";
        return new WatermarkPreset
        {
            Id = _id,
            Name = _name.Text.Trim(),
            Text = _text.Text.Trim(),
            FontFamily = "Microsoft YaHei UI",
            FontSize = (float)_textSize.Value,
            Color = color,
            Opacity = (float)_textOpacity.Value / 100f,
            TextPosition = WatermarkPositions.All[Math.Clamp(_textPosition.SelectedIndex, 0, WatermarkPositions.All.Length - 1)],
            TileText = _tileText.Checked,
            TileAngle = (float)_tileAngle.Value,
            TileSpacing = (float)_tileSpacing.Value,
            ShowTime = _showTime.Checked,
            TimeFormat = string.IsNullOrWhiteSpace(_timeFormat.Text) ? "yyyy-MM-dd HH:mm:ss" : _timeFormat.Text.Trim(),
            TimeFontSize = (float)_timeSize.Value,
            TimePosition = WatermarkPositions.All[Math.Clamp(_timePosition.SelectedIndex, 0, WatermarkPositions.All.Length - 1)],
            ImagePath = _imagePath.Text.Trim(),
            ImageScale = (float)_imageScale.Value / 100f,
            ImageOpacity = (float)_imageOpacity.Value / 100f,
            ImagePosition = WatermarkPositions.All[Math.Clamp(_imagePosition.SelectedIndex, 0, WatermarkPositions.All.Length - 1)],
            TileImage = _tileImage.Checked,
            Hidden = _hidden.Checked,
            HiddenPayload = _hiddenPayload.Text.Trim()
        };
    }

    private void UpdatePreview()
    {
        if (!_built) return;
        var p = BuildPresetFromFields();
        _preview.SetPreset(p, AppContext.BaseDirectory);
        var parts = new List<string>();
        parts.Add("摘要：" + p.Summary);
        if (p.HasImage)
        {
            var path = Path.IsPathRooted(p.ImagePath) ? p.ImagePath : Path.Combine(AppContext.BaseDirectory, p.ImagePath);
            if (!File.Exists(path)) parts.Add("注意：找不到图案图片，该层不会显示。");
        }
        if (p.Hidden && string.IsNullOrWhiteSpace(p.HiddenPayload)) parts.Add("注意：已启用隐匿水印，但内容为空。");
        if (p.Hidden && p.HiddenPayload.Length > 0) parts.Add("隐匿内容在保存/录制时写入，不显示在上方预览。");
        _previewSummary.Text = string.Join("\r\n", parts);
    }

    private void SaveAndClose()
    {
        var p = BuildPresetFromFields();
        if (p.Name.Length == 0) { ShowError("请填写水印预设名称。"); return; }
        if (p.Name.Length > 60) { ShowError("水印预设名称请控制在 60 个字符以内。"); return; }
        if (!SettingsStore.TryNormalizeColor(p.Color, out _)) { ShowError("文字颜色格式无效，请使用 #RRGGBB，例如 #FFFFFF。"); return; }
        try { _ = DateTime.Now.ToString(p.TimeFormat); }
        catch { ShowError("时间格式无效，请参考：yyyy-MM-dd HH:mm:ss。"); return; }
        if (p.HasImage)
        {
            var path = Path.IsPathRooted(p.ImagePath) ? p.ImagePath : Path.Combine(AppContext.BaseDirectory, p.ImagePath);
            if (!File.Exists(path)) { ShowError("找不到图案水印图片，请检查路径或点击「浏览…」重新选择。"); return; }
        }
        if (p.Hidden && string.IsNullOrWhiteSpace(p.HiddenPayload)) { ShowError("已启用隐匿水印，请填写要写入的隐匿内容。"); return; }
        if (!p.HasVisibleText && !p.ShowTime && !p.HasImage && !p.Hidden)
        {
            ShowError("请至少配置一种水印：文字、时间、图案或隐匿水印。");
            return;
        }
        if (p.Hidden && p.HiddenPayload.Length > 4000) { ShowError("隐匿水印内容请控制在 4000 个字符以内。"); return; }
        Result = p;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void ShowError(string message)
    {
        _error.Text = message;
        _error.Visible = true;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        WindowFit.ClampToWorkingArea(this, new Size(560, 360));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _previewTimer?.Dispose();
        base.Dispose(disposing);
    }
}
