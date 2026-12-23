using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text;

namespace LiteCap.Core;

public static class ImageExporter
{
    public static ExportResult Save(Bitmap source, string path, string format, string? hiddenPayload,
        Color matteColor, string? ffmpegPath = null, bool allowOverwrite = true)
    {
        var info = ImageFormats.Find(format)
                   ?? throw new LiteCapException("format_invalid", $"不支持的图片格式「{format}」。");
        path = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(path) ?? Directory.GetCurrentDirectory();
        try { Directory.CreateDirectory(dir); }
        catch (Exception ex) { throw new LiteCapException("io_error", "无法创建导出目录：" + ex.Message, ex); }

        string? note = null;
        bool hiddenEmbedded = false;
        bool gifHiddenPending = false;
        var temp = Path.Combine(dir, "." + Path.GetFileNameWithoutExtension(path) + ".litecap-" + Guid.NewGuid().ToString("N")[..8] + "." + info.Extension);
        string? ffmpegSource = null;

        try
        {
            using var work = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(work))
            {
                if (info.SupportsAlpha)
                {
                    g.Clear(Color.Transparent);
                    g.DrawImageUnscaled(source, 0, 0);
                }
                else
                {
                    g.Clear(Color.FromArgb(255, matteColor.R, matteColor.G, matteColor.B));
                    g.DrawImageUnscaled(source, 0, 0);
                }
            }

            if (!string.IsNullOrEmpty(hiddenPayload))
            {
                if (info.Key == "gif")
                {
                    gifHiddenPending = true;
                    hiddenEmbedded = true;
                }
                else if (info.SupportsHidden)
                {
                    HiddenWatermark.Embed(work, hiddenPayload);
                    hiddenEmbedded = true;
                }
                else
                {
                    note = "该格式无法保留隐匿水印；PNG / BMP / TIFF 支持像素级隐匿水印，GIF 支持注释水印。若需隐匿溯源，请导出为 PNG。";
                }
            }

            switch (info.Key)
            {
                case "png":
                    work.Save(temp, ImageFormat.Png);
                    break;
                case "jpg":
                    SaveJpeg(work, temp, 95L);
                    break;
                case "bmp":
                    work.Save(temp, ImageFormat.Bmp);
                    break;
                case "tif":
                    work.Save(temp, ImageFormat.Tiff);
                    break;
                case "gif":
                    if (!TryConvertStillWithFfmpeg(work, temp, "gif", ffmpegPath, null))
                        work.Save(temp, ImageFormat.Gif);
                    break;
                case "webp":
                {
                    var ffmpeg = FfmpegLocator.Locate(AppContext.BaseDirectory, ffmpegPath)
                                 ?? throw new LiteCapException("ffmpeg_missing", "导出 WebP 需要 FFmpeg，请确认程序目录包含 ffmpeg\\ffmpeg.exe。");
                    ffmpegSource = temp + ".src.png";
                    work.Save(ffmpegSource, ImageFormat.Png);
                    var args = new[]
                    {
                        "-y", "-hide_banner", "-loglevel", "error", "-i", ffmpegSource,
                        "-frames:v", "1", "-c:v", "libwebp", "-lossless", "0", "-q:v", "92", temp
                    };
                    var res = FfmpegRunner.Run(ffmpeg, args, 60000);
                    if (res.ExitCode != 0 || !File.Exists(temp) || new FileInfo(temp).Length == 0)
                        throw new LiteCapException("export_failed", "WebP 编码失败：" + Tail(res.StdErr));
                    break;
                }
                case "pdf":
                    PdfExporter.Save(work, temp);
                    break;
                default:
                    throw new LiteCapException("format_invalid", $"不支持的图片格式「{format}」。");
            }

            if (gifHiddenPending && !GifComment.AppendComment(temp, HiddenWatermark.EncodeMetadata(hiddenPayload!)))
            {
                hiddenEmbedded = false;
                note = "GIF 注释水印写入失败，图片本身已导出。";
            }

            try
            {
                if (allowOverwrite)
                {
                    File.Move(temp, path, true);
                }
                else
                {
                    // Auto-generated names must never overwrite another process's capture. Reserve the
                    // final name atomically with File.Move(overwrite:false) and add _2, _3, ... on collision.
                    for (int n = 1; ; n++)
                    {
                        var candidate = n == 1 ? path : FileNaming.SiblingCandidate(path, n);
                        try { File.Move(temp, candidate, false); path = candidate; break; }
                        catch (IOException) when (File.Exists(candidate)) { /* name taken since planning */ }
                    }
                }
            }
            catch (IOException ex)
            {
                throw new LiteCapException("export_failed", "导出文件写入失败（目标可能正被其它程序占用）：" + ex.Message, ex);
            }
            long bytes = new FileInfo(path).Length;
            return new ExportResult
            {
                Path = path, Format = info.Key, Width = source.Width, Height = source.Height,
                FileBytes = bytes, HiddenEmbedded = hiddenEmbedded, Note = note
            };
        }
        catch (LiteCapException) { throw; }
        catch (Exception ex)
        {
            throw new LiteCapException("export_failed", "导出失败：" + ex.Message, ex);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            try { if (ffmpegSource != null && File.Exists(ffmpegSource)) File.Delete(ffmpegSource); } catch { }
        }
    }

    public static byte[] EncodePngBytes(Bitmap source, string? hiddenPayload)
    {
        using var work = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(work))
        {
            g.Clear(Color.Transparent);
            g.DrawImageUnscaled(source, 0, 0);
        }
        if (!string.IsNullOrEmpty(hiddenPayload)) HiddenWatermark.Embed(work, hiddenPayload);
        using var ms = new MemoryStream();
        work.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    public static Bitmap CreateOpaqueCopy(Bitmap source, Color matteColor)
    {
        var flat = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(flat);
        g.Clear(Color.FromArgb(255, matteColor.R, matteColor.G, matteColor.B));
        g.DrawImageUnscaled(source, 0, 0);
        return flat;
    }

    private static void SaveJpeg(Bitmap bitmap, string path, long quality)
    {
        var codec = ImageCodecInfo.GetImageEncoders().FirstOrDefault(e => e.FormatID == ImageFormat.Jpeg.Guid);
        if (codec == null) { bitmap.Save(path, ImageFormat.Jpeg); return; }
        using var parameters = new EncoderParameters(1);
        parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
        bitmap.Save(path, codec, parameters);
    }

    private static bool TryConvertStillWithFfmpeg(Bitmap work, string outputPath, string format, string? ffmpegPath, string? filter)
    {
        string? ffmpeg = null;
        try { ffmpeg = FfmpegLocator.Locate(AppContext.BaseDirectory, ffmpegPath); } catch { }
        if (ffmpeg == null) return false;
        var src = outputPath + ".src.png";
        try
        {
            work.Save(src, ImageFormat.Png);
            var args = new List<string> { "-y", "-hide_banner", "-loglevel", "error", "-i", src, "-frames:v", "1" };
            if (format == "gif")
            {
                args.Add("-vf");
                args.Add("split[a][b];[a]palettegen=max_colors=256:reserve_transparent=0:stats_mode=single[p];[b][p]paletteuse=new=1:dither=bayer:bayer_scale=3");
            }
            args.Add(outputPath);
            var res = FfmpegRunner.Run(ffmpeg, args, 60000);
            if (res.ExitCode == 0 && File.Exists(outputPath) && new FileInfo(outputPath).Length > 0) return true;
            try { if (File.Exists(outputPath)) File.Delete(outputPath); } catch { }
            return false;
        }
        catch { return false; }
        finally { try { if (File.Exists(src)) File.Delete(src); } catch { } }
    }

    private static string Tail(string text)
    {
        text = (text ?? "").Trim();
        return text.Length <= 800 ? text : text[^800..];
    }
}

