using System.Diagnostics;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text;
using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

public sealed partial class MainForm : Form
{
    public const string GitHubRepoUrl = "https://github.com/synklein/LIME-Hub";

    private const int DefaultFormWidth = 1040;
    private const int DefaultFormHeight = 768;
    private const int TitleBarHeight = 36;
    private const int SidebarWidth = 212;
    private const int BottomBarHeight = 56;
    private const int CanvasRightMargin = 10;
    private const int CanvasPadX = 24;
    private const int CanvasPadTop = 18;
    private const int CanvasPadBottom = 10;

    private int CardWidth => Math.Max(460, ClientSize.Width - SidebarWidth - CanvasRightMargin - CanvasPadX * 2);

    private readonly StrataService _strataService = new();
    private readonly StrataHostService _strataHost = new();
    private readonly DshHostService _dshHost = new();
    private readonly ComfyUiHostService _comfyHost = new();
    private readonly DshPluginService _dshService = new();
    private readonly DshMcpService _mcpService = new();
    private readonly SkillsHubService _skillsService = new();
    private readonly AppInstallerService _appInstaller = new();
    private readonly LiveTelemetryService _telemetryService = new();
    private readonly StrataBenchmarkService _benchmarkService = new();
    private readonly UserPreferences _prefs;
    private readonly AppUpdateService _updateService = new();
    private LiveTelemetrySnapshot _liveTelemetry = new();
    private List<BenchmarkRunRecord> _benchmarkHistory = [];
    private Dictionary<string, string> _outdatedPluginUpdates = new(StringComparer.OrdinalIgnoreCase);
    private List<DoctorCheckItem>? _doctorResults;
    private readonly Dictionary<string, (bool Ok, string Message)> _mcpTestResults = new(StringComparer.OrdinalIgnoreCase);
    private bool _telemetryPolling;
    private bool _showHighVram8GbNotice;
    private readonly System.Windows.Forms.Timer _layoutTimer;
    private Size _lastLaidOutClientSize;
    private LimeUpdateInfo? _limeUpdate;
    private DateTime? _limeUpdateCheckedAt;
    private string? _limeUpdateError;
    private bool _relayoutAfterBusy;
    private bool _isFullscreen;
    internal bool IsFullscreenMode => _isFullscreen;
    private Rectangle _restoreBounds;
    private bool _updatingSelf;
    private bool _inSizeMove;
    private FormWindowState _lastWindowState = FormWindowState.Normal;
    private int _lastBuiltTabIndex = -1;
    private string _lastBuiltSubKey = "";

    // Inline expansion state (details grow inside the current tab, never in a new window)
    private sealed class InlineExpansionState
    {
        public required Control Anchor { get; init; }
        public required AppleCardPanel Card { get; init; }
        public required Panel Detail { get; init; }
        public required string Key { get; init; }
        public List<Control> PushedSiblings { get; init; } = [];
    }

    private InlineExpansionState? _inlineExpansion;

    // MCP Discover Hub state (mirrors Skills Hub)
    private readonly McpHubService _mcpHubService = new();
    private int _mcpSubTabIndex; // 0 = Installed & Studio MCPs, 1 = Discover (MCP Hub)
    private List<McpCatalogEntry> _mcpHubEntries = McpHubService.CuratedCatalog.ToList();
    private bool _mcpHubLoaded;
    private bool _mcpHubLoading;
    private string _mcpSearchQuery = "";
    private TextBox? _mcpSearchBox;

    private StrataEnvironmentSnapshot _strataSnap = new();
    private DshEnvironmentSnapshot _dshSnap = new();
    private DshMcpSnapshot _mcpSnap = new();
    private List<InstalledSkillInfo> _installedSkills = [];
    private CoreAppsSnapshot _appsSnap = new();
    private HardwareProfile _hardware = new();

    // Plugin Hub & Skills Hub live catalog state
    private int _pluginsSubTabIndex; // 0 = Starter Pack (14), 1 = DSH Plugin Hub
    private List<PluginHubCatalogEntry> _pluginHubEntries = [];
    private bool _pluginHubLoaded;
    private bool _pluginHubLoading;
    private string _pluginHubQuery = "";
    private string _pluginHubCategory = "all";
    private bool _pluginHubVerifiedOnly;

    private int _skillsSubTabIndex; // 0 = Installed Skills, 1 = Discover (skills.sh)
    private List<RemoteSkillCatalogItem> _remoteSkills = SkillsHubService.FeaturedSkills.ToList();
    private string _skillsSearchQuery = "";
    private bool _skillsSearching;

    // Staged Pending Changes (nothing is written to disk until user clicks Apply & Save!)
    private StrataModelConfig? _activeModel;
    private ModelTweakState _workingState = new();
    private HardwareProfile? _pendingStrataHwProfile;
    private string? _pendingStrataPresetName;
    private readonly Dictionary<string, bool> _pendingPluginToggles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, McpServerConfig> _pendingMcpUpserts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (McpServerConfig Config, bool KeepSaved)> _pendingMcpRemovals = new(StringComparer.OrdinalIgnoreCase);

    private bool _strataNeedsRestart;
    private bool _dshNeedsRestart;

    // Plugin selection & log state
    private readonly HashSet<string> _selectedPluginPackages = new(StringComparer.OrdinalIgnoreCase);
    private readonly StringBuilder _activityLog = new();
    private TextBox? _activeLogTextBox;
    private TextBox? _customPluginInput;

    private bool _isBusy;
    private bool _suppressEvents;
    private bool _checkedOnlineReleasesOnce;

    // Studio Shell: Sidebar + Minimal Top Bar + Inset Canvas + Full-Width Bottom Console Bar
    private readonly StudioSidebarControl _studioSidebar;
    private readonly Panel _titleBar;
    private readonly WindowsCaptionButtonsControl _winCaption;
    private readonly AppleButton _btnRefresh;
    private readonly AppleButton _btnUpdate;

    // Inset Canvas & Navigation
    private readonly StudioCanvasHostPanel _canvasHost;
    private readonly AppleSegmentedControl _mainTabs; // hidden synced tab index state
    private readonly Panel _contentHost;
    private readonly NotifyIcon _trayIcon;

    // Live-updating Hero Metric Strip references (updated by 2.2s telemetry poll without rebuilding tabs)
    private HeroMetricStripControl? _setupHeroMetrics;
    private HeroMetricStripControl? _hwHeroMetrics;

    // Dynamic check tracking for Strata Tweaks tab
    private readonly Dictionary<string, AppleCheckBox> _visibleStrataCheckBoxes = new(StringComparer.OrdinalIgnoreCase);
    private int _strataSubTabIndex = 4;

    // Full-Width Bottom Console Bar (VODKA-style status dot on left, ghost + primary action on right)
    private readonly Panel _bottomBar;
    private readonly AppleProgressBar _progressBar;
    private readonly AppleStatusBanner _statusBanner;
    private readonly AppleButton _btnBottomLeft1;
    private readonly AppleButton _btnBottomLeft2;
    private readonly AppleButton _btnBottomPrimary;
    private bool _showBottomLeft1 = true;
    private bool _showBottomLeft2 = true;

    private readonly ToolTip _toolTip = new() { AutoPopDelay = 12000, InitialDelay = 250, ReshowDelay = 100 };
    private readonly System.Windows.Forms.Timer _liveTimer;

    public MainForm(int initialMainTab = 0, int initialSubTab = 0)
    {
        _prefs = UserPrefsService.Load();
        AppleTheme.TextScale = _prefs.TextScale / 100f;
        _settingsShowAdvanced = _prefs.ShowExtraSettings;
        _prefs.PreferredDshProfile = "desktop";
        LocalizationService.Initialize(_prefs.PreferredLanguage);

        int clampedMain = Math.Clamp(initialMainTab, 0, 8);
        if (clampedMain == 1) _pluginsSubTabIndex = Math.Clamp(initialSubTab, 0, 1);
        else if (clampedMain == 2) _skillsSubTabIndex = Math.Clamp(initialSubTab, 0, 1);
        else if (clampedMain == 3) _mcpSubTabIndex = Math.Clamp(initialSubTab, 0, 1);
        else if (clampedMain == 4) _strataSubTabIndex = Math.Clamp(initialSubTab, 0, 4);

        Text = "LIME Harness — Local AI Model Environment";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = true;
        MinimizeBox = true;
        MinimumSize = new Size(900, 680);
        KeyPreview = true;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(DefaultFormWidth, DefaultFormHeight);
        Icon = IconGenerator.CreateAppIcon();
        AllowDrop = true;

        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw,
            true);

        DragEnter += MainForm_DragEnter;
        DragDrop += MainForm_DragDrop;

        // === ALWAYS-ON LEFT STUDIO SIDEBAR (Brand + Vertical Nav + Action Cards + Version) ===
        _studioSidebar = new StudioSidebarControl
        {
            Location = new Point(0, 0),
            Size = new Size(SidebarWidth, DefaultFormHeight - BottomBarHeight),
            AppVersionText = $"v{AppUpdateService.CurrentVersion}",
        };
        _studioSidebar.AdvancedExpanded = _prefs.AdvancedNav;
        _studioSidebar.ExpansionChanged += (_, _) => { _prefs.AdvancedNav = _studioSidebar.AdvancedExpanded; UserPrefsService.Save(_prefs); };
        _studioSidebar.ExtensionsClicked += (_, _) => OpenExtensions();
        _studioSidebar.SetSelectedSilent(clampedMain);
        _studioSidebar.SelectedIndexChanged += (_, _) =>
        {
            if (_mainTabs is not null && _mainTabs.SelectedIndex != _studioSidebar.SelectedIndex)
                _mainTabs.SelectedIndex = _studioSidebar.SelectedIndex;
        };
        _studioSidebar.CommandPaletteClicked += (_, _) => OpenCommandPalette();
        _studioSidebar.GitHubClicked += DevWatermark_Click;
        _studioSidebar.CheckUpdatesClicked += async (_, _) =>
        {
            if (_isBusy) return;
            if (_limeUpdate is not null)
                await RunLimeUpdateAsync();
            else
            {
                await RefreshOnlineReleasesAsync(silent: true);
                await CheckForLimeUpdateAsync(silent: false, autoApplyIfFound: true);
            }
        };
        _studioSidebar.BrandAreaMouseDown += TitleBar_MouseDown;
        Controls.Add(_studioSidebar);

        // === MINIMAL TOP WINDOW BAR (Right of Sidebar — clean drag strip + Theme/Refresh/Caption) ===
        _titleBar = new DoubleBufferedPanel
        {
            Location = new Point(SidebarWidth, 0),
            Size = new Size(DefaultFormWidth - SidebarWidth, TitleBarHeight),
        };
        _titleBar.Paint += TitleBar_Paint;
        _titleBar.MouseDown += TitleBar_MouseDown;

        _winCaption = new WindowsCaptionButtonsControl
        {
            Location = new Point(_titleBar.Width - 138, 0),
            Size = new Size(138, TitleBarHeight),
        };
        _winCaption.MinimizeClicked += (_, _) =>
        {
            if (_prefs.MinimizeToTray)
            {
                Hide();
                if (_trayIcon is not null) _trayIcon.Visible = true;
            }
            else
            {
                WindowState = FormWindowState.Minimized;
            }
        };
        _winCaption.MaximizeClicked += (_, _) => ToggleMaximize();
        _winCaption.CloseClicked += (_, _) => Close();
        _titleBar.Controls.Add(_winCaption);

        _btnRefresh = new AppleButton
        {
            Text = "↻",
            Variant = AppleButtonVariant.Subtle,
            CornerRadius = 6f,
            FontSizePt = 10.0f,
            Size = new Size(28, 24),
            Location = new Point(_winCaption.Left - 34, 6),
        };
        _btnRefresh.Click += async (_, _) =>
        {
            RefreshAllState(showToast: true, allowAutoSelect: true);
            await RefreshOnlineReleasesAsync(silent: true);
            await CheckForLimeUpdateAsync(silent: true);
        };
        _toolTip.SetToolTip(_btnRefresh, "Rescan Strata, DeepSeek Harness, Plugins, Skills, MCP Servers & Hardware");
        _titleBar.Controls.Add(_btnRefresh);

        _btnUpdate = new AppleButton
        {
            Text = "⬆ Update",
            Variant = AppleButtonVariant.Success,
            CornerRadius = 6f,
            FontSizePt = 7.9f,
            Size = new Size(88, 24),
            Visible = false,
            Location = new Point(0, 6),
        };
        _btnUpdate.Click += async (_, _) => await RunLimeUpdateAsync();
        _toolTip.SetToolTip(_btnUpdate, "Download and auto-update to the latest LIME Harness GitHub release");
        _titleBar.Controls.Add(_btnUpdate);
        Controls.Add(_titleBar);

        // === INSET ROUNDED MAIN CANVAS ===
        _canvasHost = new StudioCanvasHostPanel
        {
            Location = new Point(SidebarWidth, TitleBarHeight),
            Size = new Size(DefaultFormWidth - SidebarWidth, DefaultFormHeight - TitleBarHeight - BottomBarHeight),
        };
        Controls.Add(_canvasHost);

        // Hidden synced index holder so all tab handlers remain unified
        _mainTabs = new AppleSegmentedControl
        {
            Location = new Point(0, 0),
            Size = new Size(10, 10),
            Visible = false,
            Items = ["✦ Setup", "❖ Plugins & Hub", "◈ Skills Hub", "⬡ MCP Servers", "⚡ Strata & Models", "◉ Hardware", "Create", "⚙ Settings", "Hub"],
            SelectedIndex = clampedMain,
        };
        _mainTabs.SelectedIndexChanged += async (_, _) =>
        {
            if (!_goingBack && _lastBuiltTabIndex >= 0 && _lastBuiltTabIndex != _mainTabs.SelectedIndex)
                _navigation.Push(_lastBuiltTabIndex);
            _studioSidebar.SetSelectedSilent(_mainTabs.SelectedIndex);
            RebuildActiveMainTab();
            UpdateBottomBar();
            ShowDefaultBannerForActiveTab();
            if (_mainTabs.SelectedIndex == 1 && _pluginsSubTabIndex == 1 && !_pluginHubLoaded && !_pluginHubLoading)
                await EnsurePluginHubLoadedAsync(forceRefresh: false);
            else if (_mainTabs.SelectedIndex == 3 && _mcpSubTabIndex == 1 && !_mcpHubLoaded && !_mcpHubLoading)
                await EnsureMcpHubLoadedAsync(forceRefresh: false);
            else if (_mainTabs.SelectedIndex == 4 && _strataSubTabIndex == 4)
                await RefreshStrataNativeStateAsync(forceRefresh: true);
        };
        Controls.Add(_mainTabs);

