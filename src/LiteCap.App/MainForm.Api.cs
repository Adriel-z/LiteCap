using System.Text.Json;
using System.Windows.Forms;
using LiteCap.Core;

namespace LiteCap.App;

internal sealed partial class MainForm
{
    private ApiServer? CreateAndStartApi(int port, string key, out string? error)
    {
        error = null;
        var server = new ApiServer(port, key, request => RunOnUiThreadAsync(() => HandleApiRequestAsync(request)));
        server.UnhandledError += ex => AppLog.Error("API 未处理异常", ex);
        if (!server.Start())
        {
            error = server.LastError ?? "未知错误";
            try { server.Stop(); } catch { }
            return null;
        }
        return server;
    }

    private void StartApiFromSettings()
    {
        _apiServer = null;
        _apiError = null;
        if (!_settings.ApiEnabled) return;
        _apiServer = CreateAndStartApi(_settings.ApiPort, _settings.ApiKey, out var error);
        _apiError = _apiServer == null ? error ?? "未知错误" : null;
    }

    private void RestoreOldApi(AppSettings old)
    {
        _apiServer = null;
        _apiError = null;
        if (!old.ApiEnabled) return;
        _apiServer = CreateAndStartApi(old.ApiPort, old.ApiKey, out var err);
        _apiError = _apiServer == null ? err ?? "未知错误" : null;
    }

    internal bool TryApplyApiSettings(bool enabled, int port, string apiKey, out string error)
    {
        error = "";
        if (port < 1024 || port > 65535) { error = "端口范围应为 1024–65535。"; return false; }
        apiKey = (apiKey ?? "").Trim();
        if (apiKey.Length < 16) { error = "API Key 至少需要 16 个字符。"; return false; }
        if (apiKey.Length > 256) { error = "API Key 请控制在 256 个字符以内。"; return false; }

        var old = _settings;
        _apiServer?.Stop();
        _apiServer = null;
        _apiError = null;

        ApiServer? fresh = null;
        string? startError = null;
        if (enabled)
        {
            fresh = CreateAndStartApi(port, apiKey, out startError);
            if (fresh == null)
            {
                error = $"无法启动 HTTP API（端口 {port}）：{startError ?? "未知错误"}。端口可能被其它程序占用。";
                RestoreOldApi(old);
                return false;
            }
        }

        var candidate = SettingsStore.Clone(old);
        candidate.ApiEnabled = enabled;
        candidate.ApiPort = port;
        candidate.ApiKey = apiKey;
        try
        {
            SettingsStore.Normalize(candidate);
            SettingsStore.Save(candidate);
        }
        catch (Exception ex)
        {
            error = "无法保存 API 设置：" + ex.Message;
            fresh?.Stop();
            RestoreOldApi(old);
            return false;
        }
        _settings = candidate;
        _apiServer = fresh;
        _apiError = enabled ? startError : null;
        RefreshAllPages();
        return true;
    }

