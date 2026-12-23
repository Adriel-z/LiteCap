using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;
using LiteCap.Core;

namespace LiteCap.App;

internal sealed partial class MainForm : Form
{
    private const int HotkeyShotId = 0x4C01;
    private const int HotkeyRecordId = 0x4C02;
    private const int WmHotkey = 0x0312;

    private readonly bool _startHidden;
    private readonly string _assetBaseDir;
    private AppSettings _settings;
    private readonly string? _ffmpegPath;
    private readonly string? _ffprobePath;
    private bool _runtimeInitialized;
    private bool _isShuttingDown;
    private bool _isExiting;
    private bool _isUiBusy;
    private bool _selectionActive;
    private int _modalDepth;
    private bool _hasShownTrayHint;
    private long _lastHotkeyTick;
    private string? _hotkeyWarning;

    private Panel _contentHost = null!;
    private readonly List<UserControl> _pages = new();
    private readonly List<NavButton> _navButtons = new();
    private HomePage _homePage = null!;
    private RegionPresetsPage _regionPage = null!;
    private WatermarkPresetsPage _watermarkPage = null!;
    private SettingsPage _settingsPage = null!;
    private ApiPage _apiPage = null!;
    private Label _sidebarHotkeys = null!;
    private int _currentPage;

    private NotifyIcon _trayIcon = null!;
    private ContextMenuStrip _trayMenu = null!;
    private ToolStripMenuItem _trayShowItem = null!, _trayScreenshotItem = null!, _trayRecordItem = null!;
    private Icon? _normalIcon, _recordIcon;
    private System.Windows.Forms.Timer _uiTimer = null!;
    private ToastForm? _toast;
    private readonly HotkeyBox _unusedHotkeyBox = new();

    private bool _shotHotkeyRegistered, _recordHotkeyRegistered;
    private ApiServer? _apiServer;
    private string? _apiError;

    private ScreenshotDraft? _latestDraft;
    private string? _latestSavedPath;
    private RecordingSession? _recording;

    private sealed class ShotRequest
    {
        public required RegionPreset Region { get; init; }
        public WatermarkPreset? Watermark { get; init; }
        public bool Save { get; init; } = true;
        public bool Copy { get; init; }
        public string? Format { get; init; }
        public string? OutputPath { get; init; }
        public bool ReturnBase64 { get; init; }
        public bool IsUi { get; init; }
        public int CountdownSeconds { get; init; }
    }

    private sealed class ShotExecution
    {
        public bool Saved { get; set; }
        public string? Path { get; set; }
        public string Format { get; set; } = "png";
        public bool Copied { get; set; }
        public string? CopyWarning { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public bool HiddenEmbedded { get; set; }
        public bool HiddenPayloadPresent { get; set; }
        public string? Note { get; set; }
        public long FileBytes { get; set; }
        public byte[]? PngBytes { get; set; }
        public DateTime CapturedAt { get; set; }
        public long DurationMs { get; set; }
    }

    private sealed class RecordingRequest
    {
        public required RegionPreset Region { get; init; }
        public WatermarkPreset? Watermark { get; init; }
        public string? Format { get; init; }
        public int Fps { get; init; } = 30;
        public int Crf { get; init; } = 18;
        public bool IncludeCursor { get; init; }
        public string? OutputPath { get; init; }
        public double? DurationSeconds { get; init; }
        public bool IsUi { get; init; }
        public int CountdownSeconds { get; init; }
    }

    private sealed class RecordingOutcome
    {
        public RecordingResult? Result { get; init; }
        public string? ErrorCode { get; init; }
        public string? ErrorMessage { get; init; }
        public bool Ok => Result != null;
    }

    private sealed class RecordingSession
    {
        public required RecordingEngine Engine { get; init; }
        public required string Path { get; set; }
        public required string Format { get; init; }
        public int Width { get; init; }
        public int Height { get; init; }
        public int Fps { get; init; }
        public DateTime StartedAt { get; init; }
        public bool FromUi { get; init; }
        public bool RestoreMainWhenDone { get; init; }
        public Stopwatch Clock { get; init; } = Stopwatch.StartNew();
        public RecordingPillForm? Pill { get; set; }
        public bool FinalizedFlag { get; set; }
        public TaskCompletionSource<RecordingOutcome> Finalized { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public MainForm(string[] args)
    {
        _startHidden = args.Any(a => string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase));
        _assetBaseDir = AppContext.BaseDirectory;
        try
        {
            _settings = SettingsStore.Load();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                "无法读取设置文件（可能被其他程序占用或没有访问权限）。为避免覆盖原设置，LiteCap 不会继续启动。\n" +
                "请关闭占用 settings.json 的程序后重试。\n" + ex.Message, ex);
        }
        try { SettingsStore.Save(_settings); }
        catch (Exception ex) { AppLog.Error("初始化保存设置", ex); }
        _ffmpegPath = FfmpegLocator.Locate(_assetBaseDir, _settings.FfmpegPath);
        _ffprobePath = FfmpegLocator.LocateFfprobe(_ffmpegPath);

        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "LiteCap · 轻影截图录屏";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1180, 846);
        MinimumSize = new Size(720, 480);
        BackColor = Theme.Bg;
        Font = Theme.F(9.5f);
        DoubleBuffered = true;
        try
        {
            var iconPath = Path.Combine(_assetBaseDir, "assets", "litecap.ico");
            if (File.Exists(iconPath)) Icon = new Icon(iconPath);
        }
        catch { }

        BuildUi();
        BuildTray();

        _uiTimer = new System.Windows.Forms.Timer { Interval = 500 };
        _uiTimer.Tick += (_, _) => OnUiTimerTick();
        ShowPage(0);
    }

