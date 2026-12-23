using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace LiteCap.Core;

/// <summary>Generates a demo desktop frame used by preset previews and documentation.</summary>
public static class SampleArt
{
    public static Bitmap Create(int width = 1280, int height = 720)
    {
        var bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        float sx = width / 1280f, sy = height / 720f;
        float S(float v) => v * sx;
        float T(float v) => v * sy;

        using (var brush = new LinearGradientBrush(new Rectangle(0, 0, width, height),
                   Color.FromArgb(22, 30, 52), Color.FromArgb(9, 15, 32), 48f))
            g.FillRectangle(brush, 0, 0, width, height);

        // Ambient light
        using (var glow = new SolidBrush(Color.FromArgb(48, 45, 212, 191)))
            g.FillEllipse(glow, S(610), T(-220), S(900), S(700));
        using (var glow = new SolidBrush(Color.FromArgb(56, 99, 102, 241)))
            g.FillEllipse(glow, S(-280), T(360), S(850), S(640));

        using var titleFont = new Font("Microsoft YaHei UI", S(34), FontStyle.Bold, GraphicsUnit.Pixel);
        using var hFont = new Font("Microsoft YaHei UI", S(22), FontStyle.Bold, GraphicsUnit.Pixel);
        using var body = new Font("Microsoft YaHei UI", S(15), FontStyle.Regular, GraphicsUnit.Pixel);
        using var mono = new Font("Consolas", S(15), FontStyle.Regular, GraphicsUnit.Pixel);
        using var white = new SolidBrush(Color.FromArgb(245, 248, 252));
        using var muted = new SolidBrush(Color.FromArgb(160, 184, 198, 220));
        using var softWhite = new SolidBrush(Color.FromArgb(224, 236, 242, 255));

        // Top bar
        using (var bar = new SolidBrush(Color.FromArgb(140, 15, 23, 42)))
            g.FillRectangle(bar, 0, 0, width, T(54));
        g.FillEllipse(new SolidBrush(Color.FromArgb(248, 113, 113)), S(26), T(21), S(12), S(12));
        g.FillEllipse(new SolidBrush(Color.FromArgb(251, 191, 36)), S(48), T(21), S(12), S(12));
        g.FillEllipse(new SolidBrush(Color.FromArgb(74, 222, 128)), S(70), T(21), S(12), S(12));
        g.DrawString("LiteCap 演示桌面  ·  1280 × 720 示例画面", body, muted, S(106), T(17));

        // Main editor window
        var mainRect = new RectangleF(S(54), T(90), S(790), T(548));
        using (var path = RoundedRect(mainRect, S(20)))
        using (var fill = new LinearGradientBrush(mainRect, Color.FromArgb(225, 30, 41, 59), Color.FromArgb(225, 15, 23, 42), 90f))
            g.FillPath(fill, path);
        using (var pen = new Pen(Color.FromArgb(70, 148, 163, 184), Math.Max(1f, S(1.5f))))
        using (var path = RoundedRect(mainRect, S(20)))
            g.DrawPath(pen, path);

        g.DrawString("产品发布计划", titleFont, white, S(90), T(122));
        using (var accent = new SolidBrush(Color.FromArgb(94, 234, 212)))
            g.FillRectangle(accent, S(90), T(175), S(48), T(4));

        string[] lines = { "01   目标与范围", "02   时间线与里程碑", "03   交付清单", "04   风险与预案" };
        for (int i = 0; i < lines.Length; i++)
        {
            float y = T(212 + i * 48);
            var row = new RectangleF(S(90), y, S(420), T(36));
            if (i == 1)
            {
                using var selected = RoundedRect(row, S(9));
                using var b = new SolidBrush(Color.FromArgb(80, 99, 102, 241));
                g.FillPath(b, selected);
            }
            g.DrawString(lines[i], body, i == 1 ? white : softWhite, S(108), y + T(7));
        }

        // Chart card
        using (var chart = RoundedRect(new RectangleF(S(548), T(214), S(256), T(228)), S(16)))
        using (var fill = new SolidBrush(Color.FromArgb(110, 51, 65, 85)))
            g.FillPath(fill, chart);
        g.DrawString("本周进度", body, muted, S(568), T(230));
        float[] heights = { 54, 96, 74, 128, 106, 148 };
        for (int i = 0; i < heights.Length; i++)
        {
            var bar = new RectangleF(S(570 + i * 36), T(422 - heights[i] * 0.72f), S(18), T(heights[i] * 0.72f));
            using var bp = RoundedRect(bar, S(6));
            using var bb = new SolidBrush(i == 5 ? Color.FromArgb(94, 234, 212) : i == 3 ? Color.FromArgb(129, 140, 248) : Color.FromArgb(100, 116, 139));
            g.FillPath(bb, bp);
        }

        // Code strip
        var codeRect = new RectangleF(S(90), T(430), S(420), T(166));
        using (var cr = RoundedRect(codeRect, S(14)))
        using (var cf = new SolidBrush(Color.FromArgb(150, 2, 6, 23)))
            g.FillPath(cf, cr);
        string[] code =
        {
            "snapshot.capture(preset, watermark)",
            "  .saveAs(\"demo.png\")",
            "  .copyToClipboard();",
            "",
            "recorder.record(preset, \"demo.mp4\");"
        };
        for (int i = 0; i < code.Length; i++)
            g.DrawString(code[i], mono, i < 3 ? new SolidBrush(Color.FromArgb(167, 243, 208)) : new SolidBrush(Color.FromArgb(226, 232, 240)), S(112), T(448 + i * 26));

        // Timeline column
        float x = 888;
        string[] times = { "09:00", "11:30", "14:00" };
        string[] tasks = { "设计评审", "发布准备", "上线复盘" };
        for (int i = 0; i < 3; i++)
        {
            float y = T(98 + i * 116);
            using var card = RoundedRect(new RectangleF(S(x), y, S(320), T(96)), S(17));
            using var fill = new SolidBrush(Color.FromArgb(230, 30, 41, 59));
            g.FillPath(fill, card);
            using var dot = new SolidBrush(i == 1 ? Color.FromArgb(251, 113, 133) : Color.FromArgb(94, 234, 212));
            g.FillEllipse(dot, S(x + 22), y + T(24), S(12), S(12));
            g.DrawString(tasks[i], hFont, white, S(x + 46), y + T(18));
            g.DrawString(times[i] + "  ·  团队同步", body, muted, S(x + 46), y + T(52));
        }

        // Little stats pills
        using (var pill = RoundedRect(new RectangleF(S(888), T(472), S(148), T(86)), S(16)))
        using (var pf = new SolidBrush(Color.FromArgb(225, 49, 46, 129)))
            g.FillPath(pf, pill);
        g.DrawString("原生分辨率", body, softWhite, S(906), T(488));
        g.DrawString("1920 × 1080", hFont, white, S(906), T(512));

        using (var pill = RoundedRect(new RectangleF(S(1056), T(472), S(152), T(86)), S(16)))
        using (var pf = new SolidBrush(Color.FromArgb(220, 13, 78, 82)))
            g.FillPath(pf, pill);
        g.DrawString("高保真录制", body, softWhite, S(1074), T(488));
        g.DrawString("H.264 · CRF 18", hFont, white, S(1074), T(512));

        return bmp;
    }

    private static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
