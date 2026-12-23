using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using LiteCap.Core;

namespace LiteCap.App;

internal static class Theme
{
    public static readonly Color Bg = Color.FromArgb(244, 246, 251);
    public static readonly Color Surface = Color.White;
    public static readonly Color Sidebar = Color.FromArgb(15, 23, 42);
    public static readonly Color SidebarHover = Color.FromArgb(30, 41, 59);
    public static readonly Color SidebarActive = Color.FromArgb(31, 43, 68);
    public static readonly Color SidebarText = Color.FromArgb(203, 213, 225);
    public static readonly Color Primary = Color.FromArgb(79, 70, 229);
    public static readonly Color PrimaryHover = Color.FromArgb(67, 56, 202);
    public static readonly Color PrimarySoft = Color.FromArgb(238, 242, 255);
    public static readonly Color PrimarySoftHover = Color.FromArgb(224, 231, 255);
    public static readonly Color Danger = Color.FromArgb(225, 29, 72);
    public static readonly Color DangerHover = Color.FromArgb(190, 18, 60);
    public static readonly Color DangerSoft = Color.FromArgb(255, 241, 242);
    public static readonly Color DangerSoftHover = Color.FromArgb(255, 228, 230);
    public static readonly Color DangerBorder = Color.FromArgb(253, 164, 175);
    public static readonly Color Success = Color.FromArgb(5, 150, 105);
    public static readonly Color SuccessSoft = Color.FromArgb(236, 253, 245);
    public static readonly Color Warning = Color.FromArgb(180, 83, 9);
    public static readonly Color WarningSoft = Color.FromArgb(255, 247, 237);
    public static readonly Color Text = Color.FromArgb(15, 23, 42);
    public static readonly Color Muted = Color.FromArgb(100, 116, 139);
    public static readonly Color Faint = Color.FromArgb(148, 163, 184);
    public static readonly Color Border = Color.FromArgb(226, 232, 240);
    public static readonly Color InputBorder = Color.FromArgb(203, 213, 225);
    public static readonly Color Dark = Color.FromArgb(15, 23, 42);

    public static Font F(float size, FontStyle style = FontStyle.Regular) =>
        new("Microsoft YaHei UI", size, style, GraphicsUnit.Point);

    public static Font Mono(float size, FontStyle style = FontStyle.Regular) =>
        new("Consolas", size, style, GraphicsUnit.Point);

    public static Font Icon(float size, FontStyle style = FontStyle.Regular) =>
        new("Segoe MDL2 Assets", size, style, GraphicsUnit.Point);

    public static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        if (radius <= 0.5f) { p.AddRectangle(r); return p; }
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        if (d <= 0.1f) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Color Mix(Color a, Color b, float amount)
    {
        amount = Math.Clamp(amount, 0f, 1f);
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * amount),
            (int)(a.R + (b.R - a.R) * amount),
            (int)(a.G + (b.G - a.G) * amount),
            (int)(a.B + (b.B - a.B) * amount));
    }
}

internal static class Ui
{
    public static Label Label(string text, float size = 9.5f, FontStyle style = FontStyle.Regular,
        Color? color = null, bool autoSize = true)
    {
        return new Label
        {
            Text = text,
            AutoSize = autoSize,
            BackColor = Color.Transparent,
            ForeColor = color ?? Theme.Text,
            Font = Theme.F(size, style),
            Margin = new Padding(0),
            UseMnemonic = false
        };
    }

    public static LiteButton Button(string text, bool primary = false, string? icon = null, int width = 110, int height = 38)
    {
        var b = new LiteButton
        {
            Text = text,
            IconGlyph = icon ?? "",
            Width = width,
            Height = height,
            FillColor = primary ? Theme.Primary : Theme.Surface,
            HoverColor = primary ? Theme.PrimaryHover : Color.FromArgb(248, 250, 252),
            PressedColor = primary ? Color.FromArgb(55, 48, 163) : Color.FromArgb(241, 245, 249),
            TextColor = primary ? Color.White : Theme.Text,
            BorderColor = primary ? Color.Transparent : Theme.InputBorder,
            Font = Theme.F(9.2f, FontStyle.Bold)
        };
        return b;
    }

