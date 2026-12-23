using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;
using LiteCap.Core;

namespace LiteCap.App;

internal sealed class RegionSelectionResult
{
    public Rectangle Bounds { get; init; }
    public RegionShape Shape { get; init; }
    public float CornerRadius { get; init; }
    public List<NormalizedPoint> Points { get; init; } = new();
}

internal static class RegionSelector
{
    public static async Task<RegionSelectionResult?> PickAsync(RegionShape shape, float cornerRadius)
    {
        var coordinator = new SelectionCoordinator(shape, cornerRadius);
        return await coordinator.RunAsync();
    }

    private sealed class SelectionCoordinator
    {
        private readonly RegionShape _shape;
        private readonly float _radius;
        private readonly TaskCompletionSource<RegionSelectionResult?> _tcs =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<RegionOverlayForm> _forms = new();
        private bool _finished;

        public SelectionCoordinator(RegionShape shape, float radius) { _shape = shape; _radius = radius; }

        public async Task<RegionSelectionResult?> RunAsync()
        {
            try
            {
                // Capture every monitor BEFORE showing any overlay, so one overlay is not captured by another.
                foreach (var screen in Screen.AllScreens)
                {
                    var overlay = new RegionOverlayForm(screen, _shape, _radius, this);
                    _forms.Add(overlay);
                }
                foreach (var f in _forms) f.Show();
                _forms[0].Activate();
                _forms[0].Focus();
                return await _tcs.Task.ConfigureAwait(true);
            }
            finally
            {
                foreach (var f in _forms)
                {
                    try { if (!f.IsDisposed) { f.Close(); f.Dispose(); } } catch { }
                }
            }
        }

        public void Complete(RegionSelectionResult? result)
        {
            if (_finished) return;
            _finished = true;
            foreach (var f in _forms)
            {
                try { if (!f.IsDisposed) f.Close(); } catch { }
            }
            _tcs.TrySetResult(result);
        }
    }

    private sealed class RegionOverlayForm : Form
    {
        private readonly Rectangle _screenBounds;
        private readonly RegionShape _shape;
        private readonly float _cornerRadius;
        private readonly SelectionCoordinator _coordinator;
        private readonly Bitmap _backdrop;
        private readonly List<Point> _lasso = new();
        private Point _start, _current;
        private bool _dragging;
        private bool _finished;

        public RegionOverlayForm(Screen screen, RegionShape shape, float radius, SelectionCoordinator coordinator)
        {
            _screenBounds = screen.Bounds;
            _shape = shape;
            _cornerRadius = radius;
            _coordinator = coordinator;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = _screenBounds;
            TopMost = true;
            KeyPreview = true;
            BackColor = Color.Black;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Cross;
            Text = "LiteCap 区域选择";
            _backdrop = ScreenCapture.CaptureRgb(_screenBounds, false);
            MouseDown += OnMouseDown;
            MouseMove += OnMouseMove;
            MouseUp += OnMouseUp;
            KeyDown += OnKeyDown;
            FormClosed += (_, _) => { if (!_finished) { _finished = true; _coordinator.Complete(null); } };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW: keep overlays out of Alt+Tab
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            Focus();
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                Cancel();
            }
        }

        private void Cancel()
        {
            if (_finished) return;
            _finished = true;
            _coordinator.Complete(null);
        }

        private void OnMouseDown(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { Cancel(); return; }
            if (e.Button != MouseButtons.Left) return;
            _dragging = true;
            _start = _current = ClampPoint(e.Location);
            _lasso.Clear();
            if (_shape == RegionShape.Freeform) _lasso.Add(_start);
            Capture = true;
            Invalidate();
        }

        private void OnMouseMove(object? sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            var p = ClampPoint(e.Location);
            _current = p;
            if (_shape == RegionShape.Freeform)
            {
                if (_lasso.Count == 0 || Distance(_lasso[^1], p) >= 2) _lasso.Add(p);
            }
            Invalidate();
        }

        private void OnMouseUp(object? sender, MouseEventArgs e)
        {
            if (!_dragging || e.Button != MouseButtons.Left) return;
            _dragging = false;
            Capture = false;
            _current = ClampPoint(e.Location);
            RegionSelectionResult? result = null;

            if (_shape == RegionShape.Freeform)
            {
                if (_lasso.Count >= 4)
                {
                    int step = Math.Max(1, _lasso.Count / 900);
                    var sampled = new List<Point>();
                    for (int i = 0; i < _lasso.Count; i += step) sampled.Add(_lasso[i]);
                    if (Distance(sampled[^1], _lasso[^1]) > 0) sampled.Add(_lasso[^1]);
                    int minX = sampled.Min(p => p.X), maxX = sampled.Max(p => p.X);
                    int minY = sampled.Min(p => p.Y), maxY = sampled.Max(p => p.Y);
                    int w = maxX - minX, h = maxY - minY;
                    if (w >= 12 && h >= 12 && sampled.Count >= 3)
                    {
                        var points = sampled.Select(p => new NormalizedPoint(
                            (float)(p.X - minX) / w, (float)(p.Y - minY) / h)).ToList();
                        result = new RegionSelectionResult
                        {
                            Bounds = new Rectangle(_screenBounds.X + minX, _screenBounds.Y + minY, w, h),
                            Shape = RegionShape.Freeform, CornerRadius = 0f, Points = points
                        };
                    }
                }
            }
            else
            {
                var rect = Normalize(_start, _current);
                if (rect.Width >= 12 && rect.Height >= 12)
                {
                    var temp = BuildPreset(rect, _shape, _cornerRadius);
                    if (ShapeGeometry.ContainsPoint(temp, rect.Width / 2f, rect.Height / 2f))
                    {
                        result = new RegionSelectionResult
                        {
                            Bounds = new Rectangle(_screenBounds.X + rect.X, _screenBounds.Y + rect.Y, rect.Width, rect.Height),
                            Shape = _shape, CornerRadius = _cornerRadius
                        };
                    }
                }
            }

            if (result == null)
            {
                _lasso.Clear();
                Invalidate();
                return;
            }
            _finished = true;
            _coordinator.Complete(result);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImageUnscaled(_backdrop, 0, 0);
            using (var dim = new SolidBrush(Color.FromArgb(128, 3, 7, 18)))
                g.FillRectangle(dim, ClientRectangle);

            Rectangle? currentRect = null;
            using var path = BuildCurrentPath(out var rectOrNull);
            if (path != null && rectOrNull.HasValue)
            {
                currentRect = rectOrNull.Value;
                var state = g.Save();
                // Replace the current clip with our selection to reveal the original backdrop there.
                g.SetClip(path, CombineMode.Replace);
                g.DrawImageUnscaled(_backdrop, 0, 0);
                g.ResetClip();
                g.Restore(state);
                using var dimEdge = new Pen(Color.FromArgb(155, 99, 102, 241), 2.5f) { LineJoin = LineJoin.Round };
                g.DrawPath(dimEdge, path);
                using var inner = new Pen(Color.FromArgb(230, 255, 255, 255), 1f) { DashStyle = DashStyle.Dash, DashPattern = new[] { 4f, 4f } };
                g.DrawPath(inner, path);
            }

            DrawHint(g);
            if (currentRect.HasValue && (_dragging || _shape == RegionShape.Freeform))
                DrawSizeBadge(g, currentRect.Value);
        }

