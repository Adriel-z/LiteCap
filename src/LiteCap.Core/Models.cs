using System.Drawing;
using System.Text.Json.Serialization;

namespace LiteCap.Core;

public static class AppVersion
{
    public const string Product = "LiteCap";
    public const string Version = "1.0.0";
    public const string ApiVersion = "1";
}

public enum RegionShape
{
    Rectangle,
    RoundedRectangle,
    Ellipse,
    Freeform
}

public static class RegionShapeLabels
{
    public static string Label(this RegionShape shape) => shape switch
    {
        RegionShape.Rectangle => "矩形",
        RegionShape.RoundedRectangle => "圆角矩形",
        RegionShape.Ellipse => "椭圆 / 圆形",
        RegionShape.Freeform => "自由形状",
        _ => shape.ToString()
    };

    public static RegionShape Parse(string? text)
    {
        if (Enum.TryParse<RegionShape>(text, true, out var shape)) return shape;
        return text?.Trim() switch
        {
            "圆角矩形" => RegionShape.RoundedRectangle,
            "椭圆" or "圆形" or "椭圆 / 圆形" => RegionShape.Ellipse,
            "自由形状" or "套索" => RegionShape.Freeform,
            _ => RegionShape.Rectangle
        };
    }
}

public enum WatermarkPosition
{
    TopLeft,
    TopCenter,
    TopRight,
    Center,
    BottomLeft,
    BottomCenter,
    BottomRight
}

public static class WatermarkPositions
{
    public static readonly WatermarkPosition[] All =
    {
        WatermarkPosition.TopLeft, WatermarkPosition.TopCenter, WatermarkPosition.TopRight,
        WatermarkPosition.Center,
        WatermarkPosition.BottomLeft, WatermarkPosition.BottomCenter, WatermarkPosition.BottomRight
    };

    public static string Label(WatermarkPosition p) => p switch
    {
        WatermarkPosition.TopLeft => "左上",
        WatermarkPosition.TopCenter => "上方居中",
        WatermarkPosition.TopRight => "右上",
        WatermarkPosition.Center => "正中",
        WatermarkPosition.BottomLeft => "左下",
        WatermarkPosition.BottomCenter => "下方居中",
        WatermarkPosition.BottomRight => "右下",
        _ => p.ToString()
    };
}

public sealed class NormalizedPoint
{
    public float X { get; set; }
    public float Y { get; set; }

    public NormalizedPoint() { }
    public NormalizedPoint(float x, float y) { X = x; Y = y; }
}

public sealed class RegionPreset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "未命名区域";
    public RegionShape Shape { get; set; } = RegionShape.Rectangle;
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; } = 960;
    public int Height { get; set; } = 540;
    public float CornerRadius { get; set; } = 24f;
    public List<NormalizedPoint> Points { get; set; } = new();

    [JsonIgnore]
    public Rectangle Bounds => new(X, Y, Width, Height);

    [JsonIgnore]
    public string ShapeLabel => Shape.Label();

    [JsonIgnore]
    public string Summary => $"{ShapeLabel} · {Width} × {Height} px";

    public RegionPreset Clone() => new()
    {
        Id = Id,
        Name = Name,
        Shape = Shape,
        X = X,
        Y = Y,
        Width = Width,
        Height = Height,
        CornerRadius = CornerRadius,
        Points = Points.Select(p => new NormalizedPoint(p.X, p.Y)).ToList()
    };
}

public sealed class WatermarkPreset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "未命名水印";

    // Text watermark
    public string Text { get; set; } = "";
    public string FontFamily { get; set; } = "Microsoft YaHei UI";
    public float FontSize { get; set; } = 28f;
    public string Color { get; set; } = "#FFFFFF";
    public float Opacity { get; set; } = 0.85f;
    public WatermarkPosition TextPosition { get; set; } = WatermarkPosition.BottomRight;
    public bool TileText { get; set; }
    public float TileAngle { get; set; } = -25f;
    public float TileSpacing { get; set; } = 170f;

    // Time watermark
    public bool ShowTime { get; set; }
    public string TimeFormat { get; set; } = "yyyy-MM-dd HH:mm:ss";
    public float TimeFontSize { get; set; } = 22f;
    public WatermarkPosition TimePosition { get; set; } = WatermarkPosition.BottomLeft;

    // Image / pattern watermark
    public string ImagePath { get; set; } = "";
    public float ImageScale { get; set; } = 0.35f;
    public float ImageOpacity { get; set; } = 0.85f;
    public WatermarkPosition ImagePosition { get; set; } = WatermarkPosition.BottomRight;
    public bool TileImage { get; set; }

    // Invisible / hidden watermark
    public bool Hidden { get; set; }
    public string HiddenPayload { get; set; } = "";

    [JsonIgnore]
    public bool HasVisibleText => !string.IsNullOrWhiteSpace(Text);
    [JsonIgnore]
    public bool HasImage => !string.IsNullOrWhiteSpace(ImagePath);

    [JsonIgnore]
    public string Summary
    {
        get
        {
            var parts = new List<string>();
            if (HasVisibleText) parts.Add(TileText ? "平铺文字" : $"文字·{WatermarkPositions.Label(TextPosition)}");
            if (ShowTime) parts.Add($"时间·{WatermarkPositions.Label(TimePosition)}");
            if (HasImage) parts.Add(TileImage ? "图案平铺" : "图案");
            if (Hidden) parts.Add("隐匿");
            if (parts.Count == 0) return "未配置可见或隐匿水印";
            return string.Join(" + ", parts);
        }
    }

    public WatermarkPreset Clone() => new()
    {
        Id = Id,
        Name = Name,
        Text = Text,
        FontFamily = FontFamily,
        FontSize = FontSize,
        Color = Color,
        Opacity = Opacity,
        TextPosition = TextPosition,
        TileText = TileText,
        TileAngle = TileAngle,
        TileSpacing = TileSpacing,
        ShowTime = ShowTime,
        TimeFormat = TimeFormat,
        TimeFontSize = TimeFontSize,
        TimePosition = TimePosition,
        ImagePath = ImagePath,
        ImageScale = ImageScale,
        ImageOpacity = ImageOpacity,
        ImagePosition = ImagePosition,
        TileImage = TileImage,
        Hidden = Hidden,
        HiddenPayload = HiddenPayload
    };
}

public sealed class RecordingStats
{
    public long CapturedFrames { get; set; }
    public long WrittenFrames { get; set; }
    public long DroppedFrames { get; set; }
    public double ElapsedMilliseconds { get; set; }
}

public sealed class RecordingResult
{
    public string Path { get; set; } = "";
    public string Format { get; set; } = "mp4";
    public int Width { get; set; }
    public int Height { get; set; }
    public int Fps { get; set; }
    public double DurationSeconds { get; set; }
    public long Frames { get; set; }
    public long FileBytes { get; set; }
    public bool HiddenEmbedded { get; set; }
    public bool Transparent { get; set; }
}

public sealed class ExportResult
{
    public string Path { get; set; } = "";
    public string Format { get; set; } = "png";
    public int Width { get; set; }
    public int Height { get; set; }
    public long FileBytes { get; set; }
    public bool HiddenEmbedded { get; set; }
    public string? Note { get; set; }
}

public sealed class HiddenExtractionResult
{
    public bool Found { get; set; }
    public string Payload { get; set; } = "";
    public string Method { get; set; } = "";
    public string? Note { get; set; }
}

public sealed class LiteCapException : Exception
{
    public string Code { get; }

    public LiteCapException(string code, string message, Exception? inner = null) : base(message, inner)
    {
        Code = code;
    }
}
