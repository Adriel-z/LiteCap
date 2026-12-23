using System.Drawing;
using System.Windows.Forms;
using LiteCap.Core;

namespace LiteCap.App;

internal sealed class RegionEditorDialog : Form
{
    private readonly MainForm _host;
    private readonly string _id;
    private readonly TextBox _name;
    private readonly ComboBox _shape;
    private readonly NumericUpDown _x, _y, _w, _h, _radius;
    private readonly Label _hint, _error;
    private readonly LiteButton _save;
    private List<NormalizedPoint> _points = new();
    private bool _loading;

    public RegionPreset? Result { get; private set; }

    public RegionEditorDialog(MainForm host, RegionPreset? existing, bool forceNew = false)
    {
        _host = host;
        bool isNewDialog = existing == null || forceNew;
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = isNewDialog ? "新建区域预设" : "编辑区域预设";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(590, 574);
        BackColor = Theme.Bg;
        Font = Theme.F(9.5f);
        Icon = host.Icon;
        DoubleBuffered = true;

        RegionPreset working;
        if (existing != null)
        {
            working = existing.Clone();
        }
        else
        {
            var primary = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
            int w = Math.Min(960, Math.Max(64, primary.Width - 40));
            int h = Math.Min(540, Math.Max(64, primary.Height - 40));
            working = new RegionPreset
            {
                Id = Guid.NewGuid().ToString("N")[..8],
                Name = host.NextRegionName(),
                Shape = RegionShape.Rectangle,
                X = primary.X + (primary.Width - w) / 2,
                Y = primary.Y + (primary.Height - h) / 2,
                Width = w, Height = h, CornerRadius = 24f
            };
        }
        _id = working.Id;
        _points = working.Points.Select(p => new NormalizedPoint(p.X, p.Y)).ToList();

        var header = new Panel { Dock = DockStyle.Top, Height = 76, BackColor = Color.Transparent };
        var title = Ui.Label(isNewDialog ? "新建区域预设" : "编辑区域预设", 15.5f, FontStyle.Bold);
        title.Location = new Point(24, 18);
        var sub = Ui.Label("坐标单位为物理像素，原点位于虚拟桌面左上角；多显示器时 X / Y 可为负数。", 8.7f, FontStyle.Regular, Theme.Muted);
        sub.Location = new Point(26, 49);
        header.Controls.Add(sub);
        header.Controls.Add(title);

        var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(22, 18, 22, 16), Margin = new Padding(20, 0, 20, 0) };
        // The outer form margin is achieved with a wrapper panel so the CardPanel fills nicely.
        var cardWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 0, 20, 0), BackColor = Theme.Bg };
        card.Dock = DockStyle.Fill;
        cardWrap.Controls.Add(card);

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 4,
            RowCount = 8,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Color.Transparent
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 98));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        for (int i = 0; i < 8; i++) grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _name = Ui.TextBox("例如：聊天窗口、产品演示区");
        _shape = Ui.ComboBox();
        foreach (var s in Enum.GetValues<RegionShape>()) _shape.Items.Add(s.Label());
        _radius = Ui.Numeric(0, 5000, 24, 0, 2);
        _x = Ui.Numeric(-100000, 100000, working.X);
        _y = Ui.Numeric(-100000, 100000, working.Y);
        _w = Ui.Numeric(8, 100000, working.Width);
        _h = Ui.Numeric(8, 100000, working.Height);
        _radius.Width = 126;
        foreach (var n in new[] { _x, _y, _w, _h }) n.Width = 126;

        _hint = Ui.Hint("提示：点击「屏幕框选」可直接在桌面上拖拽选择。");
        _hint.AutoSize = false; _hint.Dock = DockStyle.Fill; _hint.Height = 42;

        _error = Ui.Label("", 8.8f, FontStyle.Regular, Theme.Danger);
        _error.AutoSize = false; _error.Dock = DockStyle.Fill; _error.Height = 26; _error.Visible = false;

        grid.Controls.Add(FieldLabel("预设名称"), 0, 0);
        _name.Dock = DockStyle.Fill;
        grid.Controls.Add(_name, 1, 0);
        grid.SetColumnSpan(_name, 3);

        grid.Controls.Add(FieldLabel("形状"), 0, 1);
        _shape.Dock = DockStyle.Fill;
        grid.Controls.Add(_shape, 1, 1);
        grid.Controls.Add(FieldLabel("圆角半径"), 2, 1);
        _radius.Dock = DockStyle.Fill;
        grid.Controls.Add(_radius, 3, 1);

        grid.Controls.Add(FieldLabel("X 坐标"), 0, 2);
        _x.Dock = DockStyle.Fill; grid.Controls.Add(_x, 1, 2);
        grid.Controls.Add(FieldLabel("Y 坐标"), 2, 2);
        _y.Dock = DockStyle.Fill; grid.Controls.Add(_y, 3, 2);

        grid.Controls.Add(FieldLabel("宽度 (px)"), 0, 3);
        _w.Dock = DockStyle.Fill; grid.Controls.Add(_w, 1, 3);
        grid.Controls.Add(FieldLabel("高度 (px)"), 2, 3);
        _h.Dock = DockStyle.Fill; grid.Controls.Add(_h, 3, 3);

        var pickBar = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = true, BackColor = Color.Transparent, Margin = new Padding(0, 6, 0, 4) };
        var pick = Ui.Button("屏幕框选", false, "\uE7A8", 118, 36);
        var primaryBtn = Ui.Button("填入主屏", false, "", 102, 36);
        var allBtn = Ui.Button("填入全部屏幕", false, "", 124, 36);
        pick.Click += async (_, _) => await PickFromScreenAsync();
        primaryBtn.Click += (_, _) => { var b = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080); _x.Value = b.X; _y.Value = b.Y; _w.Value = b.Width; _h.Value = b.Height; };
        allBtn.Click += (_, _) => { var b = ShapeGeometry.VirtualDesktopBounds(); _x.Value = b.X; _y.Value = b.Y; _w.Value = b.Width; _h.Value = b.Height; };
        pickBar.Controls.Add(pick); pickBar.Controls.Add(primaryBtn); pickBar.Controls.Add(allBtn);
        grid.Controls.Add(pickBar, 0, 4);
        grid.SetColumnSpan(pickBar, 4);
        grid.Controls.Add(_hint, 0, 5); grid.SetColumnSpan(_hint, 4);
        grid.Controls.Add(_error, 0, 6); grid.SetColumnSpan(_error, 4);
        card.Controls.Add(grid);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 66, BackColor = Theme.Bg };
        var cancel = Ui.Button("取消", false, "", 96, 38);
        cancel.Location = new Point(ClientSize.Width - 118, 15);
        cancel.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        _save = Ui.Button("保存预设", true, "\uE74E", 118, 38);
        _save.Location = new Point(ClientSize.Width - 244, 15);
        _save.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        _save.Click += (_, _) => SaveAndClose();
        footer.Controls.Add(_save);
        footer.Controls.Add(cancel);

        Controls.Add(cardWrap);
        Controls.Add(footer);
        Controls.Add(header);
        AcceptButton = _save;
        CancelButton = cancel;

        _loading = true;
        _name.Text = working.Name;
        _shape.SelectedIndex = (int)working.Shape;
        _radius.Value = Math.Clamp((decimal)working.CornerRadius, _radius.Minimum, _radius.Maximum);
        _loading = false;
        _shape.SelectedIndexChanged += (_, _) => RefreshShapeState();
        _radius.ValueChanged += (_, _) => RefreshShapeState();
        RefreshShapeState();
    }

    private static Label FieldLabel(string text) => new()
    {
        Text = text, AutoSize = true, ForeColor = Color.FromArgb(51, 65, 85), Font = Theme.F(9.1f),
        BackColor = Color.Transparent, Margin = new Padding(0, 8, 8, 0), Anchor = AnchorStyles.Left | AnchorStyles.Top
    };

    private RegionShape SelectedShape => (RegionShape)Math.Clamp(_shape.SelectedIndex, 0, 3);

    private void RefreshShapeState()
    {
        if (_loading) return;
        _radius.Enabled = SelectedShape == RegionShape.RoundedRectangle;
        _hint.Text = SelectedShape switch
        {
            RegionShape.Freeform => "自由形状：点击「屏幕框选」，按住鼠标拖动圈出任意轮廓；松开即记录形状。",
            RegionShape.RoundedRectangle => "圆角矩形：圆角半径以像素为单位；较大的半径会更圆润。",
            RegionShape.Ellipse => "椭圆 / 圆形：宽高相等时就是正圆。",
            _ => "矩形：填入坐标或点击「屏幕框选」直接拖拽选择。"
        };
        _error.Visible = false;
    }

    private void ShowError(string text)
    {
        _error.Text = text;
        _error.Visible = true;
    }

    private async Task PickFromScreenAsync()
    {
        var shape = SelectedShape;
        float radius = (float)_radius.Value;
        try
        {
            double oldHostOpacity = _host.Opacity;
            double oldOpacity = Opacity;
            _host.Opacity = 0;
            Opacity = 0;
            await Task.Delay(180);
            RegionSelectionResult? res = null;
            try { res = await _host.SelectRegionAsync(shape, radius); }
            finally
            {
                _host.Opacity = oldHostOpacity;
                Opacity = oldOpacity;
                Activate();
            }
            if (res == null) return;
            _loading = true;
            _x.Value = Math.Clamp(res.Bounds.X, (int)_x.Minimum, (int)_x.Maximum);
            _y.Value = Math.Clamp(res.Bounds.Y, (int)_y.Minimum, (int)_y.Maximum);
            _w.Value = Math.Clamp(res.Bounds.Width, (int)_w.Minimum, (int)_w.Maximum);
            _h.Value = Math.Clamp(res.Bounds.Height, (int)_h.Minimum, (int)_h.Maximum);
            if (res.Shape == RegionShape.Freeform) _points = res.Points.Select(p => new NormalizedPoint(p.X, p.Y)).ToList();
            _loading = false;
            if (_shape.SelectedIndex != (int)shape) _shape.SelectedIndex = (int)shape;
            _radius.Enabled = shape == RegionShape.RoundedRectangle;
            _error.Visible = false;
        }
        catch (Exception ex)
        {
            _host.Opacity = 1;
            Opacity = 1;
            ShowError("屏幕框选失败：" + ex.Message);
        }
    }

    private void SaveAndClose()
    {
        var name = _name.Text.Trim();
        if (name.Length == 0) { ShowError("请填写预设名称。"); _name.Focus(); return; }
        if (name.Length > 60) { ShowError("预设名称请控制在 60 个字符以内。"); _name.Focus(); return; }
        var shape = SelectedShape;
        if (shape == RegionShape.Freeform && _points.Count < 3)
        {
            ShowError("自由形状尚无轮廓点。请点击「屏幕框选」，按住鼠标拖动圈出任意形状。");
            return;
        }
        int w = (int)_w.Value, h = (int)_h.Value;
        int x = (int)_x.Value, y = (int)_y.Value;
        var bounds = new Rectangle(x, y, w, h);
        if (w < 8 || h < 8) { ShowError("区域宽度和高度至少需要 8 像素。"); return; }
        if (!ShapeGeometry.IsInside(bounds, ShapeGeometry.VirtualDesktopBounds()))
        {
            ShowError("区域超出了当前桌面范围，请调整坐标或点击「屏幕框选」重新选择。");
            return;
        }
        Result = new RegionPreset
        {
            Id = _id, Name = name, Shape = shape, X = x, Y = y, Width = w, Height = h,
            CornerRadius = shape == RegionShape.RoundedRectangle ? (float)_radius.Value : 0f,
            Points = shape == RegionShape.Freeform
                ? _points.Select(p => new NormalizedPoint(p.X, p.Y)).ToList()
                : new List<NormalizedPoint>()
        };
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        WindowFit.ClampToWorkingArea(this, new Size(460, 380));
    }
}
