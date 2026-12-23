using System.Drawing;
using System.Drawing.Drawing2D;

namespace LiteCap.Core;

public static class ShapeGeometry
{
    /// <summary>Creates a shape in local coordinates (0,0)-(width,height).</summary>
    public static GraphicsPath CreatePath(RegionPreset region, float width, float height)
    {
        var path = new GraphicsPath(FillMode.Winding);
        width = Math.Max(1f, width);
        height = Math.Max(1f, height);

        switch (region.Shape)
        {
            case RegionShape.Ellipse:
                path.AddEllipse(0f, 0f, width, height);
                break;

            case RegionShape.RoundedRectangle:
            {
                var r = Math.Clamp(region.CornerRadius, 0f, Math.Min(width, height) / 2f);
                if (r < 0.5f)
                {
                    path.AddRectangle(new RectangleF(0f, 0f, width, height));
                }
                else
                {
                    var d = r * 2f;
                    path.AddArc(0f, 0f, d, d, 180f, 90f);
                    path.AddArc(width - d, 0f, d, d, 270f, 90f);
                    path.AddArc(width - d, height - d, d, d, 0f, 90f);
                    path.AddArc(0f, height - d, d, d, 90f, 90f);
                    path.CloseFigure();
                }
                break;
            }

            case RegionShape.Freeform:
            {
                if (region.Points is { Count: >= 3 })
                {
                    var pts = new PointF[region.Points.Count];
                    for (int i = 0; i < pts.Length; i++)
                    {
                        var p = region.Points[i];
                        pts[i] = new PointF(Math.Clamp(p.X, 0f, 1f) * width, Math.Clamp(p.Y, 0f, 1f) * height);
                    }
                    path.AddPolygon(pts);
                }
                else
                {
                    path.AddRectangle(new RectangleF(0f, 0f, width, height));
                }
                break;
            }

            default:
                path.AddRectangle(new RectangleF(0f, 0f, width, height));
                break;
        }

        return path;
    }

    /// <summary>True when pixels outside the shape should be masked out.</summary>
    public static bool HasMask(RegionPreset region) =>
        region.Shape != RegionShape.Rectangle &&
        !(region.Shape == RegionShape.RoundedRectangle && region.CornerRadius < 0.5f);

    public static bool ContainsPoint(RegionPreset region, float localX, float localY)
    {
        using var path = CreatePath(region, region.Width, region.Height);
        return path.IsVisible(localX, localY);
    }

    /// <summary>Determines whether a screen-space rectangle is fully inside the current virtual desktop.</summary>
    public static bool IsInside(Rectangle inner, Rectangle outer) =>
        inner.Width > 0 && inner.Height > 0 &&
        inner.Left >= outer.Left && inner.Top >= outer.Top &&
        inner.Right <= outer.Right && inner.Bottom <= outer.Bottom;

    public static Rectangle VirtualDesktopBounds()
    {
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length == 0) return new Rectangle(0, 0, 1920, 1080);
        var left = screens.Min(s => s.Bounds.Left);
        var top = screens.Min(s => s.Bounds.Top);
        var right = screens.Max(s => s.Bounds.Right);
        var bottom = screens.Max(s => s.Bounds.Bottom);
        return Rectangle.FromLTRB(left, top, right, bottom);
    }
}
