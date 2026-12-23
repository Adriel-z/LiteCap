using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LiteCap.Core;

public static class FfmpegLocator
{
    public static string? Locate(string? baseDirectory = null, string? explicitPath = null)
    {
        baseDirectory ??= AppContext.BaseDirectory;
        var candidates = new List<string>();

        void AddFile(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            candidates.Add(path);
        }
        void AddDir(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return;
            AddFile(Path.Combine(dir, "ffmpeg.exe"));
        }

        var overrideValue = explicitPath;
        if (string.IsNullOrWhiteSpace(overrideValue))
            overrideValue = Environment.GetEnvironmentVariable("LITECAP_FFMPEG");
        if (!string.IsNullOrWhiteSpace(overrideValue))
        {
            if (Directory.Exists(overrideValue)) AddDir(overrideValue);
            else AddFile(overrideValue);
        }

        try
        {
            AddDir(Path.Combine(baseDirectory, "ffmpeg"));
            AddDir(Path.Combine(baseDirectory, "vendor", "ffmpeg"));
            AddFile(Path.Combine(baseDirectory, "ffmpeg.exe"));
            AddDir(Path.Combine(baseDirectory, "tools", "ffmpeg"));

            var dir = new DirectoryInfo(baseDirectory);
            for (int i = 0; i < 7 && dir != null; i++, dir = dir.Parent)
            {
                AddDir(Path.Combine(dir.FullName, "vendor", "ffmpeg"));
                AddDir(Path.Combine(dir.FullName, "ffmpeg"));
            }
        }
        catch { /* malformed base dir: keep searching */ }

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var part in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var p = part.Trim().Trim('"');
            if (p.Length > 0) AddDir(p);
        }

        foreach (var c in candidates)
        {
            try
            {
                if (File.Exists(c)) return Path.GetFullPath(c);
            }
            catch { /* ignore invalid path */ }
        }
        return null;
    }

    public static string? LocateFfprobe(string? ffmpegPath)
    {
        if (!string.IsNullOrWhiteSpace(ffmpegPath))
        {
            try
            {
                var sibling = Path.Combine(Path.GetDirectoryName(ffmpegPath) ?? "", "ffprobe.exe");
                if (File.Exists(sibling)) return Path.GetFullPath(sibling);
            }
            catch { }
        }
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var part in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(part.Trim().Trim('"'), "ffprobe.exe");
                if (File.Exists(candidate)) return Path.GetFullPath(candidate);
            }
            catch { }
        }
        return null;
    }
}

public static class FfmpegRunner
{
    public static async Task<(int ExitCode, string StdOut, string StdErr)> RunAsync(string executable,
        IEnumerable<string> args, CancellationToken cancellationToken = default, int timeoutMilliseconds = 180000)
    {
        var psi = new ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var process = new Process { StartInfo = psi };
        try { process.Start(); }
        catch (Exception ex) { throw new LiteCapException("ffmpeg_failed", "无法启动 FFmpeg：" + ex.Message, ex); }

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(Math.Max(1000, timeoutMilliseconds));
        bool timedOut = false;
        try { await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            timedOut = true;
            try { process.Kill(true); } catch { }
            try { await process.WaitForExitAsync().ConfigureAwait(false); } catch { }
        }
        string stdout = await stdoutTask.ConfigureAwait(false);
        string stderr = await stderrTask.ConfigureAwait(false);
        if (timedOut)
            throw new LiteCapException("ffmpeg_timeout", "FFmpeg 处理超时，任务已终止。");
        return (process.ExitCode, stdout, stderr);
    }

    public static (int ExitCode, string StdOut, string StdErr) Run(string executable, IEnumerable<string> args,
        int timeoutMilliseconds = 180000) =>
        RunAsync(executable, args, default, timeoutMilliseconds).GetAwaiter().GetResult();
}