    public static LiteButton DangerButton(string text, string? icon = null, int width = 110, int height = 38)
    {
        return new LiteButton
        {
            Text = text,
            IconGlyph = icon ?? "",
            Width = width,
            Height = height,
            FillColor = Theme.Danger,
            HoverColor = Theme.DangerHover,
            PressedColor = Color.FromArgb(159, 18, 57),
            TextColor = Color.White,
            BorderColor = Color.Transparent,
            Font = Theme.F(9.2f, FontStyle.Bold)
        };
    }

    public static Label SectionLabel(string text) => Label(text, 10.5f, FontStyle.Bold);

    public static Label Hint(string text) => Label(text, 8.6f, FontStyle.Regular, Theme.Muted);

    public static Panel PageHeader(string title, string subtitle, int height = 66)
    {
        var panel = new Panel { Dock = DockStyle.Top, Height = height, BackColor = Color.Transparent };
        var t = Label(title, 18.5f, FontStyle.Bold);
        t.Location = new Point(0, 0);
        var s = Label(subtitle, 9.2f, FontStyle.Regular, Theme.Muted);
        s.Location = new Point(2, 39);
        panel.Controls.Add(s);
        panel.Controls.Add(t);
        return panel;
    }

    public static void StyleInput(Control c)
    {
        c.Font = Theme.F(9.5f);
        c.Margin = new Padding(0, 4, 0, 8);
    }

    public static TextBox TextBox(string placeholder = "")
    {
        return new TextBox
        {
            PlaceholderText = placeholder,
            BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.F(9.5f),
            BackColor = Color.White,
            ForeColor = Theme.Text,
            Margin = new Padding(0, 4, 0, 8)
        };
    }

    public static ComboBox ComboBox()
    {
        return new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            Font = Theme.F(9.5f),
            BackColor = Color.White,
            ForeColor = Theme.Text,
            Margin = new Padding(0, 4, 0, 8),
            IntegralHeight = false,
            DropDownHeight = 260
        };
    }

    public static NumericUpDown Numeric(decimal min, decimal max, decimal value, int decimalPlaces = 0, decimal increment = 1)
    {
        return new NumericUpDown
        {
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(value, min, max),
            DecimalPlaces = decimalPlaces,
            Increment = increment,
            Font = Theme.F(9.5f),
            BackColor = Color.White,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, 4, 0, 8),
            TextAlign = HorizontalAlignment.Left,
            Width = 130
        };
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return bytes + " B";
        if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
        if (bytes < 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024)).ToString("0.0") + " MB";
        return (bytes / (1024.0 * 1024 * 1024)).ToString("0.00") + " GB";
    }

    public static string Elide(string text, int max)
    {
        if (string.IsNullOrEmpty(text) || text.Length <= max) return text ?? "";
        return "…" + text[^Math.Max(1, max - 1)..];
    }
}

internal static class LogoPainter
{
    public static void Draw(Graphics g, RectangleF rect)
    {
        var state = g.Save();
        var sm = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            using var path = Theme.RoundedRect(rect, rect.Width * 0.23f);
            using var brush = new LinearGradientBrush(rect, Color.FromArgb(79, 70, 229), Color.FromArgb(6, 182, 212), 35f);
            g.FillPath(brush, path);
            float l = rect.Left + rect.Width * 0.27f;
            float r = rect.Right - rect.Width * 0.27f;
            float t = rect.Top + rect.Height * 0.27f;
            float b = rect.Bottom - rect.Height * 0.27f;
            float arm = rect.Width * 0.115f;
            using var pen = new Pen(Color.White, Math.Max(1.5f, rect.Width * 0.055f))
            {
                StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round
            };
            g.DrawLines(pen, new[] { new PointF(l, t + arm), new PointF(l, t), new PointF(l + arm, t) });
            g.DrawLines(pen, new[] { new PointF(r - arm, t), new PointF(r, t), new PointF(r, t + arm) });
            g.DrawLines(pen, new[] { new PointF(r, b - arm), new PointF(r, b), new PointF(r - arm, b) });
            g.DrawLines(pen, new[] { new PointF(l + arm, b), new PointF(l, b), new PointF(l, b - arm) });
            float dot = rect.Width * 0.10f;
            using var dotBrush = new SolidBrush(Color.FromArgb(235, 255, 255, 255));
            g.FillEllipse(dotBrush, rect.X + (rect.Width - dot) / 2f, rect.Y + (rect.Height - dot) / 2f, dot, dot);
        }
        finally
        {
            g.SmoothingMode = sm;
            g.Restore(state);
        }
    }
}

