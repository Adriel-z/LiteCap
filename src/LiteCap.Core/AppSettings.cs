using System.Drawing;
using System.Text.Json.Serialization;

namespace LiteCap.Core;

public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 1;
    public string OutputDirectory { get; set; } = "";
    public string ScreenshotFormat { get; set; } = "png";
    public string RecordingFormat { get; set; } = "mp4";
    public int RecordFps { get; set; } = 30;
    public int RecordCrf { get; set; } = 18;
    public bool IncludeCursor { get; set; }
    public bool AutoSaveScreenshot { get; set; } = true;
    public bool CopyAfterScreenshot { get; set; } = true;
    public int ScreenshotCountdownSeconds { get; set; }
    public bool CloseToTray { get; set; } = true;
    public string ScreenshotHotkey { get; set; } = "F1";
    public string RecordingHotkey { get; set; } = "F2";
    public string ScreenshotPrefix { get; set; } = "shot";
    public string RecordingPrefix { get; set; } = "rec";
    public string TimestampFormat { get; set; } = "yyyyMMdd_HHmmss";
    public string ShapeMatteColor { get; set; } = "#101828";

    public bool ApiEnabled { get; set; } = true;
    public int ApiPort { get; set; } = 37621;
    public string ApiKey { get; set; } = "";

    public string ActiveRegionId { get; set; } = "primary";
    public string ActiveWatermarkId { get; set; } = "";
    public List<RegionPreset> Regions { get; set; } = new();
    public List<WatermarkPreset> Watermarks { get; set; } = new();

    /// <summary>Optional explicit ffmpeg.exe override. Empty means auto-discovery.</summary>
    public string? FfmpegPath { get; set; }

    [JsonIgnore]
    public string ScreenshotDirectory => Path.Combine(OutputDirectory, "Screenshots");

    [JsonIgnore]
    public string RecordingDirectory => Path.Combine(OutputDirectory, "Recordings");

    public RegionPreset? FindRegion(string? idOrName)
    {
        if (string.IsNullOrWhiteSpace(idOrName)) return null;
        return Regions.FirstOrDefault(r => string.Equals(r.Id, idOrName, StringComparison.OrdinalIgnoreCase))
               ?? Regions.FirstOrDefault(r => string.Equals(r.Name, idOrName, StringComparison.OrdinalIgnoreCase));
    }

    public WatermarkPreset? FindWatermark(string? idOrName)
    {
        if (string.IsNullOrWhiteSpace(idOrName)) return null;
        return Watermarks.FirstOrDefault(w => string.Equals(w.Id, idOrName, StringComparison.OrdinalIgnoreCase))
               ?? Watermarks.FirstOrDefault(w => string.Equals(w.Name, idOrName, StringComparison.OrdinalIgnoreCase));
    }

    public Color MatteColor
    {
        get
        {
            try { return ColorTranslator.FromHtml(ShapeMatteColor); }
            catch { return Color.FromArgb(16, 24, 40); }
        }
    }
}

public static class DefaultPresets
{
    public static List<RegionPreset> CreateRegions(Rectangle primary)
    {
        int W(int wanted) => Math.Max(32, Math.Min(wanted, primary.Width));
        int H(int wanted) => Math.Max(32, Math.Min(wanted, primary.Height));

        var demoW = W(1280);
        var demoH = H(720);
        var circle = Math.Max(32, Math.Min(640, Math.Min(primary.Width, primary.Height)));
        var diamondW = W(700);
        var diamondH = H(700);

        return new List<RegionPreset>
        {
            new()
            {
                Id = "primary", Name = "主屏全屏", Shape = RegionShape.Rectangle,
                X = primary.X, Y = primary.Y, Width = primary.Width, Height = primary.Height
            },
            new()
            {
                Id = "rounded-demo", Name = "演示窗口", Shape = RegionShape.RoundedRectangle,
                X = primary.X + (primary.Width - demoW) / 2, Y = primary.Y + (primary.Height - demoH) / 2,
                Width = demoW, Height = demoH, CornerRadius = 28f
            },
            new()
            {
                Id = "circle-focus", Name = "圆形聚焦", Shape = RegionShape.Ellipse,
                X = primary.X + (primary.Width - circle) / 2, Y = primary.Y + (primary.Height - circle) / 2,
                Width = circle, Height = circle
            },
            new()
            {
                Id = "diamond-focus", Name = "菱形聚焦（自由形状示例）", Shape = RegionShape.Freeform,
                X = primary.X + (primary.Width - diamondW) / 2, Y = primary.Y + (primary.Height - diamondH) / 2,
                Width = diamondW, Height = diamondH,
                Points = new List<NormalizedPoint>
                {
                    new(0.5f, 0f), new(1f, 0.5f), new(0.5f, 1f), new(0f, 0.5f)
                }
            }
        };
    }

    public static List<WatermarkPreset> CreateWatermarks() => new()
    {
        new()
        {
            Id = "wm-text", Name = "文字 · 内部资料", Text = "内部资料 · 仅供审阅",
            FontSize = 26f, Color = "#FFFFFF", Opacity = 0.86f,
            TextPosition = WatermarkPosition.BottomRight
        },
        new()
        {
            Id = "wm-time", Name = "时间水印", ShowTime = true,
            TimeFormat = "yyyy-MM-dd HH:mm:ss", TimeFontSize = 22f,
            TimePosition = WatermarkPosition.BottomLeft, Opacity = 0.82f, Color = "#FFFFFF"
        },
        new()
        {
            Id = "wm-tile", Name = "平铺 · 严禁外传", Text = "严禁外传 · 内部资料",
            FontSize = 24f, Opacity = 0.30f, Color = "#FFFFFF", TileText = true,
            TileAngle = -28f, TileSpacing = 190f
        },
        new()
        {
            Id = "wm-logo", Name = "图案 · LiteCap 标识", ImagePath = "assets/logo.png",
            ImageScale = 0.36f, ImageOpacity = 0.88f, ImagePosition = WatermarkPosition.BottomRight
        },
        new()
        {
            Id = "wm-hidden", Name = "隐匿 · 版权追踪", Hidden = true,
            HiddenPayload = "LiteCap · 内部资料 · 禁止外传"
        }
    };
}