        // System Tray Icon (activated when Minimize to Tray is enabled)
        var trayMenu = new ContextMenuStrip { Renderer = new AppleMenuRenderer(), ShowImageMargin = false };
        trayMenu.Items.Add("Open LIME Harness", null, (_, _) => RestoreFromTray());
        var switcher = new ToolStripMenuItem("Switch model");
        switcher.DropDownOpening += (_, _) =>
        {
            switcher.DropDownItems.Clear();
            foreach (var entry in _strataNativeState?.Catalog.Where(m => m.IsReady || m.IsLoaded) ?? [])
                switcher.DropDownItems.Add(entry.Label, null, async (_, _) => await LoadStrataModelAndSyncChatAsync(entry.ModelId, entry.Label));
            if (switcher.DropDownItems.Count == 0) switcher.DropDownItems.Add("Open Models", null, (_, _) => { RestoreFromTray(); OpenModelSection(4); });
        };
        switcher.DropDownItems.Add("Models");
        trayMenu.Items.Add(switcher);
        trayMenu.Items.Add("Unload active model", null, async (_, _) => await UnloadActiveStrataModelFromChatAsync());
        trayMenu.Items.Add("Launch Local AI Stack (Strata + Chat + ComfyUI)", null, async (_, _) => await LaunchLocalAiStackAsync());
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Restart Strata Engine", null, async (_, _) => await ExecuteRestartOnlyAsync());
        trayMenu.Items.Add("Restart DeepSeek Harness", null, async (_, _) => await ReloadLimeChatAsync());
        trayMenu.Items.Add("Restart Headless ComfyUI", null, async (_, _) => await RestartHeadlessComfyUiWithUiAsync());
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Exit LIME Harness", null, (_, _) => { if (_trayIcon is not null) _trayIcon.Visible = false; Close(); });

        _trayIcon = new NotifyIcon
        {
            Icon = Icon,
            Text = "LIME Harness — Local AI Model Environment",
            ContextMenuStrip = trayMenu,
            Visible = _prefs.MinimizeToTray,
        };
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();

        // Main Content Host inside the Inset Rounded Canvas
        _contentHost = new DoubleBufferedPanel
        {
            Location = new Point(CanvasPadX, CanvasPadTop),
            Size = new Size(CardWidth, _canvasHost.Height - CanvasPadTop - CanvasPadBottom),
        };
        _canvasHost.Controls.Add(_contentHost);

        // === FULL-WIDTH BOTTOM CONSOLE & ACTION BAR (VODKA-style status left + actions right) ===
        _bottomBar = new DoubleBufferedPanel
        {
            Location = new Point(0, DefaultFormHeight - BottomBarHeight),
            Size = new Size(DefaultFormWidth, BottomBarHeight),
        };
        _bottomBar.Paint += BottomBar_Paint;
        Controls.Add(_bottomBar);

        _progressBar = new AppleProgressBar
        {
            Location = new Point(0, 0),
            Size = new Size(DefaultFormWidth, 3),
            Visible = false,
        };
        _bottomBar.Controls.Add(_progressBar);

        _statusBanner = new AppleStatusBanner
        {
            CompactConsoleMode = true,
            Location = new Point(16, 12),
            Size = new Size(460, 32),
            Height = 32,
        };
        _bottomBar.Controls.Add(_statusBanner);

        _btnBottomLeft1 = new AppleButton
        {
            Text = "Open Folder",
            Variant = AppleButtonVariant.Subtle,
            CornerRadius = 8f,
            FontSizePt = 8.4f,
            Size = new Size(132, 34),
        };
        _btnBottomLeft1.Click += BtnBottomLeft1_Click;
        _bottomBar.Controls.Add(_btnBottomLeft1);

        _btnBottomLeft2 = new AppleButton
        {
            Text = "Secondary",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 8f,
            FontSizePt = 8.4f,
            Size = new Size(148, 34),
        };
        _btnBottomLeft2.Click += BtnBottomLeft2_Click;
        _bottomBar.Controls.Add(_btnBottomLeft2);

        _btnBottomPrimary = new AppleButton
        {
            Text = "Auto-Setup Everything",
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 9f,
            FontSizePt = 8.9f,
            Size = new Size(192, 36),
        };
        _btnBottomPrimary.Click += BtnBottomPrimary_Click;
        _bottomBar.Controls.Add(_btnBottomPrimary);

        AppleTheme.ThemeChanged += (_, _) => ApplyTheme();
        LocalizationService.LanguageChanged += OnLanguageChanged;

        _layoutTimer = new System.Windows.Forms.Timer { Interval = 120 };
        _layoutTimer.Tick += (_, _) =>
        {
            _layoutTimer.Stop();
            if (_isBusy || !IsHandleCreated || _inSizeMove) return;
            if (ClientSize == _lastLaidOutClientSize) return;
            RebuildActiveMainTab();
            UpdateBottomBar();
        };

        Resize += (_, _) =>
        {
            if (_canvasHost is null || !IsHandleCreated) return;

            // Never lay out or rebuild while minimized (ClientSize temporarily drops to 0x0 and glitches restore).
            if (WindowState == FormWindowState.Minimized || ClientSize.Width < 200 || ClientSize.Height < 200)
            {
                _lastWindowState = FormWindowState.Minimized;
                _layoutTimer.Stop();
                return;
            }

            bool restoredFromMinimized = _lastWindowState == FormWindowState.Minimized;
            _lastWindowState = WindowState;

            _winCaption.IsMaximized = WindowState == FormWindowState.Maximized || _isFullscreen;
            LayoutChrome();

            if (restoredFromMinimized)
            {
                DwmHelper.ApplyModernBorderWindow(Handle, AppleTheme.Current.IsDark, AppleTheme.Current.WindowBorder);
                if (ClientSize != _lastLaidOutClientSize && !_isBusy)
                {
                    RebuildActiveMainTab();
                    UpdateBottomBar();
                }
                Invalidate(true);
                return;
            }

            // While actively dragging a border, keep outer chrome 60fps and reflow inner cards once on WM_EXITSIZEMOVE.
            if (_inSizeMove) return;
            if (_isBusy)
            {
                _relayoutAfterBusy = true;
                return;
            }
            _layoutTimer.Stop();
            _layoutTimer.Start();
        };

        _liveTimer = new System.Windows.Forms.Timer { Interval = 2200 };
        _liveTimer.Tick += async (_, _) =>
        {
            await MonitorRuntimeAsync();
            if (IsDisposed) return;
            PollLiveEnvironment();
            await PollLiveTelemetryAsync();
        };
        _liveTimer.Start();
        _benchmarkHistory = _benchmarkService.LoadHistory();

        foreach (var def in DshPluginService.StarterCatalog)
            _selectedPluginPackages.Add(def.PackageName);

        _comfyHost.StateChanged += () =>
        {
            if (!IsDisposed && IsHandleCreated)
            {
                try { BeginInvoke(UpdateChatComfyStatusPill); } catch { /* Shutting down */ }
            }
        };

        AppendLog("LIME Harness initialized.");
        LayoutChrome();
        ApplyTheme();
        RefreshAllState(showToast: false, allowAutoSelect: true);

