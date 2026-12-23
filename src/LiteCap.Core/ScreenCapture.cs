using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LiteCap.Core;

public static class ScreenCapture
{
    private const int CursorShowing = 0x00000001;
    private const int DiNormal = 0x0003;
    private const int SmCxCursor = 49;
    private const int SmCyCursor = 50;

    [StructLayout(LayoutKind.Sequential)]
    private struct PointStruct { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct CursorInfo
    {
        public int cbSize;
        public int flags;
        public IntPtr hCursor;
        public PointStruct ptScreenPos;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        [MarshalAs(UnmanagedType.Bool)] public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorInfo(ref CursorInfo pci);

    [DllImport("user32.dll")]
    private static extern bool GetIconInfo(IntPtr hIcon, out IconInfo piconinfo);

    [DllImport("user32.dll")]
    private static extern bool DrawIconEx(IntPtr hdc, int xLeft, int yTop, IntPtr hIcon,
        int cxWidth, int cyWidth, int istepIfAniCur, IntPtr hbrFlickerFreeDraw, int diFlags);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    /// <summary>Captures a screen rectangle in physical pixels, without alpha channel.</summary>
    public static Bitmap CaptureRgb(Rectangle bounds, bool includeCursor = false)
    {
        ValidateBounds(bounds);
        var bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb);
        try
        {
            CaptureInto(bmp, bounds, includeCursor);
            return bmp;
        }
        catch
        {
            bmp.Dispose();
            throw;
        }
    }

    /// <summary>Captures into an existing 32bpp RGB bitmap of the same dimensions.</summary>
    public static void CaptureInto(Bitmap targetRgb, Rectangle bounds, bool includeCursor = false)
    {
        ValidateBounds(bounds);
        if (targetRgb.Width != bounds.Width || targetRgb.Height != bounds.Height)
            throw new ArgumentException("目标位图尺寸与捕获区域不一致。", nameof(targetRgb));

        try
        {
            using var g = Graphics.FromImage(targetRgb);
            g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, new Size(bounds.Width, bounds.Height), CopyPixelOperation.SourceCopy);
            if (includeCursor) DrawCursor(g, bounds);
        }
        catch (Exception ex) when (ex is not LiteCapException)
        {
            throw new LiteCapException("capture_failed", "屏幕捕获失败：" + ex.Message, ex);
        }
    }

    private static void ValidateBounds(Rectangle bounds)
    {
        if (bounds.Width < 1 || bounds.Height < 1 || bounds.Width > 100000 || bounds.Height > 100000)
            throw new LiteCapException("region_invalid", "捕获区域尺寸无效，宽高必须大于 0。");
    }

    private static void DrawCursor(Graphics g, Rectangle bounds)
    {
        try
        {
            var ci = new CursorInfo { cbSize = Marshal.SizeOf<CursorInfo>() };
            if (!GetCursorInfo(ref ci) || (ci.flags & CursorShowing) == 0) return;
            if (!GetIconInfo(ci.hCursor, out var ii)) return;
            try
            {
                int size = Math.Max(1, GetSystemMetrics(SmCxCursor));
                int x = ci.ptScreenPos.X - bounds.Left - ii.xHotspot;
                int y = ci.ptScreenPos.Y - bounds.Top - ii.yHotspot;
                if (x + size < 0 || y + size < 0 || x > bounds.Width || y > bounds.Height) return;
                IntPtr hdc = g.GetHdc();
                try { DrawIconEx(hdc, x, y, ci.hCursor, 0, 0, 0, IntPtr.Zero, DiNormal); }
                finally { g.ReleaseHdc(hdc); }
            }
            finally
            {
                if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
                if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
            }
        }
        catch
        {
            // A cursor failing to draw must not break a screenshot or recording.
        }
    }
}
