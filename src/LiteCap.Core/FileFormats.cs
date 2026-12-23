namespace LiteCap.Core;

public sealed record ImageFormatInfo(string Key, string Label, string Extension, bool SupportsAlpha, bool SupportsHidden)
{
    public string Filter => $"{Label} (*.{Extension})|*.{Extension}";
}

public static class ImageFormats
{
    public static readonly ImageFormatInfo[] All =
    {
        new("png", "PNG 图片", "png", true, true),
        new("jpg", "JPEG 图片", "jpg", false, false),
        new("bmp", "BMP 位图", "bmp", false, true),
        new("tif", "TIFF 图片", "tif", true, true),
        new("gif", "GIF 图片（注释水印）", "gif", false, true),
        new("webp", "WebP 图片", "webp", true, false),
        new("pdf", "PDF 文档", "pdf", false, false)
    };

    public static ImageFormatInfo? Find(string? formatOrExtension)
    {
        if (string.IsNullOrWhiteSpace(formatOrExtension)) return null;
        var key = formatOrExtension.Trim().TrimStart('.').ToLowerInvariant();
        if (key == "jpeg") key = "jpg";
        if (key == "tiff") key = "tif";
        if (key == "jpe") key = "jpg";
        return All.FirstOrDefault(f => f.Key == key);
    }

    public static string? Normalize(string? formatOrExtension) => Find(formatOrExtension)?.Key;

    public static string DefaultFilter => string.Join("|", All.Select(x => x.Filter)) + "|所有文件 (*.*)|*.*";

    public static string FilterFor(string format) => Find(format)?.Filter ?? DefaultFilter;
}

public sealed record RecordingFormatInfo(string Key, string Label, string Extension, bool SupportsAlpha, bool SupportsHidden)
{
    public string Filter => $"{Label} (*.{Extension})|*.{Extension}";
}

public static class RecordingFormats
{
    public static readonly RecordingFormatInfo[] All =
    {
        new("mp4", "MP4 视频 · H.264", "mp4", false, true),
        new("mkv", "MKV 视频 · H.264", "mkv", false, true),
        new("mov", "MOV 视频 · H.264", "mov", false, true),
        new("webm", "WebM 视频 · VP9（支持透明）", "webm", true, true),
        new("gif", "GIF 动图（支持透明）", "gif", true, true)
    };

    public static RecordingFormatInfo? Find(string? formatOrExtension)
    {
        if (string.IsNullOrWhiteSpace(formatOrExtension)) return null;
        var key = formatOrExtension.Trim().TrimStart('.').ToLowerInvariant();
        return All.FirstOrDefault(f => f.Key == key);
    }

    public static string? Normalize(string? formatOrExtension) => Find(formatOrExtension)?.Key;

    public static string FilterFor(string format) => Find(format)?.Filter ?? string.Join("|", All.Select(x => x.Filter));
}

public static class RecordingGeometry
{
    /// <summary>H.264 with yuv420p and VP9 4:2:0 need even frame dimensions.</summary>
    public static bool RequiresEvenDimensions(string? format) =>
        RecordingFormats.Normalize(format) is "mp4" or "mkv" or "mov" or "webm";

    /// <summary>
    /// Returns a capture region suitable for the container. For 4:2:0 codecs an odd width or
    /// height is reduced by one physical pixel (cropped from the right / bottom) so recording
    /// never fails with "width not divisible by 2". GIF keeps its exact dimensions.
    /// </summary>
    public static RegionPreset PrepareRegion(RegionPreset region, string format)
    {
        var copy = region.Clone();
        if (!RequiresEvenDimensions(format)) return copy;
        if ((copy.Width & 1) != 0) copy.Width = Math.Max(2, copy.Width - 1);
        if ((copy.Height & 1) != 0) copy.Height = Math.Max(2, copy.Height - 1);
        copy.CornerRadius = Math.Clamp(copy.CornerRadius, 0f, Math.Min(copy.Width, copy.Height) / 2f);
        return copy;
    }
}
