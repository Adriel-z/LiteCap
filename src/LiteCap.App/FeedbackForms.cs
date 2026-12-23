using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using LiteCap.Core;

namespace LiteCap.App;

internal enum ToastKind { Info, Success, Warning, Error }

internal sealed class ToastForm : Form
{
    private readonly string _title;
    private readonly string _message;
    private readonly ToastKind _kind;
    private readonly Action? _onClick;
    private readonly System.Windows.Forms.Timer _timer;
    private bool _hover;

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x00000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            return cp;
        }
    }

    public ToastForm(string title, string message, ToastKind kind, Action? onClick)
    {
        _title = title;
        _message = message;
        _kind = kind;
        _onClick = onClick;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(392, 78);
        BackColor = Color.FromArgb(15, 23, 42);
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        Cursor = onClick != null ? Cursors.Hand : Cursors.Default;
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        Location = new Point(area.Right - Width - 18, area.Bottom - Height - 18);
        UpdateRegionShape();
        _timer = new System.Windows.Forms.Timer { Interval = 4500 };
        _timer.Tick += (_, _) => Close();
        MouseEnter += (_, _) => { _hover = true; _timer.Stop(); Invalidate(); };
        MouseLeave += (_, _) => { _hover = false; _timer.Start(); Invalidate(); };
        Click += (_, _) => { if (_onClick != null) { var a = _onClick; Close(); a(); } };
        Shown += (_, _) => _timer.Start();
        FormClosed += (_, _) => _timer.Dispose();
    }

    private void UpdateRegionShape()
    {
        using var p = Theme.RoundedRect(new RectangleF(0, 0, Width, Height), 15);
        Region = new Region(p);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        Color accent = _kind switch
        {
            ToastKind.Success => Color.FromArgb(52, 211, 153),
            ToastKind.Warning => Color.FromArgb(251, 191, 36),
            ToastKind.Error => Color.FromArgb(251, 113, 133),
            _ => Color.FromArgb(129, 140, 248)
        };
        using (var line = new SolidBrush(accent))
            g.FillRectangle(line, 0, 13, 4, Height - 26);
        using (var circle = new SolidBrush(Color.FromArgb(38, accent)))
            g.FillEllipse(circle, 20, 20, 38, 38);
        using (var markBrush = new SolidBrush(accent))
        using (var markFont = Theme.F(15f, FontStyle.Bold))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            string mark = _kind switch { ToastKind.Success => "✓", ToastKind.Warning => "!", ToastKind.Error => "×", _ => "i" };
            g.DrawString(mark, markFont, markBrush, new RectangleF(20, 20, 38, 38), sf);
        }
        using var tf = Theme.F(10f, FontStyle.Bold);
        using var mf = Theme.F(8.7f);
        using var tb = new SolidBrush(Color.White);
        using var mb = new SolidBrush(Color.FromArgb(186, 203, 213, 225));
        using var nw = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
        g.DrawString(_title, tf, tb, new RectangleF(72, 11, Width - 92, 26), nw);
        g.DrawString(_message, mf, mb, new RectangleF(72, 39, Width - 94, 24), nw);
        if (_onClick != null)
        {
            using var hintFont = Theme.F(8f, FontStyle.Bold);
            using var hintBrush = new SolidBrush(accent);
            using var right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
            g.DrawString(_hover ? "点击查看 →" : "点击查看", hintFont, hintBrush, new RectangleF(Width - 92, 39, 78, 24), right);
        }
    }
}

internal sealed class CountdownForm : Form
{
    private readonly string _action;
    private readonly CancellationTokenSource _cts = new();
    private int _number;
    private float _progress;

    protected override bool ShowWithoutActivation => true;

