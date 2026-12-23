using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace LiteCap.Core;

/// <summary>A watermark compiled for one frame size. Draw() is cheap and can be called per frame.</summary>
public sealed class CompiledWatermark : IDisposable
{
    private readonly Bitmap? _staticLayer;
    private readonly Rectangle _staticBounds;
    private readonly Font? _timeFont;
    private readonly string _timeFormat;
    private readonly Color _timeColor;
    private readonly float _timeOpacity;
    private readonly float _timeFontSize;
    private readonly WatermarkPosition _timePosition;
    private readonly int _frameWidth;
    private readonly int _frameHeight;

    public bool HasVisible { get; }

    private CompiledWatermark(Bitmap? staticLayer, Rectangle staticBounds, Font? timeFont, string timeFormat, Color timeColor,
        float timeOpacity, float timeFontSize, WatermarkPosition timePosition, int frameWidth, int frameHeight)
    {
        _staticLayer = staticLayer;
        _staticBounds = staticBounds;
        _timeFont = timeFont;
        _timeFormat = timeFormat;
        _timeColor = timeColor;
        _timeOpacity = timeOpacity;
        _timeFontSize = timeFontSize;
        _timePosition = timePosition;
        _frameWidth = frameWidth;
        _frameHeight = frameHeight;
        HasVisible = (staticLayer != null && staticBounds.Width > 0) || timeFont != null;
    }

    public static CompiledWatermark? Compile(WatermarkPreset? preset, int width, int height,
        string assetBaseDirectory, DateTime now)
    {
        if (preset == null || width < 1 || height < 1) return null;
        bool hasText = !string.IsNullOrWhiteSpace(preset.Text);
        bool hasTime = preset.ShowTime && !string.IsNullOrWhiteSpace(preset.TimeFormat);
        Bitmap? image = LoadImage(preset, assetBaseDirectory);
        if (!hasText && !hasTime && image == null) return null;

        var textColor = ParseColor(preset.Color, Color.White);
        float opacity = Math.Clamp(preset.Opacity, 0f, 1f);
        Bitmap? staticLayer = null;
        try
        {
            if ((hasText || image != null) && opacity > 0f)
            {
                staticLayer = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                using var g = Graphics.FromImage(staticLayer);
                Configure(g);
                g.Clear(Color.Transparent);
                if (image != null) DrawImageLayer(g, image, preset, width, height);
                if (hasText)
                {
                    using var font = CreateFont(preset.FontFamily, preset.FontSize);
                    if (preset.TileText) DrawTiledText(g, preset.Text, font, textColor, opacity, preset.TileAngle, preset.TileSpacing, width, height);
                    else DrawAnchoredText(g, preset.Text, font, textColor, opacity, preset.TextPosition, width, height, true);
                }
            }

            Font? timeFont = null;
            if (hasTime && opacity > 0f)
                timeFont = CreateFont(preset.FontFamily, Math.Clamp(preset.TimeFontSize, 6f, 300f));

            var staticBounds = staticLayer != null ? FindOpaqueBounds(staticLayer) : Rectangle.Empty;
            var result = new CompiledWatermark(staticLayer, staticBounds, timeFont, preset.TimeFormat, textColor, opacity,
                preset.TimeFontSize, preset.TimePosition, width, height);
            if (!result.HasVisible)
            {
                result.Dispose();
                return null;
            }
            return result;
        }
        catch
        {
            staticLayer?.Dispose();
            image?.Dispose();
            throw;
        }
        finally
        {
            image?.Dispose();
        }
    }

    public void Draw(Graphics g, DateTime now)
    {
        if (_staticLayer != null && _staticBounds.Width > 0)
            g.DrawImage(_staticLayer, _staticBounds, _staticBounds, GraphicsUnit.Pixel);
        if (_timeFont != null)
        {
            string text;
            try { text = now.ToString(_timeFormat); }
            catch { text = now.ToString("yyyy-MM-dd HH:mm:ss"); }
            DrawAnchoredText(g, text, _timeFont, _timeColor, _timeOpacity, _timePosition,
                _frameWidth, _frameHeight, true);
        }
    }

