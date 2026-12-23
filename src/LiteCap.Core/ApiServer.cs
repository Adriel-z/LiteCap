using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LiteCap.Core;

public sealed class ApiHttpRequest
{
    public string Method { get; init; } = "GET";
    public string Path { get; init; } = "/";
    public string Query { get; init; } = "";
    public Dictionary<string, string> Headers { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public string Body { get; init; } = "";

    public string? Header(string name) => Headers.TryGetValue(name, out var v) ? v : null;
}

public sealed class ApiHttpResponse
{
    public int StatusCode { get; init; } = 200;
    public object? Body { get; init; }

    public static ApiHttpResponse Ok(object body) => new() { StatusCode = 200, Body = body };
    public static ApiHttpResponse Json(int status, object body) => new() { StatusCode = status, Body = body };
    public static ApiHttpResponse Error(int status, string code, string message) =>
        new() { StatusCode = status, Body = new { ok = false, error = code, message } };
}

/// <summary>
/// Small loopback-only HTTP/1.1 JSON API server built on TcpListener, so it needs no
/// administrator URL ACL and never listens on an external interface.
/// </summary>
public sealed class ApiServer
{
    private readonly int _requestedPort;
    private readonly string _apiKey;
    private readonly Func<ApiHttpRequest, Task<ApiHttpResponse>> _handler;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private bool _running;

    public int Port { get; private set; }
    public bool IsRunning => _running;
    public string? LastError { get; private set; }
    public event Action<Exception>? UnhandledError;

    public ApiServer(int port, string apiKey, Func<ApiHttpRequest, Task<ApiHttpResponse>> handler)
    {
        _requestedPort = port;
        _apiKey = apiKey ?? "";
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
    }

    public bool Start()
    {
        if (_running) return true;
        LastError = null;
        try
        {
            var listener = new TcpListener(IPAddress.Loopback, _requestedPort);
            listener.Start();
            _listener = listener;
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _running = true;
            _loopTask = Task.Run(() => AcceptLoopAsync(listener, token));
            return true;
        }
        catch (Exception ex) when (ex is SocketException or InvalidOperationException)
        {
            LastError = ex.Message;
            _running = false;
            try { _listener?.Stop(); } catch { }
            _listener = null;
            return false;
        }
    }

