using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;
using LiteCap.Core;

namespace LiteCap.App;

internal sealed class RegionPreviewControl : Control
{
    private readonly Bitmap _sample = SampleArt.Create(640, 360);
    private RegionPreset? _preset;

    public RegionPreviewControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Theme.Bg;
        DoubleBuffered = true;
    }

    public RegionPreset? Preset
    {
        get => _preset;
        set { _preset = value?.Clone(); Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var full = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        using (var bg = Theme.RoundedRect(full, 14))
        {
            using var fill = new LinearGradientBrush(full, Color.FromArgb(15, 23, 42), Color.FromArgb(30, 41, 59), 45f);
            g.FillPath(fill, bg);
            g.SetClip(bg, CombineMode.Replace);
        }
        if (_preset == null || _preset.Width < 1 || _preset.Height < 1)
        {
            using var b = new SolidBrush(Color.FromArgb(148, 163, 184));
            using var placeholderFont = Theme.F(9.5f);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("选择一个区域预设查看形状", placeholderFont, b, new RectangleF(0, 0, Width, Height), sf);
            g.ResetClip();
            return;
        }

        float padX = 28, top = 24, bottomLabel = 36;
        float maxW = Math.Max(20, Width - padX * 2);
        float maxH = Math.Max(20, Height - top - bottomLabel);
        float scale = Math.Min(maxW / _preset.Width, maxH / _preset.Height);
        float dw = _preset.Width * scale, dh = _preset.Height * scale;
        float dx = (Width - dw) / 2f, dy = top + (maxH - dh) / 2f;
        var dest = new RectangleF(dx, dy, dw, dh);

        // A faint grid gives scale context.
        using (var gridPen = new Pen(Color.FromArgb(22, 148, 163, 184), 1f))
        {
            for (float gx = 16; gx < Width; gx += 24) g.DrawLine(gridPen, gx, 8, gx, Height - 8);
            for (float gy = 16; gy < Height; gy += 24) g.DrawLine(gridPen, 8, gy, Width - 8, gy);
        }

        // Dim the full rectangular frame with the screenshot, then redraw the shape brightly.
        g.DrawImage(_sample, dest);
        using (var dim = new SolidBrush(Color.FromArgb(135, 6, 11, 24)))
            g.FillRectangle(dim, dest);
        using var path = ShapeGeometry.CreatePath(_preset, _preset.Width, _preset.Height);
        var state = g.Save();
        try
        {
            g.TranslateTransform(dx, dy);
            g.ScaleTransform(dw / _preset.Width, dh / _preset.Height);
            g.SetClip(path, CombineMode.Replace);
            g.DrawImage(_sample, new RectangleF(0, 0, _preset.Width, _preset.Height));
            g.ResetClip();
            using var pen = new Pen(Color.FromArgb(129, 140, 248), Math.Max(2f, 2.6f / scale));
            g.DrawPath(pen, path);
        }
        finally { g.Restore(state); }

        // Dashed bounding frame
        using (var dash = new Pen(Color.FromArgb(130, 148, 163, 184), 1f) { DashStyle = DashStyle.Dash })
            g.DrawRectangle(dash, dx, dy, dw, dh);

        string label = $"{_preset.ShapeLabel} · {_preset.Width} × {_preset.Height} px";
        using var lb = new SolidBrush(Color.FromArgb(226, 232, 240));
        using var labelFont = Theme.F(9f, FontStyle.Bold);
        using var lf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(label, labelFont, lb, new RectangleF(8, Height - bottomLabel, Width - 16, bottomLabel - 2), lf);
        g.ResetClip();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _sample.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class WatermarkPreviewControl : Control
{
    private readonly Bitmap _sample = SampleArt.Create(1280, 720);
    private CompiledWatermark? _overlay;
    private WatermarkPreset? _preset;
    private string _baseDir = AppContext.BaseDirectory;

    public WatermarkPreviewControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Theme.Bg;
        DoubleBuffered = true;
    }

    public WatermarkPreset? Preset => _preset;

    public void SetPreset(WatermarkPreset? preset, string assetBaseDirectory)
    {
        _overlay?.Dispose();
        _overlay = null;
        _preset = preset?.Clone();
        _baseDir = string.IsNullOrEmpty(assetBaseDirectory) ? AppContext.BaseDirectory : assetBaseDirectory;
        if (_preset != null)
        {
            try { _overlay = CompiledWatermark.Compile(_preset, 1280, 720, _baseDir, DateTime.Now); }
            catch { _overlay = null; }
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        using var clip = Theme.RoundedRect(rect, 14);
        var state = g.Save();
        try
        {
            g.SetClip(clip, CombineMode.Replace);
            g.DrawImage(_sample, rect);
            if (_overlay is { HasVisible: true })
            {
                g.TranslateTransform(rect.X, rect.Y);
                g.ScaleTransform(rect.Width / 1280f, rect.Height / 720f);
                _overlay.Draw(g, DateTime.Now);
            }
            else
            {
                using var b = new SolidBrush(Color.FromArgb(24, 9, 15, 32));
                g.FillRectangle(b, rect);
                using var white = new SolidBrush(Color.FromArgb(235, 248, 250, 252));
                using var titleFont = Theme.F(11f, FontStyle.Bold);
                using var smallFont = Theme.F(8.8f);
                using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString("未配置可见水印", titleFont, white, rect, sf);
                using var small = new SolidBrush(Color.FromArgb(190, 203, 213, 225));
                var r2 = rect;
                r2.Y += 30;
                g.DrawString("时间 / 图案 / 文字水印会显示在这里", smallFont, small, r2, sf);
            }
            g.ResetTransform();
        }
        finally
        {
            g.Restore(state);
        }
        using var border = new Pen(Color.FromArgb(55, 148, 163, 184), 1f);
        g.DrawPath(border, clip);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _overlay?.Dispose();
            _sample.Dispose();
        }
        base.Dispose(disposing);
    }
}