internal static class WindowFit
{
    /// <summary>Shrinks a just-loaded dialog/form when its DPI-scaled size exceeds the monitor work area.</summary>
    public static void ClampToWorkingArea(Form form, Size minimum)
    {
        var area = Screen.FromControl(form).WorkingArea;
        int w = Math.Min(form.Width, Math.Max(minimum.Width, area.Width - 24));
        int h = Math.Min(form.Height, Math.Max(minimum.Height, area.Height - 24));
        if (w >= form.Width && h >= form.Height) return;
        form.Size = new Size(w, h);
        form.Location = new Point(area.Left + Math.Max(0, (area.Width - w) / 2), area.Top + Math.Max(0, (area.Height - h) / 2));
    }
}

internal class CardPanel : Panel
{
    public Color FillColor { get; set; } = Theme.Surface;
    public Color BorderColor { get; set; } = Theme.Border;
    public int CornerRadius { get; set; } = 16;
    public int BorderThickness { get; set; } = 1;

    public CardPanel()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.Bg;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.RoundedRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), CornerRadius);
        using var brush = new SolidBrush(FillColor);
        g.FillPath(brush, path);
        if (BorderThickness > 0 && BorderColor.A > 0)
        {
            using var pen = new Pen(BorderColor, BorderThickness);
            g.DrawPath(pen, path);
        }
    }
}

internal class LiteButton : Button
{
    private bool _hover, _down;
    public Color FillColor { get; set; } = Theme.Primary;
    public Color HoverColor { get; set; } = Theme.PrimaryHover;
    public Color PressedColor { get; set; } = Color.FromArgb(55, 48, 163);
    public Color TextColor { get; set; } = Color.White;
    public Color BorderColor { get; set; } = Color.Transparent;
    public string IconGlyph { get; set; } = "";
    public int CornerRadius { get; set; } = 9;

    public LiteButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        FlatAppearance.MouseOverBackColor = Color.Transparent;
        FlatAppearance.MouseDownBackColor = Color.Transparent;
        BackColor = Color.Transparent;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        TabStop = true;
        Font = Theme.F(9.2f, FontStyle.Bold);
        Height = 38;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnTextChanged(EventArgs e) { AccessibleName = Text; Invalidate(); base.OnTextChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        Color fill = !Enabled ? Color.FromArgb(238, 242, 247) : _down ? PressedColor : _hover ? HoverColor : FillColor;
        Color fg = !Enabled ? Theme.Faint : TextColor;
        using var path = Theme.RoundedRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), CornerRadius);
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, path);
        if (BorderColor.A > 0)
        {
            using var pen = new Pen(Enabled ? BorderColor : Theme.Border, 1f);
            g.DrawPath(pen, path);
        }
        if (Focused && ShowFocusCues)
        {
            using var fp = Theme.RoundedRect(new RectangleF(2.5f, 2.5f, Width - 5f, Height - 5f), Math.Max(3, CornerRadius - 2));
            using var fpen = new Pen(Color.FromArgb(150, Theme.Primary), 1.5f) { DashStyle = DashStyle.Dot };
            g.DrawPath(fpen, fp);
        }
        float textW = g.MeasureString(Text, Font).Width;
        float iconW = string.IsNullOrEmpty(IconGlyph) ? 0f : 20f;
        float gap = iconW > 0 ? 5f : 0f;
        float total = iconW + gap + textW;
        float x = (Width - total) / 2f;
        if (iconW > 0)
        {
            using var iconFont = Theme.Icon(Math.Min(11f, Font.Size + 1f));
            using var iconBrush = new SolidBrush(fg);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(IconGlyph, iconFont, iconBrush, new RectangleF(x, 0, iconW, Height), sf);
            x += iconW + gap;
        }
        using var textBrush = new SolidBrush(fg);
        using var tsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString(Text, Font, textBrush, new RectangleF(x, 0, textW + 3, Height), tsf);
    }
}