        private GraphicsPath? BuildCurrentPath(out Rectangle? rectOut)
        {
            rectOut = null;
            if (!_dragging) return null;
            if (_shape == RegionShape.Freeform)
            {
                if (_lasso.Count < 2) return null;
                var p = new GraphicsPath(FillMode.Winding);
                p.AddPolygon(_lasso.ToArray());
                rectOut = Normalize(_lasso[0], _lasso[^1]);
                int minX = _lasso.Min(x => x.X), maxX = _lasso.Max(x => x.X);
                int minY = _lasso.Min(x => x.Y), maxY = _lasso.Max(x => x.Y);
                rectOut = new Rectangle(minX, minY, Math.Max(1, maxX - minX), Math.Max(1, maxY - minY));
                return p;
            }
            var rect = Normalize(_start, _current);
            if (rect.Width < 2 || rect.Height < 2) return null;
            rectOut = rect;
            var preset = BuildPreset(rect, _shape, _cornerRadius);
            var local = ShapeGeometry.CreatePath(preset, rect.Width, rect.Height);
            using var matrix = new Matrix();
            matrix.Translate(rect.X, rect.Y);
            local.Transform(matrix);
            return local;
        }

        private void DrawHint(Graphics g)
        {
            string text = _shape == RegionShape.Freeform
                ? "按住鼠标拖动圈出任意形状  ·  松开完成  ·  Esc / 右键取消"
                : "按住鼠标拖动框选区域  ·  松开完成  ·  Esc / 右键取消";
            using var font = Theme.F(10f, FontStyle.Bold);
            var size = g.MeasureString(text, font);
            float w = Math.Min(Width - 32, size.Width + 36), h = 42;
            float x = (Width - w) / 2f, y = 26;
            using var bar = Theme.RoundedRect(new RectangleF(x, y, w, h), 12);
            using var bg = new SolidBrush(Color.FromArgb(225, 10, 15, 30));
            g.FillPath(bg, bar);
            using var pen = new Pen(Color.FromArgb(90, 165, 180, 252), 1f);
            g.DrawPath(pen, bar);
            using var tb = new SolidBrush(Color.White);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            g.DrawString(text, font, tb, new RectangleF(x + 8, y, w - 16, h), sf);
        }

        private void DrawSizeBadge(Graphics g, Rectangle rect)
        {
            string text = $"{rect.Width} × {rect.Height} px";
            using var font = Theme.F(9.5f, FontStyle.Bold);
            var size = g.MeasureString(text, font);
            float w = size.Width + 22, h = 27;
            float x = Math.Clamp(rect.X + (rect.Width - w) / 2f, 6, Math.Max(6, Width - w - 6));
            float y = rect.Y > h + 14 ? rect.Y - h - 8 : Math.Min(Height - h - 6, rect.Bottom + 8);
            using var bg = Theme.RoundedRect(new RectangleF(x, y, w, h), 8);
            using var brush = new SolidBrush(Color.FromArgb(235, 79, 70, 229));
            g.FillPath(brush, bg);
            using var tb = new SolidBrush(Color.White);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(text, font, tb, new RectangleF(x, y, w, h), sf);
        }

        private Point ClampPoint(Point p) => new(Math.Clamp(p.X, 0, Math.Max(0, Width - 1)), Math.Clamp(p.Y, 0, Math.Max(0, Height - 1)));

        private static Rectangle Normalize(Point a, Point b) =>
            Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

        private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (double)(a.X - b.X) + (a.Y - b.Y) * (double)(a.Y - b.Y));

        private static RegionPreset BuildPreset(Rectangle rect, RegionShape shape, float radius) => new()
        {
            Shape = shape, X = 0, Y = 0, Width = Math.Max(1, rect.Width), Height = Math.Max(1, rect.Height), CornerRadius = radius
        };

        protected override void Dispose(bool disposing)
        {
            if (disposing) _backdrop.Dispose();
            base.Dispose(disposing);
        }
    }
}