public sealed class RecordingOptions
{
    public RegionPreset Region { get; set; } = new();
    public WatermarkPreset? Watermark { get; set; }
    public required string OutputPath { get; set; }
    public string Format { get; set; } = "mp4";
    public int Fps { get; set; } = 30;
    public int Crf { get; set; } = 18;
    public bool IncludeCursor { get; set; }
    public Color MatteColor { get; set; } = Color.FromArgb(16, 24, 40);
    public string AssetBaseDirectory { get; set; } = AppContext.BaseDirectory;
    public string? HiddenPayload { get; set; }
    public double? DurationSeconds { get; set; }
    public string? FfmpegPath { get; set; }
    /// <summary>False for automatically generated names so concurrent processes never overwrite each other.</summary>
    public bool AllowOverwrite { get; set; } = true;
}

public sealed record RecordingCommandPlan(string Format, bool Transparent, bool HiddenEmbedded, IReadOnlyList<string> Args);

public static class RecordingCommandBuilder
{
    public static RecordingCommandPlan Build(RecordingOptions options, string? outputOverride = null)
    {
        var format = RecordingFormats.Find(options.Format)
                     ?? throw new LiteCapException("format_invalid", $"不支持的录屏格式「{options.Format}」。");
        int w = options.Region.Width, h = options.Region.Height;
        if (w < 1 || h < 1) throw new LiteCapException("region_invalid", "录制区域尺寸无效。");
        int fps = Math.Clamp(options.Fps, 5, 60);
        int crf = Math.Clamp(options.Crf, 12, 35);
        bool hasMask = ShapeGeometry.HasMask(options.Region);
        bool transparent = format.SupportsAlpha && hasMask;
        bool hasHidden = !string.IsNullOrWhiteSpace(options.HiddenPayload) && format.SupportsHidden;

        var args = new List<string>
        {
            "-y", "-hide_banner", "-loglevel", "error", "-nostats",
            "-f", "rawvideo", "-use_wallclock_as_timestamps", "1",
            "-pix_fmt", "bgra", "-video_size", $"{w}x{h}", "-framerate", fps.ToString(),
            "-i", "-", "-an"
        };

        switch (format.Key)
        {
            case "mp4":
            case "mkv":
            case "mov":
                args.AddRange(new[]
                {
                    "-c:v", "libx264", "-preset", "ultrafast", "-crf", crf.ToString(),
                    "-pix_fmt", "yuv420p"
                });
                if (format.Key is "mp4" or "mov") args.AddRange(new[] { "-movflags", "+faststart" });
                break;

            case "webm":
                args.AddRange(new[]
                {
                    "-c:v", "libvpx-vp9", "-deadline", "realtime", "-cpu-used", "7", "-row-mt", "1",
                    "-b:v", "0", "-crf", "32", "-auto-alt-ref", "0",
                    "-pix_fmt", transparent ? "yuva420p" : "yuv420p"
                });
                break;

            case "gif":
                args.AddRange(new[]
                {
                    "-filter_complex", transparent
                        ? "[0:v]split[s0][s1];[s0]palettegen=max_colors=255:reserve_transparent=1:stats_mode=single[p];[s1][p]paletteuse=new=1:dither=bayer:bayer_scale=3:alpha_threshold=128"
                        : "[0:v]split[s0][s1];[s0]palettegen=max_colors=256:reserve_transparent=0:stats_mode=single[p];[s1][p]paletteuse=new=1:dither=bayer:bayer_scale=3",
                    "-loop", "0"
                });
                break;
        }

        if (hasHidden)
            args.AddRange(new[] { "-metadata", "comment=" + HiddenWatermark.EncodeMetadata(options.HiddenPayload!) });

        // Keep the real timeline even when this machine cannot capture at the target cadence.
        args.AddRange(new[] { "-fps_mode", "vfr" });
        args.Add(outputOverride ?? options.OutputPath);
        return new RecordingCommandPlan(format.Key, transparent, hasHidden, args);
    }
}

public sealed class RecordingEngine : IDisposable
{
    private readonly RecordingOptions _options;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _gate = new();
    private Task<RecordingResult>? _completion;
    private long _startTimestamp;
    private long _firstFrameTimestamp;
    private long _capturedFrames;
    private long _writtenFrames;
    private readonly TaskCompletionSource<bool> _firstFrameWritten =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private string _ffmpegPath = "";
    private bool _disposed;

