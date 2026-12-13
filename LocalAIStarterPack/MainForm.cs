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
    public const string GitHubRepoUrl = "https://github.com/gjklein04/LIME-Hub";

    private const int DefaultFormWidth = 860;
    private const int DefaultFormHeight = 776;
    private const int TitleBarHeight = 42;
    private const int SidePad = 18;
    private const int WideSidebarThreshold = 1060;
    private const int WideSidebarWidth = 190;

    private bool UseWideSidebar => ClientSize.Width >= WideSidebarThreshold;
    private int ContentLeft => UseWideSidebar ? WideSidebarWidth + SidePad : SidePad;
    private int CardWidth => Math.Max(420, ClientSize.Width - ContentLeft - SidePad);

    private readonly StrataService _strataService = new();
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
    private bool _pluginHubEnglishOnly = true;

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

    private string? _lastAutoFollowedLoadedId;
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

    // Title bar
    private readonly Panel _titleBar;
    private readonly WindowsCaptionButtonsControl _winCaption;
    private readonly AppleButton _btnTheme;
    private readonly AppleButton _btnRefresh;
    private readonly AppleButton _btnCmdPalette;
    private readonly AppleButton _btnUpdate;
    private readonly AppleBadge _titleHardwareBadge;

    // Body & Navigation
    private readonly Panel _bodyPanel;
    private readonly WideSidebarNavControl _wideSidebar;
    private readonly AppleSegmentedControl _mainTabs;
    private readonly Panel _contentHost;
    private readonly NotifyIcon _trayIcon;

    // Dynamic check tracking for Strata Tweaks tab
    private readonly Dictionary<string, AppleCheckBox> _visibleStrataCheckBoxes = new(StringComparer.OrdinalIgnoreCase);
    private int _strataSubTabIndex;

    // Bottom chrome
    private readonly AppleProgressBar _progressBar;
    private readonly AppleStatusBanner _statusBanner;
    private readonly AppleButton _btnBottomLeft1;
    private readonly AppleButton _btnBottomLeft2;
    private readonly AppleButton _btnBottomPrimary;
    private readonly DevWatermarkControl _devWatermark;
    private readonly Label _lblVersionFooter;

    private readonly ToolTip _toolTip = new() { AutoPopDelay = 12000, InitialDelay = 250, ReshowDelay = 100 };
    private readonly System.Windows.Forms.Timer _liveTimer;

    public MainForm(int initialMainTab = 0, int initialSubTab = 0)
    {
        _prefs = UserPrefsService.Load();

        int clampedMain = Math.Clamp(initialMainTab, 0, 5);
        if (clampedMain == 1) _pluginsSubTabIndex = Math.Clamp(initialSubTab, 0, 1);
        else if (clampedMain == 2) _skillsSubTabIndex = Math.Clamp(initialSubTab, 0, 1);
        else if (clampedMain == 3) _mcpSubTabIndex = Math.Clamp(initialSubTab, 0, 1);
        else if (clampedMain == 4) _strataSubTabIndex = Math.Clamp(initialSubTab, 0, 3);

        Text = "LIME Hub — Local AI Model Environment";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = true;
        MinimizeBox = true;
        MinimumSize = new Size(820, 700);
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

        // === TOP TITLE BAR ===
        _titleBar = new DoubleBufferedPanel
        {
            Location = new Point(0, 0),
            Size = new Size(DefaultFormWidth, TitleBarHeight),
        };
        _titleBar.Paint += TitleBar_Paint;
        _titleBar.MouseDown += TitleBar_MouseDown;

        _winCaption = new WindowsCaptionButtonsControl
        {
            Location = new Point(DefaultFormWidth - 138, 0),
            Size = new Size(138, TitleBarHeight - 1),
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
            CornerRadius = 7f,
            FontSizePt = 10.2f,
            Size = new Size(28, 24),
            Location = new Point(_winCaption.Left - 36, 9),
        };
        _btnRefresh.Click += async (_, _) =>
        {
            RefreshAllState(showToast: true, allowAutoSelect: true);
            await RefreshOnlineReleasesAsync(silent: true);
            await CheckForLimeUpdateAsync(silent: true);
        };
        _toolTip.SetToolTip(_btnRefresh, "Rescan Strata, DeepSeek Harness, Plugins, Skills, MCP Servers & Hardware and check GitHub for a new LIME Hub release");
        _titleBar.Controls.Add(_btnRefresh);

        _btnTheme = new AppleButton
        {
            Text = AppleTheme.Current.IsDark ? "☀ Light" : "☾ Dark",
            Variant = AppleButtonVariant.Subtle,
            CornerRadius = 7f,
            FontSizePt = 8.1f,
            Size = new Size(64, 24),
            Location = new Point(_btnRefresh.Left - 70, 9),
        };
        _btnTheme.Click += (_, _) =>
        {
            AppleTheme.Toggle();
            _prefs.PreferDarkTheme = AppleTheme.Current.IsDark;
            UserPrefsService.Save(_prefs);
        };
        _titleBar.Controls.Add(_btnTheme);

        _btnCmdPalette = new AppleButton
        {
            Text = "Ctrl+K",
            Variant = AppleButtonVariant.Subtle,
            CornerRadius = 7f,
            FontSizePt = 7.7f,
            Size = new Size(54, 24),
            Location = new Point(_btnTheme.Left - 60, 9),
        };
        _btnCmdPalette.Click += (_, _) => OpenCommandPalette();
        _toolTip.SetToolTip(_btnCmdPalette, "Open Quick Command Palette (Ctrl+K)");
        _titleBar.Controls.Add(_btnCmdPalette);

        _btnUpdate = new AppleButton
        {
            Text = "⬆ Update",
            Variant = AppleButtonVariant.Success,
            CornerRadius = 7f,
            FontSizePt = 8.1f,
            Size = new Size(88, 24),
            Visible = false,
            Location = new Point(0, 9),
        };
        _btnUpdate.Click += async (_, _) => await RunLimeUpdateAsync();
        _toolTip.SetToolTip(_btnUpdate, "Click to check GitHub again, then download and auto-update when a newer LIME Hub release exists");
        _titleBar.Controls.Add(_btnUpdate);

        _titleHardwareBadge = new AppleBadge
        {
            Text = "Scanning PC…",
            Tone = AppleBadgeTone.Green,
            ShowDot = true,
            Height = 22,
        };
        _titleBar.Controls.Add(_titleHardwareBadge);
        Controls.Add(_titleBar);

        // === BODY ===
        _bodyPanel = new DoubleBufferedPanel
        {
            Location = new Point(0, TitleBarHeight),
            Size = new Size(DefaultFormWidth, DefaultFormHeight - TitleBarHeight),
        };
        Controls.Add(_bodyPanel);

        // Responsive Wide Sidebar (shown automatically when window >= 1060px or maximized)
        _wideSidebar = new WideSidebarNavControl
        {
            Location = new Point(0, 0),
            Size = new Size(WideSidebarWidth, DefaultFormHeight - TitleBarHeight),
            Visible = false,
        };
        _wideSidebar.SetSelectedSilent(clampedMain);
        _wideSidebar.SelectedIndexChanged += (_, _) =>
        {
            if (_mainTabs is not null && _mainTabs.SelectedIndex != _wideSidebar.SelectedIndex)
                _mainTabs.SelectedIndex = _wideSidebar.SelectedIndex;
        };
        _bodyPanel.Controls.Add(_wideSidebar);

        // Primary 6-way Apple Segmented Switcher
        _mainTabs = new AppleSegmentedControl
        {
            Location = new Point(SidePad, 10),
            Size = new Size(CardWidth, 32),
            Items = ["✦ Setup", "❖ Plugins & Hub", "◈ Skills Hub", "⬡ MCP Servers", "⚡ Strata Tweaks", "◉ Hardware"],
            SelectedIndex = clampedMain,
        };
        _mainTabs.SelectedIndexChanged += async (_, _) =>
        {
            _wideSidebar.SetSelectedSilent(_mainTabs.SelectedIndex);
            RebuildActiveMainTab();
            UpdateBottomBar();
            ShowDefaultBannerForActiveTab();
            if (_mainTabs.SelectedIndex == 1 && _pluginsSubTabIndex == 1 && !_pluginHubLoaded && !_pluginHubLoading)
                await EnsurePluginHubLoadedAsync(forceRefresh: false);
            else if (_mainTabs.SelectedIndex == 3 && _mcpSubTabIndex == 1 && !_mcpHubLoaded && !_mcpHubLoading)
                await EnsureMcpHubLoadedAsync(forceRefresh: false);
        };
        _bodyPanel.Controls.Add(_mainTabs);

        // System Tray Icon (activated when Minimize to Tray is enabled)
        var trayMenu = new ContextMenuStrip { Renderer = new AppleMenuRenderer(), ShowImageMargin = false };
        trayMenu.Items.Add("Open LIME Hub", null, (_, _) => RestoreFromTray());
        trayMenu.Items.Add("Launch Local AI Stack (Strata + DSH)", null, async (_, _) => await LaunchLocalAiStackAsync());
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Restart Strata Desktop", null, async (_, _) => await ExecuteRestartOnlyAsync());
        trayMenu.Items.Add("Restart DeepSeek Harness", null, async (_, _) => await LaunchOrRestartDshDesktopAsync());
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Exit LIME Hub", null, (_, _) => { if (_trayIcon is not null) _trayIcon.Visible = false; Close(); });

        _trayIcon = new NotifyIcon
        {
            Icon = Icon,
            Text = "LIME Hub — Local AI Model Environment",
            ContextMenuStrip = trayMenu,
            Visible = _prefs.MinimizeToTray,
        };
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();

        // Main Content Host
        _contentHost = new DoubleBufferedPanel
        {
            Location = new Point(SidePad, 50),
            Size = new Size(CardWidth, 568),
        };
        _bodyPanel.Controls.Add(_contentHost);

        // Progress Bar (shown cleanly during installs / downloads)
        _progressBar = new AppleProgressBar
        {
            Location = new Point(SidePad, 622),
            Size = new Size(CardWidth, 7),
            Visible = false,
        };
        _bodyPanel.Controls.Add(_progressBar);

        // Status Banner
        _statusBanner = new AppleStatusBanner
        {
            Location = new Point(SidePad, 634),
            Size = new Size(CardWidth, 34),
            Height = 34,
        };
        _bodyPanel.Controls.Add(_statusBanner);

        // Context-Aware Bottom Action Bar
        _btnBottomLeft1 = new AppleButton
        {
            Text = "Open Folder",
            Variant = AppleButtonVariant.Secondary,
            Location = new Point(SidePad, 674),
            Size = new Size(136, 32),
        };
        _btnBottomLeft1.Click += BtnBottomLeft1_Click;
        _bodyPanel.Controls.Add(_btnBottomLeft1);

        _btnBottomLeft2 = new AppleButton
        {
            Text = "Secondary",
            Variant = AppleButtonVariant.Secondary,
            Location = new Point(SidePad + 144, 674),
            Size = new Size(156, 32),
        };
        _btnBottomLeft2.Click += BtnBottomLeft2_Click;
        _bodyPanel.Controls.Add(_btnBottomLeft2);

        _btnBottomPrimary = new AppleButton
        {
            Text = "Auto-Setup Everything",
            Variant = AppleButtonVariant.Primary,
            Size = new Size(224, 32),
            Location = new Point(DefaultFormWidth - SidePad - 224, 674),
        };
        _btnBottomPrimary.Click += BtnBottomPrimary_Click;
        _bodyPanel.Controls.Add(_btnBottomPrimary);

        // Footer Strip — clickable GitHub repo watermark!
        _devWatermark = new DevWatermarkControl
        {
            Location = new Point(SidePad + 2, 710),
            Size = new Size(440, 20),
            RepoDisplayText = "github.com/gjklein04/LIME-Hub",
            AppVersionText = "v2.0.0",
        };
        _devWatermark.Click += DevWatermark_Click;
        _toolTip.SetToolTip(_devWatermark, $"Open {GitHubRepoUrl} in your browser");
        _bodyPanel.Controls.Add(_devWatermark);

        _lblVersionFooter = new Label
        {
            Location = new Point(DefaultFormWidth - SidePad - 340, 710),
            Size = new Size(340, 20),
            TextAlign = ContentAlignment.MiddleRight,
            BackColor = Color.Transparent,
            UseMnemonic = false,
            Text = "Strata + DeepSeek Harness",
        };
        _bodyPanel.Controls.Add(_lblVersionFooter);

        AppleTheme.ThemeChanged += (_, _) => ApplyTheme();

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
            if (_bodyPanel is null || !IsHandleCreated) return;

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
            PollLiveEnvironment();
            await PollLiveTelemetryAsync();
        };
        _liveTimer.Start();
        _benchmarkHistory = _benchmarkService.LoadHistory();

        foreach (var def in DshPluginService.StarterCatalog)
            _selectedPluginPackages.Add(def.PackageName);

        AppendLog("LIME Hub v2.0 (Local AI Model Environment) initialized.");
        LayoutChrome();
        ApplyTheme();
        RefreshAllState(showToast: false, allowAutoSelect: true);

        Shown += async (_, _) =>
        {
            _ = PollLiveTelemetryAsync();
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

    private void RestoreFromTray()
    {
        Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        Activate();
    }

    private void OpenCommandPalette()
    {
        if (_isBusy) return;
        var entries = new List<CommandPaletteEntry>
        {
            new("Go to Setup", "Installers, Launch Stack, Doctor & Profile Share", "Navigate", VectorIconKind.Sparkles, () => _mainTabs.SelectedIndex = 0),
            new("Go to Plugins & Hub", "Manage Starter Pack, Update All & 7,900+ Hub plugins", "Navigate", VectorIconKind.Blocks, () => _mainTabs.SelectedIndex = 1),
            new("Go to Skills Hub", "Installed skills, skills.sh Discover & Skill Creator", "Navigate", VectorIconKind.Layers, () => _mainTabs.SelectedIndex = 2),
            new("Go to MCP Servers", "Studio MCPs, live Test & Discover MCP Hub", "Navigate", VectorIconKind.Server, () => _mainTabs.SelectedIndex = 3),
            new("Go to Strata Tweaks", "Speed presets, Speed Test, ESP & Loop, Hidden", "Navigate", VectorIconKind.Zap, () => _mainTabs.SelectedIndex = 4),
            new("Go to Hardware & Logs", "Live GPU VRAM/Temp meters, VRAM fit & activity log", "Navigate", VectorIconKind.Cpu, () => _mainTabs.SelectedIndex = 5),

            new("Run 10s Local Speed Test", "Benchmark live Strata TTFT & decode tok/s on 127.0.0.1:47831", "Action", VectorIconKind.Zap, async () => { _mainTabs.SelectedIndex = 4; await RunStrataSpeedTestAsync(); }),
            new("Run Stack Doctor (Health Check)", "Check Strata API, bridge YAML, MCP runtimes & plugin compat", "Action", VectorIconKind.Shield, async () => { _mainTabs.SelectedIndex = 0; await RunDoctorCheckAsync(); }),
            new("Launch Local AI Stack (Strata + DSH)", "Starts Strata, waits for API ready, then launches DeepSeek Harness", "Action", VectorIconKind.Rocket, async () => await LaunchLocalAiStackAsync()),
            new("Stage Lossless Fast Preset", "All lossless Strata speedups ON, zero routing approximation", "Preset", VectorIconKind.Shield, async () => { _mainTabs.SelectedIndex = 4; _strataSubTabIndex = 0; RebuildActiveMainTab(); await ApplyLosslessFastToActiveModelAsync(); }),
            new("Stage 8GB Turbo Preset", "Tight 8 GB VRAM + 32 GB RAM Strata preset", "Preset", VectorIconKind.Rocket, async () => { _mainTabs.SelectedIndex = 4; _strataSubTabIndex = 0; RebuildActiveMainTab(); await ApplyHardwareBestToActiveModelAsync(use8GbTurbo: true); }),
            new("Stage Best for My PC Preset", $"Hardware-tuned Strata preset for {_hardware.PrimaryGpu.Name}", "Preset", VectorIconKind.Sparkles, async () => { _mainTabs.SelectedIndex = 4; _strataSubTabIndex = 0; RebuildActiveMainTab(); await ApplyHardwareBestToActiveModelAsync(use8GbTurbo: false); }),
            new("Customize LIME Style UI Theme", "Change accent color, wordmark or logo on standalone dsh-lime-style", "Theme", VectorIconKind.Blocks, () => OpenLimeThemeCustomizer()),
            new("Export Shareable Setup (.limeprofile.zip)", "Export plugins, scrubbed MCPs, Strata presets & skills for friends", "Share", VectorIconKind.Download, () => ExportProfileBundleWithUi()),
            new("Create / Clone DSH Profile", "Add a clean minimal (~200 tok/s) or cloned DeepSeek Harness profile", "Profile", VectorIconKind.Plus, () => OpenCreateDshProfileDialog()),
            new("Toggle Dark / Light Theme", "Switch LIME Hub appearance", "UI", AppleTheme.Current.IsDark ? VectorIconKind.Sun : VectorIconKind.Moon, () =>
            {
                AppleTheme.Toggle();
                _prefs.PreferDarkTheme = AppleTheme.Current.IsDark;
                UserPrefsService.Save(_prefs);
            }),
            new("Restart Strata Desktop", "Cleanly restart Strata Desktop", "Action", VectorIconKind.Refresh, async () => await ExecuteRestartOnlyAsync()),
            new("Restart DeepSeek Harness", "Cleanly restart DeepSeek Harness Desktop", "Action", VectorIconKind.Refresh, async () => await LaunchOrRestartDshDesktopAsync()),
        };

        // Add MCP servers & installed plugins for instant jumping
        foreach (var mcp in _mcpSnap.Servers.Take(12))
        {
            var cap = mcp;
            entries.Add(new($"MCP: {cap.Config.DisplayName}", cap.Config.SummaryLine(), "MCP", VectorIconKind.Server, () => { _mainTabs.SelectedIndex = 3; _mcpSubTabIndex = 0; RebuildActiveMainTab(); }));
        }

        using var dlg = new CommandPaletteDialog(entries);
        dlg.ShowDialog(this);
    }

    private async Task PollLiveTelemetryAsync()
    {
        if (_telemetryPolling || IsDisposed || !Visible) return;
        _telemetryPolling = true;
        try
        {
            var snap = await _telemetryService.PollAsync();
            if (IsDisposed) return;
            _liveTelemetry = snap;

            if (snap.HasGpuMetrics)
            {
                string tempPart = snap.GpuTempC > 0 ? $" • {snap.GpuTempC}°C" : "";
                _titleHardwareBadge.Text = $"VRAM {snap.VramUsedGb:0.0}/{snap.VramTotalGb:0.#}G{tempPart}";
                double ratio = snap.VramTotalGb > 0 ? snap.VramUsedGb / snap.VramTotalGb : 0;
                _titleHardwareBadge.Tone = ratio >= 0.90 ? AppleBadgeTone.Orange : (snap.StrataApiOnline ? AppleBadgeTone.Green : AppleBadgeTone.Blue);
                LayoutChrome();
            }

            _wideSidebar.StrataOnline = snap.StrataApiOnline;
            _wideSidebar.DshRunning = _dshSnap.IsDshRunning;
            _wideSidebar.PendingChangesCount = CountTotalPendingChanges();
            _wideSidebar.LiveTelemetryLine = snap.HasGpuMetrics
                ? $"GPU {snap.GpuUtilPct}% • RAM {snap.RamUsedGb:0.#}/{snap.RamTotalGb:0.#}G"
                : $"RAM {snap.RamUsedGb:0.#}/{snap.RamTotalGb:0.#}G";
            if (_wideSidebar.Visible) _wideSidebar.Invalidate();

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

    private void LayoutChrome()
    {
        if (_titleBar is null || _bodyPanel is null || _contentHost is null || _winCaption is null) return;

        int w = ClientSize.Width;
        int bodyH = Math.Max(360, ClientSize.Height - TitleBarHeight);

        _titleBar.Size = new Size(w, TitleBarHeight);
        _winCaption.Location = new Point(w - _winCaption.Width, 0);
        _btnRefresh.Location = new Point(_winCaption.Left - 36, 9);
        _btnTheme.Location = new Point(_btnRefresh.Left - 70, 9);
        _btnCmdPalette.Location = new Point(_btnTheme.Left - _btnCmdPalette.Width - 6, 9);
        _btnUpdate.Location = new Point(_btnCmdPalette.Left - _btnUpdate.Width - 8, 9);
        int badgeRight = _btnUpdate.Visible ? _btnUpdate.Left : _btnCmdPalette.Left;
        _titleHardwareBadge.Location = new Point(badgeRight - _titleHardwareBadge.Width - 8, 10);

        _bodyPanel.Location = new Point(0, TitleBarHeight);
        _bodyPanel.Size = new Size(w, bodyH);

        bool sidebar = UseWideSidebar;
        int left = ContentLeft;
        int cw = CardWidth;

        _wideSidebar.Visible = sidebar;
        _wideSidebar.Location = new Point(0, 0);
        _wideSidebar.Size = new Size(WideSidebarWidth, bodyH);
        _wideSidebar.SetSelectedSilent(_mainTabs.SelectedIndex);
        _wideSidebar.PendingChangesCount = CountTotalPendingChanges();

        _mainTabs.Visible = !sidebar;
        _mainTabs.Location = new Point(SidePad, 10);
        _mainTabs.Size = new Size(Math.Max(420, w - SidePad * 2), 32);

        int topY = sidebar ? 12 : 50;
        int progressY = bodyH - 112;
        int bannerY = bodyH - 100;
        int buttonsY = bodyH - 60;
        int footerY = bodyH - 24;

        _contentHost.Location = new Point(left, topY);
        _contentHost.Size = new Size(cw, Math.Max(180, progressY - topY - 4));

        _progressBar.Location = new Point(left, progressY);
        _progressBar.Size = new Size(cw, 7);
        _statusBanner.Location = new Point(left, bannerY);
        _statusBanner.Size = new Size(cw, 34);

        _btnBottomLeft1.Location = new Point(left, buttonsY);
        _btnBottomLeft1.Size = new Size(136, 32);
        _btnBottomLeft2.Location = new Point(left + 144, buttonsY);
        _btnBottomLeft2.Size = new Size(156, 32);
        _btnBottomPrimary.Location = new Point(w - SidePad - 224, buttonsY);
        _btnBottomPrimary.Size = new Size(224, 32);

        _devWatermark.Location = new Point(left + 2, footerY);
        _lblVersionFooter.Location = new Point(w - SidePad - 340, footerY);
        _lblVersionFooter.Size = new Size(340, 20);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmHelper.ApplyModernBorderWindow(Handle, AppleTheme.Current.IsDark, AppleTheme.Current.WindowBorder);
    }

    private void ApplyTheme()
    {
        var p = AppleTheme.Current;
        BackColor = p.WindowBackground;
        _titleBar.BackColor = p.TitleBarBackground;
        _bodyPanel.BackColor = p.WindowBackground;
        _contentHost.BackColor = p.WindowBackground;
        _btnTheme.Text = p.IsDark ? "☀ Light" : "☾ Dark";

        _lblVersionFooter.Font = AppleTheme.MakeFont(7.7f, FontStyle.Regular);
        _lblVersionFooter.ForeColor = p.TextTertiary;

        if (IsHandleCreated)
            DwmHelper.ApplyModernBorderWindow(Handle, p.IsDark, p.WindowBorder);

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
        var g = e.Graphics;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = AppleTheme.Current;

        IconGenerator.DrawAppBadge(g, new RectangleF(12, 9, 24, 24));

        using var titleFont = AppleTheme.MakeFont(9.5f, FontStyle.Bold);
        using var subFont = AppleTheme.MakeFont(8.2f, FontStyle.Regular);
        int titleX = 43;
        var titleSz = TextRenderer.MeasureText(g, "LIME Hub", titleFont, Size.Empty, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(
            g,
            "LIME Hub",
            titleFont,
            new Rectangle(titleX, 0, titleSz.Width + 6, TitleBarHeight),
            p.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        int subX = titleX + titleSz.Width + 8;
        int subW = Math.Max(40, _titleHardwareBadge.Left - subX - 10);
        TextRenderer.DrawText(
            g,
            "— Local AI Model Environment",
            subFont,
            new Rectangle(subX, 0, subW, TitleBarHeight),
            p.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        using var sep = new Pen(p.TitleBarSeparator, 1f);
        g.DrawLine(sep, 0, TitleBarHeight - 1, Width, TitleBarHeight - 1);
    }

    // ==================== UNIFIED PENDING STAGING HELPERS ====================
    private bool HasPendingPluginChanges() => _pendingPluginToggles.Count > 0;
    private bool HasPendingMcpChanges() => _pendingMcpUpserts.Count > 0 || _pendingMcpRemovals.Count > 0;
    private bool HasPendingStrataChanges() => _pendingStrataHwProfile is not null || HasUnsavedStrataChanges();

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
            summary.Add($"Strata Tweaks → {_activeModel.DisplayName}{presetSuffix} ({onCount} tweak{(onCount == 1 ? "" : "s")} enabled)");
        }
        foreach (var kv in _pendingPluginToggles)
        {
            var pl = _dshSnap.Plugins.FirstOrDefault(x => x.PackageName.Equals(kv.Key, StringComparison.OrdinalIgnoreCase));
            string name = pl?.DisplayName ?? kv.Key;
            summary.Add($"DSH Plugin → {(kv.Value ? "Enable" : "Disable")} {name}");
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
            confirmButtonText: "Apply & Restart"))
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

            // 2. Apply staged DSH Plugin toggles + English cleanup
            if (pluginsChanged)
            {
                foreach (var kv in _pendingPluginToggles.ToList())
                {
                    var pl = _dshSnap.Plugins.FirstOrDefault(x => x.PackageName.Equals(kv.Key, StringComparison.OrdinalIgnoreCase));
                    if (pl is null) continue;
                    var res = _dshService.SetPluginEnabled(pl, _dshSnap, kv.Value);
                    AppendLog($"[DSH Plugin] {res.Message}");
                    if (res.Success) results.Add($"{pl.DisplayName} {(kv.Value ? "ON" : "OFF")}");
                    else errors.Add(res.Message);
                }
                _pendingPluginToggles.Clear();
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
                    if (_pendingStrataHwProfile is not null)
                    {
                        var hwRes = _strataService.ApplyHardwareOptimalSettings(model, _pendingStrataHwProfile, _strataSnap);
                        AppendLog($"[Strata Optimizer] {hwRes.Message}");
                        if (!hwRes.Success) errors.Add(hwRes.Message);
                    }

                    // Always apply exact final _workingState flags so any manual tweaks after clicking a preset are preserved!
                    var twRes = _strataService.ApplyTweakState(model, _workingState, _strataSnap);
                    AppendLog($"[Strata Tweaks] {twRes.Message}");
                    if (twRes.Success) results.Add($"Saved {model.FileName}");
                    else errors.Add(twRes.Message);
                }

                _pendingStrataHwProfile = null;
                _pendingStrataPresetName = null;
            }

            // 4. Cleanly restart affected apps if currently running
            if (realStrataDiskChange && AppInstallerService.IsProcessRunning("strata-desktop"))
            {
                _statusBanner.ShowMessage("Restarting Strata Desktop to apply changes…", AppleBadgeTone.Blue);
                var sr = await _strataService.RestartStrataDesktopAsync(_strataSnap);
                AppendLog($"[Strata] {sr.Message}");
                _strataNeedsRestart = !sr.Success;
                if (sr.Success) results.Add("Strata restarted");
            }
            else if (realStrataDiskChange)
            {
                _strataNeedsRestart = false;
            }

            if (dshDiskChange && AppInstallerService.IsProcessRunning("DeepSeek Harness"))
            {
                _statusBanner.ShowMessage("Restarting DeepSeek Harness to load changes…", AppleBadgeTone.Blue);
                var dr = await _appInstaller.LaunchOrRestartDshAsync(_appsSnap);
                AppendLog($"[DSH] {dr.Message}");
                _dshNeedsRestart = !dr.Success;
                if (dr.Success) results.Add("DSH restarted");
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
        _dshSnap = _dshService.ScanEnvironment(_prefs.PreferredDshProfile);
        _mcpSnap = _mcpService.ScanProfile(_prefs.PreferredDshProfile, _prefs);
        _installedSkills = _skillsService.ScanInstalledSkills();
        _appsSnap = _appInstaller.ScanInstalledApps(_prefs.PreferredDshProfile);
        _appsSnap.StrataLatest = prevStrataLatest;
        _appsSnap.DshLatest = prevDshLatest;

        _hardware = HardwareAdvisorService.Detect(_strataSnap.DataDir);
        SyncActiveStrataModel(allowAutoSelect);

        // Update top hardware pill & version footer
        _titleHardwareBadge.Text = _hardware.TierBadge;
        _titleHardwareBadge.Tone = _hardware.PrimaryGpu.VramGb >= 15.0
            ? AppleBadgeTone.Green
            : (_hardware.PrimaryGpu.VramGb >= 7.5 ? AppleBadgeTone.Blue : AppleBadgeTone.Orange);
        int badgeAnchor = _btnUpdate.Visible ? _btnUpdate.Left : _btnTheme.Left;
        _titleHardwareBadge.Location = new Point(badgeAnchor - _titleHardwareBadge.Width - 8, 10);

        string sVer = _appsSnap.StrataInstalled ? $"Strata v{_appsSnap.StrataVersion ?? "?"}" : "Strata: Not Installed";
        string dVer = _appsSnap.DshInstalled ? $"DSH v{_appsSnap.DshVersion ?? "?"}" : "DSH: Not Installed";
        _lblVersionFooter.Text = $"{sVer}  •  {dVer}  •  {_mcpSnap.ActiveCount} MCP  •  {_installedSkills.Count} Skills" +
                               (NetworkGuard.OfflineMode ? "  •  OFFLINE" : "");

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
        await Task.WhenAll(tStrata, tDsh);

        _appsSnap.StrataLatest = tStrata.Result;
        _appsSnap.DshLatest = tDsh.Result;

        if (_appsSnap.StrataLatest is not null)
            AppendLog($"[Feed] Latest Strata Desktop release: v{_appsSnap.StrataLatest.Version}");
        if (_appsSnap.DshLatest is not null)
            AppendLog($"[Feed] Latest DeepSeek Harness release: v{_appsSnap.DshLatest.Version}");

        if (_mainTabs.SelectedIndex == 0 && !_isBusy)
            RebuildActiveMainTab();

        if (!silent)
        {
            string msg = $"Latest releases — Strata: v{_appsSnap.StrataLatest?.Version ?? "?"}  •  DeepSeek Harness: v{_appsSnap.DshLatest?.Version ?? "?"}";
            _statusBanner.ShowMessage(msg, AppleBadgeTone.Green);
        }
    }

    // ==================== LIME HUB SELF-UPDATE ====================
    /// <summary>
    /// Asks the GitHub releases API for the newest LIME Hub build and refreshes the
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
            return $"GitHub: LIME Hub v{ready.Version} is ready to download{when}.";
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
        if (!NetworkGuard.AllowNetwork("LIME Hub update check", out string offlineReason))
        {
            _limeUpdateCheckedAt = DateTime.Now;
            _limeUpdateError = offlineReason;
            if (!silent) _statusBanner.ShowMessage(offlineReason, AppleBadgeTone.Orange);
            return;
        }

        bool showBusy = !silent && !_isBusy;
        if (showBusy)
            SetBusy(true, "Checking GitHub for LIME Hub releases…", indeterminate: true);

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
                    error is not null ? LimeUpdateErrorText(error) : $"LIME Hub v{AppUpdateService.CurrentVersion} is up to date.",
                    error is not null ? AppleBadgeTone.Red : AppleBadgeTone.Blue);
            return;
        }

        if (!silent)
            _statusBanner.ShowMessage(
                $"New LIME Hub release v{info.Version} found — click '⬆ v{info.Version}' in the title bar to download and auto-update.",
                AppleBadgeTone.Green);
    }

    /// <summary>
    /// The update button always asks GitHub first, so it never installs a stale cached release.
    /// When a newer release exists it downloads it and restarts into the new build.
    /// </summary>
    private async Task RunLimeUpdateAsync()
    {
        if (_isBusy || _updatingSelf) return;
        if (!NetworkGuard.AllowNetwork("LIME Hub auto-update", out string offlineReason))
        {
            _statusBanner.ShowMessage(offlineReason, AppleBadgeTone.Orange);
            return;
        }

        SetBusy(true, "Checking GitHub for LIME Hub releases…", indeterminate: true);
        var (info, error) = await FetchLimeReleaseAsync();

        if (info is null)
        {
            SetBusy(false);
            if (_mainTabs.SelectedIndex == 0) RebuildActiveMainTab();
            _statusBanner.ShowMessage(
                error is not null ? LimeUpdateErrorText(error) : $"LIME Hub v{AppUpdateService.CurrentVersion} is up to date.",
                error is not null ? AppleBadgeTone.Red : AppleBadgeTone.Blue);
            return;
        }

        await DownloadAndApplyLimeUpdateAsync(info);
    }

    private async Task DownloadAndApplyLimeUpdateAsync(LimeUpdateInfo info)
    {
        if (_updatingSelf) return;
        if (!NetworkGuard.AllowNetwork("LIME Hub auto-update", out string offlineReason))
        {
            SetBusy(false);
            _statusBanner.ShowMessage(offlineReason, AppleBadgeTone.Orange);
            return;
        }

        // The update button is the confirmation — no extra popup window.
        SetBusy(true, $"Downloading LIME Hub v{info.Version} ({info.AssetName})…", progressPct: 1f);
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
                "Pauses all outbound internet requests from LIME Hub (no online Plugin/Skills/MCP Hub browsing or GitHub update checks).",
                "Disables internet/Wi-Fi plugins in DeepSeek Harness (Plugin Hub, Phone Access / Pocket, Free Web Search).",
                "Does not modify DeepSeek account login or authentication — only disables LIME Hub online features and network plugins.",
                "If DeepSeek Harness is currently running, it will be restarted so disabled network plugins take effect.",
            };
            bool confirmed = ConfirmApplyAndRestart(
                "Enable Offline Mode?",
                bullets,
                affectsStrata: false,
                affectsDsh: AppInstallerService.IsProcessRunning("DeepSeek Harness"),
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

        if (disabled.Count > 0 && AppInstallerService.IsProcessRunning("DeepSeek Harness"))
        {
            var restart = await _appInstaller.LaunchOrRestartDshAsync(_appsSnap);
            AppendLog($"[Offline] {restart.Message}");
            _dshNeedsRestart = false;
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

        try
        {
            _activeLogTextBox = null;
            _customPluginInput = null;
            _visibleStrataCheckBoxes.Clear();
            // Drop tooltip links to controls that are about to be disposed, otherwise a ghost
            // tooltip box can stay on screen over the Strata tab (the overlay reported by users).
            _toolTip.RemoveAll();
            ReapplyChromeToolTips();

            foreach (Control c in _contentHost.Controls)
                c.Dispose();
            _contentHost.Controls.Clear();

            switch (_mainTabs.SelectedIndex)
            {
                case 0: BuildSetupTab(); break;
                case 1: BuildPluginsTab(); break;
                case 2: BuildSkillsTab(); break;
                case 3: BuildMcpTab(); break;
                case 4: BuildStrataTweakerTab(); break;
                default: BuildHardwareAndLogsTab(); break;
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
        _toolTip.SetToolTip(_btnRefresh, "Rescan Strata, DeepSeek Harness, Plugins, Skills, MCP Servers & Hardware and check GitHub for a new LIME Hub release");
        _toolTip.SetToolTip(_devWatermark, $"Open {GitHubRepoUrl} in your browser");
        if (_btnUpdate.Visible)
            _toolTip.SetToolTip(_btnUpdate, "Click to check GitHub again, then download and auto-update when a newer LIME Hub release exists");
    }

    private bool IsEverythingGreen()
    {
        bool allPluginsInstalled = _dshSnap.InstalledStarterCount >= _dshSnap.TotalStarterCount && _dshSnap.TotalStarterCount > 0;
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
            return;
        }

        if (tab == 0) // Setup
        {
            _btnBottomLeft1.Visible = true;
            _btnBottomLeft1.Text = "Check & Update";
            _btnBottomLeft1.Variant = AppleButtonVariant.Secondary;
            _btnBottomLeft1.Enabled = !_isBusy;

            _btnBottomLeft2.Visible = true;
            _btnBottomLeft2.Text = "⚡ Auto-Optimize PC";
            _btnBottomLeft2.Variant = AppleButtonVariant.Success;
            _btnBottomLeft2.Enabled = !_isBusy;

            if (pendingCount > 0)
            {
                _btnBottomPrimary.Text = $"✓ Apply & Save ({pendingCount})";
                _btnBottomPrimary.Variant = AppleButtonVariant.Primary;
                _btnBottomPrimary.Enabled = !_isBusy;
            }
            else if (IsEverythingGreen())
            {
                _btnBottomPrimary.Text = "✓ All Set Up";
                _btnBottomPrimary.Variant = AppleButtonVariant.Success;
                _btnBottomPrimary.Enabled = false;
            }
            else
            {
                _btnBottomPrimary.Text = "✦ Auto-Setup Everything";
                _btnBottomPrimary.Variant = AppleButtonVariant.Primary;
                _btnBottomPrimary.Enabled = !_isBusy;
            }
        }
        else if (tab == 1) // Plugins & Hub
        {
            _btnBottomLeft1.Visible = true;
            _btnBottomLeft1.Text = "Open DSH Folder";
            _btnBottomLeft1.Variant = AppleButtonVariant.Secondary;
            _btnBottomLeft1.Enabled = !_isBusy;

            _btnBottomLeft2.Visible = true;
            _btnBottomLeft2.Text = _pluginsSubTabIndex == 1 ? "↻ Refresh Hub" : "Install All 14";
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
        else // Hardware & Logs
        {
            _btnBottomLeft1.Visible = true;
            _btnBottomLeft1.Text = "Rescan Hardware";
            _btnBottomLeft1.Variant = AppleButtonVariant.Secondary;
            _btnBottomLeft1.Enabled = !_isBusy;

            _btnBottomLeft2.Visible = true;
            _btnBottomLeft2.Text = "🚀 Apply 8GB Turbo";
            _btnBottomLeft2.Variant = AppleButtonVariant.Success;
            _btnBottomLeft2.Enabled = !_isBusy;

            _btnBottomPrimary.Text = "⚡ Auto-Optimize This PC";
            _btnBottomPrimary.Variant = AppleButtonVariant.Primary;
            _btnBottomPrimary.Enabled = !_isBusy;
        }
    }

    private async void BtnBottomLeft1_Click(object? sender, EventArgs e)
    {
        if (_isBusy) return;
        switch (_mainTabs.SelectedIndex)
        {
            case 0:
                // Check all official GitHub releases. A newer LIME Hub build downloads
                // and updates itself right away, then restarts.
                await RefreshOnlineReleasesAsync(silent: true);
                await CheckForLimeUpdateAsync(silent: false, autoApplyIfFound: true);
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
                else await InstallAllStarterPluginsAsync();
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
                await RunUltimateAutoSetupAsync();
                break;
            case 1:
                await LaunchOrRestartDshDesktopAsync();
                break;
            case 2:
                OpenSkillEditorDialog(existing: null);
                break;
            case 3:
                if (_dshNeedsRestart && _dshSnap.IsDshInstalled)
                    await LaunchOrRestartDshDesktopAsync();
                else
                    OpenMcpEditorDialog(existing: null);
                break;
            case 4:
                await HandleStrataPrimaryActionAsync();
                break;
            case 5:
                await RunHardwareAutoOptimizeStrataAsync(use8GbTurbo: false);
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
            case 0:
                _statusBanner.ShowMessage(
                    $"LIME Hub Ready • {_hardware.PrimaryGpu.Name} ({_hardware.PrimaryGpu.VramGb:0.#} GB VRAM, {_hardware.TotalRamGb:0.#} GB RAM) • {_dshSnap.InstalledStarterCount}/{_dshSnap.TotalStarterCount} plugins • {_mcpSnap.ActiveCount} MCPs",
                    AppleBadgeTone.Green);
                break;
            case 1:
                _statusBanner.ShowMessage(
                    _pluginsSubTabIndex == 1
                        ? $"DSH Plugin Hub (English Default) • {(_pluginHubLoaded ? $"{_pluginHubEntries.Count:N0} community plugins indexed" : "Connecting to api.dsh-plugin.org…")}"
                        : $"DeepSeek Harness {_dshSnap.DshHostVersion ?? "Not Installed"} • English Default • Toggle freely & press Apply & Save",
                    AppleBadgeTone.Blue);
                break;
            case 2:
                _statusBanner.ShowMessage(
                    $"Skills Hub • {_installedSkills.Count} installed skill{(_installedSkills.Count == 1 ? "" : "s")} • Browse skills.sh or create your own SKILL.md",
                    AppleBadgeTone.Green);
                break;
            case 3:
                _statusBanner.ShowMessage(
                    $"MCP Servers • {_mcpSnap.ActiveCount} active in '{_mcpSnap.Profile}' • Toggle MCPs freely, press Apply & Save to auto-install prerequisites & restart DSH",
                    AppleBadgeTone.Blue);
                break;
            case 4:
                ShowStrataDefaultBanner();
                break;
            default:
                _statusBanner.ShowMessage($"Hardware Tier: {_hardware.TierLabel} • {_hardware.RecommendedPoolWorkers} workers • {_hardware.RecommendedVramReserveMib} MiB reserve", AppleBadgeTone.Blue);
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
        foreach (var cb in _visibleStrataCheckBoxes.Values)
            cb.Enabled = !busy;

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

        bool dshRunningNow = AppInstallerService.IsProcessRunning("DeepSeek Harness");
        if (dshRunningNow != _dshSnap.IsDshRunning)
        {
            _dshSnap.IsDshRunning = dshRunningNow;
            _appsSnap.DshRunning = dshRunningNow;
            if (_mainTabs.SelectedIndex is 0 or 1 or 3 && CountTotalPendingChanges() == 0)
                RebuildActiveMainTab();
            UpdateBottomBar();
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
        BackColor = AppleTheme.Current.WindowBackground,
    };

    private int InnerWidthFor(ScrollableContentPanel host, int estContentH) =>
        estContentH > host.Height
            ? host.Width - SystemInformation.VerticalScrollBarWidth - 4
            : host.Width;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _liveTimer.Dispose();
            _layoutTimer.Dispose();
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
        }
    }
}
