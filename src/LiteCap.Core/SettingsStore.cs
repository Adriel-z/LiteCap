using System.Drawing;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Forms;

namespace LiteCap.Core;

public static class SettingsStore
{
    public static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();
    public static string? LastLoadWarning { get; private set; }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var o = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };
        o.Converters.Add(new JsonStringEnumConverter());
        return o;
    }

    public static string ResolveDataDirectory(string? explicitDataDir = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitDataDir)) return Path.GetFullPath(explicitDataDir);
        var env = Environment.GetEnvironmentVariable("LITECAP_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(env)) return Path.GetFullPath(env);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local)) local = AppContext.BaseDirectory;
        return Path.Combine(local, "LiteCap");
    }

    public static string SettingsPath(string? dataDir = null) =>
        Path.Combine(ResolveDataDirectory(dataDir), "settings.json");

    public static string GenerateApiKey() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    public static AppSettings Clone(AppSettings settings) =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings, JsonOptions), JsonOptions)
        ?? new AppSettings();

    public static AppSettings CreateDefault()
    {
        Rectangle primary;
        try { primary = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080); }
        catch { primary = new Rectangle(0, 0, 1920, 1080); }

        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (string.IsNullOrWhiteSpace(pictures))
            pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");

        var s = new AppSettings
        {
            OutputDirectory = Path.Combine(pictures, "LiteCap"),
            Regions = DefaultPresets.CreateRegions(primary),
            Watermarks = DefaultPresets.CreateWatermarks(),
            ActiveRegionId = "primary",
            ActiveWatermarkId = "",
            ApiKey = GenerateApiKey()
        };
        Normalize(s);
        return s;
    }

    public static AppSettings Load(string? dataDir = null)
    {
        LastLoadWarning = null;
        var dir = ResolveDataDirectory(dataDir);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "settings.json");
        if (!File.Exists(path))
        {
            var fresh = CreateDefault();
            Normalize(fresh);
            return fresh;
        }

        // I/O and permission errors must propagate: treating them as "corrupt settings" and returning
        // defaults would let the next Save overwrite the user's real presets and API key.
        var json = File.ReadAllText(path, Encoding.UTF8);
        AppSettings s;
        try
        {
            s = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            Normalize(s);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            var backup = UniqueBackupPath(dir);
            try { File.Move(path, backup); }
            catch (Exception moveEx)
            {
                throw new IOException("设置文件无法解析，且无法备份原文件；已停止加载以避免覆盖原设置：" + moveEx.Message, moveEx);
            }
            LastLoadWarning = "设置文件无法解析，已恢复默认设置。原始文件已备份" +
                              "为 " + Path.GetFileName(backup) + "。 (" + ex.Message + ")";
            var fresh = CreateDefault();
            Normalize(fresh);
            return fresh;
        }
        return s;
    }

    private static string UniqueBackupPath(string dir)
    {
        for (int i = 0; i < 100; i++)
        {
            var name = "settings.broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + (i == 0 ? "" : "-" + i) + ".json";
            var candidate = Path.Combine(dir, name);
            if (!File.Exists(candidate)) return candidate;
            Thread.Sleep(2);
        }
        return Path.Combine(dir, "settings.broken-" + Guid.NewGuid().ToString("N")[..8] + ".json");
    }

    public static void Save(AppSettings settings, string? dataDir = null)
    {
        Normalize(settings);
        var dir = ResolveDataDirectory(dataDir);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "settings.json");
        var tmp = path + ".tmp";
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(tmp, json, new UTF8Encoding(false));
        File.Move(tmp, path, true);
    }

    public static void Normalize(AppSettings s)
    {
        if (s.SchemaVersion <= 0) s.SchemaVersion = 1;

        var defaultDir = Path.Combine(
            string.IsNullOrWhiteSpace(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures))
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures")
                : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "LiteCap");
        if (string.IsNullOrWhiteSpace(s.OutputDirectory))
            s.OutputDirectory = defaultDir;
        try { s.OutputDirectory = Path.GetFullPath(s.OutputDirectory); }
        catch { s.OutputDirectory = defaultDir; }

        s.ScreenshotFormat = ImageFormats.Normalize(s.ScreenshotFormat) ?? "png";
        s.RecordingFormat = RecordingFormats.Normalize(s.RecordingFormat) ?? "mp4";
        if (s.RecordFps < 5 || s.RecordFps > 60) s.RecordFps = 30;
        if (s.RecordCrf < 12 || s.RecordCrf > 35) s.RecordCrf = 18;
        if (s.ScreenshotCountdownSeconds < 0 || s.ScreenshotCountdownSeconds > 10) s.ScreenshotCountdownSeconds = 0;

        s.ScreenshotHotkey = HotkeyGesture.TryParse(s.ScreenshotHotkey, out _) ? s.ScreenshotHotkey.Trim() : "F1";
        s.RecordingHotkey = HotkeyGesture.TryParse(s.RecordingHotkey, out _) ? s.RecordingHotkey.Trim() : "F2";
        if (SameHotkey(s.ScreenshotHotkey, s.RecordingHotkey)) s.RecordingHotkey = "F2";
        if (SameHotkey(s.ScreenshotHotkey, s.RecordingHotkey)) s.RecordingHotkey = "Ctrl+Alt+R";

        s.ScreenshotPrefix = SanitizePrefix(s.ScreenshotPrefix, "shot");
        s.RecordingPrefix = SanitizePrefix(s.RecordingPrefix, "rec");
        var ts = (s.TimestampFormat ?? "").Trim();
        if (ts.Length == 0) ts = "yyyyMMdd_HHmmss";
        try { _ = DateTime.Now.ToString(ts); }
        catch { ts = "yyyyMMdd_HHmmss"; }
        if (ts.Length > 60) ts = ts[..60];
        s.TimestampFormat = ts;

        if (!TryNormalizeColor(s.ShapeMatteColor, out var matte)) matte = "#101828";
        s.ShapeMatteColor = matte;

        if (s.ApiPort < 1024 || s.ApiPort > 65535) s.ApiPort = 37621;
        if (string.IsNullOrWhiteSpace(s.ApiKey) || s.ApiKey.Length < 16) s.ApiKey = GenerateApiKey();
        s.ApiKey = s.ApiKey.Trim();

        var regions = (s.Regions ?? new List<RegionPreset>()).Where(r => r is not null).ToList();
        if (regions.Count == 0)
            regions = DefaultPresets.CreateRegions(SafePrimaryBounds());
        var usedRegionIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var normalizedRegions = new List<RegionPreset>();
        foreach (var r in regions)
        {
            if (r.Width < 2 || r.Height < 2) continue;
            if (r.Width > 100000) r.Width = 100000;
            if (r.Height > 100000) r.Height = 100000;
            r.X = Math.Clamp(r.X, -100000, 100000);
            r.Y = Math.Clamp(r.Y, -100000, 100000);
            if (string.IsNullOrWhiteSpace(r.Id) || !usedRegionIds.Add(r.Id)) r.Id = NewShortId(usedRegionIds);
            r.Name = string.IsNullOrWhiteSpace(r.Name) ? "未命名区域" : r.Name.Trim();
            if (r.Shape == RegionShape.Freeform && (r.Points == null || r.Points.Count < 3))
            {
                r.Shape = RegionShape.Rectangle;
                r.Points = new List<NormalizedPoint>();
            }
            r.Points ??= new List<NormalizedPoint>();
            foreach (var p in r.Points) { p.X = Math.Clamp(p.X, 0f, 1f); p.Y = Math.Clamp(p.Y, 0f, 1f); }
            r.CornerRadius = Math.Clamp(r.CornerRadius, 0f, Math.Min(r.Width, r.Height) / 2f);
            normalizedRegions.Add(r);
        }
        if (normalizedRegions.Count == 0)
            normalizedRegions = DefaultPresets.CreateRegions(SafePrimaryBounds());
        s.Regions = normalizedRegions;
        if (s.Regions.All(r => !string.Equals(r.Id, s.ActiveRegionId, StringComparison.OrdinalIgnoreCase)))
            s.ActiveRegionId = s.Regions[0].Id;

        var watermarks = (s.Watermarks ?? new List<WatermarkPreset>()).Where(w => w is not null).ToList();
        if (watermarks.Count == 0) watermarks = DefaultPresets.CreateWatermarks();
        var usedWatermarkIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var w in watermarks)
        {
            if (string.IsNullOrWhiteSpace(w.Id) || !usedWatermarkIds.Add(w.Id)) w.Id = NewShortId(usedWatermarkIds);
            w.Name = string.IsNullOrWhiteSpace(w.Name) ? "未命名水印" : w.Name.Trim();
            w.Text ??= "";
            w.FontFamily = string.IsNullOrWhiteSpace(w.FontFamily) ? "Microsoft YaHei UI" : w.FontFamily.Trim();
            w.FontSize = Math.Clamp(w.FontSize, 6f, 300f);
            if (!TryNormalizeColor(w.Color, out var textColor)) textColor = "#FFFFFF";
            w.Color = textColor;
            w.Opacity = Math.Clamp(w.Opacity, 0f, 1f);
            w.TileAngle = Math.Clamp(w.TileAngle, -90f, 90f);
            w.TileSpacing = Math.Clamp(w.TileSpacing, 30f, 1200f);
            w.TimeFormat = string.IsNullOrWhiteSpace(w.TimeFormat) ? "yyyy-MM-dd HH:mm:ss" : w.TimeFormat.Trim();
            try { _ = DateTime.Now.ToString(w.TimeFormat); } catch { w.TimeFormat = "yyyy-MM-dd HH:mm:ss"; }
            w.TimeFontSize = Math.Clamp(w.TimeFontSize, 6f, 300f);
            w.ImagePath = (w.ImagePath ?? "").Trim();
            w.ImageScale = Math.Clamp(w.ImageScale, 0.02f, 5f);
            w.ImageOpacity = Math.Clamp(w.ImageOpacity, 0f, 1f);
            w.HiddenPayload = (w.HiddenPayload ?? "").Trim();
            if (w.HiddenPayload.Length > 4000) w.HiddenPayload = w.HiddenPayload[..4000];
        }
        s.Watermarks = watermarks;
        if (!string.IsNullOrEmpty(s.ActiveWatermarkId) &&
            s.Watermarks.All(w => !string.Equals(w.Id, s.ActiveWatermarkId, StringComparison.OrdinalIgnoreCase)))
            s.ActiveWatermarkId = "";
        if (s.ActiveWatermarkId == null) s.ActiveWatermarkId = "";

        s.FfmpegPath = string.IsNullOrWhiteSpace(s.FfmpegPath) ? null : s.FfmpegPath!.Trim();
    }

    public static bool TryNormalizeColor(string? value, out string hex)
    {
        hex = "#000000";
        if (string.IsNullOrWhiteSpace(value)) return false;
        try
        {
            var c = ColorTranslator.FromHtml(value.Trim());
            hex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            return true;
        }
        catch { return false; }
    }

    private static bool SameHotkey(string a, string b)
    {
        return HotkeyGesture.TryParse(a, out var ga) && HotkeyGesture.TryParse(b, out var gb) && ga.Equals(gb);
    }

    public static string SanitizePrefix(string? prefix, string fallback)
    {
        var cleaned = SanitizeFileComponent(prefix ?? "", 24);
        return cleaned.Length == 0 ? fallback : cleaned;
    }

    public static string SanitizeFileComponent(string value, int maxLength)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder();
        foreach (var ch in value)
        {
            if (char.IsControl(ch) || Array.IndexOf(invalid, ch) >= 0) sb.Append('-');
            else sb.Append(ch);
        }
        var result = sb.ToString().Trim().TrimEnd('.');
        if (result.Length > maxLength) result = result[..maxLength].TrimEnd('.', ' ');
        return result;
    }

    private static Rectangle SafePrimaryBounds()
    {
        try { return Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080); }
        catch { return new Rectangle(0, 0, 1920, 1080); }
    }

    private static string NewShortId(HashSet<string> used)
    {
        while (true)
        {
            var id = Guid.NewGuid().ToString("N")[..8];
            if (used.Add(id)) return id;
        }
    }
}
