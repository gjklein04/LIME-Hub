using System.Diagnostics;
using System.Drawing.Text;
using System.Text;
using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

public sealed partial class MainForm : Form
{
    private const int FormWidth = 860;
    private const int FormHeight = 776;
    private const int TitleBarHeight = 42;
    private const int SidePad = 18;
    private const int CardWidth = FormWidth - SidePad * 2; // 824

    private readonly StrataService _strataService = new();
    private readonly DshPluginService _dshService = new();
    private readonly DshMcpService _mcpService = new();
    private readonly SkillsHubService _skillsService = new();
    private readonly AppInstallerService _appInstaller = new();
    private readonly UserPreferences _prefs;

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

    // Strata Tweaker state
    private StrataModelConfig? _activeModel;
    private ModelTweakState _workingState = new();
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
    private readonly AppleBadge _titleHardwareBadge;

    // Body & Navigation
    private readonly Panel _bodyPanel;
    private readonly AppleSegmentedControl _mainTabs;
    private readonly Panel _contentHost;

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
        else if (clampedMain == 4) _strataSubTabIndex = Math.Clamp(initialSubTab, 0, 3);

        Text = "LIME Hub — Local AI Model Environment";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(FormWidth, FormHeight);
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
            Size = new Size(FormWidth, TitleBarHeight),
        };
        _titleBar.Paint += TitleBar_Paint;
        _titleBar.MouseDown += TitleBar_MouseDown;

        _winCaption = new WindowsCaptionButtonsControl
        {
            Location = new Point(FormWidth - 92, 0),
            Size = new Size(92, TitleBarHeight - 1),
        };
        _winCaption.MinimizeClicked += (_, _) => WindowState = FormWindowState.Minimized;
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
        };
        _toolTip.SetToolTip(_btnRefresh, "Rescan Strata, DeepSeek Harness, Plugins, Skills, MCP Servers & Hardware");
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
            Size = new Size(FormWidth, FormHeight - TitleBarHeight),
        };
        Controls.Add(_bodyPanel);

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
            RebuildActiveMainTab();
            UpdateBottomBar();
            ShowDefaultBannerForActiveTab();
            if (_mainTabs.SelectedIndex == 1 && _pluginsSubTabIndex == 1 && !_pluginHubLoaded && !_pluginHubLoading)
                await EnsurePluginHubLoadedAsync(forceRefresh: false);
        };
        _bodyPanel.Controls.Add(_mainTabs);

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
            Size = new Size(216, 32),
            Location = new Point(FormWidth - SidePad - 216, 674),
        };
        _btnBottomPrimary.Click += BtnBottomPrimary_Click;
        _bodyPanel.Controls.Add(_btnBottomPrimary);

        // Footer Strip
        _devWatermark = new DevWatermarkControl
        {
            Location = new Point(SidePad + 2, 710),
            Size = new Size(440, 20),
            DevName = _prefs.DevWatermarkName,
            AppVersionText = "v1.0",
        };
        _devWatermark.Click += DevWatermark_Click;
        _toolTip.SetToolTip(_devWatermark, "Click to customize your Dev / GitHub watermark name");
        _bodyPanel.Controls.Add(_devWatermark);

        _lblVersionFooter = new Label
        {
            Location = new Point(FormWidth - SidePad - 340, 710),
            Size = new Size(340, 20),
            TextAlign = ContentAlignment.MiddleRight,
            BackColor = Color.Transparent,
            UseMnemonic = false,
            Text = "Strata + DeepSeek Harness",
        };
        _bodyPanel.Controls.Add(_lblVersionFooter);

        AppleTheme.ThemeChanged += (_, _) => ApplyTheme();

        _liveTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        _liveTimer.Tick += (_, _) => PollLiveEnvironment();
        _liveTimer.Start();

        foreach (var def in DshPluginService.StarterCatalog)
            _selectedPluginPackages.Add(def.PackageName);

        AppendLog("LIME Hub (Local AI Model Environment) initialized.");
        ApplyTheme();
        RefreshAllState(showToast: false, allowAutoSelect: true);

        Shown += async (_, _) =>
        {
            if (!_checkedOnlineReleasesOnce)
            {
                _checkedOnlineReleasesOnce = true;
                await RefreshOnlineReleasesAsync(silent: true);
                if (_mainTabs.SelectedIndex == 1 && _pluginsSubTabIndex == 1 && !_pluginHubLoaded)
                    await EnsurePluginHubLoadedAsync(forceRefresh: false);
            }
        };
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
        if (e.Button == MouseButtons.Left)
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
        _titleHardwareBadge.Location = new Point(_btnTheme.Left - _titleHardwareBadge.Width - 8, 10);

        string sVer = _appsSnap.StrataInstalled ? $"Strata v{_appsSnap.StrataVersion ?? "?"}" : "Strata: Not Installed";
        string dVer = _appsSnap.DshInstalled ? $"DSH v{_appsSnap.DshVersion ?? "?"}" : "DSH: Not Installed";
        _lblVersionFooter.Text = $"{sVer}  •  {dVer}  •  {_mcpSnap.ActiveCount} MCP  •  {_installedSkills.Count} Skills";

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

    private void RebuildActiveMainTab()
    {
        _suppressEvents = true;
        _contentHost.SuspendLayout();
        try
        {
            _activeLogTextBox = null;
            _customPluginInput = null;
            _visibleStrataCheckBoxes.Clear();
            _strataInspectorBox = null;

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
    }

    private void UpdateBottomBar()
    {
        int tab = _mainTabs.SelectedIndex;
        _btnRefresh.Enabled = !_isBusy;

        if (tab == 0) // Setup
        {
            _btnBottomLeft1.Visible = true;
            _btnBottomLeft1.Text = "Check Updates";
            _btnBottomLeft1.Variant = AppleButtonVariant.Secondary;
            _btnBottomLeft1.Enabled = !_isBusy;

            _btnBottomLeft2.Visible = true;
            _btnBottomLeft2.Text = "⚡ Auto-Optimize PC";
            _btnBottomLeft2.Variant = AppleButtonVariant.Success;
            _btnBottomLeft2.Enabled = !_isBusy;

            _btnBottomPrimary.Text = "✦ Auto-Setup Everything";
            _btnBottomPrimary.Variant = AppleButtonVariant.Primary;
            _btnBottomPrimary.Enabled = !_isBusy;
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
                await RefreshOnlineReleasesAsync(silent: false);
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
        switch (_mainTabs.SelectedIndex)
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
        switch (_mainTabs.SelectedIndex)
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
                        ? $"DSH Plugin Hub • {(_pluginHubLoaded ? $"{_pluginHubEntries.Count:N0} community plugins indexed" : "Connecting to api.dsh-plugin.org…")} • 1-Click Install into '{_dshSnap.ActiveProfile}'"
                        : $"DeepSeek Harness {_dshSnap.DshHostVersion ?? "Not Installed"} • Profile '{_dshSnap.ActiveProfile}' • Drag & drop any .zip/.tgz plugin to inject",
                    AppleBadgeTone.Blue);
                break;
            case 2:
                _statusBanner.ShowMessage(
                    $"Skills Hub • {_installedSkills.Count} installed skill{(_installedSkills.Count == 1 ? "" : "s")} • Browse skills.sh or create your own SKILL.md",
                    AppleBadgeTone.Green);
                break;
            case 3:
                _statusBanner.ShowMessage(
                    $"MCP Servers • {_mcpSnap.ActiveCount} active in '{_mcpSnap.Profile}' • Toggle Godot, Unity, Blender, Figma, REA, Roblox Studio, Unreal & Custom MCPs",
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
        using var dlg = new DevNameDialog(_prefs.DevWatermarkName);
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            _prefs.DevWatermarkName = dlg.EnteredName;
            UserPrefsService.Save(_prefs);
            _devWatermark.DevName = _prefs.DevWatermarkName;
            _devWatermark.Invalidate();
            _statusBanner.ShowMessage(
                string.IsNullOrWhiteSpace(_prefs.DevWatermarkName)
                    ? "Cleared developer watermark name."
                    : $"Watermark updated to \"{_prefs.DevWatermarkName}\".",
                AppleBadgeTone.Green);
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
            if (_mainTabs.SelectedIndex is 0 or 1 or 3)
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

    private static ScrollableContentPanel CreateScrollHost(int height) => new()
    {
        Location = new Point(0, 0),
        Size = new Size(CardWidth, height),
        AutoScroll = true,
        BackColor = AppleTheme.Current.WindowBackground,
    };

    private static int InnerWidthFor(ScrollableContentPanel host, int estContentH) =>
        estContentH > host.Height
            ? host.Width - SystemInformation.VerticalScrollBarWidth - 4
            : host.Width;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _liveTimer.Dispose();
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