    public CountdownForm(int seconds, string action)
    {
        _action = action;
        _number = seconds;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        ClientSize = new Size(340, 172);
        BackColor = Color.FromArgb(15, 23, 42);
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        KeyPreview = true;
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
        using var path = Theme.RoundedRect(new RectangleF(0, 0, Width, Height), 20);
        Region = new Region(path);
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { _cts.Cancel(); e.Handled = true; } };
    }

    public static async Task<bool> RunAsync(int seconds, string action)
    {
        if (seconds <= 0) return true;
        using var form = new CountdownForm(seconds, action);
        form.Show();
        form.Activate();
        try
        {
            for (int remaining = seconds; remaining > 0; remaining--)
            {
                form.SetStep(remaining, 1f - (remaining - 1) / (float)seconds);
                try { await Task.Delay(1000, form._cts.Token).ConfigureAwait(true); }
                catch (OperationCanceledException) { return false; }
            }
            return true;
        }
        finally
        {
            form.Close();
        }
    }

    private void SetStep(int number, float progress)
    {
        _number = number;
        _progress = Math.Clamp(progress, 0f, 1f);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        using var titleFont = Theme.F(11f, FontStyle.Bold);
        using var white = new SolidBrush(Color.White);
        using var muted = new SolidBrush(Color.FromArgb(160, 203, 213, 225));
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(_action, titleFont, white, new RectangleF(0, 14, Width, 24), sf);
        // Circular countdown ring
        var ringRect = new RectangleF(Width / 2f - 32, 44, 64, 64);
        using var ringBg = new Pen(Color.FromArgb(55, 148, 163, 184), 5f);
        g.DrawEllipse(ringBg, ringRect);
        using var ring = new Pen(Color.FromArgb(129, 140, 248), 5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(ring, ringRect, -90, 360f * Math.Max(0.02f, _progress));
        using var numFont = Theme.F(25f, FontStyle.Bold);
        g.DrawString(_number.ToString(), numFont, white, ringRect, sf);
        using var hintFont = Theme.F(8.5f);
        g.DrawString("按 Esc 取消", hintFont, muted, new RectangleF(0, Height - 38, Width, 22), sf);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _cts.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class RecordingPillForm : Form
{
    private TimeSpan _elapsed;
    private bool _pulse;
    private readonly System.Windows.Forms.Timer _timer;
    public event EventHandler? StopRequested;

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008; // NOACTIVATE | TOOLWINDOW | TOPMOST
            return cp;
        }
    }

    public RecordingPillForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(252, 46);
        BackColor = Color.FromArgb(15, 23, 42);
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        using var p = Theme.RoundedRect(new RectangleF(0, 0, Width, Height), 14);
        Region = new Region(p);
        Cursor = Cursors.Hand;
        _timer = new System.Windows.Forms.Timer { Interval = 500 };
        _timer.Tick += (_, _) => { _pulse = !_pulse; Invalidate(); };
        MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) StopRequested?.Invoke(this, EventArgs.Empty); };
        Shown += (_, _) => _timer.Start();
        FormClosed += (_, _) => _timer.Dispose();
    }

    public void UpdateElapsed(TimeSpan elapsed)
    {
        _elapsed = elapsed;
        Invalidate();
    }

    /// <summary>Places the pill only if it is fully outside the capture rectangle.</summary>
    public bool ShowOutside(Rectangle captureRect)
    {
        int w = Width, h = Height, gap = 10;
        foreach (var screen in Screen.AllScreens)
        {
            var wa = screen.WorkingArea;
            var candidates = new[]
            {
                new Point(captureRect.Left + (captureRect.Width - w) / 2, captureRect.Top - h - gap),
                new Point(captureRect.Left + (captureRect.Width - w) / 2, captureRect.Bottom + gap),
                new Point(captureRect.Right + gap, captureRect.Top + 12),
                new Point(captureRect.Left - w - gap, captureRect.Top + 12),
                new Point(wa.Right - w - 12, wa.Top + 12),
                new Point(wa.Right - w - 12, wa.Bottom - h - 12),
                new Point(wa.Left + 12, wa.Top + 12),
                new Point(wa.Left + 12, wa.Bottom - h - 12)
            };
            foreach (var c in candidates)
            {
                var r = new Rectangle(c.X, c.Y, w, h);
                if (!wa.Contains(r)) continue;
                if (r.IntersectsWith(captureRect)) continue;
                Location = c;
                Show();
                return true;
            }
        }
        return false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        int alpha = _pulse ? 255 : 120;
        using (var dot = new SolidBrush(Color.FromArgb(alpha, 244, 63, 94)))
            g.FillEllipse(dot, 15, Height / 2f - 5, 10, 10);
        using var font = Theme.F(9.4f, FontStyle.Bold);
        using var white = new SolidBrush(Color.White);
        using var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
        g.DrawString($"录制中  {FormatElapsed(_elapsed)}", font, white, new RectangleF(34, 0, 140, Height), sf);
        var btn = new RectangleF(Width - 70, 8, 60, Height - 16);
        using var bp = Theme.RoundedRect(btn, 8);
        using var bb = new SolidBrush(Color.FromArgb(225, 29, 72));
        g.FillPath(bb, bp);
        using var bf = Theme.F(8.5f, FontStyle.Bold);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString("停止", bf, white, btn, center);
    }

    private static string FormatElapsed(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"mm\:ss");
}