    public string OutputPath => _options.OutputPath;
    public string Format => _options.Format;
    public int Width => _options.Region.Width;
    public int Height => _options.Region.Height;
    public int Fps => _options.Fps;
    public Task<RecordingResult> Completion => _completion ?? throw new InvalidOperationException("录制尚未启动。");

    /// <summary>Completes with true after the first frame has been accepted by FFmpeg.</summary>
    public Task<bool> FirstFrameWritten => _firstFrameWritten.Task;

    public RecordingEngine(RecordingOptions options)
    {
        if (options == null) throw new ArgumentNullException(nameof(options));
        if (options.Region.Width < 2 || options.Region.Height < 2)
            throw new LiteCapException("region_invalid", "录制区域宽高至少需要 2 像素。");
        if (options.DurationSeconds.HasValue && (options.DurationSeconds <= 0 || options.DurationSeconds > 86400))
            throw new LiteCapException("invalid_duration", "录制时长必须大于 0 且不超过 86400 秒。");
        if (!ShapeGeometry.IsInside(options.Region.Bounds, ShapeGeometry.VirtualDesktopBounds()))
            throw new LiteCapException("region_out_of_bounds",
                $"区域「{options.Region.Name}」超出当前桌面范围，请重新框选或编辑区域。");
        _ffmpegPath = FfmpegLocator.Locate(AppContext.BaseDirectory, options.FfmpegPath)
                      ?? throw new LiteCapException("ffmpeg_missing",
                          "未找到 FFmpeg。请确认程序目录下存在 ffmpeg\\ffmpeg.exe，或在设置中指定 FFmpeg 路径。");
        _options = CloneOptions(options);
        // 4:2:0 codecs cannot encode odd frame dimensions; crop one pixel from the right/bottom.
        _options.Region = RecordingGeometry.PrepareRegion(options.Region, options.Format);
    }

    private static RecordingOptions CloneOptions(RecordingOptions o) => new()
    {
        Region = o.Region.Clone(), Watermark = o.Watermark?.Clone(), OutputPath = o.OutputPath, Format = o.Format,
        Fps = o.Fps, Crf = o.Crf, IncludeCursor = o.IncludeCursor, MatteColor = o.MatteColor,
        AssetBaseDirectory = o.AssetBaseDirectory, HiddenPayload = o.HiddenPayload,
        DurationSeconds = o.DurationSeconds, FfmpegPath = o.FfmpegPath, AllowOverwrite = o.AllowOverwrite
    };

    public void Start()
    {
        lock (_gate)
        {
            if (_completion != null) throw new InvalidOperationException("录制已经启动。");
            _completion = Task.Run(RunAsync);
        }
    }

    public async Task<RecordingResult> StopAsync()
    {
        _cts.Cancel();
        var task = _completion ?? throw new InvalidOperationException("录制尚未启动。");
        return await task.ConfigureAwait(false);
    }

    public RecordingStats GetStats()
    {
        long start = Interlocked.Read(ref _startTimestamp);
        double elapsed = start == 0 ? 0 : Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        return new RecordingStats
        {
            CapturedFrames = Interlocked.Read(ref _capturedFrames),
            WrittenFrames = Interlocked.Read(ref _writtenFrames),
            DroppedFrames = 0,
            ElapsedMilliseconds = elapsed
        };
    }

    private async Task<RecordingResult> RunAsync()
    {
        try { return await RunCoreAsync().ConfigureAwait(false); }
        finally
        {
            _firstFrameWritten.TrySetResult(false);
            _startTimestamp = 0;
        }
    }