    private static Rectangle FindOpaqueBounds(Bitmap bitmap)
    {
        var bd = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, bitmap.PixelFormat);
        try
        {
            int stride = bd.Stride;
            var bytes = new byte[stride * bitmap.Height];
            Marshal.Copy(bd.Scan0, bytes, 0, bytes.Length);
            int minX = bitmap.Width, minY = bitmap.Height, maxX = -1, maxY = -1;
            for (int y = 0; y < bitmap.Height; y++)
            {
                int row = y * stride;
                int first = -1, last = -1;
                for (int x = 0; x < bitmap.Width; x++)
                {
                    if (bytes[row + x * 4 + 3] != 0)
                    {
                        if (first < 0) first = x;
                        last = x;
                    }
                }
                if (first >= 0)
                {
                    if (y < minY) minY = y;
                    maxY = y;
                    if (first < minX) minX = first;
                    if (last > maxX) maxX = last;
                }
            }
            if (maxX < minX || maxY < minY) return Rectangle.Empty;
            return Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
        }
        finally { bitmap.UnlockBits(bd); }
    }

    private static void Configure(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.CompositingQuality = CompositingQuality.HighQuality;
    }

    private static Font CreateFont(string family, float size)
    {
        try { return new Font(string.IsNullOrWhiteSpace(family) ? "Microsoft YaHei UI" : family, size, FontStyle.Regular, GraphicsUnit.Pixel); }
        catch
        {
            try { return new Font("Microsoft YaHei UI", size, FontStyle.Regular, GraphicsUnit.Pixel); }
            catch { return new Font(FontFamily.GenericSansSerif, size, FontStyle.Regular, GraphicsUnit.Pixel); }
        }
    }

    private static Color ParseColor(string? html, Color fallback)
    {
        try { return ColorTranslator.FromHtml(html ?? ""); }
        catch { return fallback; }
    }

    private static Bitmap? LoadImage(WatermarkPreset preset, string baseDir)
    {
        if (!preset.HasImage) return null;
        try
        {
            var path = preset.ImagePath;
            if (!Path.IsPathRooted(path)) path = Path.Combine(baseDir, path);
            if (!File.Exists(path)) return null;
            using var ms = new MemoryStream(File.ReadAllBytes(path));
            using var src = Image.FromStream(ms);
            return new Bitmap(src);
        }
        catch { return null; }
    }

    private static SizeF Measure(Graphics g, string text, Font font, StringFormat format) =>
        g.MeasureString(text, font, new SizeF(100000f, 100000f), format);

    private static PointF Anchor(SizeF size, int width, int height, WatermarkPosition pos, float margin)
    {
        if (pos == WatermarkPosition.Center)
        {
            return new PointF(Math.Max(0, (width - size.Width) / 2f), Math.Max(0, (height - size.Height) / 2f));
        }
        float x = pos is WatermarkPosition.TopLeft or WatermarkPosition.BottomLeft
            ? margin
            : pos is WatermarkPosition.TopCenter or WatermarkPosition.BottomCenter
                ? (width - size.Width) / 2f
                : width - size.Width - margin;
        float y = pos is WatermarkPosition.TopLeft or WatermarkPosition.TopCenter or WatermarkPosition.TopRight
            ? margin
            : height - size.Height - margin;
        x = Math.Clamp(x, 0f, Math.Max(0f, width - size.Width));
        y = Math.Clamp(y, 0f, Math.Max(0f, height - size.Height));
        return new PointF(x, y);
    }

    private static void DrawAnchoredText(Graphics g, string text, Font font, Color color, float opacity,
        WatermarkPosition position, int width, int height, bool plate)
    {
        if (width < 1 || height < 1) return;
        using var format = new StringFormat(StringFormat.GenericTypographic)
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Near,
            FormatFlags = StringFormatFlags.NoWrap
        };
        var measured = Measure(g, text, font, format);
        float margin = Math.Clamp(Math.Min(width, height) * 0.026f, 10f, 48f);
        var loc = Anchor(measured, width, height, position, margin);
        float fontPx = Math.Max(6f, font.Size);
        float padX = fontPx * 0.42f;
        float padY = fontPx * 0.24f;

        var oldMode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (plate)
        {
            float plateX = Math.Max(2f, loc.X - padX);
            float plateY = Math.Max(2f, loc.Y - padY);
            float plateW = Math.Min(width - plateX - 2f, measured.Width + 2 * padX);
            float plateH = Math.Min(height - plateY - 2f, measured.Height + 2 * padY);
            if (plateW > 4 && plateH > 4)
            {
                int alpha = (int)Math.Clamp(95f * opacity, 0f, 255f);
                using var platePath = RoundedRect(new RectangleF(plateX, plateY, plateW, plateH), Math.Min(plateH / 2f, Math.Max(4f, fontPx * 0.25f)));
                using var plateBrush = new SolidBrush(Color.FromArgb(alpha, 8, 12, 24));
                g.FillPath(plateBrush, platePath);
            }
        }
        int textAlpha = (int)Math.Clamp(opacity * color.A, 0f, 255f);
        using var brush = new SolidBrush(Color.FromArgb(textAlpha, color.R, color.G, color.B));
        g.DrawString(text, font, brush, loc, format);
        g.SmoothingMode = oldMode;
    }

    private static void DrawTiledText(Graphics g, string text, Font font, Color color, float opacity,
        float angle, float spacing, int width, int height)
    {
        using var format = new StringFormat(StringFormat.GenericTypographic)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap
        };
        var measured = Measure(g, text, font, format);
        float stepX = measured.Width + Math.Max(70f, spacing * 0.85f);
        float stepY = measured.Height + Math.Max(46f, spacing * 0.42f);
        var state = g.Save();
        try
        {
            g.TranslateTransform(width / 2f, height / 2f);
            g.RotateTransform(angle);
            float diag = (float)Math.Sqrt((double)width * width + (double)height * height) + stepX;
            int alpha = (int)Math.Clamp(opacity * color.A, 0f, 255f);
            using var brush = new SolidBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
            int row = 0;
            for (float y = -diag / 2f; y <= diag / 2f; y += stepY, row++)
            {
                float offset = (row & 1) == 0 ? 0f : stepX / 2f;
                for (float x = -diag / 2f - offset; x <= diag / 2f; x += stepX)
                    g.DrawString(text, font, brush, new PointF(x, y), format);
            }
        }
        finally { g.Restore(state); }
    }

    private static void DrawImageLayer(Graphics g, Bitmap image, WatermarkPreset preset, int width, int height)
    {
        float scale = Math.Clamp(preset.ImageScale, 0.02f, 5f);
        int targetW = Math.Max(1, (int)Math.Round(image.Width * scale));
        int targetH = Math.Max(1, (int)Math.Round(image.Height * scale));
        float alpha = Math.Clamp(preset.ImageOpacity, 0f, 1f);
        if (alpha <= 0f) return;

        using var attrs = new ImageAttributes();
        var matrix = new ColorMatrix { Matrix00 = 1f, Matrix11 = 1f, Matrix22 = 1f, Matrix33 = alpha, Matrix44 = 1f };
        attrs.SetColorMatrix(matrix);
        if (preset.TileImage)
        {
            float stepX = Math.Max(preset.TileSpacing, targetW + 36f);
            float stepY = Math.Max(60f, targetH + 44f);
            int row = 0;
            for (float y = 8f; y < height; y += stepY, row++)
            {
                float offset = (row & 1) == 0 ? 0f : stepX / 2f;
                for (float x = -offset; x < width; x += stepX)
                {
                    var dest = new Rectangle((int)Math.Round(x), (int)Math.Round(y), targetW, targetH);
                    g.DrawImage(image, dest, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attrs);
                }
            }
        }
        else
        {
            float margin = Math.Clamp(Math.Min(width, height) * 0.026f, 10f, 48f);
            var loc = Anchor(new SizeF(targetW, targetH), width, height, preset.ImagePosition, margin);
            var dest = new Rectangle((int)Math.Round(loc.X), (int)Math.Round(loc.Y), targetW, targetH);
            g.DrawImage(image, dest, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attrs);
        }
    }

    internal static GraphicsPath RoundedRect(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        if (radius <= 0.5f)
        {
            path.AddRectangle(rect);
            return path;
        }
        float d = radius * 2f;
        d = Math.Min(d, Math.Min(rect.Width, rect.Height));
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        _staticLayer?.Dispose();
        _timeFont?.Dispose();
    }
}