    public void Stop()
    {
        _running = false;
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        try { _loopTask?.Wait(2000); } catch { }
        _listener = null;
        _loopTask = null;
        _cts = null;
    }

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(token).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (SocketException) { if (token.IsCancellationRequested) break; continue; }
            _ = Task.Run(() => HandleClientAsync(client, token));
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken serverToken)
    {
        using (client)
        {
            try
            {
                client.NoDelay = true;
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(serverToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                var stream = client.GetStream();
                var parsed = await ReadRequestAsync(stream, timeout.Token).ConfigureAwait(false);
                if (parsed.ErrorResponse != null)
                {
                    await WriteResponseAsync(stream, parsed.ErrorResponse, timeout.Token).ConfigureAwait(false);
                    return;
                }

                var request = parsed.Request!;
                ApiHttpResponse response;
                if (request.Method.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase))
                {
                    response = new ApiHttpResponse { StatusCode = 204, Body = null };
                }
                else if (request.Path.TrimEnd('/') != "/api/v1/health" && !IsAuthorized(request))
                {
                    response = ApiHttpResponse.Error(401, "unauthorized", "缺少或无效的 API Key。请通过 X-API-Key 请求头提供本机设置中的密钥。");
                }
                else
                {
                    try { response = await _handler(request).ConfigureAwait(false); }
                    catch (JsonException)
                    {
                        response = ApiHttpResponse.Error(400, "invalid_json", "请求体不是有效的 JSON。");
                    }
                    catch (LiteCapException ex)
                    {
                        response = ApiHttpResponse.Error(StatusCodeFor(ex.Code), ex.Code, ex.Message);
                    }
                    catch (Exception ex)
                    {
                        try { UnhandledError?.Invoke(ex); } catch { }
                        response = ApiHttpResponse.Error(500, "internal_error", "服务器内部错误：" + ex.Message);
                    }
                }
                await WriteResponseAsync(stream, response, timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (IOException) { }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
        }
    }

    private bool IsAuthorized(ApiHttpRequest request)
    {
        if (_apiKey.Length == 0) return false;
        string? supplied = request.Header("X-API-Key");
        if (string.IsNullOrWhiteSpace(supplied))
        {
            var auth = request.Header("Authorization");
            if (!string.IsNullOrWhiteSpace(auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                supplied = auth[7..].Trim();
        }
        if (string.IsNullOrWhiteSpace(supplied)) return false;
        var a = Encoding.UTF8.GetBytes(supplied.Trim());
        var b = Encoding.UTF8.GetBytes(_apiKey);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    private static int StatusCodeFor(string code) => code switch
    {
        "not_found" => 404,
        "recording_active" or "not_recording" or "busy" or "busy_recording" or "busy_selecting" => 409,
        "ffmpeg_missing" or "ffprobe_missing" or "unavailable" => 503,
        "ffmpeg_failed" or "ffmpeg_timeout" or "export_failed" or "recording_failed" or "capture_failed"
            or "hidden_watermark_failed" or "internal_error" => 500,
        _ => 400
    };

    private sealed record ReadResult(ApiHttpRequest? Request, ApiHttpResponse? ErrorResponse);

    private static async Task<ReadResult> ReadRequestAsync(NetworkStream stream, CancellationToken ct)
    {
        const int maxHeader = 64 * 1024;
        const int maxBody = 1024 * 1024;
        using var received = new MemoryStream();
        var buffer = new byte[8192];
        int headerEnd = -1;
        while (headerEnd < 0)
        {
            if (received.Length > maxHeader)
                return new ReadResult(null, ApiHttpResponse.Error(431, "headers_too_large", "请求头过大。"));
            int n = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false);
            if (n == 0)
                return new ReadResult(null, ApiHttpResponse.Error(400, "invalid_request", "请求不完整。"));
            received.Write(buffer, 0, n);
            headerEnd = FindHeaderEnd(received.GetBuffer(), (int)received.Length);
            if (headerEnd < 0 && received.Length > maxHeader)
                return new ReadResult(null, ApiHttpResponse.Error(431, "headers_too_large", "请求头过大。"));
        }

        var all = received.GetBuffer();
        int total = (int)received.Length;
        string headerText = Encoding.ASCII.GetString(all, 0, headerEnd);
        var lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
        if (lines.Length == 0) return new ReadResult(null, ApiHttpResponse.Error(400, "invalid_request", "请求行缺失。"));
        var first = lines[0].Split(' ');
        if (first.Length < 3) return new ReadResult(null, ApiHttpResponse.Error(400, "invalid_request", "请求行格式错误。"));
        var method = first[0].ToUpperInvariant();
        if (method is not ("GET" or "POST" or "OPTIONS"))
            return new ReadResult(null, ApiHttpResponse.Error(405, "method_not_allowed", "仅支持 GET、POST 与 OPTIONS。"));

        var target = first[1];
        var qIndex = target.IndexOf('?');
        string path = qIndex >= 0 ? target[..qIndex] : target;
        string query = qIndex >= 0 ? target[(qIndex + 1)..] : "";
        try { path = Uri.UnescapeDataString(path); } catch { }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < lines.Length; i++)
        {
            int colon = lines[i].IndexOf(':');
            if (colon <= 0) continue;
            var name = lines[i][..colon].Trim();
            var value = lines[i][(colon + 1)..].Trim();
            if (name.Length == 0) continue;
            headers[name] = headers.TryGetValue(name, out var existing) ? existing + ", " + value : value;
        }

        int contentLength = 0;
        if (headers.TryGetValue("Content-Length", out var clText))
        {
            if (!int.TryParse(clText, out contentLength) || contentLength < 0)
                return new ReadResult(null, ApiHttpResponse.Error(400, "invalid_request", "Content-Length 无效。"));
            if (contentLength > maxBody)
            {
                // Drain a moderately oversized body before answering, otherwise many HTTP clients see a
                // connection reset while uploading and never get to read the 413 response.
                long remaining = contentLength - Math.Max(0, total - (headerEnd + 4));
                if (contentLength <= 8 * 1024 * 1024)
                {
                    while (remaining > 0)
                    {
                        int n = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), ct).ConfigureAwait(false);
                        if (n == 0) break;
                        remaining -= n;
                    }
                }
                return new ReadResult(null, ApiHttpResponse.Error(413, "body_too_large", "请求体超过 1 MB 限制。"));
            }
        }

        int bodyStart = headerEnd + 4;
        int already = Math.Max(0, Math.Min(contentLength, total - bodyStart));
        var body = new byte[contentLength];
        if (already > 0) Buffer.BlockCopy(all, bodyStart, body, 0, already);
        int have = already;
        while (have < contentLength)
        {
            int n = await stream.ReadAsync(body.AsMemory(have, contentLength - have), ct).ConfigureAwait(false);
            if (n == 0) return new ReadResult(null, ApiHttpResponse.Error(400, "invalid_request", "请求体不完整。"));
            have += n;
        }

        return new ReadResult(new ApiHttpRequest
        {
            Method = method,
            Path = path,
            Query = query,
            Headers = headers,
            Body = contentLength > 0 ? Encoding.UTF8.GetString(body) : ""
        }, null);
    }

    private static int FindHeaderEnd(byte[] buffer, int length)
    {
        for (int i = 0; i <= length - 4; i++)
        {
            if (buffer[i] == 13 && buffer[i + 1] == 10 && buffer[i + 2] == 13 && buffer[i + 3] == 10)
                return i;
        }
        return -1;
    }

    private static async Task WriteResponseAsync(NetworkStream stream, ApiHttpResponse response, CancellationToken ct)
    {
        byte[] bodyBytes = Array.Empty<byte>();
        if (response.StatusCode != 204 && response.Body != null)
            bodyBytes = JsonSerializer.SerializeToUtf8Bytes(response.Body, SettingsStore.JsonOptions);

        var sb = new StringBuilder();
        sb.Append("HTTP/1.1 ").Append(response.StatusCode).Append(' ').Append(ReasonPhrase(response.StatusCode)).Append("\r\n");
        if (response.StatusCode != 204)
            sb.Append("Content-Type: application/json; charset=utf-8\r\n");
        sb.Append("Content-Length: ").Append(bodyBytes.Length).Append("\r\n");
        sb.Append("Connection: close\r\n");
        sb.Append("Cache-Control: no-store\r\n");
        sb.Append("X-Content-Type-Options: nosniff\r\n");
        sb.Append("Access-Control-Allow-Origin: *\r\n");
        sb.Append("Access-Control-Allow-Headers: Content-Type, X-API-Key, Authorization\r\n");
        sb.Append("Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n");
        sb.Append("\r\n");
        var head = Encoding.ASCII.GetBytes(sb.ToString());
        await stream.WriteAsync(head.AsMemory(0, head.Length), ct).ConfigureAwait(false);
        if (bodyBytes.Length > 0)
            await stream.WriteAsync(bodyBytes.AsMemory(0, bodyBytes.Length), ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    private static string ReasonPhrase(int code) => code switch
    {
        200 => "OK", 204 => "No Content", 400 => "Bad Request", 401 => "Unauthorized",
        403 => "Forbidden", 404 => "Not Found", 405 => "Method Not Allowed", 409 => "Conflict",
        413 => "Payload Too Large", 415 => "Unsupported Media Type", 431 => "Request Header Fields Too Large",
        500 => "Internal Server Error", 503 => "Service Unavailable", _ => "Response"
    };
}