    private async Task<RecordingResult> RunCoreAsync()
    {
        string finalOutputPath = _options.OutputPath;
        string dir;
        try
        {
            dir = Path.GetDirectoryName(Path.GetFullPath(finalOutputPath)) ?? Directory.GetCurrentDirectory();
            Directory.CreateDirectory(dir);
        }
        catch (Exception ex) { throw new LiteCapException("io_error", "无法创建录制输出目录：" + ex.Message, ex); }
        string tempOutputPath = Path.Combine(dir, "." + Path.GetFileNameWithoutExtension(finalOutputPath) +
                                                   ".litecap-" + Guid.NewGuid().ToString("N")[..8] + Path.GetExtension(finalOutputPath));
        var plan = RecordingCommandBuilder.Build(_options, tempOutputPath);

        using var overlay = CompiledWatermark.Compile(_options.Watermark, Width, Height,
            _options.AssetBaseDirectory, DateTime.Now);
        using var composer = new FrameComposer(_options.Region, overlay, plan.Transparent, _options.MatteColor);
        Process? process = null;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = _ffmpegPath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardError = true,
                RedirectStandardOutput = false
            };
            foreach (var a in plan.Args) psi.ArgumentList.Add(a);

            process = new Process { StartInfo = psi };
            try { process.Start(); }
            catch (Exception ex) { throw new LiteCapException("ffmpeg_failed", "无法启动 FFmpeg：" + ex.Message, ex); }

            Interlocked.Exchange(ref _startTimestamp, Stopwatch.GetTimestamp());
            var stderrTask = process.StandardError.ReadToEndAsync();
            var input = process.StandardInput.BaseStream;
            int w = Width, h = Height;
            var buffer = new byte[checked(w * h * 4)];
            int fps = Math.Clamp(_options.Fps, 5, 60);
            double frameMs = 1000.0 / fps;
            var sw = Stopwatch.StartNew();
            long frameIndex = 0;
            bool pipeBroken = false;

