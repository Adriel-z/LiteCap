using System.Drawing;

namespace LiteCap.Core;

public static class WatermarkExtractor
{
    public static HiddenExtractionResult Extract(string path, string? ffmpegPath = null)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new LiteCapException("invalid_request", "请提供要检查的文件路径。");
        string full;
        try { full = Path.GetFullPath(path); } catch (Exception ex) { throw new LiteCapException("invalid_path", "路径无效：" + ex.Message, ex); }
        if (!File.Exists(full)) throw new LiteCapException("not_found", "找不到文件：" + full);
        var ext = Path.GetExtension(full).ToLowerInvariant();

        if (ext is ".png" or ".bmp" or ".tif" or ".tiff" or ".dib" or ".gif" or ".jpg" or ".jpeg" or ".webp")
        {
            if (ext is ".png" or ".bmp" or ".tif" or ".tiff" or ".dib")
            {
                try
                {
                    using var fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    using var img = new Bitmap(fs);
                    if (HiddenWatermark.TryExtract(img, out var payload))
                        return new HiddenExtractionResult { Found = true, Payload = payload, Method = "lsb" };
                }
                catch (Exception ex)
                {
                    throw new LiteCapException("invalid_file", "无法读取图片：" + ex.Message, ex);
                }
                return new HiddenExtractionResult
                {
                    Found = false, Method = "lsb",
                    Note = "未检测到隐匿水印。像素级隐匿水印在 JPEG/WebP/GIF 压缩或任何缩放、编辑后会失效。"
                };
            }
            if (ext == ".gif")
            {
                if (GifComment.TryExtractComment(full, out var gifPayload))
                    return new HiddenExtractionResult { Found = true, Payload = gifPayload, Method = "gif-comment" };
                return ExtractContainerMetadata(full, ffmpegPath);
            }
            return new HiddenExtractionResult
            {
                Found = false, Method = "none",
                Note = "该有损图片格式不保留像素级隐匿水印。请使用 PNG、BMP 或 TIFF 截图文件。"
            };
        }

        return ExtractContainerMetadata(full, ffmpegPath);
    }

    private static HiddenExtractionResult ExtractContainerMetadata(string path, string? ffmpegPath)
    {
        var ffmpeg = FfmpegLocator.Locate(AppContext.BaseDirectory, ffmpegPath);
        var ffprobe = FfmpegLocator.LocateFfprobe(ffmpeg);
        if (ffprobe == null)
            throw new LiteCapException("ffprobe_missing", "未找到 ffprobe.exe，无法检查录屏文件的隐匿水印元数据。");
        var res = FfmpegRunner.Run(ffprobe, new[]
        {
            "-v", "error", "-show_entries", "format_tags=comment", "-of", "default=noprint_wrappers=1:nokey=1", path
        }, 30000);
        if (res.ExitCode != 0)
            throw new LiteCapException("invalid_file", "无法读取文件容器信息：" + Tail(res.StdErr));
        foreach (var line in res.StdOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (HiddenWatermark.TryDecodeMetadata(line.Trim(), out var payload))
                return new HiddenExtractionResult { Found = true, Payload = payload, Method = "container-metadata" };
        }
        return new HiddenExtractionResult
        {
            Found = false, Method = "container-metadata",
            Note = path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)
                ? "未检测到 GIF 注释水印（或被其他软件重新导出时移除）。"
                : "未检测到录屏容器元数据中的隐匿水印；转码、剪辑或重新封装可能已将其移除。"
        };
    }

    private static string Tail(string text)
    {
        text = (text ?? "").Trim();
        return text.Length <= 700 ? text : text[^700..];
    }
}