internal class PillLabel : Control
{
    private string _pillText = "";
    public Color FillColor { get; set; } = Theme.PrimarySoft;
    public Color TextColor { get; set; } = Theme.Primary;
    public Color BorderColor { get; set; } = Color.Transparent;
    public int Radius { get; set; } = 8;

    public PillLabel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Font = Theme.F(8.4f, FontStyle.Bold);
        Height = 25;
        TabStop = false;
    }

    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text
    {
        get => _pillText;
        set { _pillText = value ?? ""; ResizeToText(); Invalidate(); }
    }

    public void SetPill(string text, Color fill, Color fg, Color? border = null)
    {
        _pillText = text;
        FillColor = fill; TextColor = fg; BorderColor = border ?? Color.Transparent;
        ResizeToText(); Invalidate();
    }

    private void ResizeToText()
    {
        var measured = TextRenderer.MeasureText(_pillText.Length == 0 ? " " : _pillText, Font);
        Width = Math.Max(24, measured.Width + 16);
        Height = 25;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        using var path = Theme.RoundedRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), Radius);
        using var brush = new SolidBrush(FillColor);
        g.FillPath(brush, path);
        if (BorderColor.A > 0)
        {
            using var pen = new Pen(BorderColor, 1f);
            g.DrawPath(pen, path);
        }
        using var tb = new SolidBrush(TextColor);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(_pillText, Font, tb, new RectangleF(0, 0, Width, Height), sf);
    }
}

internal class QuickActionTile : Control
{
    private bool _hover, _down;
    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public string Hotkey { get; set; } = "";
    public string HintText { get; set; } = "";
    public Color AccentColor { get; set; } = Theme.Primary;
    public Color SoftColor { get; set; } = Theme.PrimarySoft;
    public Color SoftHoverColor { get; set; } = Theme.PrimarySoftHover;
    public bool RecordingState { get; set; }
    public bool CameraIcon { get; set; }

    public void PerformClick()
    {
        if (Enabled) OnClick(EventArgs.Empty);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new TileAccessibleObject(this);

    private sealed class TileAccessibleObject : ControlAccessibleObject
    {
        private readonly QuickActionTile _owner;
        public TileAccessibleObject(QuickActionTile owner) : base(owner) { _owner = owner; }
        public override string DefaultAction => "点击";
        public override void DoDefaultAction() => _owner.PerformClick();
    }

    public QuickActionTile()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleRole = AccessibleRole.PushButton;
        Height = 156;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        Color fill = !Enabled ? Color.FromArgb(241, 245, 249) : _down ? Theme.Mix(SoftColor, AccentColor, 0.10f) : _hover ? SoftHoverColor : SoftColor;
        Color accent = Enabled ? AccentColor : Theme.Faint;
        using (var path = Theme.RoundedRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 18))
        using (var brush = new SolidBrush(fill))
            g.FillPath(brush, path);
        if (_hover && Enabled)
        {
            using var path = Theme.RoundedRect(new RectangleF(1f, 1f, Width - 2f, Height - 2f), 17);
            using var pen = new Pen(Color.FromArgb(150, accent), 1.5f);
            g.DrawPath(pen, path);
        }
        if (Focused && ShowFocusCues)
        {
            using var path = Theme.RoundedRect(new RectangleF(4f, 4f, Width - 8f, Height - 8f), 14);
            using var pen = new Pen(accent, 1.5f) { DashStyle = DashStyle.Dot };
            g.DrawPath(pen, path);
        }