            while (!_cts.IsCancellationRequested)
            {
                if (DurationReached()) break;

                double waitMs = frameIndex * frameMs - sw.Elapsed.TotalMilliseconds;
                if (waitMs > 1.0)
                    await Task.Delay((int)Math.Floor(waitMs), CancellationToken.None).ConfigureAwait(false);

                if (_cts.IsCancellationRequested) break;
                if (DurationReached()) break;

                ScreenCapture.CaptureInto(composer.Source, _options.Region.Bounds, _options.IncludeCursor);
                Interlocked.Increment(ref _capturedFrames);
                var now = DateTime.Now;

                Bitmap bitmap;
                if (composer.CanUseCaptureDirectly)
                {
                    bitmap = composer.Source;
                }
                else
                {
                    composer.Compose(now);
                    bitmap = composer.Destination;
                }

                CopyBitmapBytes(bitmap, buffer);
                try
                {
                    await input.WriteAsync(buffer.AsMemory(0, buffer.Length), CancellationToken.None).ConfigureAwait(false);
                    await input.FlushAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (IOException)
                {
                    pipeBroken = true;
                    break;
                }
                Interlocked.Increment(ref _writtenFrames);
                if (Interlocked.CompareExchange(ref _firstFrameTimestamp, Stopwatch.GetTimestamp(), 0) == 0)
                {
                    _firstFrameWritten.TrySetResult(true);
                    Interlocked.Exchange(ref _startTimestamp, Stopwatch.GetTimestamp());
                    sw.Restart();
                    frameIndex = 1;
                }
                else frameIndex++;
            }

            try { await input.FlushAsync(CancellationToken.None).ConfigureAwait(false); } catch { }
            try { input.Close(); } catch { }
            long loopEndTimestamp = Stopwatch.GetTimestamp();

            bool exitTimedOut = false;
            using (var exitCts = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
            {
                try { await process.WaitForExitAsync(exitCts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException)
                {
                    exitTimedOut = true;
                    try { process.Kill(true); } catch { }
                    try { await process.WaitForExitAsync().ConfigureAwait(false); } catch { }
                }
            }
            string stderr = await stderrTask.ConfigureAwait(false);
            long written = Interlocked.Read(ref _writtenFrames);
            long firstFrame = Interlocked.Read(ref _firstFrameTimestamp);
            double actualDuration = firstFrame != 0
                ? Math.Max(1.0 / fps, Stopwatch.GetElapsedTime(firstFrame, loopEndTimestamp).TotalSeconds)
                : written / (double)fps;

            if (exitTimedOut)
                throw new LiteCapException("ffmpeg_timeout", "FFmpeg 封装超时，录制未能正常完成。");
            if (process.ExitCode != 0 || pipeBroken || written == 0)
            {
                var detail = Tail(stderr, 1200);
                throw new LiteCapException("ffmpeg_failed",
                    $"FFmpeg 编码失败（退出码 {process.ExitCode}）：{(detail.Length > 0 ? detail : "没有可用的错误输出")}");
            }
            if (!File.Exists(tempOutputPath) || new FileInfo(tempOutputPath).Length == 0)
                throw new LiteCapException("ffmpeg_failed", "FFmpeg 未生成有效的录制文件。");

            bool hiddenEmbedded = plan.HiddenEmbedded;
            if (hiddenEmbedded && plan.Format == "gif" && !string.IsNullOrWhiteSpace(_options.HiddenPayload))
            {
                hiddenEmbedded = GifComment.AppendComment(tempOutputPath, HiddenWatermark.EncodeMetadata(_options.HiddenPayload!));
                if (!hiddenEmbedded)
                    throw new LiteCapException("hidden_watermark_failed", "录屏已生成，但未能写入 GIF 注释水印。");
            }

            string actualOutputPath = finalOutputPath;
            try
            {
                if (_options.AllowOverwrite)
                {
                    File.Move(tempOutputPath, finalOutputPath, true);
                }
                else
                {
                    for (int n = 1; ; n++)
                    {
                        var candidate = n == 1 ? finalOutputPath : FileNaming.SiblingCandidate(finalOutputPath, n);
                        try { File.Move(tempOutputPath, candidate, false); actualOutputPath = candidate; break; }
                        catch (IOException) when (File.Exists(candidate)) { /* name taken since planning */ }
                    }
                }
            }
            catch (Exception ex)
            {
                throw new LiteCapException("io_error", "无法写入录制文件（目标文件可能正被其它程序占用）：" + ex.Message, ex);
            }

            return new RecordingResult
            {
                Path = Path.GetFullPath(actualOutputPath),
                Format = plan.Format,
                Width = w,
                Height = h,
                Fps = fps,
                Frames = written,
                DurationSeconds = actualDuration,
                FileBytes = new FileInfo(actualOutputPath).Length,
                HiddenEmbedded = hiddenEmbedded,
                Transparent = plan.Transparent
            };
        }
        finally
        {
            _firstFrameWritten.TrySetResult(false);
            try { if (process != null) { if (!process.HasExited) { try { process.Kill(true); } catch { } } process.Dispose(); } }
            catch { }
            try { if (File.Exists(tempOutputPath)) File.Delete(tempOutputPath); } catch { }
            _startTimestamp = 0;
        }
    }

    private bool DurationReached()
    {
        if (!_options.DurationSeconds.HasValue) return false;
        long first = Interlocked.Read(ref _firstFrameTimestamp);
        if (first == 0) return false;
        return Stopwatch.GetElapsedTime(first).TotalSeconds >= _options.DurationSeconds.Value;
    }

    private static void CopyBitmapBytes(Bitmap bitmap, byte[] buffer)
    {
        int w = bitmap.Width, h = bitmap.Height;
        int rowBytes = checked(w * 4);
        var lockFormat = bitmap.PixelFormat == PixelFormat.Format32bppRgb
            ? PixelFormat.Format32bppRgb
            : PixelFormat.Format32bppArgb;
        var bd = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, lockFormat);
        try
        {
            if (bd.Stride == rowBytes)
            {
                Marshal.Copy(bd.Scan0, buffer, 0, rowBytes * h);
            }
            else
            {
                for (int y = 0; y < h; y++)
                    Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), buffer, y * rowBytes, rowBytes);
            }
        }
        finally { bitmap.UnlockBits(bd); }
    }

    private static string Tail(string text, int maxLength)
    {
        if (string.IsNullOrEmpty(text)) return "";
        text = text.Trim();
        return text.Length <= maxLength ? text : text[^maxLength..];
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _cts.Cancel(); } catch { }
        _cts.Dispose();
    }
}