public static class PdfExporter
{
    public static void Save(Bitmap bitmap, string path)
    {
        byte[] jpeg;
        using (var ms = new MemoryStream())
        {
            var codec = ImageCodecInfo.GetImageEncoders().FirstOrDefault(e => e.FormatID == ImageFormat.Jpeg.Guid);
            if (codec != null)
            {
                using var ep = new EncoderParameters(1);
                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 93L);
                bitmap.Save(ms, codec, ep);
            }
            else bitmap.Save(ms, ImageFormat.Jpeg);
            jpeg = ms.ToArray();
        }

        float pageW = bitmap.Width * 0.75f;
        float pageH = bitmap.Height * 0.75f;
        string content = $"q {pageW.ToString("0.###", CultureInfo.InvariantCulture)} 0 0 {pageH.ToString("0.###", CultureInfo.InvariantCulture)} 0 0 cm /Im0 Do Q";
        byte[] contentBytes = Encoding.ASCII.GetBytes(content);

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        var offsets = new long[6];
        void Ascii(string s) { var b = Encoding.ASCII.GetBytes(s); fs.Write(b, 0, b.Length); }

        Ascii("%PDF-1.4\n");
        fs.Write(new byte[] { 0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A }, 0, 6);

        offsets[1] = fs.Position;
        Ascii("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        offsets[2] = fs.Position;
        Ascii("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");

        offsets[3] = fs.Position;
        Ascii($"3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {pageW.ToString("0.###", CultureInfo.InvariantCulture)} {pageH.ToString("0.###", CultureInfo.InvariantCulture)}] /Resources << /XObject << /Im0 4 0 R >> >> /Contents 5 0 R >>\nendobj\n");

        offsets[4] = fs.Position;
        Ascii($"4 0 obj\n<< /Type /XObject /Subtype /Image /Width {bitmap.Width} /Height {bitmap.Height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {jpeg.Length} >>\nstream\n");
        fs.Write(jpeg, 0, jpeg.Length);
        Ascii("\nendstream\nendobj\n");

        offsets[5] = fs.Position;
        Ascii($"5 0 obj\n<< /Length {contentBytes.Length} >>\nstream\n");
        fs.Write(contentBytes, 0, contentBytes.Length);
        Ascii("\nendstream\nendobj\n");

        long xref = fs.Position;
        Ascii("xref\n0 6\n");
        Ascii("0000000000 65535 f \n");
        for (int i = 1; i <= 5; i++)
            Ascii(offsets[i].ToString("0000000000", CultureInfo.InvariantCulture) + " 00000 n \n");
        Ascii("trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n" + xref.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n");
    }
}
