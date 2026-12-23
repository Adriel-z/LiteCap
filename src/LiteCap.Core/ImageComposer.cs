using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace LiteCap.Core;

public static class ImageComposer
{
    /// <summary>
    /// Copies a captured RGB frame into an ARGB bitmap, clips it to the preset shape and
    /// draws the visible watermark. Everything outside a non-rectangular shape stays transparent.
    /// </summary>
    public static Bitmap ComposeStill(Bitmap sourceRgb, RegionPreset region, CompiledWatermark? overlay,
        DateTime now, bool transparentOutside = true)
    {
        int w = sourceRgb.Width, h = sourceRgb.Height;
        var dest = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        bool mask = ShapeGeometry.HasMask(region);
        try
        {
            using var g = Graphics.FromImage(dest);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            if (mask && transparentOutside) g.Clear(Color.Transparent);
            if (mask)
            {
                using var path = ShapeGeometry.CreatePath(region, w, h);
                g.SetClip(path, CombineMode.Replace);
            }
            g.DrawImageUnscaled(sourceRgb, 0, 0);
            overlay?.Draw(g, now);
            if (mask) g.ResetClip();
            return dest;
        }
        catch
        {
            dest.Dispose();
            throw;
        }
    }
}

/// <summary>Reusable per-frame compositor for screen recording.</summary>
public sealed class FrameComposer : IDisposable
{
    private readonly Bitmap _source;
    private readonly Bitmap _dest;
    private readonly Graphics _graphics;
    private readonly CompiledWatermark? _overlay;
    private readonly GraphicsPath? _maskPath;
    private readonly bool _transparentOutside;
    private readonly Color _matte;
    private readonly bool _hasMask;

    public Bitmap Source => _source;
    public Bitmap Destination => _dest;
    public bool CanUseCaptureDirectly => !_hasMask && _overlay == null && !_transparentOutside;

    public FrameComposer(RegionPreset region, CompiledWatermark? overlay, bool transparentOutside, Color matte)
    {
        int w = region.Width, h = region.Height;
        _overlay = overlay;
        _transparentOutside = transparentOutside;
        _matte = Color.FromArgb(255, matte.R, matte.G, matte.B);
        _hasMask = ShapeGeometry.HasMask(region);
        _source = new Bitmap(w, h, PixelFormat.Format32bppRgb);
        _dest = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        _graphics = Graphics.FromImage(_dest);
        _graphics.SmoothingMode = SmoothingMode.AntiAlias;
        _graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        _graphics.PixelOffsetMode = PixelOffsetMode.Half;
        if (_hasMask) _maskPath = ShapeGeometry.CreatePath(region, w, h);
    }

    public void Compose(DateTime now)
    {
        if (_hasMask)
        {
            _graphics.Clear(_transparentOutside ? Color.Transparent : _matte);
            _graphics.SetClip(_maskPath!, CombineMode.Replace);
            _graphics.DrawImageUnscaled(_source, 0, 0);
            _overlay?.Draw(_graphics, now);
            _graphics.ResetClip();
        }
        else
        {
            _graphics.DrawImageUnscaled(_source, 0, 0);
            _overlay?.Draw(_graphics, now);
        }
    }

    public void Dispose()
    {
        _graphics.Dispose();
        _maskPath?.Dispose();
        _dest.Dispose();
        _source.Dispose();
    }
}

public sealed class ScreenshotDraft : IDisposable
{
    public Bitmap Image { get; }
    public RegionPreset Region { get; }
    public WatermarkPreset? Watermark { get; }
    public string? HiddenPayload { get; }
    public DateTime CapturedAt { get; }
    public long CaptureMilliseconds { get; }
    public int Width => Image.Width;
    public int Height => Image.Height;

    public ScreenshotDraft(Bitmap image, RegionPreset region, WatermarkPreset? watermark,
        string? hiddenPayload, DateTime capturedAt, long captureMilliseconds)
    {
        Image = image;
        Region = region;
        Watermark = watermark;
        HiddenPayload = hiddenPayload;
        CapturedAt = capturedAt;
        CaptureMilliseconds = captureMilliseconds;
    }

    public void Dispose() => Image.Dispose();
}

public static class ScreenshotService
{
    public static ScreenshotDraft Capture(RegionPreset region, WatermarkPreset? watermark, string assetBaseDirectory,
        bool includeCursor, DateTime capturedAt)
    {
        if (region.Width < 1 || region.Height < 1)
            throw new LiteCapException("region_invalid", "捕获区域尺寸无效。");
        var virtualDesktop = ShapeGeometry.VirtualDesktopBounds();
        if (!ShapeGeometry.IsInside(region.Bounds, virtualDesktop))
            throw new LiteCapException("region_out_of_bounds",
                $"区域「{region.Name}」超出当前桌面范围 ({virtualDesktop.Width}×{virtualDesktop.Height})，请重新框选或编辑区域。");

        var sw = Stopwatch.StartNew();
        using var source = ScreenCapture.CaptureRgb(region.Bounds, includeCursor);
        using var overlay = CompiledWatermark.Compile(watermark, region.Width, region.Height, assetBaseDirectory, capturedAt);
        var image = ImageComposer.ComposeStill(source, region, overlay, capturedAt, true);
        sw.Stop();
        var hidden = watermark is { Hidden: true } && !string.IsNullOrWhiteSpace(watermark.HiddenPayload)
            ? watermark.HiddenPayload : null;
        return new ScreenshotDraft(image, region, watermark, hidden, capturedAt, sw.ElapsedMilliseconds);
    }
}