    protected override void SetVisibleCore(bool value)
    {
        if (!IsHandleCreated)
        {
            CreateHandle();
            if (_startHidden) { base.SetVisibleCore(false); return; }
        }
        base.SetVisibleCore(value);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!_runtimeInitialized) InitializeRuntime();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (!_startHidden) WindowFit.ClampToWorkingArea(this, new Size(720, 480));
    }

    private void InitializeRuntime()
    {
        if (_runtimeInitialized) return;
        _runtimeInitialized = true;

        RefreshAllPages();
        if (!TryRegisterHotkeyPair(GetGesture(_settings.ScreenshotHotkey), GetGesture(_settings.RecordingHotkey), out var hkError))
            _hotkeyWarning = hkError;
        StartApiFromSettings();
        _uiTimer.Start();
        UpdateTrayVisuals();

        if (!string.IsNullOrEmpty(SettingsStore.LastLoadWarning))
            ShowToast("已恢复默认设置", SettingsStore.LastLoadWarning!, ToastKind.Warning);
        else if (_hotkeyWarning != null)
            ShowToast("热键注册失败", _hotkeyWarning, ToastKind.Warning, () => ShowMainPage(3));
        if (_ffmpegPath == null)
            ShowToast("未找到 FFmpeg", "录屏与 WebP / GIF 导出暂不可用；请确认 ffmpeg\\ffmpeg.exe 位于程序目录。", ToastKind.Error);
        else if (_apiError != null && _settings.ApiEnabled)
            ShowToast("本机 API 启动失败", _apiError, ToastKind.Warning, () => ShowMainPage(4));
    }

    private void BuildUi()
    {
        _contentHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
        var sidebar = new Panel { Dock = DockStyle.Left, Width = 214, BackColor = Theme.Sidebar };
        Controls.Add(_contentHost);
        Controls.Add(sidebar);

        _homePage = new HomePage(this);
        _regionPage = new RegionPresetsPage(this);
        _watermarkPage = new WatermarkPresetsPage(this);
        _settingsPage = new SettingsPage(this);
        _apiPage = new ApiPage(this);
        _pages.AddRange(new UserControl[] { _homePage, _regionPage, _watermarkPage, _settingsPage, _apiPage });
        foreach (var page in _pages)
        {
            page.Visible = false;
            _contentHost.Controls.Add(page);
        }

        var brand = new Panel { Dock = DockStyle.Top, Height = 100, BackColor = Theme.Sidebar };
        brand.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            LogoPainter.Draw(g, new RectangleF(20, 26, 42, 42));
            using var titleFont = Theme.F(16f, FontStyle.Bold);
            using var subFont = Theme.F(8.2f);
            using var white = new SolidBrush(Color.White);
            using var muted = new SolidBrush(Color.FromArgb(148, 163, 184));
            g.DrawString("LiteCap", titleFont, white, 72, 24);
            g.DrawString("轻影截图录屏", subFont, muted, 74, 52);
        };
        sidebar.Controls.Add(brand);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 112, BackColor = Theme.Sidebar };
        _sidebarHotkeys = new Label
        {
            AutoSize = false, BackColor = Theme.Sidebar, ForeColor = Theme.SidebarText, Font = Theme.F(8.7f),
            Location = new Point(22, 14), Size = new Size(180, 46), UseMnemonic = false
        };
        var ver = new Label
        {
            AutoSize = false, BackColor = Theme.Sidebar, ForeColor = Color.FromArgb(100, 116, 139), Font = Theme.F(7.8f),
            Location = new Point(22, 72), Size = new Size(180, 24), Text = "LiteCap 1.0.0  ·  本机离线运行", UseMnemonic = false
        };
        footer.Controls.Add(_sidebarHotkeys);
        footer.Controls.Add(ver);
        sidebar.Controls.Add(footer);

        string[] navTexts = { "快捷操作", "区域预设", "水印预设", "设置", "API 接入" };
        string[] navIcons = { "\uE80F", "\uE7A8", "\uE8B9", "\uE713", "\uE943" };
        for (int i = 0; i < navTexts.Length; i++)
        {
            int index = i;
            var b = new NavButton(navTexts[i], navIcons[i]) { Location = new Point(14, 114 + i * 47) };
            b.Click += (_, _) => ShowPage(index);
            _navButtons.Add(b);
            sidebar.Controls.Add(b);
            b.BringToFront();
        }
        var sep = new Panel { Location = new Point(14, 102), Size = new Size(186, 1), BackColor = Color.FromArgb(31, 41, 55) };
        sidebar.Controls.Add(sep);
        sep.BringToFront();
        UpdateSidebarHotkeys();
    }

    private void BuildTray()
    {
        string iconPath = Path.Combine(_assetBaseDir, "assets", "litecap.ico");
        _normalIcon = File.Exists(iconPath) ? new Icon(iconPath, new Size(32, 32)) : (Icon)SystemIcons.Application.Clone();
        _recordIcon = CreateRecordingIcon(iconPath);

        _trayMenu = new ContextMenuStrip { Font = Theme.F(9.2f) };
        _trayShowItem = new ToolStripMenuItem("显示主界面");
        _trayShowItem.Click += (_, _) => ShowMainFromTray();
        _trayScreenshotItem = new ToolStripMenuItem("截图");
        _trayScreenshotItem.Click += async (_, _) => await CaptureScreenshotFromUiAsync();
        _trayRecordItem = new ToolStripMenuItem("开始录屏");
        _trayRecordItem.Click += async (_, _) => await ToggleRecordingFromUiAsync();
        var openOutput = new ToolStripMenuItem("打开输出文件夹");
        openOutput.Click += (_, _) => OpenOutputFolder();
        var openDocs = new ToolStripMenuItem("打开用户手册");
        openDocs.Click += (_, _) => OpenDocsFile();
        var exit = new ToolStripMenuItem("退出 LiteCap");
        exit.Click += async (_, _) => await ExitApplicationAsync();
        _trayMenu.Items.Add(_trayShowItem);
        _trayMenu.Items.Add(_trayScreenshotItem);
        _trayMenu.Items.Add(_trayRecordItem);
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add(openOutput);
        _trayMenu.Items.Add(openDocs);
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add(exit);
        _trayMenu.Opening += (_, _) => UpdateTrayVisuals();

        _trayIcon = new NotifyIcon
        {
            Icon = _normalIcon, Text = "LiteCap · 轻影截图录屏", ContextMenuStrip = _trayMenu, Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => ShowMainFromTray();
    }

    private static Icon CreateRecordingIcon(string iconPath)
    {
        try
        {
            Icon baseIcon = File.Exists(iconPath) ? new Icon(iconPath, new Size(32, 32)) : SystemIcons.Application;
            using var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.DrawIcon(baseIcon, new Rectangle(0, 0, 32, 32));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var brush = new SolidBrush(Color.FromArgb(244, 63, 94));
                using var pen = new Pen(Color.White, 2f);
                g.FillEllipse(brush, 18, 18, 13, 13);
                g.DrawEllipse(pen, 18, 18, 13, 13);
            }
            IntPtr h = bmp.GetHicon();
            try { using var tmp = Icon.FromHandle(h); return (Icon)tmp.Clone(); }
            finally { DestroyIcon(h); }
        }
        catch { return (Icon)SystemIcons.Application.Clone(); }
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey)
        {
            int id = m.WParam.ToInt32();
            if (id == HotkeyShotId || id == HotkeyRecordId)
            {
                // When the user is recording a new shortcut in a hotkey box, a currently registered
                // global shortcut would normally be consumed by the shell before reaching the TextBox.
                // Redirect that WM_HOTKEY to the focused box so F1/F2 and swapping shortcuts work.
                IntPtr focusedHandle = GetFocus();
                if (focusedHandle != IntPtr.Zero && FromHandle(focusedHandle) is HotkeyBox hb)
                {
                    long lp = m.LParam.ToInt64();
                    uint mods = (uint)(lp & 0xFFFF);
                    var vk = (Keys)(int)((lp >> 16) & 0xFFFF);
                    var captured = new HotkeyGesture(vk, (mods & 2) != 0, (mods & 1) != 0, (mods & 4) != 0, (mods & 8) != 0);
                    if (captured.IsValid) { hb.AssignGesture(captured); return; }
                }
                long now = Environment.TickCount64;
                if (now - _lastHotkeyTick >= 350)
                {
                    _lastHotkeyTick = now;
                    if (_modalDepth == 0 && !_selectionActive && !_isUiBusy && !_isShuttingDown)
                    {
                        if (id == HotkeyShotId)
                        {
                            if (_recording == null) _ = CaptureScreenshotFromUiAsync();
                        }
                        else _ = ToggleRecordingFromUiAsync();
                    }
                }
                return;
            }
        }
        base.WndProc(ref m);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetFocus();

    private static HotkeyGesture? GetGesture(string? text) =>
        HotkeyGesture.TryParse(text, out var g) ? g : null;

    private bool TryRegisterHotkeyPair(HotkeyGesture? shot, HotkeyGesture? record, out string error)
    {
        error = "";
        if (shot == null || !shot.Value.IsValid) { error = "截图热键无效。"; return false; }
        if (record == null || !record.Value.IsValid) { error = "录屏热键无效。"; return false; }
        if (shot.Value.Equals(record.Value)) { error = "截图热键与录屏热键不能相同。"; return false; }
        UnregisterAllHotkeys();
        if (!RegisterHotKey(Handle, HotkeyShotId, (uint)shot.Value.Win32Modifiers, (uint)shot.Value.Key))
        {
            error = $"热键 {shot.Value.Format()} 注册失败，可能已被其他程序占用。请到「设置」中更换。";
            return false;
        }
        _shotHotkeyRegistered = true;
        if (!RegisterHotKey(Handle, HotkeyRecordId, (uint)record.Value.Win32Modifiers, (uint)record.Value.Key))
        {
            UnregisterAllHotkeys();
            error = $"热键 {record.Value.Format()} 注册失败，可能已被其他程序占用。请到「设置」中更换。";
            return false;
        }
        _recordHotkeyRegistered = true;
        return true;
    }

    private void UnregisterAllHotkeys()
    {
        if (IsHandleCreated)
        {
            if (_shotHotkeyRegistered) { try { UnregisterHotKey(Handle, HotkeyShotId); } catch { } }
            if (_recordHotkeyRegistered) { try { UnregisterHotKey(Handle, HotkeyRecordId); } catch { } }
        }
        _shotHotkeyRegistered = _recordHotkeyRegistered = false;
    }

    private void UpdateSidebarHotkeys()
    {
        if (_sidebarHotkeys == null) return;
        _sidebarHotkeys.Text = $"{_settings.ScreenshotHotkey}   截图\r\n{_settings.RecordingHotkey}   开始 / 停止录屏";
    }

    private void UpdateTrayVisuals()
    {
        if (_trayIcon == null || _trayMenu == null) return;
        bool rec = _recording != null;
        try { _trayIcon.Icon = rec ? _recordIcon : _normalIcon; } catch { }
        string tip = rec
            ? $"LiteCap · 录制中 {FormatElapsed(_recording!.Clock.Elapsed)} · 按 {_settings.RecordingHotkey} 停止"
            : $"LiteCap · {_settings.ScreenshotHotkey} 截图 / {_settings.RecordingHotkey} 录屏";
        if (tip.Length > 63) tip = tip[..63];
        try { _trayIcon.Text = tip; } catch { }
        _trayShowItem.Enabled = !rec;
        _trayShowItem.Text = rec ? "录制中（停止后显示主界面）" : "显示主界面";
        _trayScreenshotItem.Enabled = !rec;
        _trayRecordItem.Text = rec ? "停止录屏并保存" : "开始录屏";
    }

    private void OnUiTimerTick()
    {
        if (_recording is { } rec)
        {
            var elapsed = rec.Clock.Elapsed;
            rec.Pill?.UpdateElapsed(elapsed);
            _homePage.SetRecordingState(true, elapsed);
            UpdateTrayVisuals();
        }
    }

    internal AppSettings Settings => _settings;
    internal bool IsRecording => _recording != null;
    internal TimeSpan RecordingElapsed => _recording?.Clock.Elapsed ?? TimeSpan.Zero;
    internal bool IsUiBusy => _isUiBusy;
    internal bool ApiRunning => _apiServer?.IsRunning == true;
    internal int ApiBoundPort => _apiServer?.IsRunning == true ? _apiServer.Port : 0;
    internal string? ApiLastError => _apiError;
    internal ScreenshotDraft? LatestDraft => _latestDraft;
    internal string? LatestSavedPath => _latestSavedPath;

    private void ShowPage(int index)
    {
        if (index < 0 || index >= _pages.Count) return;
        _currentPage = index;
        for (int i = 0; i < _pages.Count; i++)
        {
            _pages[i].Visible = i == index;
            _navButtons[i].Active = i == index;
        }
        _pages[index].BringToFront();
        if (_pages[index] is IRefreshablePage p) p.RefreshFromSettings();
    }

    private void ShowMainPage(int index)
    {
        ShowMainWindow();
        ShowPage(index);
    }
    private void ShowMainHome() => ShowMainPage(0);

    private void ShowMainWindow()
    {
        if (_isShuttingDown) return;
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();
    }

    private void ShowMainFromTray()
    {
        if (_recording != null) return;
        ShowMainWindow();
    }

    private void RefreshAllPages()
    {
        foreach (var page in _pages)
            if (page is IRefreshablePage rp) rp.RefreshFromSettings();
        UpdateSidebarHotkeys();
    }

    private void SetUiBusy(bool busy)
    {
        _isUiBusy = busy;
        if (_homePage != null) _homePage.SetRecordingState(_recording != null, _recording?.Clock.Elapsed ?? TimeSpan.Zero);
    }

    internal void PersistCurrentSettings()
    {
        try
        {
            SettingsStore.Normalize(_settings);
            SettingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            AppLog.Error("保存设置", ex);
            ShowToast("保存设置失败", ex.Message, ToastKind.Error);
        }
        RefreshAllPages();
    }

    internal bool TrySaveGeneralSettings(AppSettings candidate, out string error)
    {
        error = "";
        if (!HotkeyGesture.TryParse(candidate.ScreenshotHotkey, out var newShot)) { error = "截图热键无效。"; return false; }
        if (!HotkeyGesture.TryParse(candidate.RecordingHotkey, out var newRecord)) { error = "录屏热键无效。"; return false; }
        if (newShot.Equals(newRecord)) { error = "截图热键与录屏热键不能相同，请修改其中一个。"; return false; }

        var old = _settings;
        bool hadOld = _shotHotkeyRegistered && _recordHotkeyRegistered;
        if (!TryRegisterHotkeyPair(newShot, newRecord, out var registerError))
        {
            error = registerError;
            if (hadOld) TryRegisterHotkeyPair(GetGesture(old.ScreenshotHotkey), GetGesture(old.RecordingHotkey), out _);
            return false;
        }
        try
        {
            SettingsStore.Normalize(candidate);
            SettingsStore.Save(candidate);
            _settings = candidate;
        }
        catch (Exception ex)
        {
            error = "无法保存设置：" + ex.Message;
            if (hadOld) TryRegisterHotkeyPair(GetGesture(old.ScreenshotHotkey), GetGesture(old.RecordingHotkey), out _);
            return false;
        }
        RefreshAllPages();
        UpdateTrayVisuals();
        return true;
    }

    internal void SetActiveRegion(string id)
    {
        if (_settings.FindRegion(id) == null) return;
        _settings.ActiveRegionId = id;
        PersistCurrentSettings();
    }

    internal void SetActiveWatermark(string id)
    {
        if (!string.IsNullOrEmpty(id) && _settings.FindWatermark(id) == null) return;
        _settings.ActiveWatermarkId = id ?? "";
        PersistCurrentSettings();
    }

    internal string NextRegionName()
    {
        for (int i = 1; i < 10000; i++)
        {
            var name = $"新区域 {i}";
            if (_settings.Regions.All(r => !string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))) return name;
        }
        return "新区域";
    }

    internal string NextWatermarkName()
    {
        for (int i = 1; i < 10000; i++)
        {
            var name = $"新水印 {i}";
            if (_settings.Watermarks.All(w => !string.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase))) return name;
        }
        return "新水印";
    }

    internal async Task<RegionSelectionResult?> SelectRegionAsync(RegionShape shape, float cornerRadius)
    {
        if (_recording != null) throw new LiteCapException("recording_active", "录屏进行中，无法框选区域。");
        if (_selectionActive) throw new LiteCapException("busy_selecting", "已有一个屏幕框选正在进行。");
        _selectionActive = true;
        try { return await RegionSelector.PickAsync(shape, cornerRadius); }
        finally { _selectionActive = false; }
    }

    internal async Task PickRegionAndCreatePresetAsync()
    {
        if (_isUiBusy || _selectionActive || _modalDepth > 0 || _isShuttingDown || _recording != null) return;
        var active = _settings.FindRegion(_settings.ActiveRegionId) ?? _settings.Regions[0];
        bool wasVisible = Visible;
        SetUiBusy(true);
        RegionSelectionResult? res = null;
        Exception? failure = null;
        try
        {
            if (wasVisible) Hide();
            CloseToast();
            await Task.Delay(280);
            res = await SelectRegionAsync(active.Shape, Math.Max(0, active.CornerRadius));
        }
        catch (Exception ex) { failure = ex; }
        finally
        {
            if (wasVisible && !Visible) { Show(); Activate(); }
            SetUiBusy(false);
        }
        if (failure != null) { HandleOperationException("屏幕框选失败", failure); return; }
        if (res == null) return;
        if (!Visible) { Show(); if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; }
        var candidate = new RegionPreset
        {
            Id = Guid.NewGuid().ToString("N")[..8], Name = NextRegionName(), Shape = res.Shape,
            X = res.Bounds.X, Y = res.Bounds.Y, Width = res.Bounds.Width, Height = res.Bounds.Height,
            CornerRadius = res.Shape == RegionShape.RoundedRectangle ? res.CornerRadius : 0f,
            Points = res.Points.Select(p => new NormalizedPoint(p.X, p.Y)).ToList()
        };
        EditRegion(candidate, true);
    }

    internal void EditRegion(RegionPreset? preset, bool forceNew = false)
    {
        if (_recording != null || _modalDepth > 0) return;
        _modalDepth++;
        try
        {
            using var dlg = new RegionEditorDialog(this, preset, forceNew);
            if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Result != null)
            {
                var r = dlg.Result;
                bool isNew = forceNew || preset == null || _settings.Regions.All(x => x.Id != r.Id);
                int idx = _settings.Regions.FindIndex(x => x.Id == r.Id);
                if (idx >= 0) _settings.Regions[idx] = r; else _settings.Regions.Add(r);
                if (isNew) _settings.ActiveRegionId = r.Id;
                PersistCurrentSettings();
                ShowToast("区域预设已保存", $"{r.Name} · {r.Summary}", ToastKind.Success);
            }
        }
        catch (Exception ex) { HandleOperationException("区域预设", ex); }
        finally { _modalDepth--; RefreshAllPages(); }
    }

    internal void EditWatermark(WatermarkPreset? preset)
    {
        if (_recording != null || _modalDepth > 0) return;
        _modalDepth++;
        try
        {
            using var dlg = new WatermarkEditorDialog(this, preset);
            if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Result != null)
            {
                var w = dlg.Result;
                bool isNew = preset == null || _settings.Watermarks.All(x => x.Id != w.Id);
                int idx = _settings.Watermarks.FindIndex(x => x.Id == w.Id);
                if (idx >= 0) _settings.Watermarks[idx] = w; else _settings.Watermarks.Add(w);
                if (isNew) _settings.ActiveWatermarkId = w.Id;
                PersistCurrentSettings();
                ShowToast("水印预设已保存", isNew ? $"{w.Name} 已创建并启用。" : w.Name, ToastKind.Success);
            }
        }
        catch (Exception ex) { HandleOperationException("水印预设", ex); }
        finally { _modalDepth--; RefreshAllPages(); }
    }

    // ------------------------- Screenshot flow -------------------------

    internal async Task CaptureScreenshotFromUiAsync()
    {
        if (_isShuttingDown || _recording != null) return;
        if (_isUiBusy || _selectionActive || _modalDepth > 0) return;
        var active = _settings.FindRegion(_settings.ActiveRegionId) ?? _settings.Regions[0];
        var wm = _settings.FindWatermark(_settings.ActiveWatermarkId);
        var req = new ShotRequest
        {
            Region = active.Clone(), Watermark = wm?.Clone(), Save = _settings.AutoSaveScreenshot,
            Copy = _settings.CopyAfterScreenshot, Format = _settings.ScreenshotFormat, OutputPath = null,
            ReturnBase64 = false, IsUi = true, CountdownSeconds = _settings.ScreenshotCountdownSeconds
        };
        try { await ExecuteShotAsync(req); }
        catch (Exception ex) { HandleOperationException("截图失败", ex); }
    }

    private async Task<ShotExecution?> ExecuteShotAsync(ShotRequest req)
    {
        if (_recording != null) throw new LiteCapException("busy_recording", "录屏进行中，暂时不能截图。");
        if (_selectionActive) throw new LiteCapException("busy_selecting", "正在屏幕框选，请完成后再截图。");
        if (_isUiBusy) throw new LiteCapException("busy", "LiteCap 正在处理上一项操作，请稍后再试。");
        SetUiBusy(true);
        bool wasVisible = Visible;
        bool cancelled = false;
        ShotExecution? result = null;
        Exception? error = null;
        try
        {
            if (wasVisible) Hide();
            CloseToast();
            if (req.IsUi && req.CountdownSeconds > 0)
            {
                bool ok = await CountdownForm.RunAsync(req.CountdownSeconds, "准备截图");
                if (!ok) cancelled = true;
                else await Task.Delay(140);
            }
            else
            {
                await Task.Delay(wasVisible ? 200 : 110);
            }

            if (!cancelled)
            {
                var now = DateTime.Now;
                var draft = await Task.Run(() => ScreenshotService.Capture(req.Region, req.Watermark, _assetBaseDir,
                    _settings.IncludeCursor, now));
                try
                {
                    var exec = new ShotExecution
                    {
                        Width = draft.Width, Height = draft.Height, CapturedAt = now,
                        HiddenPayloadPresent = draft.HiddenPayload != null, DurationMs = draft.CaptureMilliseconds,
                        Format = ImageFormats.Normalize(req.Format ?? _settings.ScreenshotFormat) ?? "png"
                    };
                    if (req.Save)
                    {
                        bool autoNamed = string.IsNullOrWhiteSpace(req.OutputPath) || Directory.Exists(req.OutputPath);
                        var plan = FileNaming.PlanImage(req.OutputPath, req.Format, _settings.ScreenshotFormat,
                            _settings.ScreenshotDirectory, _settings.ScreenshotPrefix, _settings.TimestampFormat, now);
                        var exp = await Task.Run(() => ImageExporter.Save(draft.Image, plan.Path, plan.Format,
                            draft.HiddenPayload, _settings.MatteColor, _ffmpegPath, allowOverwrite: !autoNamed));
                        exec.Saved = true; exec.Path = exp.Path; exec.Format = exp.Format; exec.FileBytes = exp.FileBytes;
                        exec.HiddenEmbedded = exp.HiddenEmbedded; exec.Note = exp.Note;
                    }
                    if (req.Copy)
                    {
                        var cp = ClipboardService.SetImage(draft.Image, draft.HiddenPayload, _settings.MatteColor);
                        exec.Copied = cp.Success;
                        if (!cp.Success) exec.CopyWarning = cp.Error;
                    }
                    if (req.ReturnBase64)
                    {
                        exec.PngBytes = await Task.Run(() => ImageExporter.EncodePngBytes(draft.Image, draft.HiddenPayload));
                        if (exec.PngBytes != null && draft.HiddenPayload != null) exec.HiddenEmbedded = true;
                    }

                    var old = _latestDraft;
                    _latestDraft = draft;
                    _latestSavedPath = exec.Saved ? exec.Path : null;
                    old?.Dispose();
                    result = exec;
                }
                catch
                {
                    draft.Dispose();
                    throw;
                }
            }
        }
        catch (Exception ex) { error = ex; }
        finally
        {
            if (wasVisible && !Visible) Show();
            if (result != null && req.IsUi)
            {
                if (wasVisible) ShowPage(0);
                else if (!result.Saved && !result.Copied) ShowPage(0);
            }
            SetUiBusy(false);
            RefreshAllPages();
        }

        if (error != null) throw error;
        if (cancelled || result == null) return null;

        if (req.IsUi && !wasVisible)
        {
            if (result.Saved || result.Copied)
            {
                string title = result.CopyWarning != null ? "截图已保存，但复制失败"
                    : result.Saved && result.Copied ? "截图已保存并复制" : result.Saved ? "截图已保存" : "截图已复制";
                ShowToast(title, BuildShotToast(result), result.CopyWarning != null ? ToastKind.Warning : ToastKind.Success, ShowMainHome);
            }
            else ShowMainHome();
        }
        return result;
    }

    private static string BuildShotToast(ShotExecution r)
    {
        var parts = new List<string>();
        if (r.Saved && r.Path != null) parts.Add(Path.GetFileName(r.Path)); else parts.Add($"{r.Width} × {r.Height}");
        if (r.Copied) parts.Add("已复制到剪贴板");
        if (r.CopyWarning != null) parts.Add("剪贴板被占用");
        if (r.HiddenPayloadPresent && r.Saved && !r.HiddenEmbedded && r.Format is "jpg" or "gif" or "webp" or "pdf")
            parts.Add("该格式未嵌入隐匿水印");
        return string.Join(" · ", parts);
    }

    // ------------------------- Recording flow -------------------------

    internal async Task ToggleRecordingFromUiAsync()
    {
        if (_isShuttingDown) return;
        if (_recording != null) { await StopRecordingFromUiAsync(); return; }
        if (_isUiBusy || _selectionActive || _modalDepth > 0) return;
        if (_ffmpegPath == null)
        {
            ShowToast("无法开始录屏", "未找到 FFmpeg，请确认程序目录包含 ffmpeg\\ffmpeg.exe。", ToastKind.Error);
            return;
        }
        var active = _settings.FindRegion(_settings.ActiveRegionId) ?? _settings.Regions[0];
        var wm = _settings.FindWatermark(_settings.ActiveWatermarkId);
        var req = new RecordingRequest
        {
            Region = active.Clone(), Watermark = wm?.Clone(), Format = _settings.RecordingFormat,
            Fps = _settings.RecordFps, Crf = _settings.RecordCrf, IncludeCursor = _settings.IncludeCursor,
            OutputPath = null, DurationSeconds = null, IsUi = true, CountdownSeconds = _settings.ScreenshotCountdownSeconds
        };
        try { await StartRecordingAsync(req); }
        catch (Exception ex) { HandleOperationException("开始录屏失败", ex); }
    }

    private async Task<RecordingSession?> StartRecordingAsync(RecordingRequest req)
    {
        if (_recording != null) throw new LiteCapException("recording_active", "当前已有录屏正在进行，请先停止。");
        if (_selectionActive) throw new LiteCapException("busy_selecting", "正在屏幕框选，请完成后再开始录屏。");
        if (_isUiBusy) throw new LiteCapException("busy", "LiteCap 正在处理上一项操作，请稍后再试。");
        if (string.IsNullOrWhiteSpace(_ffmpegPath) || !File.Exists(_ffmpegPath))
            throw new LiteCapException("ffmpeg_missing", "未找到 FFmpeg，请确认程序目录包含 ffmpeg\\ffmpeg.exe。");

        SetUiBusy(true);
        RecordingEngine? engine = null;
        bool wasVisible = Visible;
        bool cancelled = false;
        try
        {
            var plan = FileNaming.PlanRecording(req.OutputPath, req.Format, _settings.RecordingFormat,
                _settings.RecordingDirectory, _settings.RecordingPrefix, _settings.TimestampFormat, DateTime.Now);
            int fps = Math.Clamp(req.Fps, 5, 60);
            int crf = Math.Clamp(req.Crf, 12, 35);
            var options = new RecordingOptions
            {
                Region = req.Region.Clone(), Watermark = req.Watermark?.Clone(), OutputPath = plan.Path, Format = plan.Format,
                Fps = fps, Crf = crf, IncludeCursor = req.IncludeCursor, MatteColor = _settings.MatteColor,
                AssetBaseDirectory = _assetBaseDir,
                HiddenPayload = req.Watermark is { Hidden: true } && !string.IsNullOrWhiteSpace(req.Watermark.HiddenPayload)
                    ? req.Watermark.HiddenPayload : null,
                DurationSeconds = req.DurationSeconds, FfmpegPath = _ffmpegPath,
                AllowOverwrite = !(string.IsNullOrWhiteSpace(req.OutputPath) || Directory.Exists(req.OutputPath))
            };
            engine = new RecordingEngine(options);
            int effectiveWidth = engine.Width, effectiveHeight = engine.Height;

            if (wasVisible) Hide();
            CloseToast();
            if (req.IsUi && req.CountdownSeconds > 0)
            {
                bool ok = await CountdownForm.RunAsync(req.CountdownSeconds, "准备录屏");
                if (!ok) cancelled = true;
                else await Task.Delay(150);
            }
            else await Task.Delay(wasVisible ? 190 : 100);
            if (cancelled)
            {
                if (wasVisible) { Show(); Activate(); }
                return null;
            }

            engine.Start();
            var session = new RecordingSession
            {
                Engine = engine, Path = plan.Path, Format = plan.Format, Width = effectiveWidth,
                Height = effectiveHeight, Fps = options.Fps, StartedAt = DateTime.Now,
                FromUi = req.IsUi, RestoreMainWhenDone = !req.IsUi && wasVisible
            };
            engine = null;
            _recording = session;
            try
            {
                session.Pill = new RecordingPillForm();
                session.Pill.StopRequested += async (_, _) =>
                {
                    var current = _recording;
                    if (current != null) { try { await StopSessionAndWaitAsync(current); } catch { } }
                };
                if (!session.Pill.ShowOutside(options.Region.Bounds))
                {
                    session.Pill.Dispose();
                    session.Pill = null;
                }
            }
            catch { try { session.Pill?.Dispose(); } catch { } session.Pill = null; }

            UpdateTrayVisuals();
            _ = WatchRecordingAsync(session);
            if (!req.IsUi)
            {
                // Do not report a successful API start until FFmpeg has actually accepted a frame.
                await Task.WhenAny(session.Engine.FirstFrameWritten, session.Engine.Completion);
                if (session.Engine.Completion.IsCompleted)
                {
                    await session.Engine.Completion; // propagate the real encoder error
                    throw new LiteCapException("recording_failed", "FFmpeg 在写入首帧之前已退出。");
                }
                bool accepted = await session.Engine.FirstFrameWritten;
                if (!accepted)
                {
                    await session.Engine.Completion;
                    throw new LiteCapException("recording_failed", "FFmpeg 未能接受首帧。");
                }
            }
            return session;
        }
        catch
        {
            if (wasVisible && !Visible) { Show(); Activate(); }
            throw;
        }
        finally
        {
            engine?.Dispose();
            SetUiBusy(false);
            RefreshAllPages();
        }
    }

    private async Task WatchRecordingAsync(RecordingSession session)
    {
        RecordingResult? result = null;
        Exception? error = null;
        try { result = await session.Engine.Completion; }
        catch (Exception ex) { error = ex; }
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(() => FinalizeRecording(session, result, error))); } catch { }
        }
        else FinalizeRecording(session, result, error);
    }

    private void FinalizeRecording(RecordingSession session, RecordingResult? result, Exception? error)
    {
        if (session.FinalizedFlag) return;
        session.FinalizedFlag = true;
        if (ReferenceEquals(_recording, session)) _recording = null;

        var pill = session.Pill;
        session.Pill = null;
        try { pill?.Close(); pill?.Dispose(); } catch { }

        RecordingOutcome outcome;
        if (error == null && result != null)
        {
            outcome = new RecordingOutcome { Result = result };
        }
        else
        {
            string code = (error as LiteCapException)?.Code ?? "recording_failed";
            string message = error?.Message ?? "未知错误";
            AppLog.Error("录屏失败", error ?? new Exception(message));
            outcome = new RecordingOutcome { ErrorCode = code, ErrorMessage = message };
        }
        if (outcome.Ok && outcome.Result != null) session.Path = outcome.Result.Path;
        session.Finalized.TrySetResult(outcome);
        session.Engine.Dispose();
        UpdateTrayVisuals();

        if (IsDisposed) return;
        RefreshAllPages();
        if (outcome.Ok)
        {
            if (session.RestoreMainWhenDone) ShowMainWindow();
            else if (session.FromUi)
            {
                var r = outcome.Result!;
                ShowToast("录屏已保存", $"{Path.GetFileName(r.Path)} · {FormatDuration(r.DurationSeconds)} · {Ui.FormatBytes(r.FileBytes)} · 点击查看",
                    ToastKind.Success, ShowMainHome);
            }
        }
        else
        {
            if (session.RestoreMainWhenDone) ShowMainWindow();
            if (session.FromUi) ShowToast("录屏未能保存", outcome.ErrorMessage ?? "请查看日志", ToastKind.Error, ShowMainHome);
        }
    }

    private async Task<RecordingOutcome> StopSessionAndWaitAsync(RecordingSession session)
    {
        try { await session.Engine.StopAsync(); }
        catch { /* the watcher owns error reporting */ }
        return await session.Finalized.Task;
    }

    private async Task StopRecordingFromUiAsync()
    {
        var session = _recording;
        if (session == null) return;
        try { await StopSessionAndWaitAsync(session); }
        catch (Exception ex) { AppLog.Error("停止录屏", ex); }
    }

    // ------------------------- Tray, dialogs, helpers -------------------------

    internal void ShowToast(string title, string message, ToastKind kind = ToastKind.Info, Action? onClick = null)
    {
        if (_isShuttingDown) return;
        CloseToast();
        var toast = new ToastForm(title, message, kind, onClick);
        _toast = toast;
        toast.FormClosed += (_, _) => { if (ReferenceEquals(_toast, toast)) _toast = null; };
        toast.Show();
    }

    private void CloseToast()
    {
        var t = _toast;
        _toast = null;
        if (t != null) { try { t.Close(); t.Dispose(); } catch { } }
    }

    private void HandleOperationException(string title, Exception ex)
    {
        AppLog.Error(title, ex);
        string message = ex is LiteCapException ? ex.Message : $"{title}：{ex.Message}";
        if (Visible)
        {
            try { MessageBox.Show(this, message, title, MessageBoxButtons.OK, MessageBoxIcon.Error); return; } catch { }
        }
        ShowToast(title, message, ToastKind.Error, ShowMainHome);
    }

    internal void CopyLatestScreenshot()
    {
        if (_latestDraft == null) return;
        var cp = ClipboardService.SetImage(_latestDraft.Image, _latestDraft.HiddenPayload, _settings.MatteColor);
        if (cp.Success) ShowToast("已复制到剪贴板", "最近一次截图已复制，可直接粘贴。", ToastKind.Success);
        else ShowToast("复制失败", "剪贴板被其他程序占用：" + (cp.Error ?? "未知错误"), ToastKind.Error);
    }

    internal async void SaveLatestWithDialog()
    {
        if (_latestDraft == null || _isUiBusy) return;
        var draft = _latestDraft;
        string fmt = ImageFormats.Normalize(_settings.ScreenshotFormat) ?? "png";
        var info = ImageFormats.Find(fmt) ?? ImageFormats.All[0];
        using var dlg = new SaveFileDialog
        {
            Title = "另存最近一次截图", Filter = info.Filter, DefaultExt = info.Extension, AddExtension = true,
            OverwritePrompt = true, FileName = Path.GetFileName(_latestSavedPath ?? FileNaming.BuildBaseName(DateTime.Now, _settings.TimestampFormat, _settings.ScreenshotPrefix) + "." + info.Extension),
            InitialDirectory = Directory.Exists(_settings.ScreenshotDirectory) ? _settings.ScreenshotDirectory : _settings.OutputDirectory
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        await SaveLatestToAsync(draft, dlg.FileName, fmt);
    }

    internal async void ExportLatestScreenshot(string format)
    {
        if (_latestDraft == null || _isUiBusy) return;
        var info = ImageFormats.Find(format);
        if (info == null) return;
        using var dlg = new SaveFileDialog
        {
            Title = "导出截图", Filter = info.Filter, DefaultExt = info.Extension, AddExtension = true, OverwritePrompt = true,
            FileName = FileNaming.BuildBaseName(DateTime.Now, _settings.TimestampFormat, _settings.ScreenshotPrefix) + "." + info.Extension,
            InitialDirectory = Directory.Exists(_settings.OutputDirectory) ? _settings.OutputDirectory : null
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        await SaveLatestToAsync(_latestDraft, dlg.FileName, info.Key);
    }

    private async Task SaveLatestToAsync(ScreenshotDraft draft, string path, string format)
    {
        SetUiBusy(true);
        try
        {
            var res = await Task.Run(() => ImageExporter.Save(draft.Image, path, format, draft.HiddenPayload,
                _settings.MatteColor, _ffmpegPath));
            string msg = $"{Path.GetFileName(res.Path)} · {res.Width} × {res.Height} · {Ui.FormatBytes(res.FileBytes)}";
            if (!string.IsNullOrEmpty(res.Note)) msg += " · " + res.Note;
            ShowToast("截图已导出", msg, res.Note != null ? ToastKind.Warning : ToastKind.Success, () => { ShowMainHome(); OpenOutputFolder(); });
        }
        catch (Exception ex) { HandleOperationException("导出截图失败", ex); }
        finally
        {
            SetUiBusy(false);
            RefreshAllPages();
        }
    }

    internal void OpenOutputFolder()
    {
        try
        {
            Directory.CreateDirectory(_settings.OutputDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_settings.OutputDirectory}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { ShowToast("无法打开输出文件夹", ex.Message, ToastKind.Error); }
    }

    internal void OpenDocsFile()
    {
        var candidates = new[]
        {
            Path.Combine(_assetBaseDir, "docs", "用户手册与开发指南.md"),
            Path.Combine(_assetBaseDir, "docs", "LiteCap-用户手册与开发指南.md"),
            Path.GetFullPath(Path.Combine(_assetBaseDir, "..", "..", "..", "..", "docs", "用户手册与开发指南.md"))
        };
        var path = candidates.FirstOrDefault(File.Exists);
        if (path == null)
        {
            ShowToast("未找到用户手册", "请确认程序目录下存在 docs\\用户手册与开发指南.md。", ToastKind.Warning);
            return;
        }
        try { Process.Start(new ProcessStartInfo("notepad.exe", $"\"{path}\"") { UseShellExecute = true }); }
        catch (Exception ex) { ShowToast("无法打开用户手册", ex.Message, ToastKind.Error); }
    }

    internal async Task ExitApplicationAsync()
    {
        if (_isExiting) return;
        _isExiting = true;
        try
        {
            var session = _recording;
            if (session != null)
            {
                try { await StopSessionAndWaitAsync(session); } catch { }
            }
        }
        catch { }
        _isShuttingDown = true;
        try { Close(); } catch { }
        Application.Exit();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_isShuttingDown || e.CloseReason is CloseReason.WindowsShutDown or CloseReason.ApplicationExitCall or CloseReason.TaskManagerClosing)
        {
            base.OnFormClosing(e);
            return;
        }
        if (e.CloseReason == CloseReason.UserClosing)
        {
            if (_recording != null)
            {
                e.Cancel = true;
                _ = ConfirmExitDuringRecordingAsync();
                return;
            }
            if (_settings.CloseToTray)
            {
                e.Cancel = true;
                Hide();
                if (!_hasShownTrayHint)
                {
                    _hasShownTrayHint = true;
                    ShowToast("LiteCap 仍在后台运行", $"{_settings.ScreenshotHotkey} 截图 · {_settings.RecordingHotkey} 录屏；双击托盘图标可重新打开。", ToastKind.Info);
                }
                return;
            }
        }
        base.OnFormClosing(e);
    }

    private async Task ConfirmExitDuringRecordingAsync()
    {
        if (MessageBox.Show(this, "正在录制中。退出将停止并保存当前录制。\n确定退出吗？", "退出 LiteCap",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        await ExitApplicationAsync();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        UnregisterAllHotkeys();
        _uiTimer.Stop();
        try { _apiServer?.Stop(); } catch { }
        _apiServer = null;
        CloseToast();
        if (_recording?.Pill != null) { try { _recording.Pill.Close(); _recording.Pill.Dispose(); } catch { } }
        if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); }
        _trayMenu?.Dispose();
        _recordIcon?.Dispose();
        _normalIcon?.Dispose();
        _latestDraft?.Dispose();
        _latestDraft = null;
        base.OnFormClosed(e);
    }

    private static string FormatElapsed(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"mm\:ss");
    private static string FormatDuration(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"mm\:ss");
    }
}
