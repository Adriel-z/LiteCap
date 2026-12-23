using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using LiteCap.Core;

namespace LiteCap.Cli;

internal static class Program
{
    private static readonly string HelpText = """
LiteCap.Cli 1.0.0 — 轻影截图录屏命令行 / 自动化接口

用法：
  LiteCap.Cli.exe screenshot [选项]
  LiteCap.Cli.exe record [选项]
  LiteCap.Cli.exe presets [--json]
  LiteCap.Cli.exe regions [--json]
  LiteCap.Cli.exe watermarks [--json]
  LiteCap.Cli.exe extract-watermark <文件> [--json]
  LiteCap.Cli.exe version
  LiteCap.Cli.exe help

screenshot 选项：
  --region <ID或名称>        指定区域预设；省略时使用当前启用区域
  --watermark <ID或名称|none> 指定水印预设；省略时使用当前水印，none 表示不加水印
  --output <文件或目录>      指定输出路径；若为已存在的目录则按时间戳命名保存
  --format <png|jpg|bmp|tif|gif|webp|pdf>  指定输出格式
  --no-save                  不自动保存（可配合 --copy 或 --base64）
  --copy                     复制到剪贴板
  --base64                   在结果中输出 PNG 的 Base64
  --countdown <秒>           截图前倒计时
  --json                     输出机器可读 JSON

record 选项：
  --duration <秒>            录制时长；省略时按 Enter 或 Ctrl+C 停止
  --region <ID或名称>        指定区域预设；省略时使用当前启用区域
  --watermark <ID或名称|none> 指定水印预设；省略时使用当前水印
  --output <文件或目录>      指定输出路径；若为已存在的目录则按时间戳命名保存
  --format <mp4|mkv|mov|webm|gif>  指定录屏格式（默认读取设置）
  --fps <5-60>               帧率（默认读取设置，通常 30）
  --crf <12-35>              H.264 质量（数值越小越清晰，默认 18）
  --no-cursor                不绘制鼠标指针
  --json                     输出机器可读 JSON

示例：
  LiteCap.Cli.exe screenshot --region primary --watermark wm-text --output C:\shots\demo.png --json
  LiteCap.Cli.exe record --duration 10 --format mp4 --json
  LiteCap.Cli.exe extract-watermark C:\shots\demo.png --json

说明：
  · 预设、默认格式、输出目录与水印保存在同一份 settings.json 中，与桌面程序共享。
  · CLI 默认不复制到剪贴板，复制请加 --copy；保存位置以返回的 path 为准。
  · 使用自定义数据目录可设置环境变量 LITECAP_DATA_DIR。
  · 退出码：0 成功；2 参数/预设/格式错误；3 截图或导出失败；4 录屏或 FFmpeg 失败。
""";