        Shown += async (_, _) =>
        {
            LayoutChrome();
            UpdateBottomBar();
            _ = PollLiveTelemetryAsync();
            if (_prefs.AutoStartStackOnLaunch && _appsSnap.StrataInstalled && _appsSnap.DshInstalled && !_dshHost.IsRunning && !_chatStarting)
            {
                _ = StartEmbeddedStackAndOpenChatAsync(autoSwitchToChat: _mainTabs.SelectedIndex == 8);
            }
            if (!_checkedOnlineReleasesOnce)
            {
                _checkedOnlineReleasesOnce = true;
                if (NetworkGuard.IsOnline)
                {
                    await RefreshOnlineReleasesAsync(silent: true);
                    await CheckForLimeUpdateAsync(silent: true);
                    _ = CheckOutdatedPluginsBackgroundAsync();
                }
                if (_mainTabs.SelectedIndex == 1 && _pluginsSubTabIndex == 1 && !_pluginHubLoaded)
                    await EnsurePluginHubLoadedAsync(forceRefresh: false);
                if (_mainTabs.SelectedIndex == 3 && _mcpSubTabIndex == 1 && !_mcpHubLoaded)
                    await EnsureMcpHubLoadedAsync(forceRefresh: false);
            }
        };
    }

    private const int WM_NCHITTEST = 0x0084;
    private const int WM_NCCALCSIZE = 0x0083;
    private const int WM_GETMINMAXINFO = 0x0024;
    private const int WM_ENTERSIZEMOVE = 0x0231;
    private const int WM_EXITSIZEMOVE = 0x0232;
    private const int HTTRANSPARENT = -1;
    private const int HTCLIENT = 1;
    private const int HTLEFT = 10;
    private const int HTRIGHT = 11;
    private const int HTTOP = 12;
    private const int HTTOPLEFT = 13;
    private const int HTTOPRIGHT = 14;
    private const int HTBOTTOM = 15;
    private const int HTBOTTOMLEFT = 16;
    private const int HTBOTTOMRIGHT = 17;
    private const int ResizeGrip = 7;

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hWnd);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NCCALCSIZE_PARAMS
    {
        public RECT rgrc0;
        public RECT rgrc1;
        public RECT rgrc2;
        public IntPtr lppos;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // Official Windows 11 borderless-resizable pattern: overlapped caption+thickframe + WM_NCCALCSIZE=0.
            // Gives crisp 1px DWM rounded border, native drop shadow, Snap Layouts, and zero legacy white thick border!
            cp.Style &= ~unchecked((int)0x80000000); // never WS_POPUP (causes white thick border with WS_THICKFRAME)
            cp.Style |= 0x00C00000; // WS_CAPTION
            cp.Style |= 0x00080000; // WS_SYSMENU
            cp.Style |= 0x00040000; // WS_THICKFRAME
            cp.Style |= 0x00020000; // WS_MINIMIZEBOX
            cp.Style |= 0x00010000; // WS_MAXIMIZEBOX
            return cp;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public Point Reserved;
        public Point MaxSize;
        public Point MaxPosition;
        public Point MinTrackSize;
        public Point MaxTrackSize;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        MaximizedBounds = Screen.FromControl(this).WorkingArea;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCCALCSIZE && m.WParam != IntPtr.Zero)
        {
            // When maximized on Windows, WS_THICKFRAME inflates the window off-screen by ~8px per side.
            // Clamp rgrc0 to the monitor's WorkingArea so title bar, Close button and footer stay flush!
            if (IsZoomed(Handle) && !_isFullscreen)
            {
                try
                {
                    var ncp = Marshal.PtrToStructure<NCCALCSIZE_PARAMS>(m.LParam);
                    var wa = Screen.FromHandle(Handle).WorkingArea;
                    ncp.rgrc0 = new RECT { Left = wa.Left, Top = wa.Top, Right = wa.Right, Bottom = wa.Bottom };
                    Marshal.StructureToPtr(ncp, m.LParam, false);
                }
                catch { }
            }
            m.Result = IntPtr.Zero;
            return;
        }

        if (m.Msg == WM_GETMINMAXINFO)
        {
            base.WndProc(ref m);
            try
            {
                var screen = Screen.FromHandle(Handle);
                var info = Marshal.PtrToStructure<MINMAXINFO>(m.LParam);
                // Maximize to the working area only, so the taskbar is never covered.
                info.MaxPosition = new Point(screen.WorkingArea.X - screen.Bounds.X, screen.WorkingArea.Y - screen.Bounds.Y);
                info.MaxSize = new Point(screen.WorkingArea.Width, screen.WorkingArea.Height);
                info.MinTrackSize = new Point(MinimumSize.Width, MinimumSize.Height);
                Marshal.StructureToPtr(info, m.LParam, false);
            }
            catch
            {
                // Keep the default bounds if Windows sends an unexpected structure.
            }
            return;
        }

        if (m.Msg == WM_ENTERSIZEMOVE)
        {
            _inSizeMove = true;
            _layoutTimer.Stop();
        }
        else if (m.Msg == WM_EXITSIZEMOVE)
        {
            _inSizeMove = false;
            _layoutTimer.Stop();
            MaximizedBounds = Screen.FromControl(this).WorkingArea;
            LayoutChrome();
            if (ClientSize != _lastLaidOutClientSize)
            {
                if (_isBusy) _relayoutAfterBusy = true;
                else
                {
                    RebuildActiveMainTab();
                    UpdateBottomBar();
                }
            }
        }

        if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal && !_isFullscreen)
        {
            base.WndProc(ref m);
            if (m.Result == (IntPtr)HTCLIENT)
            {
                long lp = m.LParam.ToInt64();
                var screenPoint = new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
                var pt = PointToClient(screenPoint);
                bool left = pt.X <= ResizeGrip;
                bool right = pt.X >= ClientSize.Width - ResizeGrip;
                bool top = pt.Y <= ResizeGrip;
                bool bottom = pt.Y >= ClientSize.Height - ResizeGrip;

                if (top && left) m.Result = (IntPtr)HTTOPLEFT;
                else if (top && right) m.Result = (IntPtr)HTTOPRIGHT;
                else if (bottom && left) m.Result = (IntPtr)HTBOTTOMLEFT;
                else if (bottom && right) m.Result = (IntPtr)HTBOTTOMRIGHT;
                else if (left) m.Result = (IntPtr)HTLEFT;
                else if (right) m.Result = (IntPtr)HTRIGHT;
                else if (top) m.Result = (IntPtr)HTTOP;
                else if (bottom) m.Result = (IntPtr)HTBOTTOM;
            }
            return;
        }
        base.WndProc(ref m);
    }

    private bool _paletteRequested;

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Alt | Keys.Left) && _navigation.TryPop(out int previous))
        {
            _goingBack = true;
            try { _mainTabs.SelectedIndex = previous; } finally { _goingBack = false; }
            return true;
        }
        if (keyData == (Keys.Control | Keys.Oemcomma)) { _mainTabs.SelectedIndex = 7; return true; }
        if (keyData == (Keys.Control | Keys.M)) { OpenModelSection(4); return true; }
        if (keyData == (Keys.Control | Keys.K))
        {
            OpenCommandPalette();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.K)
        {
            OpenCommandPalette();
            e.Handled = true;
            e.SuppressKeyPress = true;
            return;
        }
        if (e.KeyCode == Keys.F11)
        {
            ToggleFullscreen();
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Escape && _isFullscreen)
        {
            ToggleFullscreen();
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    internal void RestoreFromTray()
    {
        Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        Activate();
    }

    private void JumpToInstalledItem(int tab, string key)
    {
        switch (tab)
        {
            case 1: _pluginsSubTabIndex = 0; break;
            case 2: _skillsSubTabIndex = 0; break;
            case 3: _mcpSubTabIndex = 0; break;
        }
        if (_mainTabs.SelectedIndex == tab) RebuildActiveMainTab();
        else _mainTabs.SelectedIndex = tab;
        var row = _contentHost.Controls.Find("item-" + key, true).FirstOrDefault();
        if (row is null) return;
        var scroll = _contentHost.Controls.OfType<ScrollableContentPanel>().FirstOrDefault();
        scroll?.ScrollControlIntoView(row);
        _toolTip.Show(key, row, 12, 0, 1800);
    }

    private void OpenCommandPalette()
    {
        if (_paletteRequested || !IsHandleCreated || Disposing || IsDisposed) return;
        _paletteRequested = true;
        // Leave the WebView accelerator or menu callback before taking focus.
        BeginInvoke(() =>
        {
            try { if (!Disposing && !IsDisposed) ShowCommandPalette(); }
            finally { _paletteRequested = false; }
        });
    }

    private void ShowCommandPalette()
    {
        var entries = new List<CommandPaletteEntry>
        {
            new("Open DeepSeek Harness", "Open or focus the chat window with your current model and plugins", "Navigate", VectorIconKind.MessageSquare, async () => await OpenHarnessAsync()),
            new("LIME Hub", "Startup notes, active model and plugin status", "Navigate", VectorIconKind.Gauge, () => _mainTabs.SelectedIndex = 8),
            new("Edit running model", "Open settings for the active Strata model", "Navigate", VectorIconKind.Sliders, EditRunningModel),
            new("Download or Start Strata Models", "Browse Strata catalog, download models, load/unload & global settings", "Navigate", VectorIconKind.Download, () => OpenModelSection(4)),
            new("Go to Setup", "Installers, Launch Stack, Doctor & Profile Share", "Navigate", VectorIconKind.Sparkles, () => _mainTabs.SelectedIndex = 0),
            new("Go to Plugins & Hub", "Manage Starter Pack, Update All & 7,900+ Hub plugins", "Navigate", VectorIconKind.Blocks, () => _mainTabs.SelectedIndex = 1),
            new("Go to Skills Hub", "Installed skills, skills.sh Discover & Skill Creator", "Navigate", VectorIconKind.Layers, () => _mainTabs.SelectedIndex = 2),
            new("Go to MCP Servers", "Studio MCPs, live Test & Discover MCP Hub", "Navigate", VectorIconKind.Server, () => _mainTabs.SelectedIndex = 3),
            new("Loop adapter · 2 steps", "Download or select a Qwen4 safetensors adapter, configure ESP", "Navigate", VectorIconKind.Zap, () => OpenModelSection(1)),
            new("Offline mode, backups and updates", "Open advanced settings", "Navigate", VectorIconKind.Sliders, OpenAdvancedSettings),
            new("Profiles and add-ons", "Default, Max Speed or a custom profile", "Navigate", VectorIconKind.Sparkles, () => { _setupShowAdvanced = true; _mainTabs.SelectedIndex = 0; RebuildActiveMainTab(); }),
            new("Loop recovery", "Manage reasoning recovery and stuck thinking for the selected model", "Navigate", VectorIconKind.Shield, () => OpenModelSection(2)),
            new("Go to Strata & Models", "Downloads, Start/Unload, Speed presets, Speed Test, ESP & Loop", "Navigate", VectorIconKind.Zap, () => _mainTabs.SelectedIndex = 4),
            new("Go to Hardware & Logs", "Live GPU VRAM/Temp meters, VRAM fit & activity log", "Navigate", VectorIconKind.Cpu, () => _mainTabs.SelectedIndex = 5),
            new("Go to Settings", "Display language, theme, tray, offline mode & shortcuts", "Navigate", VectorIconKind.Sliders, () => _mainTabs.SelectedIndex = 7),

            new("Run 10s Local Speed Test", "Benchmark live Strata TTFT & decode tok/s on 127.0.0.1:47831", "Action", VectorIconKind.Zap, async () => { _mainTabs.SelectedIndex = 4; await RunStrataSpeedTestAsync(); }),
            new("Run Stack Doctor (Health Check)", "Check Strata API, bridge YAML, MCP runtimes & plugin compat", "Action", VectorIconKind.Shield, async () => { _mainTabs.SelectedIndex = 0; await RunDoctorCheckAsync(); }),
            new("Launch Local AI Stack (Strata + Chat + ComfyUI)", "Start Strata and ComfyUI and open the DeepSeek Harness window", "Action", VectorIconKind.Rocket, async () => await LaunchLocalAiStackAsync()),
            new("Stage Lossless Fast Preset", "All lossless Strata speedups ON, zero routing approximation", "Preset", VectorIconKind.Shield, async () => { if (!SelectRunningForTuning()) return; OpenModelSection(0, keepTarget: true); await ApplyLosslessFastToActiveModelAsync(); }),
            new("Stage Auto-Optimize for Small Cards", "Tight 6–8 GB VRAM Strata preset for small GPUs", "Preset", VectorIconKind.Rocket, async () => { if (!SelectRunningForTuning()) return; OpenModelSection(0, keepTarget: true); await ApplyHardwareBestToActiveModelAsync(use8GbTurbo: true); }),
            new("Stage Best for My PC Preset", $"Hardware-tuned Strata preset for {_hardware.PrimaryGpu.Name}", "Preset", VectorIconKind.Sparkles, async () => { if (!SelectRunningForTuning()) return; OpenModelSection(0, keepTarget: true); await ApplyHardwareBestToActiveModelAsync(use8GbTurbo: false); }),
            new("Customize LIME Style UI Theme", "Change accent color, wordmark or logo on dsh-claude-style", "Theme", VectorIconKind.Blocks, () => OpenLimeThemeCustomizer()),
            new("Export Shareable Setup (.limeprofile.zip)", "Export plugins, scrubbed MCPs, Strata presets & skills for friends", "Share", VectorIconKind.Download, () => ExportProfileBundleWithUi()),
            new("Toggle Dark / Light Theme", "Switch LIME Harness appearance", "UI", AppleTheme.Current.IsDark ? VectorIconKind.Sun : VectorIconKind.Moon, () =>
            {
                AppleTheme.Toggle();
                _prefs.PreferDarkTheme = AppleTheme.Current.IsDark;
                UserPrefsService.Save(_prefs);
            }),
            new("Restart Headless Strata Engine", "Cleanly restart embedded Strata host", "Action", VectorIconKind.Refresh, async () => await ExecuteRestartOnlyAsync()),
            new("Reload DeepSeek Harness", "Restart the local DSH service and refresh its window", "Action", VectorIconKind.Refresh, async () => await ReloadLimeChatAsync()),
            new("Restart Headless ComfyUI", "Cleanly restart background headless ComfyUI on 127.0.0.1:8000", "Action", VectorIconKind.Refresh, async () => await RestartHeadlessComfyUiWithUiAsync()),
        };

        AddStudioCommands(entries);
        foreach (var model in _strataSnap.Models.Where(m => !m.IsVirtualCatalogProfile))
            entries.Add(new($"Edit {EditingLabel(model)}", model.FileName, "Model", VectorIconKind.Sliders,
                () => OpenModelSettingsForConfig(model)));
        foreach (var plugin in _dshSnap.Plugins)
            entries.Add(new(plugin.DisplayName, plugin.PackageName, "Plugin", VectorIconKind.Blocks,
                () => JumpToInstalledItem(1, plugin.PackageName)));
        foreach (var skill in _installedSkills)
            entries.Add(new($"/{skill.Slug}", skill.ScopeLabel, "Skill", VectorIconKind.Layers,
                () => JumpToInstalledItem(2, skill.Slug)));
        foreach (var mcp in _mcpSnap.Servers)
            entries.Add(new(mcp.Config.DisplayName, mcp.Config.ServerName, "MCP", VectorIconKind.Server,
                () => JumpToInstalledItem(3, mcp.Config.ServerName)));

        using var dlg = new CommandPaletteDialog(entries);
        dlg.StartPosition = FormStartPosition.Manual;
        var wa = Screen.FromControl(this).WorkingArea;
        int x = Math.Clamp(Left + (Width - dlg.Width) / 2, wa.Left + 8, Math.Max(wa.Left + 8, wa.Right - dlg.Width - 8));
        int y = Math.Clamp(Top + (Height - dlg.Height) / 2, wa.Top + 8, Math.Max(wa.Top + 8, wa.Bottom - dlg.Height - 8));
        dlg.Location = new Point(x, y);
        var owner = ChatDialogOwner;
        if (dlg.ShowDialog(owner) != DialogResult.OK || dlg.Selection is not {} selected) return;
        if (owner != this) RestoreFromTray();
        if (_isBusy && selected.Category is not ("Navigate" or "Plugin" or "Skill" or "MCP"))
        {
            _statusBanner.ShowMessage("Wait for the current operation to finish before running this command.", AppleBadgeTone.Orange);
            return;
        }
        selected.Execute();
    }

    private async Task PollLiveTelemetryAsync()
    {
        if (_telemetryPolling || IsDisposed || (!Visible && _harnessWindow?.Visible != true)) return;
        _telemetryPolling = true;
        try
        {
            var snap = await _telemetryService.PollAsync();
            if (IsDisposed) return;
            _liveTelemetry = snap;

            _appsSnap.StrataRunning = _strataHost.IsOwnedByLimeHub || snap.StrataApiOnline || _strataSnap.IsDesktopRunning;
            _appsSnap.DshRunning = _dshHost.IsRunning;
            _dshSnap.IsDshRunning = _appsSnap.DshRunning;
            _appsSnap.ComfyUiRunning = _comfyHost.IsRunning || snap.ComfyUiOnline || AppInstallerService.IsProcessRunning("ComfyUI");

            bool strataModelChanged = !string.Equals(snap.StrataApiModelId, _lastTelemetryStrataModelId, StringComparison.OrdinalIgnoreCase);
            _lastTelemetryStrataModelId = snap.StrataApiModelId;

            if (snap.StrataApiOnline &&
                (strataModelChanged || _strataNativeState is null || _mainTabs.SelectedIndex == 8 || (_mainTabs.SelectedIndex == 4 && _strataSubTabIndex == 4)))
            {
                await RefreshStrataNativeStateAsync(forceRefresh: false);
            }
            else
            {
                SyncChatDefaultToRunningStrata();
                UpdateChatActiveModelHeader();
            }

            UpdateChatComfyStatusPill();
            SyncSidebarState();
            _hubCard?.Invalidate();
            RefreshHeroMetricStrips();

            // Refresh live telemetry panel inside Hardware tab if visible and not busy
            if (_mainTabs.SelectedIndex == 5 && !_isBusy)
                UpdateHardwareLiveTelemetryControls();
        }
        catch { }
        finally
        {
            _telemetryPolling = false;
        }
    }

    private async Task CheckOutdatedPluginsBackgroundAsync()
    {
        try
        {
            var found = await _dshService.CheckOutdatedPluginsAsync(_dshSnap);
            if (IsDisposed || found.Count == 0) return;
            _outdatedPluginUpdates = found;
            SyncSidebarState();
            AppendLog($"[Plugins] Found {found.Count} compatible plugin update(s): {string.Join(", ", found.Select(k => $"{k.Key}→v{k.Value}"))}");
            if (_mainTabs.SelectedIndex == 1 && !_isBusy)
                RebuildActiveMainTab();
        }
        catch { }
    }

    private void ToggleMaximize()
    {
        if (_isFullscreen)
        {
            ToggleFullscreen();
            return;
        }
        MaximizedBounds = Screen.FromControl(this).WorkingArea;
        WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        _winCaption.IsMaximized = WindowState == FormWindowState.Maximized;

        // Let Windows finish the state change, then lay out once. The resize debounce is skipped
        // so the tab never shows clipped content for a moment while it switches size.
        BeginInvoke(() =>
        {
            _layoutTimer.Stop();
            MaximizedBounds = Screen.FromControl(this).WorkingArea;
            LayoutChrome();
            RebuildActiveMainTab();
            UpdateBottomBar();
        });
    }

    private void ToggleFullscreen()
    {
        if (!_isFullscreen)
        {
            _isFullscreen = true;
            _restoreBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            WindowState = FormWindowState.Normal;
            Bounds = Screen.FromControl(this).Bounds;
            _winCaption.IsMaximized = true;
        }
        else
        {
            _isFullscreen = false;
            Bounds = _restoreBounds;
            _winCaption.IsMaximized = WindowState == FormWindowState.Maximized;
        }
        LayoutChrome();
        RebuildActiveMainTab();
        UpdateBottomBar();
    }

    private void SyncSidebarState()
    {
        if (_studioSidebar is null || _studioSidebar.IsDisposed) return;
        var active = _strataNativeState?.ActiveReadyInstance;
        _studioSidebar.ActiveModel = active?.Label ?? "";
        _studioSidebar.Usage = _liveTelemetry.HasGpuMetrics
            ? $"{_liveTelemetry.VramUsedGb:0.#} / {_liveTelemetry.VramTotalGb:0.#} GB VRAM" : "Strata ready";
        _studioSidebar.StrataOnline = _liveTelemetry.StrataApiOnline || _appsSnap.StrataRunning || _strataHost.IsOwnedByLimeHub;
        _studioSidebar.DshRunning = _dshHost.IsRunning || _dshSnap.IsDshRunning;
        _studioSidebar.HasGpuTelemetry = _liveTelemetry.HasGpuMetrics;
        _studioSidebar.PendingChangesCount = CountTotalPendingChanges();
        _studioSidebar.OutdatedPluginsCount = _outdatedPluginUpdates.Count;
        _studioSidebar.AvailableUpdateVersion = _limeUpdate?.Version;
        _studioSidebar.IsOfflineMode = NetworkGuard.OfflineMode;
        _studioSidebar.SetSelectedSilent(_mainTabs.SelectedIndex);
        _studioSidebar.Invalidate();
    }

    private void RefreshHeroMetricStrips()
    {
        if (_setupHeroMetrics is { IsDisposed: false })
            _setupHeroMetrics.Cells = BuildSetupHeroCells();
        if (_hwHeroMetrics is { IsDisposed: false })
            _hwHeroMetrics.Cells = BuildHardwareHeroCells();
    }

    private HeroMetricCell[] BuildSetupHeroCells()
    {
        string vramVal = _liveTelemetry.HasGpuMetrics
            ? $"{_liveTelemetry.VramUsedGb:0.0}"
            : $"{_hardware.PrimaryGpu.VramGb:0.#}";
        string vramUnit = _liveTelemetry.HasGpuMetrics
            ? $"/ {_liveTelemetry.VramTotalGb:0.#} GB"
            : "GB VRAM";

        bool strataRunning = _strataHost.IsOwnedByLimeHub || _liveTelemetry.StrataApiOnline || _appsSnap.StrataRunning || _strataSnap.IsDesktopRunning;
        bool dshRunning = _dshHost.IsRunning || _dshSnap.IsDshRunning;
        bool bothRunning = strataRunning && dshRunning;
        string stackVal = !_appsSnap.StrataInstalled || !_appsSnap.DshInstalled ? "Setup" : bothRunning
            ? "Online"
            : (strataRunning
                ? "Strata Live"
                : (dshRunning ? "Chat Live" : "Stopped"));
        string stackUnit = _liveTelemetry.StrataApiOnline && _liveTelemetry.StrataApiLatencyMs > 0
            ? $"{_liveTelemetry.StrataApiLatencyMs} ms"
            : _strataSnap.Models.Count == 1 ? "1 model" : $"{_strataSnap.Models.Count} models";

        string extVal = $"{_dshSnap.InstalledStarterCount}/{Math.Max(1, _dshSnap.TotalStarterCount)}";
        string extUnit = $"plugins · {_mcpSnap.ActiveCount} MCP";

        return
        [
            new("GPU VRAM", vramVal, vramUnit, AccentValue: false),
            new("LOCAL STACK", stackVal, stackUnit, AccentValue: bothRunning || _liveTelemetry.StrataApiOnline),
            new("EXTENSIONS", extVal, extUnit, AccentValue: false),
        ];
    }

    private HeroMetricCell[] BuildHardwareHeroCells()
    {
        string loadVal = _liveTelemetry.HasGpuMetrics ? $"{_liveTelemetry.GpuUtilPct}" : "--";
        string loadUnit = _liveTelemetry.GpuTempC > 0 ? $"% · {_liveTelemetry.GpuTempC}°C" : "% GPU";

        string vramVal = _liveTelemetry.HasGpuMetrics
            ? $"{_liveTelemetry.VramUsedGb:0.0}"
            : $"{_hardware.PrimaryGpu.VramGb:0.#}";
        string vramUnit = _liveTelemetry.HasGpuMetrics
            ? $"/ {_liveTelemetry.VramTotalGb:0.#} GB"
            : "GB VRAM";

        string ramVal = _liveTelemetry.RamTotalGb > 0
            ? $"{_liveTelemetry.RamUsedGb:0.0}"
            : $"{_hardware.TotalRamGb:0.#}";
        string ramUnit = _liveTelemetry.RamTotalGb > 0
            ? $"/ {_liveTelemetry.RamTotalGb:0.#} GB"
            : "GB RAM";

        return
        [
            new("GPU LOAD", loadVal, loadUnit, AccentValue: _liveTelemetry.HasGpuMetrics),
            new("VRAM USED", vramVal, vramUnit, AccentValue: false),
            new("SYSTEM RAM", ramVal, ramUnit, AccentValue: false),
        ];
    }

    private void LayoutChrome()
    {
        if (_titleBar is null || _canvasHost is null || _contentHost is null || _bottomBar is null || _winCaption is null) return;

        int w = ClientSize.Width;
        int h = ClientSize.Height;
        int mainX = SidebarWidth;
        int mainW = Math.Max(460, w - SidebarWidth);
        int midH = Math.Max(300, h - BottomBarHeight);

        // Full-height left sidebar down to the bottom bar
        _studioSidebar.Location = new Point(0, 0);
        _studioSidebar.Size = new Size(SidebarWidth, midH);
        SyncSidebarState();

        // Minimal top window strip right of sidebar
        _titleBar.Location = new Point(mainX, 0);
        _titleBar.Size = new Size(mainW, TitleBarHeight);
        _winCaption.Location = new Point(mainW - _winCaption.Width, 0);
        _winCaption.Height = TitleBarHeight;
        _btnRefresh.Location = new Point(_winCaption.Left - 34, 6);
        _btnUpdate.Location = new Point(_btnRefresh.Left - _btnUpdate.Width - 8, 6);

        // Inset rounded canvas host
        int canvasH = Math.Max(220, midH - TitleBarHeight);
        _canvasHost.Location = new Point(mainX, TitleBarHeight);
        _canvasHost.Size = new Size(mainW, canvasH);
        LayoutChatContainer();

        int innerW = Math.Max(420, mainW - CanvasRightMargin - CanvasPadX * 2);
        int innerH = Math.Max(180, canvasH - CanvasPadTop - CanvasPadBottom);
        _contentHost.Location = new Point(CanvasPadX, CanvasPadTop);
        _contentHost.Size = new Size(innerW, innerH);

        // Full-width VODKA-style bottom console & action bar
        _bottomBar.Location = new Point(0, midH);
        _bottomBar.Size = new Size(w, BottomBarHeight);
        _progressBar.Location = new Point(0, 0);
        _progressBar.Size = new Size(w, 3);

        // Right-aligned buttons inside bottom bar (use explicit visibility flags so pre-Show layout is exact!)
        int rightX = w - 16;
        _btnBottomPrimary.Size = new Size(192, 36);
        _btnBottomPrimary.Location = new Point(rightX - _btnBottomPrimary.Width, 10);
        rightX = _btnBottomPrimary.Left - 10;

        if (_showBottomLeft2)
        {
            _btnBottomLeft2.Size = new Size(142, 34);
            _btnBottomLeft2.Location = new Point(rightX - _btnBottomLeft2.Width, 11);
            rightX = _btnBottomLeft2.Left - 8;
        }
        if (_showBottomLeft1)
        {
            _btnBottomLeft1.Size = new Size(134, 34);
            _btnBottomLeft1.Location = new Point(rightX - _btnBottomLeft1.Width, 11);
            rightX = _btnBottomLeft1.Left - 12;
        }

        _statusBanner.Location = new Point(16, 12);
        _statusBanner.Size = new Size(Math.Max(180, rightX - 24), 32);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmHelper.ApplyModernBorderWindow(Handle, AppleTheme.Current.IsDark, AppleTheme.Current.WindowBorder);
    }

    private void ApplyTheme()
    {
        var p = AppleTheme.Current;
        BackColor = p.ShellBackground;
        _titleBar.BackColor = p.ShellBackground;
        _bottomBar.BackColor = p.ShellBackground;
        _contentHost.BackColor = p.CanvasBackground;

        if (IsHandleCreated)
            DwmHelper.ApplyModernBorderWindow(Handle, p.IsDark, p.WindowBorder);

        UpdateChatTheme();
        if (_chatWebViewInitialized)
            _ = SyncChatEmbedThemeAsync();
        LayoutChrome();
        RebuildActiveMainTab();
        UpdateBottomBar();
        Invalidate(true);
    }

    private void TitleBar_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (e.Clicks == 2)
        {
            ToggleMaximize();
            return;
        }
        DwmHelper.BeginWindowDrag(Handle);
    }

    private void TitleBar_Paint(object? sender, PaintEventArgs e)
    {
        // Minimal clean drag strip matching the VODKA reference shell (brand lives in left sidebar).
        using var bg = new SolidBrush(AppleTheme.Current.ShellBackground);
        e.Graphics.FillRectangle(bg, _titleBar.ClientRectangle);
    }

    private void BottomBar_Paint(object? sender, PaintEventArgs e)
    {
        var p = AppleTheme.Current;
        using var bg = new SolidBrush(p.ShellBackground);
        e.Graphics.FillRectangle(bg, _bottomBar.ClientRectangle);
        using var sep = new Pen(p.TitleBarSeparator, 1f);
        e.Graphics.DrawLine(sep, 0, 0, _bottomBar.Width, 0);
    }

    // ==================== UNIFIED PENDING STAGING HELPERS ====================
    private bool HasPendingPluginChanges() => _pendingPluginToggles.Count > 0;
    private bool HasPendingMcpChanges() => _pendingMcpUpserts.Count > 0 || _pendingMcpRemovals.Count > 0;
    private bool HasPendingStrataChanges() => _pendingStrataPresetName is "Stock" or "Direct answers" || _pendingStrataHwProfile is not null || HasUnsavedStrataChanges();

    private int CountTotalPendingChanges()
    {
        int n = _pendingPluginToggles.Count + _pendingMcpUpserts.Count + _pendingMcpRemovals.Count;
        if (HasPendingStrataChanges()) n++;
        return n;
    }

    private bool ConfirmApplyAndRestart(
        string title,
        IReadOnlyList<string> changes,
        bool affectsStrata,
        bool affectsDsh,
        string confirmButtonText = "Apply & Restart")
    {
        using var dlg = new ApplyRestartWarningDialog(title, changes, affectsStrata, affectsDsh, confirmButtonText);
        return dlg.ShowDialog(this) == DialogResult.OK;
    }

    private void DiscardAllPendingChanges()
    {
        _pendingPluginToggles.Clear();
        _pendingMcpUpserts.Clear();
        _pendingMcpRemovals.Clear();
        _pendingStrataHwProfile = null;
        _pendingStrataPresetName = null;
        if (_activeModel is not null)
            _workingState = _activeModel.CurrentState.Clone();

        RebuildActiveMainTab();
        UpdateBottomBar();
        _statusBanner.ShowMessage("Discarded all unsaved changes — no files were modified.", AppleBadgeTone.Blue);
    }

    private async Task ApplyAllPendingChangesAsync()
    {
        if (_isBusy) return;

        bool strataChanged = HasPendingStrataChanges() && _activeModel is not null;
        bool pluginsChanged = HasPendingPluginChanges();
        bool mcpChanged = HasPendingMcpChanges();

        if (strataChanged && _engineDraftChanged)
        {
            _statusBanner.ShowMessage("Save or close the model settings in Library before applying presets.", AppleBadgeTone.Orange);
            return;
        }

        if (!strataChanged && !pluginsChanged && !mcpChanged)
        {
            _statusBanner.ShowMessage("No pending changes to apply.", AppleBadgeTone.Blue);
            return;
        }

        // Build crisp summary list for the confirmation warning dialog
        var summary = new List<string>();
        if (strataChanged && _activeModel is not null)
        {
            int onCount = _strataService.CountActiveSupportedFeatures(_activeModel, _workingState);
            string presetSuffix = !string.IsNullOrEmpty(_pendingStrataPresetName) ? $" [{_pendingStrataPresetName}]" : "";
            if (_pendingStrataPresetName == "Direct answers")
                summary.Add("Set thinking and effort to Off. Restore Auto in the model’s engine settings.");
            if (_pendingStrataPresetName == "Stock")
                summary.Add("Reset model tuning, including context, memory, reasoning and adapter overrides.");
            summary.Add($"Strata Tweaks → {EditingLabel(_activeModel)} • {_activeModel.FileName}{presetSuffix} ({onCount} tweak{(onCount == 1 ? "" : "s")} enabled)");
        }
        foreach (var kv in _pendingPluginToggles)
        {
            var pl = _dshSnap.Plugins.FirstOrDefault(x => x.PackageName.Equals(kv.Key, StringComparison.OrdinalIgnoreCase));
            string name = pl?.DisplayName ?? kv.Key;
            string verb = kv.Value
                ? (pl is { IsInstalled: false } ? "Install & Enable" : "Enable")
                : "Disable";
            summary.Add($"DSH Plugin → {verb} {name}");
        }
        foreach (var kv in _pendingMcpUpserts)
        {
            summary.Add($"MCP Server → Enable & verify prerequisites for {kv.Value.DisplayName} ({kv.Value.SummaryLine()})");
        }
        foreach (var kv in _pendingMcpRemovals)
        {
            summary.Add($"MCP Server → {(kv.Value.KeepSaved ? "Disable" : "Remove")} {kv.Value.Config.DisplayName}");
        }

        bool realStrataDiskChange = strataChanged && _activeModel is { IsVirtualCatalogProfile: false };
        bool dshDiskChange = pluginsChanged || mcpChanged;

        if ((pluginsChanged || mcpChanged) && !InstallSafety.EnsureAccepted(this)) return;

        if (!ConfirmApplyAndRestart(
            "Apply & Save Changes",
            summary,
            affectsStrata: realStrataDiskChange,
            affectsDsh: dshDiskChange,
            confirmButtonText: "Apply & Refresh"))
        {
            return;
        }

        SetBusy(true, "Applying changes & verifying required runtimes…", indeterminate: true);
        var results = new List<string>();
        var errors = new List<string>();

        try
        {
            // 1. Apply staged MCP Servers (auto-install prerequisites FIRST!)
            if (mcpChanged)
            {
                var upserts = _pendingMcpUpserts.Values.ToList();
                var removals = _pendingMcpRemovals.Values.ToList();

                foreach (var cfg in upserts)
                {
                    _statusBanner.ShowMessage($"Installing/verifying prerequisites for {cfg.DisplayName}…", AppleBadgeTone.Blue);
                    var prereq = await _mcpService.EnsureMcpPrerequisitesAsync(cfg, AppendLog);
                    AppendLog($"[MCP] {prereq.Message}");
                    if (!prereq.Success) errors.Add(prereq.Message);

                    var wr = _mcpService.UpsertMcpServer(_mcpSnap.Profile, cfg, _prefs, AppendLog);
                    if (wr.Success) results.Add($"MCP {cfg.DisplayName} ON");
                    else errors.Add(wr.Message);
                }

                foreach (var (cfg, keepSaved) in removals)
                {
                    var rm = _mcpService.RemoveMcpServer(_mcpSnap.Profile, cfg, keepSaved, _prefs, AppendLog);
                    if (rm.Success) results.Add($"MCP {cfg.DisplayName} OFF");
                    else errors.Add(rm.Message);
                }

                _pendingMcpUpserts.Clear();
                _pendingMcpRemovals.Clear();
            }

            // 2. Apply staged DSH Plugin toggles (enabling an uninstalled plugin auto-installs it!)
            if (pluginsChanged)
            {
                foreach (var kv in _pendingPluginToggles.ToList())
                {
                    var pl = _dshSnap.Plugins.FirstOrDefault(x => x.PackageName.Equals(kv.Key, StringComparison.OrdinalIgnoreCase));
                    if (pl is null) continue;

                    OperationResult res;
                    if (kv.Value && !pl.IsInstalled)
                    {
                        _statusBanner.ShowMessage($"Installing & enabling {pl.DisplayName}…", AppleBadgeTone.Blue);
                        res = await _dshService.InstallStarterPluginAsync(pl, _dshSnap, _prefs.PluginInstallSource, AppendLog);
                    }
                    else
                    {
                        res = _dshService.SetPluginEnabled(pl, _dshSnap, kv.Value);
                    }

                    AppendLog($"[DSH Plugin] {res.Message}");
                    if (res.Success) results.Add($"{pl.DisplayName} {(kv.Value ? "ON" : "OFF")}");
                    else errors.Add(res.Message);
                }
                _pendingPluginToggles.Clear();
                DshPluginService.RepairLimeStyleComposerGlitch(_dshSnap.ProfileDir, AppendLog);
                DshPluginService.EnforceEnglishAndCleanNonEnglishFiles(_dshSnap.ProfileDir, AppendLog);
            }

            // 3. Apply staged Strata Tweaks (and hardware args if preset was staged!)
            if (strataChanged && _activeModel is not null)
            {
                var model = _activeModel;
                if (model.IsVirtualCatalogProfile)
                {
                    _prefs.SavedCatalogPresets[model.CatalogKey] = _workingState.Clone();
                    model.CurrentState = _workingState.Clone();
                    UserPrefsService.Save(_prefs);
                    results.Add($"Saved preset for {model.DisplayName}");
                }
                else
                {
                    var twRes = _strataService.ApplyTweakState(model, _workingState, _strataSnap, resetOverrides: _pendingStrataPresetName == "Stock",
                        directAnswers: _pendingStrataPresetName == "Direct answers", hardware: _pendingStrataHwProfile);
                    AppendLog($"[Strata Tweaks] {twRes.Message}");
                    if (twRes.Success)
                    {
                        _prefs.AppliedProfiles[model.FilePath] = _pendingStrataPresetName ?? "Custom";
                        UserPrefsService.Save(_prefs);
                        CloseEngineEditor();
                        results.Add($"Saved {model.FileName}");
                    }
                    else errors.Add(twRes.Message);
                }

                _pendingStrataHwProfile = null;
                _pendingStrataPresetName = null;
            }

            // 4. Cleanly restart affected apps if currently running
            if (realStrataDiskChange && _strataHost.IsOwnedByLimeHub)
            {
                _statusBanner.ShowMessage("Refreshing the local Strata engine to apply changes…", AppleBadgeTone.Blue);
                var sr = await RestartOwnedStrataAsync();
                AppendLog($"[Strata] {sr.Message}");
                _strataNeedsRestart = !sr.Success;
                if (sr.Success) results.Add("Strata restarted");
            }
            else if (realStrataDiskChange)
            {
                _strataNeedsRestart = false;
            }

            if (dshDiskChange && (_dshHost.IsRunning || _chatStarting))
            {
                _statusBanner.ShowMessage("Reloading DeepSeek Harness to load changes…", AppleBadgeTone.Blue);
                var dr = await RefreshEmbeddedChatAfterApplyAsync();
                AppendLog($"[DSH] {dr.Message}");
                _dshNeedsRestart = !dr.Success;
                if (dr.Success) results.Add(dr.Message); else errors.Add(dr.Message);
            }
            else if (dshDiskChange)
            {
                _dshNeedsRestart = false;
            }

            RefreshAllState(showToast: false, allowAutoSelect: false);

            if (errors.Count > 0)
                _statusBanner.ShowMessage($"Applied with {errors.Count} note(s): {errors[0]}", AppleBadgeTone.Orange);
            else
                _statusBanner.ShowMessage($"✓ Applied & Saved: {string.Join(" • ", results.Take(4))}", AppleBadgeTone.Green);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void RefreshAllState(bool showToast, bool allowAutoSelect)
    {
        var prevStrataLatest = _appsSnap.StrataLatest;
        var prevDshLatest = _appsSnap.DshLatest;

        _strataSnap = _strataService.ScanEnvironment();
        InitializeCurrentAppProfileSettings();
        _dshSnap = _dshService.ScanEnvironment(_prefs.PreferredDshProfile);
        _mcpSnap = _mcpService.ScanProfile(_prefs.PreferredDshProfile, _prefs);
        _installedSkills = _skillsService.ScanInstalledSkills();
        _appsSnap = _appInstaller.ScanInstalledApps(_prefs.PreferredDshProfile);
        _appsSnap.StrataLatest = prevStrataLatest;
        _appsSnap.DshLatest = prevDshLatest;
        _appsSnap.StrataRunning = _strataHost.IsOwnedByLimeHub || _liveTelemetry.StrataApiOnline || _strataSnap.IsDesktopRunning || _appsSnap.StrataRunning;
        _appsSnap.DshRunning = _dshHost.IsRunning || _appsSnap.DshRunning;
        _dshSnap.IsDshRunning = _appsSnap.DshRunning;
        _appsSnap.ComfyUiInstalled = _appsSnap.ComfyUiInstalled || ComfyUiHostService.ResolveRuntime().IsAvailable;
        _appsSnap.ComfyUiRunning = _comfyHost.IsRunning || _liveTelemetry.ComfyUiOnline || _appsSnap.ComfyUiRunning;

        _hardware = HardwareAdvisorService.Detect(_strataSnap.DataDir);
        SyncActiveStrataModel(allowAutoSelect);
        SyncSidebarState();
        UpdateChatComfyStatusPill();

        RebuildActiveMainTab();
        UpdateBottomBar();

        if (showToast)
        {
            _statusBanner.ShowMessage(
                $"Refreshed • {_dshSnap.InstalledStarterCount}/{_dshSnap.TotalStarterCount} plugins • {_installedSkills.Count} skills • {_mcpSnap.ActiveCount} MCPs • {_strataSnap.Models.Count} models",
                AppleBadgeTone.Green);
        }
        else if (string.IsNullOrEmpty(_statusBanner.Text))
        {
            ShowDefaultBannerForActiveTab();
        }
    }

    private static (string Value, string Label)[] BuildAppProfileOptions(IEnumerable<string> profiles) =>
        profiles.Select(profile => (
            Value: profile,
            Label: profile.Equals("desktop", StringComparison.OrdinalIgnoreCase) ? "Default" : profile))
        .ToArray();

    private AppProfileSettings GetOrCreateAppProfileSettings(string profile)
    {
        if (!_prefs.AppProfiles.TryGetValue(profile, out var settings))
        {
            settings = new AppProfileSettings();
            _prefs.AppProfiles[profile] = settings;
        }
        return settings;
    }

    private void CaptureCurrentAppProfileSettings(string profile)
    {
        var settings = GetOrCreateAppProfileSettings(profile);
        foreach (var model in _strataSnap.Models)
            settings.StrataModelConfigs[Path.GetFullPath(model.FilePath)] = File.ReadAllText(model.FilePath);

        settings.SavedCatalogPresets.Clear();
        foreach (var preset in _prefs.SavedCatalogPresets)
            settings.SavedCatalogPresets[preset.Key] = preset.Value.Clone();
    }

    private void InitializeCurrentAppProfileSettings()
    {
        bool changed = false;
        if (!_prefs.AppProfiles.ContainsKey(_prefs.PreferredDshProfile))
        {
            CaptureCurrentAppProfileSettings(_prefs.PreferredDshProfile);
            changed = true;
        }

        foreach (var model in _strataSnap.Models)
        {
            string path = Path.GetFullPath(model.FilePath);
            if (_prefs.AppProfiles.Values.All(settings => settings.StrataModelConfigs.ContainsKey(path)))
                continue;

            string config = File.ReadAllText(model.FilePath);
            foreach (var settings in _prefs.AppProfiles.Values)
            {
                if (settings.StrataModelConfigs.TryAdd(path, config))
                    changed = true;
            }
        }

        if (changed)
            UserPrefsService.Save(_prefs);
    }

    private async Task SelectAppProfileAsync(string profile)
    {
        if (_isBusy || profile.Equals(_prefs.PreferredDshProfile, StringComparison.OrdinalIgnoreCase))
            return;

        if (CountTotalPendingChanges() > 0)
        {
            var discard = MessageBox.Show(
                this,
                "Switching profiles will discard your staged, unapplied changes. Continue?",
                "Discard staged changes?",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (discard != DialogResult.Yes)
                return;
            DiscardAllPendingChanges();
        }

        string currentProfile = _prefs.PreferredDshProfile;
        CaptureCurrentAppProfileSettings(currentProfile);
        UserPrefsService.Save(_prefs);

        var currentSettings = GetOrCreateAppProfileSettings(currentProfile);
        if (!_prefs.AppProfiles.TryGetValue(profile, out var targetSettings))
        {
            targetSettings = currentSettings.Clone();
            _prefs.AppProfiles[profile] = targetSettings;
        }

        var changes = _strataSnap.Models
            .Where(model => targetSettings.StrataModelConfigs.TryGetValue(Path.GetFullPath(model.FilePath), out var target) &&
                            !string.Equals(File.ReadAllText(model.FilePath), target, StringComparison.Ordinal))
            .Select(model => (
                Model: model,
                Before: File.ReadAllText(model.FilePath),
                Target: targetSettings.StrataModelConfigs[Path.GetFullPath(model.FilePath)]))
            .ToList();

        if (changes.Count > 0 &&
            !ConfirmApplyAndRestart(
                "Switch App Profile",
                changes.Select(change => $"Strata Tweaks → {change.Model.DisplayName}").ToList(),
                affectsStrata: true,
                affectsDsh: false,
                confirmButtonText: "Switch Profile"))
        {
            return;
        }

        SetBusy(true, $"Switching to app profile '{profile}'…", indeterminate: true);
        var applied = new List<(StrataModelConfig Model, string Before)>();
        try
        {
            foreach (var change in changes)
            {
                var result = _strataService.ApplyProfileConfigSnapshot(change.Model, change.Target);
                AppendLog($"[App Profile] {result.Message}");
                if (!result.Success)
                {
                    foreach (var previous in applied.AsEnumerable().Reverse())
                    {
                        var rollback = _strataService.ApplyProfileConfigSnapshot(previous.Model, previous.Before);
                        AppendLog($"[App Profile] Rollback: {rollback.Message}");
                    }
                    _statusBanner.ShowMessage($"Profile switch stopped: {result.Message}", AppleBadgeTone.Red);
                    return;
                }
                applied.Add((change.Model, change.Before));
            }

            _prefs.SavedCatalogPresets = targetSettings.SavedCatalogPresets
                .ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.OrdinalIgnoreCase);
            _prefs.PreferredDshProfile = profile;
            UserPrefsService.Save(_prefs);

            if (changes.Count > 0 && _strataHost.IsOwnedByLimeHub)
            {
                var restart = await RestartOwnedStrataAsync();
                AppendLog($"[Strata] {restart.Message}");
                _strataNeedsRestart = !restart.Success;
            }

            RefreshAllState(showToast: false, allowAutoSelect: false);
            await RefreshEmbeddedChatAfterApplyAsync();
            _statusBanner.ShowMessage($"Switched to app profile '{profile}'.", AppleBadgeTone.Green);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task RefreshOnlineReleasesAsync(bool silent)
    {
        if (!NetworkGuard.AllowNetwork("Release check", out string offlineReason))
        {
            if (!silent) _statusBanner.ShowMessage(offlineReason, AppleBadgeTone.Orange);
            return;
        }

        if (!silent)
            _statusBanner.ShowMessage("Checking latest official Strata & DeepSeek Harness releases…", AppleBadgeTone.Blue);

        var tStrata = _appInstaller.FetchLatestStrataReleaseAsync();
        var tDsh = _appInstaller.FetchLatestDshReleaseAsync();
        var tComfy = _appInstaller.FetchLatestComfyUiReleaseAsync();
        await Task.WhenAll(tStrata, tDsh, tComfy);

        _appsSnap.StrataLatest = tStrata.Result;
        _appsSnap.DshLatest = tDsh.Result;
        _appsSnap.ComfyUiLatest = tComfy.Result;

        if (_appsSnap.StrataLatest is not null)
            AppendLog($"[Feed] Latest Strata Desktop release: v{_appsSnap.StrataLatest.Version}");
        if (_appsSnap.DshLatest is not null)
            AppendLog($"[Feed] Latest DeepSeek Harness release: v{_appsSnap.DshLatest.Version}");

        if (_mainTabs.SelectedIndex == 0 && !_isBusy)
            RebuildActiveMainTab();
        else if (_mainTabs.SelectedIndex == 8 && !_isBusy && CountTotalPendingChanges() == 0)
            ShowChatDefaultBanner();

        if (!silent)
        {
            string msg = $"Latest releases — Strata: v{_appsSnap.StrataLatest?.Version ?? "?"}  •  DeepSeek Harness: v{_appsSnap.DshLatest?.Version ?? "?"}";
            _statusBanner.ShowMessage(msg, AppleBadgeTone.Green);
        }
    }

    // ==================== LIME HARNESS SELF-UPDATE ====================
    /// <summary>
    /// Asks the GitHub releases API for the newest LIME Harness build and refreshes the
    /// title-bar update button. Returns the release plus the check error, if any.
    /// </summary>
    private async Task<(LimeUpdateInfo? Info, string? Error)> FetchLimeReleaseAsync()
    {
        var result = await _updateService.CheckForUpdateResultAsync(AppendLog);
        var info = result.Info;
        string? error = result.Error;
        _limeUpdateCheckedAt = DateTime.Now;
        _limeUpdateError = error;

        // Keep a known update on screen when GitHub is temporarily unreachable.
        if (error is null) _limeUpdate = info;
        bool show = _limeUpdate is not null;
        string text = show ? $"⬆ v{_limeUpdate!.Version}" : "⬆ Update";
        if (_btnUpdate.Visible != show || _btnUpdate.Text != text)
        {
            _btnUpdate.Text = text;
            _btnUpdate.Visible = show;
            LayoutChrome();
        }
        SyncSidebarState();

        return (info, error);
    }

    private static string LimeUpdateErrorText(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return "GitHub update check failed.";
        return message.Replace("[Update] ", "", StringComparison.Ordinal).Trim();
    }

    private string BuildLimeUpdateStatusLine()
    {
        if (_limeUpdate is { } ready)
        {
            string when = _limeUpdateCheckedAt is { } t0 ? $" • checked {t0:HH:mm}" : "";
            return $"GitHub: LIME Harness v{ready.Version} is ready to download{when}.";
        }
        if (_limeUpdateError is not null)
            return $"GitHub check issue: {LimeUpdateErrorText(_limeUpdateError)}";
        if (_limeUpdateCheckedAt is { } t)
            return $"GitHub: v{AppUpdateService.CurrentVersion} is the newest release • checked {t:HH:mm}.";
        return "GitHub release check runs at startup and when you press Check & Update.";
    }

    /// <summary>
    /// Checks GitHub now. With autoApplyIfFound, a newer release is downloaded and
    /// applied right away (used by the 'Check & Update' button). No popup window.
    /// </summary>
    private async Task CheckForLimeUpdateAsync(bool silent, bool autoApplyIfFound = false)
    {
        if (!NetworkGuard.AllowNetwork("LIME Harness update check", out string offlineReason))
        {
            _limeUpdateCheckedAt = DateTime.Now;
            _limeUpdateError = offlineReason;
            if (!silent) _statusBanner.ShowMessage(offlineReason, AppleBadgeTone.Orange);
            return;
        }

        bool showBusy = !silent && !_isBusy;
        if (showBusy)
            SetBusy(true, "Checking GitHub for LIME Harness releases…", indeterminate: true);

        var (info, error) = await FetchLimeReleaseAsync();

        if (info is not null && autoApplyIfFound)
        {
            await DownloadAndApplyLimeUpdateAsync(info);
            return;
        }

        if (showBusy) SetBusy(false);
        if (_mainTabs.SelectedIndex == 0) RebuildActiveMainTab();

        if (info is null)
        {
            if (!silent)
                _statusBanner.ShowMessage(
                    error is not null ? LimeUpdateErrorText(error) : $"LIME Harness v{AppUpdateService.CurrentVersion} is up to date.",
                    error is not null ? AppleBadgeTone.Red : AppleBadgeTone.Blue);
            return;
        }

        if (!silent)
            _statusBanner.ShowMessage(
                $"New LIME Harness release v{info.Version} found — click '⬆ v{info.Version}' in the title bar to download and auto-update.",
                AppleBadgeTone.Green);
    }

    /// <summary>
    /// The update button always asks GitHub first, so it never installs a stale cached release.
    /// When a newer release exists it downloads it and restarts into the new build.
    /// </summary>
    private async Task RunLimeUpdateAsync()
    {
        if (_isBusy || _updatingSelf) return;
        if (!NetworkGuard.AllowNetwork("LIME Harness auto-update", out string offlineReason))
        {
            _statusBanner.ShowMessage(offlineReason, AppleBadgeTone.Orange);
            return;
        }

        SetBusy(true, "Checking GitHub for LIME Harness releases…", indeterminate: true);
        var (info, error) = await FetchLimeReleaseAsync();

        if (info is null)
        {
            SetBusy(false);
            if (_mainTabs.SelectedIndex == 0) RebuildActiveMainTab();
            _statusBanner.ShowMessage(
                error is not null ? LimeUpdateErrorText(error) : $"LIME Harness v{AppUpdateService.CurrentVersion} is up to date.",
                error is not null ? AppleBadgeTone.Red : AppleBadgeTone.Blue);
            return;
        }

        await DownloadAndApplyLimeUpdateAsync(info);
    }

    private async Task DownloadAndApplyLimeUpdateAsync(LimeUpdateInfo info)
    {
        if (_updatingSelf) return;
        if (!NetworkGuard.AllowNetwork("LIME Harness auto-update", out string offlineReason))
        {
            SetBusy(false);
            _statusBanner.ShowMessage(offlineReason, AppleBadgeTone.Orange);
            return;
        }

        // The update button is the confirmation — no extra popup window.
        SetBusy(true, $"Downloading LIME Harness v{info.Version} ({info.AssetName})…", progressPct: 1f);
        _updatingSelf = true;
        try
        {
            var res = await _updateService.DownloadAndApplyAsync(
                info,
                (pct, msg) => UpdateProgressSafe(pct, msg),
                AppendLog);

            if (!res.Success)
            {
                _updatingSelf = false;
                _statusBanner.ShowMessage(res.Message, AppleBadgeTone.Red);
                return;
            }

            _statusBanner.ShowMessage(res.Message, AppleBadgeTone.Green);
            Close();
        }
        finally
        {
            if (!_updatingSelf) SetBusy(false);
        }
    }

    // ==================== OFFLINE MODE ====================
    private static readonly string[] NetworkPluginPackages = ["dsh-plugin", "dsh-pocket", "dsh-free-search"];

    private bool RequireOnline(string feature)
    {
        if (NetworkGuard.AllowNetwork(feature, out string reason)) return true;
        _statusBanner.ShowMessage(reason, AppleBadgeTone.Orange);
        return false;
    }

    private async Task SetOfflineModeAsync(bool offline)
    {
        if (_isBusy || offline == NetworkGuard.OfflineMode) return;

        if (offline)
        {
            var bullets = new List<string>
            {
                "Pauses all outbound internet requests from LIME Harness (no online Plugin/Skills/MCP Hub browsing or GitHub update checks).",
                "Disables internet/Wi-Fi plugins in DeepSeek Harness (Plugin Hub, Phone Access / Pocket, Free Web Search).",
                "Does not modify DeepSeek account login or authentication — only disables LIME Harness online features and network plugins.",
                "If DeepSeek Harness is currently running, it will be restarted so disabled network plugins take effect.",
            };
            bool confirmed = ConfirmApplyAndRestart(
                "Enable Offline Mode?",
                bullets,
                affectsStrata: false,
                affectsDsh: _dshHost.IsRunning,
                confirmButtonText: "Enable Offline Mode");
            if (!confirmed)
            {
                RebuildActiveMainTab();
                return;
            }
        }

        SetBusy(true, offline ? "Enabling Offline Mode…" : "Leaving Offline Mode…", indeterminate: true);
        try
        {
            NetworkGuard.SetOfflineMode(offline);
            _prefs.OfflineMode = offline;
            UserPrefsService.Save(_prefs);

            if (offline)
            {
                _limeUpdate = null;
                _btnUpdate.Visible = false;
                _pluginHubEntries = [];
                _pluginHubLoaded = false;
                LayoutChrome();
                string pluginNote = await ApplyOfflinePluginPolicyAsync();
                _statusBanner.ShowMessage($"Offline Mode ON — no internet access. {pluginNote}", AppleBadgeTone.Orange);
            }
            else
            {
                _statusBanner.ShowMessage("Offline Mode OFF — internet features are enabled again. Network plugins stay off until you turn them on.", AppleBadgeTone.Green);
                await CheckForLimeUpdateAsync(silent: true);
            }
        }
        finally
        {
            SetBusy(false);
            RefreshAllState(showToast: false, allowAutoSelect: false);
        }
    }

    private async Task<string> ApplyOfflinePluginPolicyAsync()
    {
        var targets = _dshSnap.Plugins
            .Where(p => p.IsInstalled && p.IsEnabled && NetworkPluginPackages.Contains(p.PackageName, StringComparer.OrdinalIgnoreCase))
            .ToList();

        if (targets.Count == 0)
            return "Network plugins were already disabled.";

        var disabled = new List<string>();
        foreach (var pl in targets)
        {
            var res = _dshService.SetPluginEnabled(pl, _dshSnap, false);
            AppendLog($"[Offline] {res.Message}");
            if (res.Success) disabled.Add(pl.DisplayName);
        }

        RefreshAllState(showToast: false, allowAutoSelect: false);

        if (disabled.Count > 0 && _dshHost.IsRunning)
        {
            var restart = await RefreshEmbeddedChatAfterApplyAsync();
            AppendLog($"[Offline] {restart.Message}");
        }

        return disabled.Count > 0
            ? $"Disabled network plugin{(disabled.Count == 1 ? "" : "s")}: {string.Join(", ", disabled)}."
            : "Network plugins were already disabled.";
    }

    private static Control CreateSafetyLabel() => new SafetyDisclaimerStrip();

    private sealed class SafetyDisclaimerStrip : Control
    {
        public SafetyDisclaimerStrip()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;
            Height = 18;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;
            VectorIcons.Draw(g, VectorIconKind.AlertTriangle, new RectangleF(2, 2, 13, 13), p.Orange, 1.55f);
            using var f = AppleTheme.MakeFont(7.4f);
            TextRenderer.DrawText(g, InstallSafety.ShortWarning, f, new Rectangle(20, 0, Math.Max(40, Width - 22), Height), p.Orange,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // ==================== INLINE EXPANSION (NO NEW WINDOWS) ====================
    /// <summary>
    /// Opens a detail card directly under a row inside the current tab. Clicking the same
    /// row again, or the card's Collapse button, removes it again. No Form is ever created.
    /// </summary>
    private void ToggleInlineDetail(string key, Control anchor, Func<int, Panel?> buildDetail)
    {
        bool sameCard = _inlineExpansion?.Key == key;
        CollapseInlineDetail();
        if (sameCard || anchor.IsDisposed || anchor.Parent is not AppleCardPanel card) return;

        var detail = buildDetail(card.Width);
        if (detail is null) return;

        int insertY = anchor.Bottom;
        int grow = Math.Max(0, detail.Height);

        card.SuspendLayout();
        foreach (Control sibling in card.Controls.Cast<Control>().ToList())
        {
            if (sibling.Top >= insertY) sibling.Top += grow;
        }
        detail.Location = new Point(0, insertY);
        detail.Width = card.Width;
        card.Controls.Add(detail);
        card.Height += grow;
        card.ResumeLayout(true);
        card.Invalidate();

        // Strata stacks several cards in one scroll host: push the cards below down too,
        // otherwise the expanded card would cover them.
        var pushed = new List<Control>();
        int cardBottomBefore = card.Bottom - grow;
        if (card.Parent is { } cardParent)
        {
            foreach (Control sibling in cardParent.Controls.Cast<Control>().ToList())
            {
                if (sibling != card && sibling.Top >= cardBottomBefore)
                {
                    sibling.Top += grow;
                    pushed.Add(sibling);
                }
            }
        }

        _inlineExpansion = new InlineExpansionState
        {
            Anchor = anchor,
            Card = card,
            Detail = detail,
            Key = key,
            PushedSiblings = pushed,
        };

        var scroll = FindScrollableAncestor(card);
        scroll?.PerformLayout();
        // Keep the clicked row on screen; the detail grows underneath it.
        scroll?.ScrollControlIntoView(anchor);
    }

    private void CollapseInlineDetail()
    {
        var state = _inlineExpansion;
        _inlineExpansion = null;
        if (state is null || state.Card.IsDisposed || state.Detail.IsDisposed) return;

        int detailBottom = state.Detail.Bottom;
        int shrink = state.Detail.Height;

        state.Card.SuspendLayout();
        state.Card.Controls.Remove(state.Detail);
        foreach (Control sibling in state.Card.Controls.Cast<Control>().ToList())
        {
            if (sibling.Top >= detailBottom) sibling.Top -= shrink;
        }
        state.Card.Height -= shrink;
        state.Detail.Dispose();
        state.Card.ResumeLayout(true);
        state.Card.Invalidate();

        foreach (Control sibling in state.PushedSiblings)
        {
            if (!sibling.IsDisposed) sibling.Top -= shrink;
        }

        var scroll = FindScrollableAncestor(state.Card);
        if (scroll is not null)
        {
            scroll.PerformLayout();
            scroll.ScrollControlIntoView(state.Anchor);
        }
    }

    private static ScrollableContentPanel? FindScrollableAncestor(Control control)
    {
        for (var parent = control.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is ScrollableContentPanel scroll) return scroll;
        }
        return null;
    }

    private void RebuildActiveMainTab()
    {
        if (_contentHost is null || _contentHost.IsDisposed) return;
        _suppressEvents = true;
        _contentHost.SuspendLayout();

        int previousTab = _lastBuiltTabIndex;
        string previousSubKey = _lastBuiltSubKey;
        int scrollY = 0;
        var oldScroll = _contentHost.Controls.OfType<ScrollableContentPanel>().FirstOrDefault();
        if (oldScroll is { IsHandleCreated: true })
            scrollY = Math.Max(0, -oldScroll.AutoScrollPosition.Y);

        // The builder recreates every row, so any open inline card is disposed here too.
        _inlineExpansion = null;

        if (_mainTabs.SelectedIndex == 8)
        {
            ShowChatTab();
            _lastBuiltTabIndex = 8;
            _lastBuiltSubKey = "";
            _lastLaidOutClientSize = ClientSize;
            _contentHost.ResumeLayout(true);
            _suppressEvents = false;
            return;
        }

        HideChatTab();

        try
        {
            _activeLogTextBox = null;
            _customPluginInput = null;
            _setupHeroMetrics = null;
            _hwHeroMetrics = null;
            _visibleStrataCheckBoxes.Clear();
            // Drop tooltip links to controls that are about to be disposed, otherwise a ghost
            // tooltip box can stay on screen over the Strata tab (the overlay reported by users).
            _toolTip.RemoveAll();
            ReapplyChromeToolTips();

            while (_contentHost.Controls.Count > 0) _contentHost.Controls[0].Dispose();

            switch (_mainTabs.SelectedIndex)
            {
                case 0: BuildSetupTab(); break;
                case 1: BuildPluginsTab(); break;
                case 2: BuildSkillsTab(); break;
                case 3: BuildMcpTab(); break;
                case 4: BuildStrataTweakerTab(); break;
                case 5: BuildHardwareAndLogsTab(); break;
                case 6: BuildCreateTab(); break;
                default: BuildSettingsTab(); break;
            }
        }
        finally
        {
            _contentHost.ResumeLayout(true);
            _suppressEvents = false;
        }

        int tab = _mainTabs.SelectedIndex;
        string subKey = tab switch
        {
            1 => $"p{_pluginsSubTabIndex}",
            2 => $"s{_skillsSubTabIndex}",
            3 => $"m{_mcpSubTabIndex}",
            4 => $"t{_strataSubTabIndex}",
            _ => "",
        };

        if (scrollY > 0 && previousTab == tab && previousSubKey == subKey)
        {
            var newScroll = _contentHost.Controls.OfType<ScrollableContentPanel>().FirstOrDefault();
            if (newScroll is not null)
                newScroll.AutoScrollPosition = new Point(0, scrollY);
        }

        _lastBuiltTabIndex = tab;
        _lastBuiltSubKey = subKey;
        _lastLaidOutClientSize = ClientSize;
    }

    private void ReapplyChromeToolTips()
    {
        _toolTip.SetToolTip(_btnRefresh, "Rescan Strata, DeepSeek Harness, Plugins, Skills, MCP Servers & Hardware");
        if (_btnUpdate.Visible)
            _toolTip.SetToolTip(_btnUpdate, "Download and auto-update to the latest LIME Harness GitHub release");
    }

    private void OpenAdvancedSettings()
    {
        _settingsShowAdvanced = true;
        if (_mainTabs.SelectedIndex == 7) RebuildActiveMainTab();
        else _mainTabs.SelectedIndex = 7;
    }

    private bool IsEverythingGreen()
    {
        var requiredStarter = _dshSnap.Plugins.Where(p => !p.IsCustomThirdParty && !(p.StarterDef?.IsOptional ?? false)).ToList();
        bool allPluginsInstalled = requiredStarter.Count > 0 && requiredStarter.All(p => p.IsInstalled);
        return _appsSnap.StrataInstalled
            && _appsSnap.DshInstalled
            && _appsSnap.StrataBridgeConfigured
            && allPluginsInstalled;
    }

    private void UpdateBottomBar()
    {
        int tab = _mainTabs.SelectedIndex;
        int pendingCount = CountTotalPendingChanges();
        _btnRefresh.Enabled = !_isBusy;

        // If user has staged pending changes on Plugins, MCP, or Strata, make Apply & Save + Discard immediately obvious!
        if (pendingCount > 0 && tab is 1 or 3 or 4)
        {
            _btnBottomLeft1.Visible = true;
            _btnBottomLeft1.Text = tab == 4 ? "Open Configs" : (tab == 3 ? "Open cordis.patch.yml" : "Open DSH Folder");
            _btnBottomLeft1.Variant = AppleButtonVariant.Secondary;
            _btnBottomLeft1.Enabled = !_isBusy;

            _btnBottomLeft2.Visible = true;
            _btnBottomLeft2.Text = "Discard Changes";
            _btnBottomLeft2.Variant = AppleButtonVariant.Danger;
            _btnBottomLeft2.Enabled = !_isBusy;

            _btnBottomPrimary.Text = $"✓ Apply & Save ({pendingCount})";
            _btnBottomPrimary.Variant = AppleButtonVariant.Primary;
            _btnBottomPrimary.Enabled = !_isBusy;
            LayoutChrome();
            return;
        }

        if (tab == 0) // Setup
        {
            _btnBottomLeft1.Visible = true;
            _btnBottomLeft1.Text = "Run Doctor";
            _btnBottomLeft1.Variant = AppleButtonVariant.Subtle;
            _btnBottomLeft1.Enabled = !_isBusy;

            _btnBottomLeft2.Visible = true;
            _btnBottomLeft2.Text = "⚡ Auto-Optimize";
            _btnBottomLeft2.Variant = AppleButtonVariant.Secondary;
            _btnBottomLeft2.Enabled = !_isBusy;

            if (pendingCount > 0)
            {
                _btnBottomPrimary.Text = $"✓ Apply & Save ({pendingCount})";
                _btnBottomPrimary.Variant = AppleButtonVariant.Primary;
                _btnBottomPrimary.Enabled = !_isBusy;
            }
            else if (_appsSnap.StrataInstalled && _appsSnap.DshInstalled && IsEverythingGreen())
            {
                _btnBottomPrimary.Text = _strataSnap.Models.Count == 0 ? "Browse models" : "Open DSH";
                _btnBottomPrimary.Variant = AppleButtonVariant.Primary;
                _btnBottomPrimary.Enabled = !_isBusy;
            }
            else
            {
                _btnBottomPrimary.Text = NetworkGuard.OfflineMode ? "Offline settings" : "Set up local AI";
                _btnBottomPrimary.Variant = AppleButtonVariant.Primary;
                _btnBottomPrimary.Enabled = !_isBusy;
            }
            LayoutChrome();
            return;
        }
        else if (tab == 1) // Plugins & Hub
        {
            _btnBottomLeft1.Visible = true;
            _btnBottomLeft1.Text = "Open DSH Folder";
            _btnBottomLeft1.Variant = AppleButtonVariant.Secondary;
            _btnBottomLeft1.Enabled = !_isBusy;

            _btnBottomLeft2.Visible = true;
            _btnBottomLeft2.Text = _pluginsSubTabIndex == 1 ? "↻ Refresh Hub" : "✦ Enable All";
            _btnBottomLeft2.Variant = _pluginsSubTabIndex == 1 ? AppleButtonVariant.Secondary : AppleButtonVariant.Success;
            _btnBottomLeft2.Enabled = !_isBusy && (_pluginsSubTabIndex == 1 || _dshSnap.IsDshInstalled);

            _btnBottomPrimary.Text = _dshNeedsRestart
                ? "Restart DeepSeek Harness"
                : (_dshSnap.IsDshRunning ? "Restart DeepSeek Harness" : "Launch DeepSeek Harness");
            _btnBottomPrimary.Variant = AppleButtonVariant.Primary;
            _btnBottomPrimary.Enabled = !_isBusy && _dshSnap.IsDshInstalled;
        }
        else if (tab == 2) // Skills Hub
        {
            _btnBottomLeft1.Visible = true;
            _btnBottomLeft1.Text = "Open Skills Folder";
            _btnBottomLeft1.Variant = AppleButtonVariant.Secondary;
            _btnBottomLeft1.Enabled = !_isBusy;

            _btnBottomLeft2.Visible = true;
            _btnBottomLeft2.Text = "🌐 Browse skills.sh";
            _btnBottomLeft2.Variant = AppleButtonVariant.Secondary;
            _btnBottomLeft2.Enabled = !_isBusy;

            _btnBottomPrimary.Text = "+ Create New Skill";
            _btnBottomPrimary.Variant = AppleButtonVariant.Primary;
            _btnBottomPrimary.Enabled = !_isBusy;
        }
        else if (tab == 3) // MCP Servers
        {
            _btnBottomLeft1.Visible = true;
            _btnBottomLeft1.Text = "Open cordis.patch.yml";
            _btnBottomLeft1.Variant = AppleButtonVariant.Secondary;
            _btnBottomLeft1.Enabled = !_isBusy;

            _btnBottomLeft2.Visible = true;
            _btnBottomLeft2.Text = "↓ Import from PC";
            _btnBottomLeft2.Variant = AppleButtonVariant.Success;
            _btnBottomLeft2.Enabled = !_isBusy;

            _btnBottomPrimary.Text = _dshNeedsRestart
                ? "Restart DeepSeek Harness"
                : "+ Add Custom MCP";
            _btnBottomPrimary.Variant = AppleButtonVariant.Primary;
            _btnBottomPrimary.Enabled = !_isBusy;
        }
        else if (tab == 4) // Strata Tweaks
        {
            UpdateStrataBottomBar();
        }
        else if (tab == 5) // Hardware & Logs
        {
            _btnBottomLeft1.Visible = true;
            _btnBottomLeft1.Text = "Rescan Hardware";
            _btnBottomLeft1.Variant = AppleButtonVariant.Secondary;
            _btnBottomLeft1.Enabled = !_isBusy;

            _btnBottomLeft2.Visible = true;
            _btnBottomLeft2.Text = "🚀 Small Cards";
            _btnBottomLeft2.Variant = AppleButtonVariant.Success;
            _btnBottomLeft2.Enabled = !_isBusy;

            _btnBottomPrimary.Text = "⚡ Auto-Optimize This PC";
            _btnBottomPrimary.Variant = AppleButtonVariant.Primary;
            _btnBottomPrimary.Enabled = !_isBusy;
        }
        else if (tab == 6)
        {
            _btnBottomLeft1.Visible = _btnBottomLeft2.Visible = true;
            _btnBottomLeft1.Text = "Output folder";
            _btnBottomLeft2.Text = "Refresh gallery";
            _btnBottomLeft1.Variant = AppleButtonVariant.Subtle;
            _btnBottomLeft2.Variant = AppleButtonVariant.Secondary;
            _btnBottomPrimary.Text = "Open ComfyUI";
            _btnBottomPrimary.Variant = AppleButtonVariant.Primary;
            _btnBottomLeft1.Enabled = _btnBottomLeft2.Enabled = _btnBottomPrimary.Enabled = !_isBusy;
        }
        else if (tab == 8) // Hub
        {
            _btnBottomLeft1.Visible = true;
            _btnBottomLeft1.Text = "Plugins & Hub";
            _btnBottomLeft1.Variant = AppleButtonVariant.Subtle;
            _btnBottomLeft1.Enabled = !_isBusy;

            _btnBottomLeft2.Visible = true;
            _btnBottomLeft2.Text = "Models & Downloads";
            _btnBottomLeft2.Variant = AppleButtonVariant.Secondary;
            _btnBottomLeft2.Enabled = !_isBusy;

            _btnBottomPrimary.Text = "Edit running model";
            _btnBottomPrimary.Variant = AppleButtonVariant.Primary;
            _btnBottomPrimary.Enabled = !_isBusy && !_chatStarting && !_hubModel.Loading && _hubModel.ModelId != null;
        }
        else // Settings (tab == 7)
        {
            _btnBottomLeft1.Visible = true;
            _btnBottomLeft1.Text = LocalizationService.T("bottom.open_settings_folder", "Open Config Folder");
            _btnBottomLeft1.Variant = AppleButtonVariant.Subtle;
            _btnBottomLeft1.Enabled = !_isBusy;

            _btnBottomLeft2.Visible = true;
            _btnBottomLeft2.Text = LocalizationService.T("bottom.check_updates", "Check Updates");
            _btnBottomLeft2.Variant = AppleButtonVariant.Secondary;
            _btnBottomLeft2.Enabled = !_isBusy && NetworkGuard.IsOnline;

            _btnBottomPrimary.Text = LocalizationService.T("bottom.launch_stack", "🚀 Launch Stack");
            _btnBottomPrimary.Variant = AppleButtonVariant.Primary;
            _btnBottomPrimary.Enabled = !_isBusy && _appsSnap.StrataInstalled && _appsSnap.DshInstalled;
        }

        if (_btnBottomLeft1.Variant == AppleButtonVariant.Secondary)
            _btnBottomLeft1.Variant = AppleButtonVariant.Subtle;

        LayoutChrome();
    }

    private async void BtnBottomLeft1_Click(object? sender, EventArgs e)
    {
        if (_isBusy) return;
        switch (_mainTabs.SelectedIndex)
        {
            case 0:
                await RunDoctorCheckAsync();
                break;
            case 1:
                OpenFolderSafe(_dshSnap.ProfileDir);
                break;
            case 2:
                OpenFolderSafe(SkillsHubService.GlobalAgentsSkillsDir);
                break;
            case 3:
                OpenFolderSafe(Path.GetDirectoryName(_mcpSnap.PatchFilePath));
                break;
            case 4:
                OpenActiveStrataConfigFolder();
                break;
            case 5:
                RefreshAllState(showToast: true, allowAutoSelect: false);
                break;
            case 6: OpenFolderSafe(OutputFolder); break;
            case 7:
                OpenFolderSafe(Path.GetDirectoryName(UserPrefsService.PrefsFilePath));
                break;
            case 8:
                _mainTabs.SelectedIndex = 1;
                break;
        }
    }

    private async void BtnBottomLeft2_Click(object? sender, EventArgs e)
    {
        if (_isBusy) return;
        int tab = _mainTabs.SelectedIndex;
        if (CountTotalPendingChanges() > 0 && tab is 1 or 3 or 4)
        {
            DiscardAllPendingChanges();
            return;
        }

        switch (tab)
        {
            case 0:
                await RunHardwareAutoOptimizeStrataAsync(use8GbTurbo: false);
                break;
            case 1:
                if (_pluginsSubTabIndex == 1) await EnsurePluginHubLoadedAsync(forceRefresh: true);
                else StageEnableAllStarterPlugins(enable: true);
                break;
            case 2:
                _skillsSubTabIndex = 1;
                RebuildActiveMainTab();
                break;
            case 3:
                ImportMcpsFromOtherClients();
                break;
            case 4:
                await RestoreStrataBackupAsync();
                break;
            case 5:
                await RunHardwareAutoOptimizeStrataAsync(use8GbTurbo: true);
                break;
            case 6: RebuildActiveMainTab(); break;
            case 7:
                await RefreshOnlineReleasesAsync(silent: true);
                await CheckForLimeUpdateAsync(silent: false, autoApplyIfFound: true);
                break;
            case 8:
                _strataSubTabIndex = 4;
                _mainTabs.SelectedIndex = 4;
                break;
        }
    }

    private async void BtnBottomPrimary_Click(object? sender, EventArgs e)
    {
        if (_isBusy) return;
        int tab = _mainTabs.SelectedIndex;
        if (CountTotalPendingChanges() > 0 && tab is 0 or 1 or 3 or 4)
        {
            await ApplyAllPendingChangesAsync();
            return;
        }

        switch (tab)
        {
            case 0:
                if (IsEverythingGreen() && _strataSnap.Models.Count == 0) OpenModelSection(4);
                else if (IsEverythingGreen()) await LaunchLocalAiStackAsync();
                else if (NetworkGuard.OfflineMode) OpenAdvancedSettings();
                else
                    await RunUltimateAutoSetupAsync();
                break;
            case 1:
                await ReloadLimeChatAsync();
                break;
            case 2:
                OpenSkillEditorDialog(existing: null);
                break;
            case 3:
                if (_dshNeedsRestart && _dshSnap.IsDshInstalled)
                    await ReloadLimeChatAsync();
                else
                    OpenMcpEditorDialog(existing: null);
                break;
            case 4:
                await HandleStrataPrimaryActionAsync();
                break;
            case 5:
                await RunHardwareAutoOptimizeStrataAsync(use8GbTurbo: false);
                break;
            case 6: OpenStudioChat("comfy"); break;
            case 7:
                await LaunchLocalAiStackAsync();
                break;
            case 8:
                EditRunningModel();
                break;
        }
    }

    private void ShowDefaultBannerForActiveTab()
    {
        int pending = CountTotalPendingChanges();
        if (pending > 0)
        {
            _statusBanner.ShowMessage(
                $"Pending {pending} unsaved change{(pending == 1 ? "" : "s")} — keep tweaking freely, nothing saves until you click '✓ Apply & Save'.",
                AppleBadgeTone.Orange);
            return;
        }

        switch (_mainTabs.SelectedIndex)
        {
            case 6: _statusBanner.ShowMessage("Local ComfyUI workflows and outputs", AppleBadgeTone.Neutral); break;
            case 8:
                ShowChatDefaultBanner();
                break;
            case 0:
                if (!_appsSnap.StrataInstalled || !_appsSnap.DshInstalled || _strataSnap.Models.Count == 0)
                {
                    _statusBanner.ShowMessage(!_appsSnap.StrataInstalled || !_appsSnap.DshInstalled
                        ? "Install Strata and DeepSeek Harness to start."
                        : "Open Models to install your first model.", AppleBadgeTone.Orange);
                    break;
                }
                _statusBanner.ShowMessage(
                    $"Ready • {(_prefs.ActiveSetupProfile == "max-speed" ? "Max Speed" : "Default")} • {_hardware.PrimaryGpu.Name} • {_dshSnap.InstalledStarterCount}/{_dshSnap.TotalStarterCount} plugins",
                    AppleBadgeTone.Green);
                break;
            case 1:
                _statusBanner.ShowMessage(
                    _pluginsSubTabIndex == 1
                        ? $"DSH Plugin Hub • {(_pluginHubLoaded ? $"{_pluginHubEntries.Count:N0} community plugins" : "Connecting…")}"
                        : $"DSH v{_dshSnap.DshHostVersion ?? "?"} • Toggle freely & press Apply & Save",
                    AppleBadgeTone.Blue);
                break;
            case 2:
                _statusBanner.ShowMessage(
                    $"Skills Hub • {_installedSkills.Count} installed skill{(_installedSkills.Count == 1 ? "" : "s")}",
                    AppleBadgeTone.Green);
                break;
            case 3:
                _statusBanner.ShowMessage(
                    $"MCP Servers • {_mcpSnap.ActiveCount} active • Press Apply & Save to apply changes",
                    AppleBadgeTone.Blue);
                break;
            case 4:
                ShowStrataDefaultBanner();
                break;
            case 5:
                _statusBanner.ShowMessage($"{_hardware.TierLabel} • {_hardware.RecommendedPoolWorkers} workers • {_hardware.RecommendedVramReserveMib} MiB reserve", AppleBadgeTone.Blue);
                break;
            default:
                _statusBanner.ShowMessage($"LIME Harness v{AppUpdateService.CurrentVersion} • synklein/LIME-Hub", AppleBadgeTone.Green);
                break;
        }
    }

    private void SetBusy(bool busy, string? statusMessage = null, bool indeterminate = false, float? progressPct = null)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => SetBusy(busy, statusMessage, indeterminate, progressPct));
            return;
        }

        _isBusy = busy;
        foreach (var (id, cb) in _visibleStrataCheckBoxes)
        {
            if (cb.IsDisposed) continue;
            var feature = StrataService.AllFeatures.FirstOrDefault(f => f.Id == id);
            cb.Enabled = !busy && feature != null && _activeModel != null &&
                ((id == "esp" && (_activeModel.CanRouteVectorToMain || _workingState.GetFlag(id))) || _strataService.IsFeatureSupported(feature, _activeModel) || (id == "loop_enabled" && _workingState.GetFlag(id))) &&
                (id != "loop_enabled" || _workingState.GetFlag(id) ||
                    _strataService.ResolveEffectiveLoopAdapterPath(_activeModel, _strataSnap, _workingState.CustomLoopAdapterPath) != null);
        }

        if (busy)
        {
            _progressBar.Visible = true;
            if (indeterminate) _progressBar.Indeterminate = true;
            else if (progressPct.HasValue) _progressBar.Value = progressPct.Value;
        }
        else
        {
            _progressBar.Indeterminate = false;
            _progressBar.Visible = false;
            if (_relayoutAfterBusy && IsHandleCreated)
            {
                _relayoutAfterBusy = false;
                BeginInvoke(() =>
                {
                    if (_isBusy || IsDisposed) return;
                    RebuildActiveMainTab();
                    UpdateBottomBar();
                });
            }
        }

        if (!string.IsNullOrEmpty(statusMessage))
            _statusBanner.ShowMessage(statusMessage, AppleBadgeTone.Blue);

        UpdateBottomBar();
    }

    private void UpdateProgressSafe(float pct, string message)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => UpdateProgressSafe(pct, message));
            return;
        }
        _progressBar.Visible = true;
        _progressBar.Value = pct;
        _statusBanner.ShowMessage(message, AppleBadgeTone.Blue);
    }

    private void AppendLog(string line)
    {
        string formatted = $"[{DateTime.Now:HH:mm:ss}] {line}";
        lock (_activityLog)
        {
            _activityLog.AppendLine(formatted);
            if (_activityLog.Length > 60000)
                _activityLog.Remove(0, _activityLog.Length - 45000);
        }

        if (_activeLogTextBox is { IsDisposed: false } tb)
        {
            if (tb.InvokeRequired)
            {
                try { tb.BeginInvoke(() => AppendLogLineToBox(tb, formatted)); } catch { /* Ignore */ }
            }
            else
            {
                AppendLogLineToBox(tb, formatted);
            }
        }
    }

    private static void AppendLogLineToBox(TextBox tb, string line)
    {
        if (tb.IsDisposed) return;
        tb.AppendText(line + Environment.NewLine);
        tb.SelectionStart = tb.TextLength;
        tb.ScrollToCaret();
    }

    private void MainForm_DragEnter(object? sender, DragEventArgs e)
    {
        if (_isBusy) return;
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files is { Length: > 0 } && files.Any(f =>
                f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase) ||
                Directory.Exists(f)))
            {
                e.Effect = DragDropEffects.Copy;
                return;
            }
        }
        e.Effect = DragDropEffects.None;
    }

    private async void MainForm_DragDrop(object? sender, DragEventArgs e)
    {
        if (_isBusy) return;
        var files = e.Data?.GetData(DataFormats.FileDrop) as string[];
        if (files is not { Length: > 0 }) return;

        _pluginsSubTabIndex = 0;
        _mainTabs.SelectedIndex = 1;
        foreach (var file in files)
        {
            if (file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                file.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase) ||
                Directory.Exists(file))
            {
                await InjectCustomPluginWithUiAsync(file);
            }
        }
    }

    private void DevWatermark_Click(object? sender, EventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = GitHubRepoUrl,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            _statusBanner.ShowMessage($"Could not open GitHub link: {ex.Message}", AppleBadgeTone.Red);
        }
    }

    private void OpenFolderSafe(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return;
        try
        {
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{dir}\"",
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            _statusBanner.ShowMessage($"Could not open folder: {ex.Message}", AppleBadgeTone.Red);
        }
    }

    private void PollLiveEnvironment()
    {
        if (_isBusy || !Visible) return;

        PollLiveStrataState();

        bool strataRunningNow = _strataHost.IsOwnedByLimeHub || _liveTelemetry.StrataApiOnline || _strataSnap.IsDesktopRunning;
        bool dshRunningNow = _dshHost.IsRunning;
        bool comfyRunningNow = _comfyHost.IsRunning || _liveTelemetry.ComfyUiOnline || AppInstallerService.IsProcessRunning("ComfyUI");

        bool changed = false;
        if (strataRunningNow != _appsSnap.StrataRunning)
        {
            _appsSnap.StrataRunning = strataRunningNow;
            changed = true;
        }
        if (dshRunningNow != _dshSnap.IsDshRunning || dshRunningNow != _appsSnap.DshRunning)
        {
            _dshSnap.IsDshRunning = dshRunningNow;
            _appsSnap.DshRunning = dshRunningNow;
            changed = true;
        }
        if (comfyRunningNow != _appsSnap.ComfyUiRunning)
        {
            _appsSnap.ComfyUiRunning = comfyRunningNow;
            changed = true;
        }

        if (changed)
        {
            if (_mainTabs.SelectedIndex is 0 or 1 or 3 && CountTotalPendingChanges() == 0)
                RebuildActiveMainTab();
            UpdateBottomBar();
            UpdateChatComfyStatusPill();
            SyncSidebarState();
        }
    }

    private static Label CreateSectionLabel(string text, int width = 460)
    {
        var p = AppleTheme.Current;
        return new Label
        {
            Text = text,
            UseMnemonic = false,
            AutoSize = false,
            Size = new Size(width, 18),
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Color.Transparent,
            Font = AppleTheme.MakeFont(7.6f, FontStyle.Bold),
            ForeColor = p.TextSecondary,
        };
    }

    private ScrollableContentPanel CreateScrollHost(int height) => new()
    {
        Location = new Point(0, 0),
        Size = new Size(CardWidth, height),
        AutoScroll = true,
        BackColor = AppleTheme.Current.CanvasBackground,
    };

    private int InnerWidthFor(ScrollableContentPanel host, int estContentH) =>
        estContentH > host.Height - 24
            ? Math.Max(300, host.Width - SystemInformation.VerticalScrollBarWidth - 6)
            : Math.Max(300, host.Width - 2);

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        if (IsDisposed) return;
        _studioSidebar.Invalidate();
        RebuildActiveMainTab();
        UpdateBottomBar();
        Invalidate(true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            LocalizationService.LanguageChanged -= OnLanguageChanged;
            SetAwake(false);
            _extensionsMenu?.Dispose();
            _liveTimer.Dispose();
            _layoutTimer.Dispose();
            _comfyHost.Dispose();
            _dshHost.Dispose();
            _strataHost.Dispose();
            _harnessWindow?.Dispose();
            ProcessJobGuard.Instance.Dispose();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCHITTEST && FindForm() is MainForm mf &&
                mf.WindowState == FormWindowState.Normal && !mf.IsFullscreenMode)
            {
                long lp = m.LParam.ToInt64();
                var pt = mf.PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                if (pt.X <= ResizeGrip || pt.X >= mf.ClientSize.Width - ResizeGrip ||
                    pt.Y <= ResizeGrip || pt.Y >= mf.ClientSize.Height - ResizeGrip)
                {
                    m.Result = (IntPtr)HTTRANSPARENT;
                    return;
                }
            }
            base.WndProc(ref m);
        }
    }

    private sealed class ScrollableContentPanel : Panel
    {
        private const int SB_HORZ = 0;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ShowScrollBar(IntPtr hWnd, int wBar, bool bShow);

        public ScrollableContentPanel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DwmHelper.ApplyDarkScrollBar(Handle, AppleTheme.Current.IsDark);
            SuppressHorizontalScrollBar();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            SuppressHorizontalScrollBar();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            SuppressHorizontalScrollBar();
        }

        private void SuppressHorizontalScrollBar()
        {
            if (IsDisposed) return;
            if (HorizontalScroll.Visible || HorizontalScroll.Enabled)
            {
                HorizontalScroll.Maximum = 0;
                HorizontalScroll.Visible = false;
                HorizontalScroll.Enabled = false;
            }
            if (IsHandleCreated)
                ShowScrollBar(Handle, SB_HORZ, false);
        }
    }
}