        var iconRect = new RectangleF(26, (Height - 62) / 2f, 62, 62);
        using (var ib = new SolidBrush(accent))
            g.FillEllipse(ib, iconRect);
        DrawIcon(g, iconRect, accent, RecordingState);

        float x = 108;
        using var titleFont = Theme.F(15.5f, FontStyle.Bold);
        using var subFont = Theme.F(9f);
        using var hintFont = Theme.F(8.8f, FontStyle.Bold);
        using var titleBrush = new SolidBrush(Enabled ? Theme.Text : Theme.Muted);
        using var subBrush = new SolidBrush(Enabled ? Color.FromArgb(71, 85, 105) : Theme.Faint);
        using var hintBrush = new SolidBrush(accent);
        g.DrawString(Title, titleFont, titleBrush, x, 28);
        var subRect = new RectangleF(x, 64, Math.Max(80, Width - x - 20), 42);
        g.DrawString(Subtitle, subFont, subBrush, subRect);
        g.DrawString(HintText, hintFont, hintBrush, x, Height - 36);

        if (!string.IsNullOrEmpty(Hotkey))
        {
            using var hkFont = Theme.F(8.6f, FontStyle.Bold);
            var hs = g.MeasureString(Hotkey, hkFont);
            float pw = Math.Max(42, hs.Width + 20), ph = 26;
            var hr = new RectangleF(Width - pw - 22, 21, pw, ph);
            using var hp = Theme.RoundedRect(hr, 8);
            using var hb = new SolidBrush(Color.FromArgb(225, 255, 255, 255));
            g.FillPath(hb, hp);
            using var hpen = new Pen(Color.FromArgb(90, accent), 1f);
            g.DrawPath(hpen, hp);
            using var ht = new SolidBrush(accent);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(Hotkey, hkFont, ht, hr, sf);
        }
    }

    private void DrawIcon(Graphics g, RectangleF circle, Color accent, bool recording)
    {
        if (CameraIcon)
        {
            float cx = circle.X + circle.Width / 2f, cy = circle.Y + circle.Height / 2f;
            float half = 12f, arm = 6f;
            using var pen = new Pen(Color.White, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLines(pen, new[] { new PointF(cx - half, cy - half + arm), new PointF(cx - half, cy - half), new PointF(cx - half + arm, cy - half) });
            g.DrawLines(pen, new[] { new PointF(cx + half - arm, cy - half), new PointF(cx + half, cy - half), new PointF(cx + half, cy - half + arm) });
            g.DrawLines(pen, new[] { new PointF(cx + half, cy + half - arm), new PointF(cx + half, cy + half), new PointF(cx + half - arm, cy + half) });
            g.DrawLines(pen, new[] { new PointF(cx - half + arm, cy + half), new PointF(cx - half, cy + half), new PointF(cx - half, cy + half - arm) });
            using var dot = new SolidBrush(Color.White);
            g.FillEllipse(dot, cx - 4.5f, cy - 4.5f, 9, 9);
        }
        else if (recording)
        {
            float s = 15f;
            using var b = new SolidBrush(Color.White);
            using var p = Theme.RoundedRect(new RectangleF(circle.X + (circle.Width - s) / 2f, circle.Y + (circle.Height - s) / 2f, s, s), 3);
            g.FillPath(b, p);
        }
        else
        {
            float r = 12f;
            using var b = new SolidBrush(Color.White);
            g.FillEllipse(b, circle.X + (circle.Width - r) / 2f, circle.Y + (circle.Height - r) / 2f, r, r);
            using var outer = new Pen(Color.FromArgb(130, Color.White), 2f);
            g.DrawEllipse(outer, circle.X + 15, circle.Y + 15, circle.Width - 30, circle.Height - 30);
        }
    }
}

internal class NavButton : Button
{
    private bool _active;
    private bool _hover;
    public string IconGlyph { get; set; } = "";
    public bool Active { get => _active; set { _active = value; BackColor = value ? Theme.SidebarActive : Theme.Sidebar; ForeColor = value ? Color.White : Theme.SidebarText; Invalidate(); } }