    [STAThread]
    private static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        bool json = args.Any(a => string.Equals(a, "--json", StringComparison.OrdinalIgnoreCase));
        try
        {
            if (args.Length == 0 || IsHelp(args[0]))
            {
                Console.WriteLine(HelpText);
                return 0;
            }

            // Load once so every command sees the same settings, including settings written by the GUI.
            AppSettings settings = SettingsStore.Load();
            string? ffmpeg = FfmpegLocator.Locate(AppContext.BaseDirectory, settings.FfmpegPath);
            string command = args[0].ToLowerInvariant();
            var opt = ParseOptions(args.Skip(1).ToArray());
            if (command is "record" or "recording")
                return RunRecord(settings, opt, ffmpeg).GetAwaiter().GetResult();
            return command switch
            {
                "screenshot" or "shot" or "capture" => RunScreenshot(settings, opt, ffmpeg),
                "presets" => RunPresets(settings, opt, null),
                "regions" => RunPresets(settings, opt, "regions"),
                "watermarks" => RunPresets(settings, opt, "watermarks"),
                "extract-watermark" or "extract" or "watermark-extract" => RunExtract(settings, opt, ffmpeg, args.Skip(1).ToArray()),
                "version" or "--version" => RunVersion(opt),
                _ => throw new LiteCapException("invalid_command", $"未知命令「{args[0]}」。运行 LiteCap.Cli.exe help 查看用法。")
            };
        }
        catch (Exception ex)
        {
            bool expectJson = json || args.Any(a => string.Equals(a, "--json", StringComparison.OrdinalIgnoreCase));
            var code = ex is LiteCapException le ? le.Code : "internal_error";
            var message = ex.Message;
            if (expectJson)
                Console.WriteLine(JsonSerializer.Serialize(new { ok = false, error = code, message }, SettingsStore.JsonOptions));
            else
                Console.Error.WriteLine("错误：" + message);
            return ExitCodeFor(ex);
        }
    }

    private static bool IsHelp(string s) => s is "-h" or "--help" or "/?" or "help";

    private static int ExitCodeFor(Exception ex)
    {
        if (ex is not LiteCapException le) return 1;
        var c = le.Code;
        if (c.StartsWith("invalid") || c is "not_found" or "format_invalid" or "watermark_too_long" or "watermark_format") return 2;
        if (c.StartsWith("ffmpeg") || c.StartsWith("recording") || c == "not_recording") return 4;
        if (c is "capture_failed" or "export_failed" or "region_out_of_bounds" or "region_invalid" or "io_error" or "clipboard_busy") return 3;
        return 3;
    }

    private sealed class Options
    {
        public Dictionary<string, string?> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Flags { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<string> Positionals { get; } = new();
        public bool Has(string name) => Values.ContainsKey(name) || Flags.Contains(name);
        public string? Get(string name) => Values.TryGetValue(name, out var v) ? v : null;
        public bool Flag(string name) => Flags.Contains(name);
        public bool Json => Flag("json");
    }

    private static Options ParseOptions(string[] args)
    {
        var o = new Options();
        var valueOptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "region", "watermark", "output", "format", "countdown", "duration", "fps", "crf"
        };
        var booleanOptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "json", "no-save", "copy", "base64", "no-cursor" };
        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (!a.StartsWith("--", StringComparison.Ordinal))
            {
                o.Positionals.Add(a);
                continue;
            }
            int eq = a.IndexOf('=');
            string name, value;
            if (eq > 2) { name = a[2..eq]; value = a[(eq + 1)..]; }
            else { name = a[2..]; value = ""; }

            if (booleanOptions.Contains(name))
            {
                if (eq > 2) throw new LiteCapException("invalid_request", $"选项 --{name} 不接受取值。");
                o.Flags.Add(name);
            }
            else if (valueOptions.Contains(name))
            {
                if (eq <= 2)
                {
                    if (i + 1 >= args.Length) throw new LiteCapException("invalid_request", $"选项 --{name} 缺少取值。");
                    value = args[++i];
                }
                o.Values[name] = value;
            }
            else throw new LiteCapException("invalid_request", $"未知选项 --{name}。");
        }
        return o;
    }

    private static void WriteJson(object value) => Console.WriteLine(JsonSerializer.Serialize(value, SettingsStore.JsonOptions));

    private static int RunVersion(Options o)
    {
        if (o.Json) WriteJson(new { ok = true, name = AppVersion.Product, version = AppVersion.Version, apiVersion = AppVersion.ApiVersion });
        else Console.WriteLine($"{AppVersion.Product} {AppVersion.Version}  (API v{AppVersion.ApiVersion})");
        return 0;
    }

    private static RegionPreset ResolveRegion(AppSettings settings, Options o)
    {
        string? id = o.Get("region");
        RegionPreset? r = string.IsNullOrWhiteSpace(id) ? settings.FindRegion(settings.ActiveRegionId) : settings.FindRegion(id);
        if (r == null)
        {
            if (!string.IsNullOrWhiteSpace(id)) throw new LiteCapException("not_found", $"找不到区域预设「{id}」。可运行 LiteCap.Cli.exe regions 查看。");
            if (settings.Regions.Count == 0) throw new LiteCapException("not_found", "没有可用的区域预设。");
            r = settings.Regions[0];
        }
        return r.Clone();
    }

    private static WatermarkPreset? ResolveWatermark(AppSettings settings, Options o)
    {
        if (!o.Has("watermark")) return settings.FindWatermark(settings.ActiveWatermarkId)?.Clone();
        var v = (o.Get("watermark") ?? "").Trim();
        if (v.Length == 0 || v.Equals("none", StringComparison.OrdinalIgnoreCase) || v.Equals("off", StringComparison.OrdinalIgnoreCase)) return null;
        return (settings.FindWatermark(v) ?? throw new LiteCapException("not_found", $"找不到水印预设「{v}」。可运行 LiteCap.Cli.exe watermarks 查看。")).Clone();
    }

    private static int RunPresets(AppSettings settings, Options o, string? filter)
    {
        var data = new
        {
            ok = true, activeRegionId = settings.ActiveRegionId, activeWatermarkId = settings.ActiveWatermarkId,
            regions = settings.Regions, watermarks = settings.Watermarks
        };
        if (filter == null)
        {
            if (o.Json) WriteJson(data);
            else
            {
                Console.WriteLine("区域预设：");
                foreach (var r in settings.Regions) Console.WriteLine($"  {(r.Id == settings.ActiveRegionId ? "*" : " ")} {r.Id,-14} {r.Name}  [{r.Summary}]");
                Console.WriteLine("水印预设：");
                foreach (var w in settings.Watermarks) Console.WriteLine($"  {(w.Id == settings.ActiveWatermarkId ? "*" : " ")} {w.Id,-14} {w.Name}  [{w.Summary}]");
                Console.WriteLine("  * 表示当前启用；可在桌面程序或 settings.json 中管理预设。");
            }
            return 0;
        }
        if (filter == "regions")
        {
            if (o.Json) WriteJson(new { ok = true, activeRegionId = settings.ActiveRegionId, regions = settings.Regions });
            else foreach (var r in settings.Regions) Console.WriteLine($"{(r.Id == settings.ActiveRegionId ? "*" : " ")} {r.Id}\t{r.Name}\t{r.ShapeLabel}\t{r.Width}x{r.Height}");
        }
        else
        {
            if (o.Json) WriteJson(new { ok = true, activeWatermarkId = settings.ActiveWatermarkId, watermarks = settings.Watermarks });
            else foreach (var w in settings.Watermarks) Console.WriteLine($"{(w.Id == settings.ActiveWatermarkId ? "*" : " ")} {w.Id}\t{w.Name}\t{w.Summary}");
        }
        return 0;
    }

    private static int RunScreenshot(AppSettings settings, Options o, string? ffmpeg)
    {
        var region = ResolveRegion(settings, o);
        var watermark = ResolveWatermark(settings, o);
        bool save = !o.Flag("no-save");
        bool copy = o.Flag("copy");
        bool base64 = o.Flag("base64");
        int countdown = 0;
        if (o.Get("countdown") is { } cd && (!int.TryParse(cd, out countdown) || countdown < 0 || countdown > 60))
            throw new LiteCapException("invalid_request", "--countdown 必须是 0–60 的整数秒。");
        string? format = o.Get("format");
        if (!string.IsNullOrWhiteSpace(format) && ImageFormats.Find(format) == null)
            throw new LiteCapException("format_invalid", $"不支持的图片格式「{format}」。");
        string? output = o.Get("output");

        if (countdown > 0)
        {
            for (int n = countdown; n > 0; n--)
            {
                Console.Error.WriteLine($"截图倒计时 {n} 秒…");
                Thread.Sleep(1000);
            }
        }

        var now = DateTime.Now;
        var sw = Stopwatch.StartNew();
        using var draft = ScreenshotService.Capture(region, watermark, AppContext.BaseDirectory, settings.IncludeCursor, now);
        ExportResult? export = null;
        if (save)
        {
            bool autoNamed = string.IsNullOrWhiteSpace(output) || Directory.Exists(output);
            var plan = FileNaming.PlanImage(output, format, settings.ScreenshotFormat, settings.ScreenshotDirectory,
                settings.ScreenshotPrefix, settings.TimestampFormat, now);
            export = ImageExporter.Save(draft.Image, plan.Path, plan.Format, draft.HiddenPayload, settings.MatteColor, ffmpeg,
                allowOverwrite: !autoNamed);
        }
        bool copied = false;
        string? copyWarning = null;
        if (copy)
        {
            var cp = ClipboardService.SetImage(draft.Image, draft.HiddenPayload, settings.MatteColor);
            copied = cp.Success;
            if (!cp.Success) copyWarning = cp.Error;
        }
        byte[]? pngBytes = base64 ? ImageExporter.EncodePngBytes(draft.Image, draft.HiddenPayload) : null;
        bool hiddenEmbedded = (export?.HiddenEmbedded ?? false) || (pngBytes != null && draft.HiddenPayload != null);
        sw.Stop();
        if (copy && copyWarning != null)
            throw new LiteCapException("clipboard_busy", "截图已捕获，但复制到剪贴板失败：" + copyWarning);

        if (o.Json)
        {
            WriteJson(new
            {
                ok = true, saved = export != null, path = export?.Path, format = export?.Format ?? ImageFormats.Normalize(format ?? settings.ScreenshotFormat) ?? "png",
                width = draft.Width, height = draft.Height, copied, copyWarning, hiddenEmbedded,
                note = export?.Note, bytes = export?.FileBytes ?? 0, capturedAt = now.ToString("o"), durationMs = sw.ElapsedMilliseconds,
                base64 = pngBytes != null ? Convert.ToBase64String(pngBytes) : null
            });
        }
        else
        {
            var sb = new StringBuilder();
            if (export is { } saved)
            {
                sb.Append($"截图已保存：{saved.Path}\r\n尺寸 {saved.Width} × {saved.Height}  |  {saved.Format.ToUpperInvariant()}  |  {FormatBytes(saved.FileBytes)}  |  {sw.ElapsedMilliseconds} ms");
                if (hiddenEmbedded) sb.Append("\r\n隐匿水印：已写入（" + (saved.Format == "gif" ? "GIF 注释扩展" : "像素 LSB") + "）");
                string? exportNote = saved.Note;
                if (!string.IsNullOrEmpty(exportNote)) sb.Append("\r\n提示：" + exportNote);
            }
            else sb.Append($"截图完成（未保存）：{draft.Width} × {draft.Height}");
            sb.Append(copied ? "\r\n已复制到剪贴板。" : copyWarning != null ? $"\r\n复制到剪贴板失败：{copyWarning}" : "");
            if (pngBytes != null) sb.Append("\r\nPNG Base64：\r\n" + Convert.ToBase64String(pngBytes));
            Console.WriteLine(sb.ToString());
        }
        return 0;
    }

    private static async Task<int> RunRecord(AppSettings settings, Options o, string? ffmpeg)
    {
        if (string.IsNullOrWhiteSpace(ffmpeg) || !File.Exists(ffmpeg))
            throw new LiteCapException("ffmpeg_missing", "未找到 ffmpeg.exe，请确认其位于程序目录的 ffmpeg 子目录，或设置 LITECAP_FFMPEG。");
        var region = ResolveRegion(settings, o);
        var watermark = ResolveWatermark(settings, o);
        double? duration = null;
        if (o.Get("duration") is { } ds)
        {
            if (!double.TryParse(ds, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) || d <= 0 || d > 86400)
                throw new LiteCapException("invalid_duration", "--duration 必须是大于 0 且不超过 86400 的秒数。");
            duration = d;
        }
        int fps = settings.RecordFps, crf = settings.RecordCrf;
        if (o.Get("fps") is { } fs && (!int.TryParse(fs, out fps) || fps < 5 || fps > 60))
            throw new LiteCapException("invalid_request", "--fps 必须是 5–60 的整数。");
        if (o.Get("crf") is { } cs && (!int.TryParse(cs, out crf) || crf < 12 || crf > 35))
            throw new LiteCapException("invalid_request", "--crf 必须是 12–35 的整数。");
        string? format = o.Get("format");
        if (!string.IsNullOrWhiteSpace(format) && RecordingFormats.Find(format) == null)
            throw new LiteCapException("format_invalid", $"不支持的录屏格式「{format}」。");
        bool includeCursor = !o.Flag("no-cursor") && settings.IncludeCursor;
        string? outputOption = o.Get("output");
        bool autoNamed = string.IsNullOrWhiteSpace(outputOption) || Directory.Exists(outputOption);
        var plan = FileNaming.PlanRecording(outputOption, format, settings.RecordingFormat, settings.RecordingDirectory,
            settings.RecordingPrefix, settings.TimestampFormat, DateTime.Now);

        var options = new RecordingOptions
        {
            Region = region, Watermark = watermark, OutputPath = plan.Path, Format = plan.Format, Fps = fps, Crf = crf,
            IncludeCursor = includeCursor, MatteColor = settings.MatteColor, AssetBaseDirectory = AppContext.BaseDirectory,
            HiddenPayload = watermark is { Hidden: true } && !string.IsNullOrWhiteSpace(watermark.HiddenPayload) ? watermark.HiddenPayload : null,
            FfmpegPath = ffmpeg, AllowOverwrite = !autoNamed
        };
        using var engine = new RecordingEngine(options);
        using var cts = new CancellationTokenSource();
        ConsoleCancelEventHandler cancelHandler = (_, e) => { e.Cancel = true; cts.Cancel(); };
        Console.CancelKeyPress += cancelHandler;
        engine.Start();
        Console.Error.WriteLine($"开始录制 {region.Width}×{region.Height} @ {fps} fps · {plan.Format.ToUpperInvariant()} → {plan.Path}");
        Console.Error.WriteLine(duration.HasValue
            ? $"录制 {duration.Value:0.##} 秒后自动停止；Ctrl+C 可提前结束。"
            : (Console.IsInputRedirected ? "按 Ctrl+C 停止录制。" : "按 Enter 或 Ctrl+C 停止录制。"));

        var stopper = Task.Run(async () =>
        {
            try
            {
                if (duration.HasValue)
                {
                    // Start the requested duration when the first frame has reached the encoder,
                    // so FFmpeg process start-up time does not shorten the recording.
                    await Task.WhenAny(engine.FirstFrameWritten, engine.Completion).ConfigureAwait(false);
                    if (!engine.FirstFrameWritten.IsCompletedSuccessfully || !engine.FirstFrameWritten.Result) return;
                    await Task.Delay(TimeSpan.FromSeconds(duration.Value), cts.Token).ConfigureAwait(false);
                }
                else if (!Console.IsInputRedirected)
                {
                    var lineTask = Task.Run(() => Console.ReadLine());
                    var cancelTask = Task.Delay(Timeout.Infinite, cts.Token);
                    await Task.WhenAny(lineTask, cancelTask).ConfigureAwait(false);
                }
                else await Task.Delay(Timeout.Infinite, cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            try { await engine.StopAsync().ConfigureAwait(false); } catch { }
        });

        RecordingResult result;
        try { result = await engine.Completion.ConfigureAwait(false); }
        finally
        {
            cts.Cancel();
            Console.CancelKeyPress -= cancelHandler;
            try { await Task.WhenAny(stopper, Task.Delay(1500)).ConfigureAwait(false); } catch { }
        }

        if (o.Json)
        {
            WriteJson(new
            {
                ok = true, path = result.Path, format = result.Format, width = result.Width, height = result.Height,
                fps = result.Fps, frames = result.Frames, durationSeconds = Math.Round(result.DurationSeconds, 2),
                fileBytes = result.FileBytes, hiddenEmbedded = result.HiddenEmbedded, transparent = result.Transparent,
                watermarkId = watermark?.Id, regionId = region.Id
            });
        }
        else
        {
            Console.WriteLine($"录屏已保存：{result.Path}\r\n尺寸 {result.Width} × {result.Height} @ {result.Fps} fps  |  {result.Frames} 帧  |  {result.DurationSeconds:0.00} 秒  |  {FormatBytes(result.FileBytes)}");
            if (result.HiddenEmbedded) Console.WriteLine("隐匿水印：已写入容器元数据（comment）。");
            if (result.Transparent) Console.WriteLine("透明形状：已使用支持 Alpha 的格式（" + result.Format.ToUpperInvariant() + "）。");
        }
        return 0;
    }

    private static int RunExtract(AppSettings settings, Options o, string? ffmpeg, string[] args)
    {
        string? path = o.Positionals.FirstOrDefault() ?? o.Get("path");
        if (string.IsNullOrWhiteSpace(path)) throw new LiteCapException("invalid_request", "请在命令后指定要检查的文件路径。");
        var result = WatermarkExtractor.Extract(path, ffmpeg);
        if (o.Json) WriteJson(new { ok = true, found = result.Found, payload = result.Payload, method = result.Method, note = result.Note });
        else
        {
            Console.WriteLine(result.Found ? $"发现隐匿水印（{result.Method}）：\n{result.Payload}" : "未发现隐匿水印。" + (result.Note != null ? "\n" + result.Note : ""));
        }
        return 0;
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return bytes + " B";
        if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
        if (bytes < 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024)).ToString("0.0") + " MB";
        return (bytes / (1024.0 * 1024 * 1024)).ToString("0.00") + " GB";
    }
}
