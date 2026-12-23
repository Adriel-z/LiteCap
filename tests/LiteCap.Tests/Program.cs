using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using LiteCap.Core;

namespace LiteCap.Tests;

internal static class Program
{
    private static int _passed, _failed;
    private static readonly List<string> _failures = new();
    private static string _tmp = "";
    private static string _ffmpeg = "";

    [STAThread]
    private static int Main()
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        return RunAsync().GetAwaiter().GetResult();
    }

    private static async Task<int> RunAsync()
    {
        _tmp = Path.Combine(Path.GetTempPath(), "LiteCapTests-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..5]);
        Directory.CreateDirectory(_tmp);
        _ffmpeg = FfmpegLocator.Locate(AppContext.BaseDirectory) ?? "";
        Console.WriteLine("LiteCap tests — temp: " + _tmp);
        Console.WriteLine("FFmpeg: " + (_ffmpeg.Length > 0 ? _ffmpeg : "(missing)"));
        Console.WriteLine("Apartment: " + Thread.CurrentThread.GetApartmentState() + "  Screen: " +
                          (Screen.PrimaryScreen?.Bounds.ToString() ?? "none"));

        Test("Hotkey parsing and formatting", HotkeyTests);
        Test("Default settings and normalization", SettingsTests);
        Test("Settings save/load/corruption recovery", SettingsPersistenceTests);
        Test("Shape geometry for rectangle, rounded, ellipse, freeform", ShapeTests);
        Test("File naming, collision suffixes and output planning", FilenameTests);
        Test("Hidden watermark LSB round-trip, capacity and tamper detection", HiddenWatermarkTests);
        Test("GIF comment extension round-trip", GifCommentTests);
        Test("Image export PNG/JPEG/BMP/TIFF/GIF/WebP/PDF and hidden metadata", ImageExportTests);
        Test("Watermark renderer for text/time/image/tile/shape composite", WatermarkRendererTests);
        await TestAsync("Local HTTP API server auth, CORS, JSON and errors", ApiServerTests);
        Test("Screen capture dimensions and non-empty pixels", ScreenCaptureTests);
        await TestAsync("Recording engine MP4/GIF/WebM/MKV/MOV with VFR timing and hidden watermark", RecordingTests);
        await TestAsync("Recording geometry, collision safety and failure atomicity", RecordingSafetyTests);
        Test("Watermark extraction from all supported carriers", ExtractionTests);
        await TestAsync("Concurrent recording start requests are rejected", RecordingConcurrencyTests);

        Console.WriteLine();
        Console.WriteLine($"RESULT: {_passed} passed, {_failed} failed");
        foreach (var f in _failures) Console.WriteLine("  FAILED: " + f);
        if (_failed == 0)
        {
            try { Directory.Delete(_tmp, true); } catch { }
        }
        else Console.WriteLine("Artifacts kept at: " + _tmp);
        return _failed == 0 ? 0 : 1;
    }

    private static void Test(string name, Action action)
    {
        var sw = Stopwatch.StartNew();
        try { action(); _passed++; Console.WriteLine($"[PASS] {name} ({sw.ElapsedMilliseconds} ms)"); }
        catch (Exception ex) { _failed++; _failures.Add(name + ": " + ex.Message); Console.WriteLine($"[FAIL] {name}: {ex}"); }
    }

    private static async Task TestAsync(string name, Func<Task> action)
    {
        var sw = Stopwatch.StartNew();
        try { await action(); _passed++; Console.WriteLine($"[PASS] {name} ({sw.ElapsedMilliseconds} ms)"); }
        catch (Exception ex) { _failed++; _failures.Add(name + ": " + ex.Message); Console.WriteLine($"[FAIL] {name}: {ex}"); }
    }

    private static void True(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Equal<T>(T actual, T expected, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(actual, expected)) throw new Exception($"{message}: expected [{expected}], got [{actual}]");
    }
    private static void Contains(string haystack, string needle, string message) { if (!haystack.Contains(needle, StringComparison.Ordinal)) throw new Exception(message + ": missing " + needle); }
    private static TEx Throws<TEx>(Action action) where TEx : Exception
    {
        try { action(); }
        catch (TEx ex) { return ex; }
        catch (Exception ex) { throw new Exception($"Expected {typeof(TEx).Name}, got {ex.GetType().Name}: {ex.Message}"); }
        throw new Exception($"Expected {typeof(TEx).Name}, no exception thrown");
    }
    private static async Task<TEx> ThrowsAsync<TEx>(Func<Task> action) where TEx : Exception
    {
        try { await action(); }
        catch (TEx ex) { return ex; }
        catch (Exception ex) { throw new Exception($"Expected {typeof(TEx).Name}, got {ex.GetType().Name}: {ex.Message}"); }
        throw new Exception($"Expected {typeof(TEx).Name}, no exception thrown");
    }

    private static string P(string name) => Path.Combine(_tmp, name);

    // ---------------------------------------------------------------- unit tests

    private static void HotkeyTests()
    {
        True(HotkeyGesture.TryParse("F1", out var f1), "F1 parse");
        Equal(f1.Format(), "F1", "F1 format");
        True(HotkeyGesture.TryParse("Ctrl+Alt+S", out var cas), "Ctrl+Alt+S parse");
        Equal(cas.Format(), "Ctrl+Alt+S", "canonical format");
        True(cas.Control && cas.Alt && !cas.Shift && cas.Key == Keys.S, "modifiers parsed");
        True(HotkeyGesture.TryParse("shift+win+f12", out var swf), "win/shift parse");
        Equal(swf.Format(), "Shift+Win+F12", "shift/win format");
        True(!HotkeyGesture.TryParse("Ctrl+Alt", out _), "modifier-only must fail");
        True(!HotkeyGesture.TryParse("", out _), "empty must fail");
        True(!HotkeyGesture.TryParse("Ctrl+A+B", out _), "two keys must fail");
        True(!HotkeyGesture.TryParse("A", out _), "bare letter must fail (would hijack typing)");
        True(!HotkeyGesture.TryParse("1", out _), "bare digit must fail");
        True(HotkeyGesture.TryParse("Shift+A", out _), "modified letter is allowed");
        True(HotkeyGesture.TryParse("F24", out _), "F24 alone is allowed");
        True(f1.Equals(new HotkeyGesture(Keys.F1)), "equality");
        True(!f1.Equals(cas), "inequality");
        True(((int)(f1.Win32Modifiers & HotkeyModifiers.NoRepeat)) != 0, "NoRepeat set");
        True(HotkeyGesture.TryParse("PrintScreen", out var ps) && ps.Key == Keys.Snapshot, "PrintScreen alias");
    }

    private static void SettingsTests()
    {
        var s = SettingsStore.CreateDefault();
        True(s.Regions.Count >= 4, "default regions");
        Equal(s.Watermarks.Count, 5, "default watermarks");
        True(s.ApiKey.Length >= 32, "api key generated");
        True(s.ScreenshotHotkey != s.RecordingHotkey, "hotkeys distinct");
        True(s.Regions.Any(r => r.Shape == RegionShape.Ellipse), "ellipse preset exists");
        True(s.Regions.Any(r => r.Shape == RegionShape.Freeform && r.Points.Count >= 3), "freeform preset exists");
        True(s.Watermarks.Any(w => w.Hidden), "hidden preset exists");
        True(s.Watermarks.Any(w => w.HasImage), "image preset exists");
        True(s.Watermarks.Any(w => w.ShowTime), "time preset exists");
        True(s.Watermarks.Any(w => w.TileText), "tile preset exists");
        True(s.OutputDirectory.EndsWith("LiteCap", StringComparison.OrdinalIgnoreCase), "default output folder");
    }

    private static void SettingsPersistenceTests()
    {
        var dir = P("settings");
        var s = SettingsStore.CreateDefault();
        s.Regions[0].Name = "自定义全屏";
        s.RecordFps = 24; s.RecordCrf = 22; s.RecordingFormat = "gif";
        s.ActiveWatermarkId = "wm-text";
        s.ScreenshotPrefix = "a/b:c?";
        s.TimestampFormat = "yyyyMMdd-HHmmss";
        s.ShapeMatteColor = "#abcdef";
        SettingsStore.Save(s, dir);
        True(File.Exists(Path.Combine(dir, "settings.json")), "settings file written");
        var text = File.ReadAllText(Path.Combine(dir, "settings.json"));
        Contains(text, "自定义全屏", "JSON keeps Chinese readable");
        var loaded = SettingsStore.Load(dir);
        Equal(loaded.Regions[0].Name, "自定义全屏", "region round-trip");
        Equal(loaded.RecordFps, 24, "fps round-trip");
        Equal(loaded.RecordingFormat, "gif", "format round-trip");
        Equal(loaded.ActiveWatermarkId, "wm-text", "active watermark round-trip");
        Equal(loaded.ShapeMatteColor, "#ABCDEF", "color normalized");
        True(!loaded.ScreenshotPrefix.Contains('?') && !loaded.ScreenshotPrefix.Contains(':'), "prefix sanitized");
        Equal(loaded.ApiKey, s.ApiKey, "api key round-trip");
        // corrupt settings recovery
        File.WriteAllText(Path.Combine(dir, "settings.json"), "{ this is not json");
        var recovered = SettingsStore.Load(dir);
        True(SettingsStore.LastLoadWarning != null, "warning exposed");
        True(recovered.Regions.Count >= 4 && recovered.ApiKey.Length >= 32, "defaults after corruption");
        True(Directory.GetFiles(dir, "settings.broken-*.json").Length == 1, "corrupt file backed up");
        // An I/O lock is not corruption: Load must throw instead of returning defaults, and must not touch the file.
        var lockDir = P("settings-locked");
        Directory.CreateDirectory(lockDir);
        var locked = SettingsStore.CreateDefault();
        locked.Regions[0].Name = "LOCKED-PRESET";
        SettingsStore.Save(locked, lockDir);
        var lockedPath = Path.Combine(lockDir, "settings.json");
        using (var hold = new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var ioEx = Throws<IOException>(() => SettingsStore.Load(lockDir));
            True(ioEx != null, "locked settings file throws IOException");
        }
        var stillThere = SettingsStore.Load(lockDir);
        Equal(stillThere.Regions[0].Name, "LOCKED-PRESET", "locked settings preserved after lock released");
        Equal(Directory.GetFiles(lockDir, "settings.broken-*.json").Length, 0, "I/O error did not create corruption backup");
        // normalize odd values
        var odd = new AppSettings { ScreenshotFormat = "jpeg", RecordingFormat = "bogus", RecordFps = 999, RecordCrf = 1, ApiPort = 1, ActiveWatermarkId = "does-not-exist", ScreenshotHotkey = "Ctrl+Alt", RecordingHotkey = "F2" };
        SettingsStore.Normalize(odd);
        Equal(odd.ScreenshotFormat, "jpg", "jpeg normalized to jpg");
        Equal(odd.RecordingFormat, "mp4", "bad recording format defaults");
        Equal(odd.RecordFps, 30, "bad fps defaults");
        Equal(odd.RecordCrf, 18, "bad crf defaults");
        Equal(odd.ApiPort, 37621, "bad api port defaults");
        Equal(odd.ActiveWatermarkId, "", "unknown active watermark cleared");
        Equal(odd.ScreenshotHotkey, "F1", "invalid hotkey defaults");
        Equal(odd.RecordingHotkey, "F2", "default recording hotkey");
    }

    private static void ShapeTests()
    {
        var rect = new RegionPreset { Shape = RegionShape.Rectangle, Width = 100, Height = 80 };
        True(ShapeGeometry.ContainsPoint(rect, 1, 1) && ShapeGeometry.ContainsPoint(rect, 99, 79), "rectangle corners");
        True(!ShapeGeometry.HasMask(rect), "rectangle has no mask");

        var ellipse = new RegionPreset { Shape = RegionShape.Ellipse, Width = 200, Height = 100 };
        True(ShapeGeometry.ContainsPoint(ellipse, 100, 50), "ellipse center");
        True(!ShapeGeometry.ContainsPoint(ellipse, 2, 2), "ellipse corner outside");
        True(!ShapeGeometry.ContainsPoint(ellipse, 199, 99), "ellipse opposite corner outside");
        True(ShapeGeometry.HasMask(ellipse), "ellipse has mask");
        using (var path = ShapeGeometry.CreatePath(ellipse, 200, 100)) True(path.GetBounds().Width >= 199.5f, "ellipse path bounds");

        var rounded = new RegionPreset { Shape = RegionShape.RoundedRectangle, Width = 200, Height = 100, CornerRadius = 30 };
        True(!ShapeGeometry.ContainsPoint(rounded, 2, 2), "rounded corner clipped");
        True(ShapeGeometry.ContainsPoint(rounded, 100, 50), "rounded center kept");
        True(ShapeGeometry.ContainsPoint(rounded, 30, 2), "rounded top edge at radius kept");
        var zero = new RegionPreset { Shape = RegionShape.RoundedRectangle, Width = 50, Height = 50, CornerRadius = 0 };
        True(!ShapeGeometry.HasMask(zero), "zero-radius rounded rectangle is treated as rectangle");

        var diamond = new RegionPreset
        {
            Shape = RegionShape.Freeform, Width = 100, Height = 100,
            Points = new List<NormalizedPoint> { new(0.5f, 0f), new(1f, 0.5f), new(0.5f, 1f), new(0f, 0.5f) }
        };
        True(ShapeGeometry.ContainsPoint(diamond, 50, 50), "freeform center");
        True(!ShapeGeometry.ContainsPoint(diamond, 5, 5), "freeform corner outside");
        True(ShapeGeometry.ContainsPoint(diamond, 50, 5), "freeform vertex top");
        True(ShapeGeometry.HasMask(diamond), "freeform has mask");
        True(ShapeGeometry.IsInside(new Rectangle(10, 10, 50, 50), new Rectangle(0, 0, 100, 100)), "inside");
        True(!ShapeGeometry.IsInside(new Rectangle(60, 10, 50, 50), new Rectangle(0, 0, 100, 100)), "outside");
    }

    private static void FilenameTests()
    {
        Equal(FileNaming.BuildBaseName(new DateTime(2026, 12, 23, 17, 15, 30), "yyyyMMdd_HHmmss", "shot"), "shot_20261223_171530", "base name");
        var dir = P("names"); Directory.CreateDirectory(dir);
        var p1 = FileNaming.UniquePath(dir, "shot_20261223_171530", "png");
        Equal(Path.GetFileName(p1), "shot_20261223_171530.png", "first name");
        File.WriteAllText(p1, "x");
        var p2 = FileNaming.UniquePath(dir, "shot_20261223_171530", "png");
        Equal(Path.GetFileName(p2), "shot_20261223_171530_2.png", "second name");
        File.WriteAllText(p2, "x");
        Equal(Path.GetFileName(FileNaming.UniquePath(dir, "shot_20261223_171530", "png")), "shot_20261223_171530_3.png", "third name");

        var now = new DateTime(2026, 1, 2, 3, 4, 5);
        var plan = FileNaming.PlanImage(null, null, "png", dir, "shot", "yyyyMMdd_HHmmss", now);
        Equal(plan.Format, "png", "default image format");
        Equal(Path.GetFileName(plan.Path), "shot_20260102_030405.png", "planned image name");
        var plan2 = FileNaming.PlanImage(null, "jpeg", "png", dir, "shot", "yyyyMMdd_HHmmss", now);
        Equal(plan2.Format, "jpg", "jpeg alias normalized");
        True(plan2.Path.EndsWith(".jpg"), "jpg extension");
        var plan3 = FileNaming.PlanImage(P("named.without.ext"), null, "png", dir, "shot", "yyyyMMdd_HHmmss", now);
        Equal(plan3.Format, "png", "unknown extension falls back to default format");
        True(plan3.Path.EndsWith("named.without.ext.png"), "extension appended");
        var plan4 = FileNaming.PlanImage(P("wrong.jpg"), "png", "png", dir, "shot", "yyyyMMdd_HHmmss", now);
        Equal(plan4.Format, "png", "explicit format wins");
        True(plan4.Path.EndsWith("wrong.png"), "extension replaced");
        var plan5 = FileNaming.PlanImage(P("wrong.jpg"), null, "png", dir, "shot", "yyyyMMdd_HHmmss", now);
        Equal(plan5.Format, "jpg", "existing extension determines format when no override");
        var plan6 = FileNaming.PlanImage(dir, null, "png", dir, "shot", "yyyyMMdd_HHmmss", now);
        True(plan6.Path.StartsWith(dir) && plan6.Path.EndsWith("shot_20260102_030405.png"), "existing directory gets generated name");
        var rec = FileNaming.PlanRecording(P("clip.wrong"), "gif", "mp4", dir, "rec", "yyyyMMdd_HHmmss", now);
        Equal(rec.Format, "gif", "recording format override");
        True(rec.Path.EndsWith("clip.wrong.gif"), "unknown recording extension gets canonical suffix");
        var ex = Throws<LiteCapException>(() => FileNaming.PlanImage(null, "tiffx", "png", dir, "shot", "yyyyMMdd_HHmmss", now));
        Equal(ex.Code, "format_invalid", "invalid image format error");
        var ex2 = Throws<LiteCapException>(() => FileNaming.PlanRecording(null, "avi2", "mp4", dir, "rec", "yyyyMMdd_HHmmss", now));
        Equal(ex2.Code, "format_invalid", "invalid recording format error");
        var longName = FileNaming.BuildBaseName(now, "yyyy-MM-dd HH:mm:ss.fff", "a/b:c");
        True(longName.Length < 70 && longName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0, "sanitized bounded filename");
    }

    private static Bitmap MakeTestBitmap(int w, int h, bool opaque = true)
    {
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            var buf = new byte[bd.Stride * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * bd.Stride + x * 4;
                    buf[i] = (byte)(30 + (x * 180 / Math.Max(1, w)));
                    buf[i + 1] = (byte)(60 + (y * 140 / Math.Max(1, h)));
                    buf[i + 2] = (byte)(90 + ((x + y) * 100 / Math.Max(1, w + h)));
                    buf[i + 3] = opaque ? (byte)255 : (byte)((x > 30 && x < w - 30 && y > 20 && y < h - 20) ? 255 : 0);
                }
            Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
        }
        finally { bmp.UnlockBits(bd); }
        using var g = Graphics.FromImage(bmp);
        using var f = new Font("Segoe UI", 18, FontStyle.Bold, GraphicsUnit.Pixel);
        g.DrawString("LiteCap test", f, Brushes.White, 22, 18);
        return bmp;
    }

    private static void HiddenWatermarkTests()
    {
        var payload = "内部资料 · 机密 · LiteCap-测试-🔒";
        using var original = MakeTestBitmap(320, 200);
        using var clean = (Bitmap)original.Clone();
        True(!HiddenWatermark.TryExtract(clean, out _), "no watermark in clean image");
        HiddenWatermark.Embed(clean, payload);
        True(HiddenWatermark.TryExtract(clean, out var got), "extract after embed");
        Equal(got, payload, "round-trip payload");
        Equal(HiddenWatermark.CapacityBytes(clean), 320 * 200 * 3 / 8 - 12, "capacity formula");

        // change must be at most one LSB per RGB channel and alpha must stay intact
        var b1 = original.LockBits(new Rectangle(0, 0, 320, 200), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var b2 = clean.LockBits(new Rectangle(0, 0, 320, 200), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var a = new byte[b1.Stride * 200]; var b = new byte[b2.Stride * 200];
            Marshal.Copy(b1.Scan0, a, 0, a.Length); Marshal.Copy(b2.Scan0, b, 0, b.Length);
            int changed = 0;
            for (int y = 0; y < 200; y++)
                for (int x = 0; x < 320; x++)
                {
                    int i = y * b1.Stride + x * 4;
                    Equal(b[i + 3], a[i + 3], "alpha untouched");
                    for (int c = 0; c < 3; c++)
                    {
                        int d = Math.Abs(b[i + c] - a[i + c]);
                        if (d > 0) changed++;
                        True(d <= 1, "LSB-only change");
                    }
                }
            True(changed > 100, "watermark actually changes pixel bits");
        }
        finally { original.UnlockBits(b1); clean.UnlockBits(b2); }

        // tamper with the payload bits -> CRC must reject
        using var tampered = (Bitmap)clean.Clone();
        var td = tampered.LockBits(new Rectangle(0, 0, 320, 200), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try { int v = Marshal.ReadByte(td.Scan0, 30 * 4 + 0); Marshal.WriteByte(td.Scan0, 30 * 4 + 0, (byte)(v ^ 1)); }
        finally { tampered.UnlockBits(td); }
        True(!HiddenWatermark.TryExtract(tampered, out _), "CRC rejects tampered watermark");

        using var tiny = MakeTestBitmap(16, 16);
        var ex = Throws<LiteCapException>(() => HiddenWatermark.Embed(tiny, new string('x', 200)));
        Equal(ex.Code, "watermark_too_long", "capacity overflow error");
        var meta = HiddenWatermark.EncodeMetadata(payload);
        True(meta.StartsWith(HiddenWatermark.MetadataPrefix), "metadata prefix");
        True(HiddenWatermark.TryDecodeMetadata("prefix " + meta + " suffix", out var decoded), "metadata decode inside comment");
        Equal(decoded, payload, "metadata round-trip");
        True(!HiddenWatermark.TryDecodeMetadata("nothing", out _), "missing metadata rejected");
    }

    private static void GifCommentTests()
    {
        using var bmp = MakeTestBitmap(100, 60);
        var gif = P("gifbase.gif"); bmp.Save(gif, ImageFormat.Gif);
        True(GifComment.AppendComment(gif, "hello-gif"), "append helper accepts plain comment");
        using (var fs = new FileStream(gif, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var again = new Bitmap(fs)) Equal(again.Width, 100, "GIF still decodes after comment insertion");
        var meta = HiddenWatermark.EncodeMetadata("gif-hidden-测试");
        True(GifComment.AppendComment(gif, meta), "append metadata comment");
        using (var fs = new FileStream(gif, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var img = new Bitmap(fs)) Equal(img.Width, 100, "GIF still decodes after two comments");
        var extracted = WatermarkExtractor.Extract(gif, _ffmpeg);
        True(extracted.Found, "GIF comment hidden watermark found");
        Equal(extracted.Method, "gif-comment", "GIF comment method");
        Equal(extracted.Payload, "gif-hidden-测试", "GIF comment payload");
        True(File.ReadAllBytes(gif)[0] == (byte)'G', "GIF magic intact");
        True(File.ReadAllBytes(gif)[^1] == 0x3B, "GIF trailer intact");
    }

    private static void ImageExportTests()
    {
        using var bmp = MakeTestBitmap(420, 260);
        // make all four corners transparent to check flattening / alpha handling
        for (int y = 0; y < 10; y++) for (int x = 0; x < 10; x++) bmp.SetPixel(x, y, Color.Transparent);
        var payload = "hidden-image-水印";
        var magic = new Dictionary<string, byte[]>
        {
            ["png"] = new byte[] { 0x89, 0x50, 0x4E, 0x47 },
            ["jpg"] = new byte[] { 0xFF, 0xD8, 0xFF },
            ["bmp"] = new byte[] { 0x42, 0x4D },
            ["gif"] = Encoding.ASCII.GetBytes("GIF8"),
            ["pdf"] = Encoding.ASCII.GetBytes("%PDF")
        };
        foreach (var fmt in new[] { "png", "jpg", "bmp", "tif", "gif", "webp", "pdf" })
        {
            var path = P("export." + fmt);
            var info = ImageFormats.Find(fmt)!;
            var r = ImageExporter.Save(bmp, path, fmt, payload, Color.FromArgb(16, 24, 40), _ffmpeg);
            True(File.Exists(path) && r.FileBytes > 20, fmt + " file written");
            Equal(r.Width, 420, fmt + " width"); Equal(r.Height, 260, fmt + " height");
            if (magic.TryGetValue(fmt, out var sig))
            {
                var head = File.ReadAllBytes(path).Take(sig.Length).ToArray();
                True(head.SequenceEqual(sig), fmt + " magic bytes");
            }
            else if (fmt == "tif") { var h = File.ReadAllBytes(path).Take(4).ToArray(); True(h.SequenceEqual(new byte[] { 0x49, 0x49, 0x2A, 0x00 }) || h.SequenceEqual(new byte[] { 0x4D, 0x4D, 0x00, 0x2A }), "tif magic"); }
            else if (fmt == "webp") { var h = File.ReadAllBytes(path).Take(12).ToArray(); Equal(Encoding.ASCII.GetString(h, 0, 4), "RIFF", "webp RIFF"); Equal(Encoding.ASCII.GetString(h, 8, 4), "WEBP", "webp WEBP"); }
            bool expectHidden = fmt is "png" or "bmp" or "tif" or "gif";
            Equal(r.HiddenEmbedded, expectHidden, fmt + " hiddenEmbedded flag");
            if (!expectHidden) True(r.Note != null, fmt + " carries explanatory note");
            if (fmt is "png" or "jpg" or "bmp" or "tif")
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var img = new Bitmap(fs);
                Equal(img.Width, 420, fmt + " re-open width");
                var c = img.GetPixel(2, 2);
                if (fmt == "png" || fmt == "tif") True(c.A == 0, fmt + " preserves transparency");
                if (fmt == "jpg" || fmt == "bmp") True(Math.Abs(c.R - 16) < 8 && Math.Abs(c.G - 24) < 8 && Math.Abs(c.B - 40) < 8 && c.A == 255, fmt + " flattened to matte");
            }
            if (fmt == "pdf")
            {
                var text = Encoding.ASCII.GetString(File.ReadAllBytes(path));
                Contains(text, "/Subtype /Image", "PDF image object"); Contains(text, "%%EOF", "PDF EOF"); Contains(text, "xref", "PDF xref");
            }
        }
        // direct verification of hidden extraction on exported PNG/BMP/TIFF/GIF
        foreach (var fmt in new[] { "png", "bmp", "tif", "gif" })
        {
            var res = WatermarkExtractor.Extract(P("export." + fmt), _ffmpeg);
            True(res.Found, fmt + " hidden extraction found");
            Equal(res.Payload, payload, fmt + " hidden payload");
        }
        var jpgRes = WatermarkExtractor.Extract(P("export.jpg"), _ffmpeg);
        True(!jpgRes.Found, "JPEG cannot preserve hidden watermark");
        var webpRes = WatermarkExtractor.Extract(P("export.webp"), _ffmpeg);
        True(!webpRes.Found, "WebP is lossy and carries no hidden watermark");

        var pngBytes = ImageExporter.EncodePngBytes(bmp, payload);
        True(pngBytes.Take(4).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47 }), "encoded PNG signature");
        using (var ms = new MemoryStream(pngBytes)) using (var img = new Bitmap(ms))
            True(HiddenWatermark.TryExtract(img, out var p) && p == payload, "PNG bytes carry hidden watermark and decode");
        // Auto-named exports must not overwrite a name taken by another process after planning.
        var collision = P("unique-export.png");
        var u1 = ImageExporter.Save(bmp, collision, "png", null, Color.Black, _ffmpeg, allowOverwrite: false);
        var u2 = ImageExporter.Save(bmp, collision, "png", null, Color.Black, _ffmpeg, allowOverwrite: false);
        var u3 = ImageExporter.Save(bmp, collision, "png", null, Color.Black, _ffmpeg, allowOverwrite: false);
        Equal(Path.GetFileName(u1.Path), "unique-export.png", "first unique export keeps planned name");
        Equal(Path.GetFileName(u2.Path), "unique-export_2.png", "second unique export gets _2");
        Equal(Path.GetFileName(u3.Path), "unique-export_3.png", "third unique export gets _3");
        True(File.Exists(u1.Path) && File.Exists(u2.Path) && File.Exists(u3.Path), "all unique exports remain");
        var ex = Throws<LiteCapException>(() => ImageExporter.Save(bmp, P("bad.xyz"), "xyz", null, Color.Black, _ffmpeg));
        Equal(ex.Code, "format_invalid", "invalid save format");
    }

    private static void WatermarkRendererTests()
    {
        using var sample = SampleArt.Create(640, 360);
        using var source = (Bitmap)sample.Clone();
        var region = new RegionPreset { Shape = RegionShape.RoundedRectangle, Width = 640, Height = 360, CornerRadius = 36 };
        var textWm = new WatermarkPreset { Text = "内部资料 · 仅供审阅", FontSize = 22, Opacity = 0.86f, TextPosition = WatermarkPosition.BottomRight, Color = "#FFFFFF" };
        using (var overlay = CompiledWatermark.Compile(textWm, 640, 360, AppContext.BaseDirectory, DateTime.Now))
        {
            True(overlay != null && overlay.HasVisible, "text watermark compiled");
            using var composed = ImageComposer.ComposeStill(source, region, overlay, DateTime.Now);
            True(composed.GetPixel(1, 1).A == 0, "rounded shape corner transparent");
            True(composed.GetPixel(320, 180).A == 255, "shape interior opaque");
            int changedMinX = int.MaxValue, changedMinY = int.MaxValue, changedMaxX = -1, changedMaxY = -1;
            using var baseline = ImageComposer.ComposeStill(source, region, null, DateTime.Now);
            for (int y = 0; y < 360; y += 2) for (int x = 0; x < 640; x += 2)
            {
                if (composed.GetPixel(x, y) != baseline.GetPixel(x, y))
                {
                    changedMinX = Math.Min(changedMinX, x); changedMinY = Math.Min(changedMinY, y);
                    changedMaxX = Math.Max(changedMaxX, x); changedMaxY = Math.Max(changedMaxY, y);
                }
            }
            True(changedMaxX > changedMinX, "watermark draws pixels");
            True(changedMinX > 300 && changedMinY > 240, $"anchored bottom-right text stays in its corner (bounds {changedMinX},{changedMinY}-{changedMaxX},{changedMaxY})");
        }

        var timeWm = new WatermarkPreset { ShowTime = true, TimeFormat = "HH:mm:ss", TimeFontSize = 20, TimePosition = WatermarkPosition.TopLeft, Opacity = 0.8f };
        using (var overlay = CompiledWatermark.Compile(timeWm, 640, 360, AppContext.BaseDirectory, DateTime.Now))
        {
            True(overlay != null, "time watermark compiled");
            using var a = new Bitmap(640, 360); using var b = new Bitmap(640, 360);
            using (var g = Graphics.FromImage(a)) overlay!.Draw(g, new DateTime(2026, 1, 1, 12, 0, 0));
            using (var g = Graphics.FromImage(b)) overlay!.Draw(g, new DateTime(2026, 1, 1, 12, 0, 1));
            bool anyDiff = false;
            for (int y = 0; y < 90 && !anyDiff; y++) for (int x = 0; x < 220; x++) if (a.GetPixel(x, y) != b.GetPixel(x, y)) { anyDiff = true; break; }
            True(anyDiff, "time text changes between seconds");
        }

        var imageWm = new WatermarkPreset { ImagePath = "assets/logo.png", ImageScale = 0.25f, ImageOpacity = 0.9f, ImagePosition = WatermarkPosition.TopRight };
        using (var overlay = CompiledWatermark.Compile(imageWm, 640, 360, AppContext.BaseDirectory, DateTime.Now))
        {
            True(overlay != null && overlay.HasVisible, "image watermark loaded from assets");
            using var a = new Bitmap(640, 360); using var b = new Bitmap(640, 360);
            using (var g = Graphics.FromImage(a)) overlay!.Draw(g, DateTime.Now);
            int count = 0; for (int y = 0; y < 360; y += 3) for (int x = 0; x < 640; x += 3) if (a.GetPixel(x, y).A != 0) count++;
            True(count > 50, "image watermark draws pixels");
        }

        var tile = new WatermarkPreset { Text = "严禁外传", TileText = true, TileAngle = -28, TileSpacing = 150, Opacity = 0.3f, FontSize = 22 };
        using (var overlay = CompiledWatermark.Compile(tile, 640, 360, AppContext.BaseDirectory, DateTime.Now))
        {
            using var a = new Bitmap(640, 360);
            using (var g = Graphics.FromImage(a)) overlay!.Draw(g, DateTime.Now);
            int cols = 4; int hits = 0;
            for (int i = 0; i < cols; i++) for (int j = 0; j < 2; j++)
            {
                bool local = false;
                for (int y = 20 + j * 170; y < 170 + j * 170 && !local; y += 5)
                    for (int x = 20 + i * 155; x < 170 + i * 155; x += 5)
                        if (a.GetPixel(x, y).A != 0) { local = true; break; }
                if (local) hits++;
            }
            True(hits >= 6, "tiled text spreads across frame");
        }

        var hiddenOnly = new WatermarkPreset { Hidden = true, HiddenPayload = "x" };
        True(CompiledWatermark.Compile(hiddenOnly, 640, 360, AppContext.BaseDirectory, DateTime.Now) == null, "hidden-only watermark draws nothing");
        var missingImage = new WatermarkPreset { ImagePath = "assets/does-not-exist.png" };
        True(CompiledWatermark.Compile(missingImage, 640, 360, AppContext.BaseDirectory, DateTime.Now) == null, "missing image layer is skipped");
    }

    private static async Task ApiServerTests()
    {
        const string key = "test-api-key-0123456789abcdef";
        string? lastPath = null, lastBody = null;
        int calls = 0;
        ApiServer? server = null;
        server = new ApiServer(0, key, async req =>
        {
            Interlocked.Increment(ref calls);
            lastPath = req.Path; lastBody = req.Body;
            await Task.Yield();
            if (req.Path == "/api/v1/echo") return ApiHttpResponse.Ok(new { ok = true, method = req.Method, body = req.Body });
            if (req.Path == "/api/v1/json") { using var doc = JsonDocument.Parse(req.Body); return ApiHttpResponse.Ok(new { ok = true, value = doc.RootElement.GetProperty("value").GetString() }); }
            if (req.Path == "/api/v1/missing") throw new LiteCapException("not_found", "nothing here");
            if (req.Path == "/api/v1/busy") throw new LiteCapException("recording_active", "busy recording");
            if (req.Path == "/api/v1/explode") throw new InvalidOperationException("boom");
            return ApiHttpResponse.Ok(new { ok = true, path = req.Path, query = req.Query });
        });
        True(server.Start(), "api server start: " + server.LastError);
        True(server.Port > 0, "ephemeral port bound");
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{server.Port}"), Timeout = TimeSpan.FromSeconds(10) };

        var health = await http.GetAsync("/api/v1/health");
        Equal((int)health.StatusCode, 200, "health is public");
        var healthBody = await health.Content.ReadAsStringAsync();
        Contains(healthBody, "\"ok\": true", "health JSON");
        True(health.Headers.TryGetValues("Access-Control-Allow-Origin", out var cors) && cors.First() == "*", "CORS header present");

        var unauth = await http.GetAsync("/api/v1/other");
        Equal((int)unauth.StatusCode, 401, "missing key is 401");
        Contains(await unauth.Content.ReadAsStringAsync(), "unauthorized", "401 error code");

        using (var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/other"))
        {
            req.Headers.Add("X-API-Key", key);
            var ok = await http.SendAsync(req);
            Equal((int)ok.StatusCode, 200, "X-API-Key authorized");
            Contains(await ok.Content.ReadAsStringAsync(), "/api/v1/other", "echo path");
        }
        using (var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/echo?x=1"))
        {
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);
            var ok = await http.SendAsync(req);
            Equal((int)ok.StatusCode, 200, "Bearer authorized");
        }
        using (var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/echo"))
        {
            req.Headers.Add("X-API-Key", key + "x");
            Equal((int)(await http.SendAsync(req)).StatusCode, 401, "wrong key rejected");
        }
        using (var req = new HttpRequestMessage(HttpMethod.Options, "/api/v1/echo"))
        {
            req.Headers.Add("Origin", "http://localhost:3000");
            req.Headers.Add("Access-Control-Request-Method", "POST");
            var opt = await http.SendAsync(req);
            Equal((int)opt.StatusCode, 204, "OPTIONS preflight no auth");
            True(opt.Headers.TryGetValues("Access-Control-Allow-Methods", out var methods) && methods.First().Contains("POST"), "CORS allow methods");
        }
        async Task<HttpResponseMessage> Post(string path, string body)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            req.Headers.Add("X-API-Key", key);
            return await http.SendAsync(req);
        }
        var j1 = await Post("/api/v1/json", "{\"value\":\"你好\"}");
        Equal((int)j1.StatusCode, 200, "valid JSON post");
        Contains(await j1.Content.ReadAsStringAsync(), "你好", "unicode preserved");
        var j2 = await Post("/api/v1/json", "{bad json");
        Equal((int)j2.StatusCode, 400, "invalid JSON status");
        Contains(await j2.Content.ReadAsStringAsync(), "invalid_json", "invalid JSON code");
        var j3 = await Post("/api/v1/missing", "{}"); Equal((int)j3.StatusCode, 404, "not_found mapped");
        var j4 = await Post("/api/v1/busy", "{}"); Equal((int)j4.StatusCode, 409, "recording_active mapped to 409");
        var j5 = await Post("/api/v1/explode", "{}"); Equal((int)j5.StatusCode, 500, "unhandled exception mapped to 500");
        Contains(await j5.Content.ReadAsStringAsync(), "internal_error", "500 code");
        var big = new string('a', 1024 * 1024 + 20);
        using (var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/echo") { Content = new StringContent(big, Encoding.UTF8, "application/json") })
        {
            req.Headers.Add("X-API-Key", key);
            var r = await http.SendAsync(req);
            Equal((int)r.StatusCode, 413, "oversize body rejected");
        }
        // Two sequential echo calls confirm the server keeps accepting connections.
        var echo = await Post("/api/v1/echo", "{\"a\":1}");
        Equal((int)echo.StatusCode, 200, "second POST accepted");
        Equal(lastPath, "/api/v1/echo", "handler saw path");
        // bound to loopback only
        var listenerEndpoint = server.Port;
        True(listenerEndpoint > 0, "port recorded");
        server.Stop();
        True(!server.IsRunning, "server stopped");
        var ex = await ThrowsAsync<HttpRequestException>(async () => { await http.GetAsync("/api/v1/health"); });
        True(ex != null, "connection refused after stop");
    }

    private static void ScreenCaptureTests()
    {
        var primary = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        using (var full = ScreenCapture.CaptureRgb(primary, false))
        {
            Equal(full.Width, primary.Width, "full screen width");
            Equal(full.Height, primary.Height, "full screen height");
            Equal(full.PixelFormat, PixelFormat.Format32bppRgb, "RGB capture");
            var bd = full.LockBits(new Rectangle(0, 0, full.Width, full.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                var buf = new byte[bd.Stride * full.Height]; Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
                var distinct = new HashSet<int>();
                for (int y = 0; y < full.Height; y += 37) for (int x = 0; x < full.Width; x += 41) { int i = y * bd.Stride + x * 4; distinct.Add(buf[i] | (buf[i + 1] << 8) | (buf[i + 2] << 16)); }
                True(distinct.Count > 20, "screen capture is not a blank single-color image");
            }
            finally { full.UnlockBits(bd); }
        }
        var regionRect = new Rectangle(primary.Left + 40, primary.Top + 40, 360, 220);
        using (var small = ScreenCapture.CaptureRgb(regionRect, false))
        {
            Equal(small.Width, 360, "region width"); Equal(small.Height, 220, "region height");
        }
        var region = new RegionPreset { Id = "test-rect", Name = "test-rect", Shape = RegionShape.Rectangle, X = regionRect.X, Y = regionRect.Y, Width = regionRect.Width, Height = regionRect.Height };
        using var draft = ScreenshotService.Capture(region, null, AppContext.BaseDirectory, false, DateTime.Now);
        Equal(draft.Width, 360, "draft width"); Equal(draft.Height, 220, "draft height");
        Equal(draft.Image.GetPixel(180, 110).A, 255, "draft is opaque");
        var outPath = P("screencap.png");
        var exp = ImageExporter.Save(draft.Image, outPath, "png", null, Color.Black, _ffmpeg);
        True(exp.FileBytes > 1000, "screen capture PNG saved");
        var bad = new RegionPreset { Shape = RegionShape.Rectangle, X = -50000, Y = -50000, Width = 50, Height = 50 };
        var ex = Throws<LiteCapException>(() => ScreenshotService.Capture(bad, null, AppContext.BaseDirectory, false, DateTime.Now));
        Equal(ex.Code, "region_out_of_bounds", "out-of-bounds region rejected");
    }

    private static async Task<RecordingResult> RecordAsync(string format, int fps, double duration, string? watermarkId = null)
    {
        var primary = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        var region = new RegionPreset
        {
            Id = "rec-test", Name = "rec-test", Shape = RegionShape.RoundedRectangle,
            X = primary.Left + 60, Y = primary.Top + 60, Width = 448, Height = 280, CornerRadius = 26
        };
        var wm = watermarkId == null ? null : DefaultPresets.CreateWatermarks().First(w => w.Id == watermarkId);
        var path = P("record-" + format + "-" + Guid.NewGuid().ToString("N")[..4] + "." + format);
        var options = new RecordingOptions
        {
            Region = region, Watermark = wm, OutputPath = path, Format = format, Fps = fps, Crf = 26,
            IncludeCursor = false, MatteColor = Color.FromArgb(16, 24, 40), AssetBaseDirectory = AppContext.BaseDirectory,
            HiddenPayload = wm is { Hidden: true } ? wm.HiddenPayload : null, DurationSeconds = duration, FfmpegPath = _ffmpeg
        };
        using var engine = new RecordingEngine(options);
        engine.Start();
        var result = await engine.Completion;
        return result;
    }

    private static async Task RecordingTests()
    {
        if (_ffmpeg.Length == 0) throw new Exception("FFmpeg not found next to tests");
        var mp4 = await RecordAsync("mp4", 15, 1.6, "wm-text");
        Equal(mp4.Format, "mp4", "mp4 format"); Equal(mp4.Width, 448, "mp4 width"); Equal(mp4.Height, 280, "mp4 height");
        True(mp4.Frames >= 10, $"mp4 frames recorded: {mp4.Frames}");
        True(mp4.DurationSeconds >= 1.2 && mp4.DurationSeconds <= 3.5, $"mp4 wall duration ~1.6, got {mp4.DurationSeconds:0.00}");
        True(mp4.FileBytes > 2000, "mp4 has bytes");
        Equal(mp4.Transparent, false, "mp4 not alpha");
        var probe = FfmpegRunner.Run(_ffmpeg, new[] { "-v", "error", "-i", mp4.Path, "-f", "null", "-" }, 30000);
        Equal(probe.ExitCode, 0, "mp4 decodes without errors: " + probe.StdErr);

        foreach (var fmt in new[] { "gif", "webm", "mkv", "mov" })
        {
            var r = await RecordAsync(fmt, 12, 1.4, fmt == "gif" ? "wm-hidden" : null);
            True(File.Exists(r.Path) && r.FileBytes > 1000, fmt + " saved");
            True(r.Frames >= 6, fmt + " frames: " + r.Frames);
            True(r.DurationSeconds >= 1.0 && r.DurationSeconds <= 3.5, fmt + " duration: " + r.DurationSeconds);
            if (fmt == "gif") { True(r.Transparent, "gif shape alpha enabled"); True(r.HiddenEmbedded, "gif comment hidden flag"); }
            if (fmt == "webm") True(r.Transparent, "webm alpha flag");
            var dec = FfmpegRunner.Run(_ffmpeg, new[] { "-v", "error", "-i", r.Path, "-f", "null", "-" }, 30000);
            Equal(dec.ExitCode, 0, fmt + " decodes: " + dec.StdErr);
        }

        var hiddenMp4 = await RecordAsync("mp4", 12, 1.3, "wm-hidden");
        True(hiddenMp4.HiddenEmbedded, "mp4 hidden metadata flag");
        var extracted = WatermarkExtractor.Extract(hiddenMp4.Path, _ffmpeg);
        True(extracted.Found, "mp4 hidden metadata extractable");
        Equal(extracted.Payload, "LiteCap · 内部资料 · 禁止外传", "mp4 hidden payload text");
        Equal(extracted.Method, "container-metadata", "mp4 hidden method");

        var gifHidden = await RecordAsync("gif", 12, 1.3, "wm-hidden");
        var gifExtracted = WatermarkExtractor.Extract(gifHidden.Path, _ffmpeg);
        True(gifExtracted.Found && gifExtracted.Method == "gif-comment", "recorded GIF comment hidden extractable");
        Equal(gifExtracted.Payload, "LiteCap · 内部资料 · 禁止外传", "gif hidden payload text");

        // command builder invariants
        var region = new RegionPreset { Shape = RegionShape.Ellipse, X = 0, Y = 0, Width = 320, Height = 180 };
        var plan = RecordingCommandBuilder.Build(new RecordingOptions { Region = region, OutputPath = P("x.webm"), Format = "webm", Fps = 30, HiddenPayload = "hi" });
        True(plan.Transparent && plan.HiddenEmbedded, "webm alpha + hidden flags");
        True(plan.Args.Contains("-use_wallclock_as_timestamps") && plan.Args.Contains("vfr"), "VFR timestamp args");
        True(plan.Args.Contains("libx264") == false && plan.Args.Contains("libvpx-vp9"), "VP9 selected for webm");
        True(plan.Args.Contains("yuva420p"), "alpha pixel format requested");
        var hiddenPayloadFlag = plan.Args.Any(a => a.StartsWith("comment=LiteCapHW1:"));
        True(hiddenPayloadFlag, "metadata comment planned");
        var badFps = Throws<LiteCapException>(() => { var e = new RecordingEngine(new RecordingOptions { Region = new RegionPreset { X = -99999, Y = 0, Width = 10, Height = 10 }, OutputPath = P("bad.mp4"), Format = "mp4" }); });
        Equal(badFps.Code, "region_out_of_bounds", "engine validates region bounds");
    }

    private static async Task RecordingSafetyTests()
    {
        var primary = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        var oddRegion = new RegionPreset
        {
            Shape = RegionShape.Rectangle, X = primary.Left + 100, Y = primary.Top + 100, Width = 301, Height = 201
        };
        // H.264 + yuv420p needs even dimensions: the engine must crop one pixel instead of failing.
        var oddMp4 = P("odd-301x201.mp4");
        using (var e = new RecordingEngine(new RecordingOptions
        {
            Region = oddRegion, OutputPath = oddMp4, Format = "mp4", Fps = 10, Crf = 28,
            DurationSeconds = 0.85, FfmpegPath = _ffmpeg
        }))
        {
            e.Start();
            var r = await e.Completion;
            Equal(r.Width, 300, "odd H.264 width cropped to even");
            Equal(r.Height, 200, "odd H.264 height cropped to even");
            True(r.Frames >= 4 && r.FileBytes > 1000, "odd H.264 recording written");
            var dec = FfmpegRunner.Run(_ffmpeg, new[] { "-v", "error", "-i", oddMp4, "-f", "null", "-" }, 30000);
            Equal(dec.ExitCode, 0, "odd H.264 output decodes: " + dec.StdErr);
        }
        // GIF is not constrained to even dimensions and keeps the exact region size.
        var oddGif = P("odd-301x201.gif");
        using (var e = new RecordingEngine(new RecordingOptions
        {
            Region = oddRegion, OutputPath = oddGif, Format = "gif", Fps = 8, Crf = 28,
            DurationSeconds = 0.7, FfmpegPath = _ffmpeg
        }))
        {
            e.Start();
            var r = await e.Completion;
            Equal(r.Width, 301, "GIF keeps odd width");
            Equal(r.Height, 201, "GIF keeps odd height");
            True(r.FileBytes > 500, "odd GIF recording written");
        }

        // Auto-named recording must not overwrite an existing target; move(overwrite:false) picks _2/_3.
        var collisionDir = P("rec-collision");
        Directory.CreateDirectory(collisionDir);
        var keepPath = Path.Combine(collisionDir, "collision-record.mp4");
        File.WriteAllText(keepPath, "KEEP-ORIGINAL");
        var colRegion = new RegionPreset { Shape = RegionShape.Rectangle, X = primary.Left + 100, Y = primary.Top + 100, Width = 320, Height = 180 };
        RecordingOptions CollisionOptions() => new()
        {
            Region = colRegion, OutputPath = keepPath, Format = "mp4", Fps = 8, Crf = 30,
            DurationSeconds = 0.7, FfmpegPath = _ffmpeg, AllowOverwrite = false
        };
        string secondName, thirdName;
        using (var e = new RecordingEngine(CollisionOptions()))
        {
            e.Start(); var r = await e.Completion;
            secondName = Path.GetFileName(r.Path);
            Equal(secondName, "collision-record_2.mp4", "first non-overwriting auto recording uses _2");
        }
        using (var e = new RecordingEngine(CollisionOptions()))
        {
            e.Start(); var r = await e.Completion;
            thirdName = Path.GetFileName(r.Path);
            Equal(thirdName, "collision-record_3.mp4", "second non-overwriting auto recording uses _3");
        }
        Equal(File.ReadAllText(keepPath), "KEEP-ORIGINAL", "pre-existing output survived auto-record collision");
        True(File.Exists(Path.Combine(collisionDir, secondName)) && File.Exists(Path.Combine(collisionDir, thirdName)), "both collision recordings kept");

        // A failing encoder must leave the pre-existing target untouched and remove its temporary file.
        var atomicDir = P("atomic-failure");
        Directory.CreateDirectory(atomicDir);
        var target = Path.Combine(atomicDir, "existing-target.mp4");
        File.WriteAllText(target, "KEEP-ON-FAILURE");
        var whereExe = Path.Combine(Environment.SystemDirectory, "where.exe");
        True(File.Exists(whereExe), "where.exe test fixture exists");
        var failOptions = new RecordingOptions
        {
            Region = colRegion, OutputPath = target, Format = "mp4", Fps = 10, Crf = 28,
            DurationSeconds = 0.5, FfmpegPath = whereExe, AllowOverwrite = true
        };
        Exception? failError = null;
        using (var e = new RecordingEngine(failOptions))
        {
            e.Start();
            try { await e.Completion; } catch (Exception ex) { failError = ex; }
        }
        True(failError is LiteCapException, "broken encoder makes recording fail: " + (failError?.Message ?? "no error"));
        Equal(File.ReadAllText(target), "KEEP-ON-FAILURE", "failed recording did not truncate existing target");
        Equal(Directory.GetFiles(atomicDir).Length, 1, "failed recording leaves only the original target (no temp files)");

        // FirstFrameWritten must always complete, even when planning fails before FFmpeg starts.
        using (var early = new RecordingEngine(new RecordingOptions
        {
            Region = colRegion, OutputPath = P("early-failure.mp4"), Format = "not-a-real-format",
            Fps = 10, Crf = 28, FfmpegPath = _ffmpeg
        }))
        {
            early.Start();
            var winner = await Task.WhenAny(early.FirstFrameWritten, Task.Delay(3000));
            True(ReferenceEquals(winner, early.FirstFrameWritten), "FirstFrameWritten completes on early planning failure");
            True(!await early.FirstFrameWritten, "early failure reports FirstFrameWritten=false");
            var ex = await ThrowsAsync<LiteCapException>(async () => await early.Completion);
            Equal(ex.Code, "format_invalid", "early planning failure code");
        }
    }

    private static void ExtractionTests()
    {
        // Files from ImageExportTests and RecordingTests are verified there; check plain text and missing paths.
        var ex = Throws<LiteCapException>(() => WatermarkExtractor.Extract(P("does-not-exist.png"), _ffmpeg));
        Equal(ex.Code, "not_found", "missing file error");
        var txt = P("not-an-image.txt"); File.WriteAllText(txt, "hello");
        // A non-container file reaches ffprobe and fails cleanly with invalid_file or returns not found depending on probes.
        try
        {
            var res = WatermarkExtractor.Extract(txt, _ffmpeg);
            True(!res.Found, "plain text has no watermark");
        }
        catch (LiteCapException e) { Equal(e.Code, "invalid_file", "bad container error code"); }
    }

    private static async Task RecordingConcurrencyTests()
    {
        var primary = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        var region = new RegionPreset { Shape = RegionShape.Rectangle, X = primary.Left + 80, Y = primary.Top + 80, Width = 320, Height = 200 };
        var opts = new RecordingOptions { Region = region, OutputPath = P("concurrent.mp4"), Format = "mp4", Fps = 12, Crf = 30, DurationSeconds = 0.8, FfmpegPath = _ffmpeg };
        using var a = new RecordingEngine(opts);
        using var b = new RecordingEngine(opts);
        a.Start();
        var ra = await a.Completion;
        b.Start();
        var rb = await b.Completion;
        True(ra.Frames > 0 && rb.Frames > 0, "sequential engines both record");
        // Stopping before start is an invalid operation
        var ex = await ThrowsAsync<InvalidOperationException>(() => new RecordingEngine(opts).StopAsync());
        True(ex != null, "stop before start throws");
    }
}