    private async Task<T> RunOnUiThreadAsync<T>(Func<Task<T>> action)
    {
        if (IsDisposed || _isShuttingDown) throw new LiteCapException("unavailable", "LiteCap 正在退出或尚未就绪。");
        if (!InvokeRequired) return await action();
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            BeginInvoke(new Action(async () =>
            {
                try { tcs.TrySetResult(await action()); }
                catch (Exception ex) { tcs.TrySetException(ex); }
            }));
        }
        catch (Exception ex) { tcs.TrySetException(new LiteCapException("unavailable", "LiteCap 主窗口不可用：" + ex.Message, ex)); }
        return await tcs.Task;
    }

    private async Task<ApiHttpResponse> HandleApiRequestAsync(ApiHttpRequest request)
    {
        string path = request.Path.TrimEnd('/');
        if (path.Length == 0) path = "/";
        string method = request.Method.ToUpperInvariant();

        switch (method, path)
        {
            case ("GET", "/api/v1/health"):
                return ApiHttpResponse.Ok(new
                {
                    ok = true, name = "LiteCap", version = AppVersion.Version, apiVersion = AppVersion.ApiVersion,
                    recording = _recording != null, platform = "windows"
                });

            case ("GET", "/api/v1/presets"):
                return ApiHttpResponse.Ok(new
                {
                    ok = true,
                    activeRegionId = _settings.ActiveRegionId,
                    activeWatermarkId = _settings.ActiveWatermarkId,
                    regions = _settings.Regions,
                    watermarks = _settings.Watermarks,
                    hotkeys = new { screenshot = _settings.ScreenshotHotkey, recording = _settings.RecordingHotkey },
                    defaults = new
                    {
                        screenshotFormat = _settings.ScreenshotFormat,
                        recordingFormat = _settings.RecordingFormat,
                        fps = _settings.RecordFps,
                        crf = _settings.RecordCrf,
                        includeCursor = _settings.IncludeCursor,
                        outputDirectory = _settings.OutputDirectory,
                        screenshotDirectory = _settings.ScreenshotDirectory,
                        recordingDirectory = _settings.RecordingDirectory
                    },
                    formats = new
                    {
                        images = ImageFormats.All.Select(f => f.Key).ToArray(),
                        recordings = RecordingFormats.All.Select(f => f.Key).ToArray()
                    }
                });

            case ("POST", "/api/v1/screenshot"):
                return await HandleApiScreenshotAsync(request);

            case ("POST", "/api/v1/recording/start"):
                return await HandleApiRecordingStartAsync(request);

            case ("POST", "/api/v1/recording/stop"):
                return await HandleApiRecordingStopAsync();

            case ("GET", "/api/v1/recording/status"):
                return HandleApiRecordingStatus();

            case ("POST", "/api/v1/watermark/extract"):
                return await HandleApiWatermarkExtractAsync(request);

            default:
                if (IsKnownApiPath(path))
                    return ApiHttpResponse.Error(405, "method_not_allowed", $"该端点不支持 {method} 方法。");
                return ApiHttpResponse.Error(404, "not_found", $"未知的 API 端点：{method} {path}。");
        }
    }

    private static bool IsKnownApiPath(string path) => path is
        "/api/v1/health" or "/api/v1/presets" or "/api/v1/screenshot" or "/api/v1/recording/start" or
        "/api/v1/recording/stop" or "/api/v1/recording/status" or "/api/v1/watermark/extract";

    private async Task<ApiHttpResponse> HandleApiScreenshotAsync(ApiHttpRequest request)
    {
        using var doc = ParseJsonBody(request);
        var root = doc.RootElement;
        var region = ResolveApiRegion(root);
        var watermark = ResolveApiWatermark(root);
        bool save = OptBool(root, "save", true);
        bool copy = OptBool(root, "copy", false);
        bool returnBase64 = OptBool(root, "returnBase64", false);
        string? format = OptString(root, "format");
        string? outputPath = OptString(root, "outputPath");
        if (!string.IsNullOrWhiteSpace(format) && ImageFormats.Find(format) == null)
            throw new LiteCapException("format_invalid", $"不支持的图片格式「{format}」。");
        if (!string.IsNullOrWhiteSpace(outputPath) && !save)
            throw new LiteCapException("invalid_request", "指定 outputPath 时 save 必须为 true。");
        if (!string.IsNullOrWhiteSpace(outputPath)) outputPath = SafeFullPath(outputPath!, "outputPath");

        var shot = new ShotRequest
        {
            Region = region, Watermark = watermark, Save = save, Copy = copy, Format = format,
            OutputPath = outputPath, ReturnBase64 = returnBase64, IsUi = false, CountdownSeconds = 0
        };
        var result = await ExecuteShotAsync(shot);
        if (result == null) throw new LiteCapException("capture_failed", "未能生成截图。");
        return ApiHttpResponse.Ok(new
        {
            ok = true, saved = result.Saved, path = result.Path, format = result.Format,
            width = result.Width, height = result.Height, copied = result.Copied, copyWarning = result.CopyWarning,
            hiddenEmbedded = result.HiddenEmbedded, note = result.Note, bytes = result.FileBytes,
            capturedAt = result.CapturedAt.ToString("o"), durationMs = result.DurationMs,
            base64 = result.PngBytes != null ? Convert.ToBase64String(result.PngBytes) : null
        });
    }

    private async Task<ApiHttpResponse> HandleApiRecordingStartAsync(ApiHttpRequest request)
    {
        if (_recording != null) throw new LiteCapException("recording_active", "当前已有录屏正在进行，请先停止。");
        using var doc = ParseJsonBody(request);
        var root = doc.RootElement;
        var region = ResolveApiRegion(root);
        var watermark = ResolveApiWatermark(root);
        string? format = OptString(root, "format");
        if (!string.IsNullOrWhiteSpace(format) && RecordingFormats.Find(format) == null)
            throw new LiteCapException("format_invalid", $"不支持的录屏格式「{format}」。");
        double fpsD = OptNumber(root, "fps", _settings.RecordFps) ?? _settings.RecordFps;
        if (fpsD < 5 || fpsD > 60 || Math.Abs(fpsD - Math.Round(fpsD)) > 0.001) throw new LiteCapException("invalid_request", "fps 必须是 5–60 的整数。");
        double crfD = OptNumber(root, "crf", _settings.RecordCrf) ?? _settings.RecordCrf;
        if (crfD < 12 || crfD > 35 || Math.Abs(crfD - Math.Round(crfD)) > 0.001) throw new LiteCapException("invalid_request", "crf 必须是 12–35 的整数。");
        bool cursor = OptBool(root, "includeCursor", _settings.IncludeCursor);
        string? outputPath = OptString(root, "outputPath");
        if (!string.IsNullOrWhiteSpace(outputPath)) outputPath = SafeFullPath(outputPath!, "outputPath");
        double? duration = OptNumberOrNull(root, "durationSeconds");
        if (duration.HasValue && (duration <= 0 || duration > 86400))
            throw new LiteCapException("invalid_duration", "durationSeconds 必须大于 0 且不超过 86400。");

        var req = new RecordingRequest
        {
            Region = region, Watermark = watermark, Format = format ?? _settings.RecordingFormat,
            Fps = (int)Math.Round(fpsD), Crf = (int)Math.Round(crfD), IncludeCursor = cursor,
            OutputPath = outputPath, DurationSeconds = duration, IsUi = false, CountdownSeconds = 0
        };
        var session = await StartRecordingAsync(req);
        if (session == null) throw new LiteCapException("recording_failed", "未能开始录屏。");
        return ApiHttpResponse.Ok(new
        {
            ok = true, recording = true, path = session.Path, format = session.Format, width = session.Width,
            height = session.Height, fps = session.Fps, startedAt = session.StartedAt.ToString("o"),
            durationSeconds = duration
        });
    }

    private async Task<ApiHttpResponse> HandleApiRecordingStopAsync()
    {
        var session = _recording;
        if (session == null) throw new LiteCapException("not_recording", "当前没有正在进行的录屏。");
        var outcome = await StopSessionAndWaitAsync(session);
        if (!outcome.Ok) throw new LiteCapException(outcome.ErrorCode ?? "recording_failed", outcome.ErrorMessage ?? "录屏失败。");
        var r = outcome.Result!;
        return ApiHttpResponse.Ok(new
        {
            ok = true, path = r.Path, format = r.Format, width = r.Width, height = r.Height, fps = r.Fps,
            frames = r.Frames, durationSeconds = r.DurationSeconds, fileBytes = r.FileBytes,
            hiddenEmbedded = r.HiddenEmbedded, transparent = r.Transparent
        });
    }

    private ApiHttpResponse HandleApiRecordingStatus()
    {
        var session = _recording;
        if (session == null) return ApiHttpResponse.Ok(new { ok = true, recording = false });
        var stats = session.Engine.GetStats();
        return ApiHttpResponse.Ok(new
        {
            ok = true, recording = true, elapsedMs = (long)session.Clock.Elapsed.TotalMilliseconds,
            elapsedSeconds = Math.Round(session.Clock.Elapsed.TotalSeconds, 2), frames = stats.WrittenFrames,
            capturedFrames = stats.CapturedFrames, width = session.Width, height = session.Height, fps = session.Fps,
            format = session.Format, path = session.Path, startedAt = session.StartedAt.ToString("o")
        });
    }

    private async Task<ApiHttpResponse> HandleApiWatermarkExtractAsync(ApiHttpRequest request)
    {
        using var doc = ParseJsonBody(request);
        var root = doc.RootElement;
        string path = OptString(root, "path") ?? throw new LiteCapException("invalid_request", "缺少必填字段 path。");
        var result = await Task.Run(() => WatermarkExtractor.Extract(path, _ffmpegPath));
        return ApiHttpResponse.Ok(new { ok = true, found = result.Found, payload = result.Payload, method = result.Method, note = result.Note });
    }

    private RegionPreset ResolveApiRegion(JsonElement root)
    {
        string? id = OptString(root, "regionId");
        RegionPreset? region = string.IsNullOrWhiteSpace(id)
            ? _settings.FindRegion(_settings.ActiveRegionId)
            : _settings.FindRegion(id);
        if (region == null)
            throw new LiteCapException("not_found", $"找不到区域预设「{id}」。可调用 GET /api/v1/presets 查看可用 ID。");
        return region.Clone();
    }

    private WatermarkPreset? ResolveApiWatermark(JsonElement root)
    {
        if (!TryApiProperty(root, "watermarkId", out var value) || value.ValueKind == JsonValueKind.Null)
            return _settings.FindWatermark(_settings.ActiveWatermarkId)?.Clone();
        if (value.ValueKind != JsonValueKind.String)
            throw new LiteCapException("invalid_request", "字段 watermarkId 必须是字符串、null 或省略。");
        var id = (value.GetString() ?? "").Trim();
        if (id.Length == 0 || id.Equals("none", StringComparison.OrdinalIgnoreCase) || id.Equals("off", StringComparison.OrdinalIgnoreCase))
            return null;
        var wm = _settings.FindWatermark(id) ?? throw new LiteCapException("not_found", $"找不到水印预设「{id}」。");
        return wm.Clone();
    }

    private static string SafeFullPath(string path, string field)
    {
        try { return Path.GetFullPath(path.Trim()); }
        catch (Exception ex) { throw new LiteCapException("invalid_path", $"字段 {field} 的路径无效：{ex.Message}", ex); }
    }

    private static JsonDocument ParseJsonBody(ApiHttpRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Body)) return JsonDocument.Parse("{}");
        var doc = JsonDocument.Parse(request.Body);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
        {
            doc.Dispose();
            throw new LiteCapException("invalid_request", "请求体必须是 JSON 对象。");
        }
        return doc;
    }

    private static bool TryApiProperty(JsonElement root, string name, out JsonElement value)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty(name, out value)) return true;
            foreach (var p in root.EnumerateObject())
            {
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = p.Value;
                    return true;
                }
            }
        }
        value = default;
        return false;
    }

    private static string? OptString(JsonElement root, string name)
    {
        if (!TryApiProperty(root, name, out var v) || v.ValueKind == JsonValueKind.Null) return null;
        if (v.ValueKind != JsonValueKind.String)
            throw new LiteCapException("invalid_request", $"字段 {name} 必须是字符串或 null。");
        return v.GetString();
    }

    private static bool OptBool(JsonElement root, string name, bool fallback)
    {
        if (!TryApiProperty(root, name, out var v) || v.ValueKind == JsonValueKind.Null) return fallback;
        if (v.ValueKind == JsonValueKind.True) return true;
        if (v.ValueKind == JsonValueKind.False) return false;
        throw new LiteCapException("invalid_request", $"字段 {name} 必须是 true 或 false。");
    }

    private static double? OptNumber(JsonElement root, string name, double? fallback)
    {
        if (!TryApiProperty(root, name, out var v) || v.ValueKind == JsonValueKind.Null) return fallback;
        if (v.ValueKind != JsonValueKind.Number || !v.TryGetDouble(out var d) || double.IsNaN(d) || double.IsInfinity(d))
            throw new LiteCapException("invalid_request", $"字段 {name} 必须是数字。");
        return d;
    }

    private static double? OptNumberOrNull(JsonElement root, string name) => OptNumber(root, name, null);
}