    public NavButton(string text, string iconGlyph = "")
    {
        Text = text;
        IconGlyph = iconGlyph;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        FlatAppearance.MouseOverBackColor = Theme.SidebarHover;
        FlatAppearance.MouseDownBackColor = Theme.SidebarActive;
        TextAlign = ContentAlignment.MiddleLeft;
        Padding = new Padding(18, 0, 0, 0);
        Font = Theme.F(10.2f, FontStyle.Regular);
        ForeColor = Theme.SidebarText;
        BackColor = Theme.Sidebar;
        Height = 44;
        Width = 186;
        Cursor = Cursors.Hand;
        UseVisualStyleBackColor = false;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { Invalidate(); base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        Color fill = _active ? Theme.SidebarActive : _hover ? Theme.SidebarHover : Theme.Sidebar;
        using (var bg = new SolidBrush(fill)) g.FillRectangle(bg, ClientRectangle);
        if (_active)
        {
            using var b = new SolidBrush(Color.FromArgb(99, 102, 241));
            g.FillRectangle(b, 0, 10, 3, Height - 20);
        }
        if (Focused && ShowFocusCues)
        {
            using var pen = new Pen(Color.FromArgb(130, 165, 180, 252), 1f) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(pen, 2, 2, Width - 5, Height - 5);
        }
        if (!string.IsNullOrEmpty(IconGlyph))
        {
            using var iconFont = Theme.Icon(11f);
            using var ib = new SolidBrush(ForeColor);
            using var isf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(IconGlyph, iconFont, ib, new RectangleF(16, 0, 26, Height), isf);
        }
        using var textFont = Theme.F(10.2f, FontStyle.Regular);
        using var tb = new SolidBrush(ForeColor);
        using var tsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString(Text, textFont, tb, new RectangleF(48, 0, Math.Max(20, Width - 54), Height), tsf);
    }
}

internal class HotkeyBox : TextBox
{
    private HotkeyGesture? _gesture;
    public event EventHandler? GestureChanged;
    public HotkeyGesture? Gesture => _gesture;

    public HotkeyBox()
    {
        ReadOnly = true;
        BackColor = Color.White;
        ForeColor = Theme.Text;
        BorderStyle = BorderStyle.FixedSingle;
        TextAlign = HorizontalAlignment.Center;
        Font = Theme.F(10f, FontStyle.Bold);
        Cursor = Cursors.Hand;
        ShortcutsEnabled = false;
        TabStop = true;
        Height = 32;
        Margin = new Padding(0, 4, 0, 8);
    }

    public void SetGesture(string? text)
    {
        if (HotkeyGesture.TryParse(text, out var g))
        {
            _gesture = g;
            Text = g.Format();
        }
        else
        {
            _gesture = null;
            Text = text ?? "";
        }
    }

    private void Accept(HotkeyGesture g)
    {
        _gesture = g;
        Text = g.Format();
        SelectionStart = Text.Length;
        GestureChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Used when a currently registered global hotkey is pressed while this box has focus.</summary>
    public void AssignGesture(HotkeyGesture g)
    {
        if (g.IsValid) Accept(g);
    }

    private void ClearGesture()
    {
        _gesture = null;
        Text = "";
        GestureChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        var mods = keyData & Keys.Modifiers;
        bool anyMod = (mods & (Keys.Control | Keys.Alt | Keys.Shift)) != 0;
        if (key == Keys.Back && !anyMod) { ClearGesture(); return true; }
        if (key == Keys.Delete && !anyMod) { ClearGesture(); return true; }
        if (key == Keys.Tab || key == Keys.Escape && !anyMod) return base.ProcessCmdKey(ref msg, keyData);
        if (HotkeyGesture.IsModifierKey(key)) return true;
        bool win = (ModifierKeys & Keys.LWin) == Keys.LWin || (ModifierKeys & Keys.RWin) == Keys.RWin;
        var g = new HotkeyGesture(key, (mods & Keys.Control) != 0, (mods & Keys.Alt) != 0, (mods & Keys.Shift) != 0, win);
        if (g.IsValid)
        {
            Accept(g);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
