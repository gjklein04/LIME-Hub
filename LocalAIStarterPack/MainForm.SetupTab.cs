using System.Drawing.Drawing2D;
using System.Drawing.Text;
using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    private bool _setupShowAdvanced;
    private bool _setupShowOptimizer;

    /// <summary>
    /// Reusable rounded collapsible disclosure bar styled with AppleTheme.Current colors.
    /// Click toggles the section and lets the caller rebuild while preserving scroll position.
    /// </summary>
    private static Control CreateCollapsibleSectionToggle(string title, string subtitle, bool expanded, int width, Action onToggle)
        => new CollapsibleSectionToggleControl(title, subtitle, expanded, onToggle)
        {
            Size = new Size(Math.Max(220, width), 48),
        };

    private sealed class CollapsibleSectionToggleControl : Control
    {
        private readonly string _title;
        private readonly string _subtitle;
        private readonly bool _expanded;
        private readonly Action _onToggle;
        private bool _hovered;
        private bool _pressed;

        public CollapsibleSectionToggleControl(string title, string subtitle, bool expanded, Action onToggle)
        {
            _title = title;
            _subtitle = subtitle;
            _expanded = expanded;
            _onToggle = onToggle;

            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor |
                ControlStyles.Selectable,
                true);

            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Height = 48;
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled)
            {
                _pressed = true;
                Focus();
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_pressed && e.Button == MouseButtons.Left)
            {
                _pressed = false;
                Invalidate();
                if (ClientRectangle.Contains(e.Location) && Enabled)
                    _onToggle();
            }
            base.OnMouseUp(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                e.Handled = true;
                _onToggle();
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            var p = AppleTheme.Current;
            var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);

            Color fill = _pressed
                ? p.ButtonSecondaryPressed
                : (_hovered ? p.RowHover : p.CardBackground);
            Color border = _expanded
                ? AppleTheme.WithAlpha(p.AccentBlue, p.IsDark ? 115 : 95)
                : (_hovered ? p.ButtonSecondaryBorder : p.CardBorder);

            using var path = AppleTheme.RoundedRect(rect, 10f);
            using (var fillBrush = new SolidBrush(fill))
                g.FillPath(fillBrush, path);
            using (var borderPen = new Pen(border, 1f))
                g.DrawPath(borderPen, path);

            // Left disclosure chevron
            string chevron = _expanded ? "−" : "+";
            Color chevColor = _expanded || _hovered ? p.AccentBlue : p.TextSecondary;
            using var chevFont = AppleTheme.MakeFont(10.5f, FontStyle.Bold);
            TextRenderer.DrawText(g, chevron, chevFont, new Rectangle(12, 0, 18, Height), chevColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            // Right subtle action hint
            string hint = _expanded ? "Hide" : "Expand";
            using var hintFont = AppleTheme.MakeFont(7.8f, FontStyle.Bold);
            int hintW = 54;
            TextRenderer.DrawText(g, hint, hintFont, new Rectangle(Width - hintW - 12, 0, hintW, Height),
                _hovered ? p.AccentBlue : p.TextTertiary,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            // Title & muted subtitle
            int textLeft = 34;
            int textW = Math.Max(100, Width - textLeft - hintW - 22);
            using var titleFont = AppleTheme.MakeFont(9.0f, FontStyle.Bold);
            using var subFont = AppleTheme.MakeFont(7.7f, FontStyle.Regular);

            if (string.IsNullOrWhiteSpace(_subtitle))
            {
                TextRenderer.DrawText(g, _title, titleFont, new Rectangle(textLeft, 0, textW, Height), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            else
            {
                TextRenderer.DrawText(g, _title, titleFont, new Rectangle(textLeft, 7, textW, 19), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, _subtitle, subFont, new Rectangle(textLeft, 26, textW, 16), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }

    // ==================== TAB 0: LIME HARNESS SETUP & AUTO-INSTALLER ====================
    private void BuildSetupTab()
    {
        var scroll = CreateScrollHost(_contentHost.Height);
        int estH = 56 + 12 + 82 + 16 + 20 + (58 * 3 + 8) + 14 + 48 + 10 + 48
            + (_setupShowAdvanced ? 420 : 0)
            + (_setupShowOptimizer ? 260 + (_doctorResults is { Count: > 0 } dr ? dr.Count * 48 + 40 : 0) : 0);
        int w = InnerWidthFor(scroll, estH);
        int y = 0;

        bool strataOnline = _strataHost.IsOwnedByLimeHub || _liveTelemetry.StrataApiOnline || _appsSnap.StrataRunning;
        bool dshRunning = _dshHost.IsRunning || _appsSnap.DshRunning;
        var comfyRt = ComfyUiHostService.ResolveRuntime();
        bool comfyInstalled = _appsSnap.ComfyUiInstalled || comfyRt.IsAvailable;
        bool comfyStarting = _comfyHost.IsStarting;
        bool comfyRunning = _comfyHost.IsRunning || _liveTelemetry.ComfyUiOnline || _appsSnap.ComfyUiRunning;
        bool stackInstalled = _appsSnap.StrataInstalled && _appsSnap.DshInstalled;
        bool everythingGreen = IsEverythingGreen();

        // 1. Clean Minimal Page Header + Primary & Secondary Quick Actions
        bool needsModel = stackInstalled && _strataSnap.Models.Count == 0;
        string headerTitle = !stackInstalled ? "Set up local AI" : needsModel ? "Choose a model" : (strataOnline && dshRunning)
            ? LocalizationService.T("header.setup_all_running", "All Systems Running")
            : (strataOnline
                ? LocalizationService.T("header.setup_running", "Running")
                : LocalizationService.T("header.setup_ready", "Local AI Stack"));

        var btnPrimary = new AppleButton
        {
            Text = needsModel ? "Browse models" : stackInstalled ? "Open DSH" : NetworkGuard.OfflineMode ? "Offline settings" : "Start setup",
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 9f,
            FontSizePt = 8.4f,
            Size = new Size(134, 34),
            Location = new Point(w - 134, y + 10),
            Enabled = !_isBusy,
        };
        btnPrimary.Click += async (_, _) =>
        {
            if (needsModel) OpenModelSection(4);
            else if (stackInstalled) await LaunchLocalAiStackAsync();
            else if (NetworkGuard.OfflineMode) OpenAdvancedSettings();
            else
                await RunUltimateAutoSetupAsync();
        };

        bool showAutoSetupSecondary = stackInstalled && !everythingGreen && NetworkGuard.IsOnline;
        var btnSecondary = new AppleButton
        {
            Text = showAutoSetupSecondary ? "Finish setup" : "Check setup",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 9f,
            FontSizePt = 8.4f,
            Size = new Size(128, 34),
            Location = new Point(btnPrimary.Left - 136, y + 10),
            Enabled = !_isBusy,
        };
        btnSecondary.Click += async (_, _) =>
        {
            if (showAutoSetupSecondary)
                await RunUltimateAutoSetupAsync();
            else
                await RunDoctorCheckAsync();
        };

        var pageHeader = new StudioPageHeaderControl
        {
            Location = new Point(0, y),
            Size = new Size(Math.Max(200, btnSecondary.Left - 12), 56),
            Title = headerTitle,
            Subtitle = !stackInstalled ? "Install both services, choose a model, then open Chat."
                    : needsModel ? "Open Models to download and start a local model."
                    : $"{_hardware.PrimaryGpu.Name}  •  {_hardware.PrimaryGpu.VramGb:0.#} GB VRAM  •  {_hardware.TotalRamGb:0.#} GB RAM",
        };
        scroll.Controls.Add(pageHeader);
        scroll.Controls.Add(btnSecondary);
        scroll.Controls.Add(btnPrimary);
        y += 64;

        // 2. Hero 3-Column Telemetry Metric Strip
        _setupHeroMetrics = new HeroMetricStripControl
        {
            Location = new Point(0, y),
            Size = new Size(w, 82),
            Cells = BuildSetupHeroCells(),
            ClickableCells = true,
        };
        _setupHeroMetrics.CellClicked += (_, col) =>
        {
            if (col == 0) _mainTabs.SelectedIndex = 5;
            else if (col == 1) _mainTabs.SelectedIndex = 4;
            else if (col == 2) _mainTabs.SelectedIndex = 1;
        };
        scroll.Controls.Add(_setupHeroMetrics);
        y = _setupHeroMetrics.Bottom + 16;

        // 3. LIME Harness self-update banner (only when an update is available)
        if (_limeUpdate is { } update)
        {
            var updateCard = new AppleCardPanel
            {
                Location = new Point(0, y),
                Size = new Size(w, 58),
                DrawRowDividers = false,
            };
            updateCard.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                using var tf = AppleTheme.MakeFont(9.2f, FontStyle.Bold);
                using var sf = AppleTheme.MakeFont(8.0f, FontStyle.Regular);
                TextRenderer.DrawText(g, $"LIME Harness update available — v{update.Version}", tf, new Rectangle(16, 9, w - 190, 20), AppleTheme.Current.Green,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, $"You have v{AppUpdateService.CurrentVersion}. Setup installs the app, runtimes and adapters together.", sf,
                    new Rectangle(16, 31, w - 190, 18), AppleTheme.Current.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            var btnUpdateNow = new AppleButton
            {
                Text = $"⬆ Update to v{update.Version}",
                Variant = AppleButtonVariant.Success,
                CornerRadius = 8f,
                FontSizePt = 8.2f,
                Size = new Size(158, 30),
                Location = new Point(w - 172, 14),
                Enabled = !_isBusy && NetworkGuard.IsOnline,
            };
            btnUpdateNow.Click += async (_, _) => await RunLimeUpdateAsync();
            updateCard.Controls.Add(btnUpdateNow);
            scroll.Controls.Add(updateCard);
            y = updateCard.Bottom + 10;
        }

        if (_limeUpdate is null && _limeUpdateError is not null && NetworkGuard.IsOnline)
        {
            var updateStatus = new Label
            {
                Text = BuildLimeUpdateStatusLine(),
                Location = new Point(2, y),
                Size = new Size(w - 4, 17),
                AutoSize = false,
                UseMnemonic = false,
                AutoEllipsis = true,
                BackColor = Color.Transparent,
                Font = AppleTheme.MakeFont(7.6f),
                ForeColor = AppleTheme.Current.Orange,
            };
            scroll.Controls.Add(updateStatus);
            y += 19;
        }

        // 4. Clean Background Services (Auto-Managed) Card — ONLY the 3 core services
        var lblCore = CreateSectionLabel("LOCAL SERVICES", 500);
        lblCore.Location = new Point(6, y);
        scroll.Controls.Add(lblCore);
        y += 20;

        const int rowH = 58;
        var coreCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, rowH * 3 + 8),
            DrawRowDividers = true,
            DividerLeftInset = 58,
        };

        // Row 1: Strata Model Engine (Headless 127.0.0.1:47831)
        bool strataUpdateAvail = _appsSnap.StrataInstalled && _appsSnap.StrataLatest is not null &&
                                 !string.Equals(_appsSnap.StrataVersion, _appsSnap.StrataLatest.Version, StringComparison.OrdinalIgnoreCase);
        var rowStrata = new AppleSetupRow
        {
            Location = new Point(0, 4),
            Size = new Size(w, rowH),
            Glyph = "⚡",
            GlyphColor = AppleTheme.Current.InfoBlue,
            Title = "Strata · model engine",
            Subtitle = _appsSnap.StrataInstalled
                ? $"Headless 127.0.0.1:47831  •  v{_appsSnap.StrataVersion ?? "?"}  •  {_strataSnap.Models.Count} local model{(_strataSnap.Models.Count == 1 ? "" : "s")} ready"
                : "Runs language models on this PC.",
            BadgeText = !_appsSnap.StrataInstalled
                ? "Missing"
                : (strataOnline
                    ? "Running"
                    : (strataUpdateAvail ? $"Update v{_appsSnap.StrataLatest!.Version}" : "Stopped")),
            BadgeTone = !_appsSnap.StrataInstalled
                ? AppleBadgeTone.Orange
                : (strataOnline ? AppleBadgeTone.Green : (strataUpdateAvail ? AppleBadgeTone.Blue : AppleBadgeTone.Neutral)),
            ShowBadgeDot = true,
        };
        rowStrata.ConfigureButtons(
            primaryText: !_appsSnap.StrataInstalled ? "Install" : (strataOnline ? "Restart" : "Start"),
            primaryVariant: !_appsSnap.StrataInstalled || !strataOnline ? AppleButtonVariant.Primary : AppleButtonVariant.Secondary,
            primaryEnabled: !_isBusy && (_appsSnap.StrataInstalled || NetworkGuard.IsOnline),
            secondaryText: _appsSnap.StrataInstalled ? (strataUpdateAvail ? "Update" : "Models") : null,
            secondaryEnabled: !_isBusy);
        rowStrata.PrimaryClicked += async (_, _) =>
        {
            if (!_appsSnap.StrataInstalled)
                await InstallOrUpdateStrataAsync();
            else
                await ExecuteRestartOnlyAsync();
        };
        rowStrata.SecondaryClicked += async (_, _) =>
        {
            if (strataUpdateAvail)
                await InstallOrUpdateStrataAsync();
            else
            {
                _strataSubTabIndex = 4;
                _mainTabs.SelectedIndex = 4;
            }
        };
        coreCard.Controls.Add(rowStrata);

        // Row 2: DeepSeek Harness (DeepSeek Harness)
        bool dshUpdateAvail = _appsSnap.DshInstalled && _appsSnap.DshLatest is not null &&
                              !string.Equals(_appsSnap.DshVersion, _appsSnap.DshLatest.Version, StringComparison.OrdinalIgnoreCase);
        int currentIncompat = _dshSnap.IncompatibleInstalledCount;
        var latestIncompat = dshUpdateAvail
            ? DshPluginService.FindIncompatiblePluginsForDshVersion(_dshSnap, _appsSnap.DshLatest?.Version)
            : [];

        string dshSub;
        if (!_appsSnap.DshInstalled)
            dshSub = "Powers LIME Chat and its plugins.";
        else if (currentIncompat > 0)
            dshSub = $"Headless with plugins (v{_appsSnap.DshVersion ?? "?"})  •  {currentIncompat} plugin{(currentIncompat == 1 ? "" : "s")} incompatible — switch version in Advanced";
        else if (latestIncompat.Count > 0)
            dshSub = $"Headless with {_dshSnap.InstalledStarterCount} plugins (v{_appsSnap.DshVersion ?? "?"})  •  {latestIncompat.Count} plugin{(latestIncompat.Count == 1 ? "" : "s")} may not match v{_appsSnap.DshLatest!.Version}";
        else
            dshSub = $"Headless with {_dshSnap.InstalledStarterCount} starter plugins  •  v{_appsSnap.DshVersion ?? "?"}  •  profile '{_dshSnap.ActiveProfile}'";

        var rowDsh = new AppleSetupRow
        {
            Location = new Point(0, 4 + rowH),
            Size = new Size(w, rowH),
            Glyph = "❖",
            GlyphColor = AppleTheme.Current.Purple,
            Title = "Chat · DeepSeek Harness",
            Subtitle = dshSub,
            BadgeText = !_appsSnap.DshInstalled
                ? "Missing"
                : (currentIncompat > 0
                    ? $"{currentIncompat} Compat"
                    : (dshRunning ? "Running" : (dshUpdateAvail ? $"New v{_appsSnap.DshLatest!.Version}" : "Ready"))),
            BadgeTone = !_appsSnap.DshInstalled || currentIncompat > 0
                ? AppleBadgeTone.Orange
                : (dshRunning ? AppleBadgeTone.Green : (dshUpdateAvail ? AppleBadgeTone.Blue : AppleBadgeTone.Neutral)),
            ShowBadgeDot = true,
        };
        rowDsh.ConfigureButtons(
            primaryText: !_appsSnap.DshInstalled ? "Install" : "Open DSH",
            primaryVariant: !_appsSnap.DshInstalled || !dshRunning ? AppleButtonVariant.Primary : AppleButtonVariant.Success,
            primaryEnabled: !_isBusy && (_appsSnap.DshInstalled || NetworkGuard.IsOnline),
            secondaryText: _appsSnap.DshInstalled ? (dshRunning ? "Reload" : (dshUpdateAvail ? "Update" : "Versions ▾")) : null,
            secondaryEnabled: !_isBusy);
        rowDsh.PrimaryClicked += async (_, _) =>
        {
            if (!_appsSnap.DshInstalled)
                await InstallOrUpdateDshAsync();
            else
                await LaunchLocalAiStackAsync();
        };
        rowDsh.SecondaryClicked += async (_, _) =>
        {
            if (dshRunning)
                await RestartEmbeddedDshAndReloadChatAsync();
            else if (dshUpdateAvail)
                await InstallOrUpdateDshAsync();
            else
                await ShowDshVersionMenuAsync(rowDsh);
        };
        coreCard.Controls.Add(rowDsh);

        // Row 3: ComfyUI Backend (Headless Image & 3D)
        string comfyPortLabel = (_comfyHost.CurrentUrl ?? _liveTelemetry.ComfyUiUrl)?.Contains("8188") == true ? ":8188" : ":8000";
        var rowComfy = new AppleSetupRow
        {
            Location = new Point(0, 4 + rowH * 2),
            Size = new Size(w, rowH),
            Glyph = "◆",
            GlyphColor = AppleTheme.Current.InfoBlue,
            Title = "ComfyUI · images and 3D",
            Subtitle = !comfyInstalled
                ? "Optional — headless 127.0.0.1:8000 backend for offline FLUX images & Text-to-3D (zero window)"
                : (comfyStarting
                    ? "Starting headless ComfyUI on 127.0.0.1:8000 in the background…"
                    : (comfyRunning
                        ? $"Headless 127.0.0.1{comfyPortLabel}  •  {(comfyRt.SupportsHeadless ? "Managed silently by LIME Harness" : "Online")}  •  {(_appsSnap.ComfyTextTo3DReady ? "3D Pack Ready" : "Image Ready")}"
                        : $"Headless 127.0.0.1:8000  •  v{_appsSnap.ComfyUiVersion ?? "installed"}  •  {(_prefs.AutoStartComfyUi ? "Auto-starts with stack" : "Manual start")}")),
            BadgeText = !comfyInstalled
                ? "Optional"
                : (comfyStarting ? "Starting…" : (comfyRunning ? $"Headless {comfyPortLabel}" : "Stopped")),
            BadgeTone = !comfyInstalled
                ? AppleBadgeTone.Neutral
                : (comfyStarting ? AppleBadgeTone.Blue : (comfyRunning ? AppleBadgeTone.Green : AppleBadgeTone.Neutral)),
            ShowBadgeDot = comfyInstalled,
        };
        rowComfy.ConfigureButtons(
            primaryText: !comfyInstalled ? "Install" : (comfyStarting ? "Starting…" : (comfyRunning ? "Restart" : "Start")),
            primaryVariant: !comfyInstalled ? AppleButtonVariant.Secondary : (comfyRunning ? AppleButtonVariant.Secondary : AppleButtonVariant.Primary),
            primaryEnabled: !_isBusy && !comfyStarting && (comfyInstalled || NetworkGuard.IsOnline),
            secondaryText: comfyRunning && _comfyHost.IsOwnedByLimeHub ? "Stop" : null,
            secondaryEnabled: !_isBusy && !comfyStarting);
        rowComfy.PrimaryClicked += async (_, _) =>
        {
            if (!comfyInstalled)
                await InstallOrUpdateComfyUiAsync();
            else
                await LaunchOrRestartComfyUiWithUiAsync();
        };
        rowComfy.SecondaryClicked += async (_, _) =>
        {
            if (_isBusy) return;
            SetBusy(true, "Stopping headless ComfyUI backend…", indeterminate: true);
            try
            {
                await _comfyHost.StopAsync(AppendLog);
                RefreshAllState(showToast: false, allowAutoSelect: false);
                _statusBanner.ShowMessage("Stopped headless ComfyUI backend.", AppleBadgeTone.Neutral);
            }
            finally
            {
                SetBusy(false);
            }
        };
        coreCard.Controls.Add(rowComfy);

        scroll.Controls.Add(coreCard);
        y = coreCard.Bottom + 14;

        // 5. Collapsible Drawer 1: Profiles & add-ons
        string activeProf = string.IsNullOrWhiteSpace(_prefs.ActiveSetupProfile) ? "default" : _prefs.ActiveSetupProfile;
        string activeProfDisplay = activeProf.Equals("max-speed", StringComparison.OrdinalIgnoreCase)
            ? "Max Speed"
            : (activeProf.Equals("default", StringComparison.OrdinalIgnoreCase) ? "Default" : activeProf);

        var advToggle = CreateCollapsibleSectionToggle(
            "Profiles & add-ons",
            $"Profile: {activeProfDisplay}  •  Bridge, Starter Pack ({_dshSnap.InstalledStarterCount}/{_dshSnap.TotalStarterCount}), MCP ({_mcpSnap.ActiveCount}), Skills ({_installedSkills.Count}) & 3D Pack",
            _setupShowAdvanced,
            w,
            () =>
            {
                _setupShowAdvanced = !_setupShowAdvanced;
                RebuildActiveMainTab();
            });
        advToggle.Location = new Point(0, y);
        scroll.Controls.Add(advToggle);
        y = advToggle.Bottom + 10;

        if (_setupShowAdvanced)
        {
            // Profile Selector & Creator Card
            bool isBuiltIn = activeProf.Equals("default", StringComparison.OrdinalIgnoreCase) ||
                             activeProf.Equals("max-speed", StringComparison.OrdinalIgnoreCase);

            var profileOptions = new List<(string Value, string Display)>
            {
                ("default", "Default"),
                ("max-speed", "Max Speed"),
            };
            foreach (var key in _prefs.AppProfiles.Keys
                .Where(k => !k.Equals("default", StringComparison.OrdinalIgnoreCase) &&
                            !k.Equals("max-speed", StringComparison.OrdinalIgnoreCase) &&
                            !k.Equals("desktop", StringComparison.OrdinalIgnoreCase))
                .OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
            {
                profileOptions.Add((key, key));
            }

            var profileCard = new AppleCardPanel
            {
                Location = new Point(0, y),
                Size = new Size(w, 60),
                DrawRowDividers = false,
            };

            int rightCursor = w - 14;
            if (!isBuiltIn)
            {
                var btnDelProfile = new AppleButton
                {
                    Text = "✕",
                    Variant = AppleButtonVariant.Danger,
                    CornerRadius = 8f,
                    FontSizePt = 8.4f,
                    Size = new Size(30, 28),
                    Location = new Point(rightCursor - 30, 16),
                    Enabled = !_isBusy,
                };
                btnDelProfile.Click += (_, _) => DeleteCustomSetupProfile(activeProf);
                profileCard.Controls.Add(btnDelProfile);
                rightCursor = btnDelProfile.Left - 6;
            }

            var btnNewSetupProfile = new AppleButton
            {
                Text = "+ New Profile",
                Variant = AppleButtonVariant.Secondary,
                CornerRadius = 8.5f,
                FontSizePt = 8.0f,
                Size = new Size(106, 28),
                Location = new Point(rightCursor - 106, 16),
                Enabled = !_isBusy,
            };
            btnNewSetupProfile.Click += (_, _) => OpenCreateCustomSetupProfileDialog();
            profileCard.Controls.Add(btnNewSetupProfile);
            rightCursor = btnNewSetupProfile.Left - 8;

            if (activeProf.Equals("default", StringComparison.OrdinalIgnoreCase))
            {
                var reset = new AppleButton
                {
                    Text = "Reset defaults",
                    Variant = AppleButtonVariant.Secondary,
                    Size = new Size(112, 28),
                    Location = new Point(rightCursor - 112, 16),
                    Enabled = !_isBusy,
                };
                reset.Click += async (_, _) => await SwitchSetupProfileByKeyAsync("default");
                profileCard.Controls.Add(reset);
                rightCursor = reset.Left - 8;
            }

            var pillSetupProfile = new AppleOptionPill
            {
                LabelPrefix = "Profile",
                SelectedValue = activeProf,
                Options = profileOptions.ToArray(),
                Enabled = !_isBusy,
            };
            pillSetupProfile.Location = new Point(rightCursor - pillSetupProfile.Width, 17);
            pillSetupProfile.ValueSelected += async (_, val) =>
            {
                if (val.Equals(activeProf, StringComparison.OrdinalIgnoreCase)) return;
                await SwitchSetupProfileByKeyAsync(val);
            };
            profileCard.Controls.Add(pillSetupProfile);

            profileCard.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                var p = AppleTheme.Current;
                int maxW = Math.Max(140, pillSetupProfile.Left - 24);
                using var tf = AppleTheme.MakeFont(9.4f, FontStyle.Bold);
                using var sf = AppleTheme.MakeFont(8.0f, FontStyle.Regular);
                TextRenderer.DrawText(g, "Profile", tf, new Rectangle(16, 9, maxW, 20), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                string desc = activeProf.Equals("max-speed", StringComparison.OrdinalIgnoreCase)
                    ? "Max Speed — Strata Max Speed, DSH Minimal context & speed-safe plugins only."
                    : (activeProf.Equals("default", StringComparison.OrdinalIgnoreCase)
                        ? "Stock Strata settings and standard DSH mode."
                        : $"Custom profile '{activeProf}' — stores its own Strata tweaks, plugins & DSH context.");
                TextRenderer.DrawText(g, desc, sf, new Rectangle(16, 31, maxW, 18), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            scroll.Controls.Add(profileCard);
            y = profileCard.Bottom + 10;

            // Safety disclaimer for community content
            var safety = CreateSafetyLabel();
            safety.Location = new Point(2, y);
            safety.Size = new Size(w - 4, 17);
            scroll.Controls.Add(safety);
            y += 22;

            // Add-ons, Bridge & Runtime Tools Card
            var advCard = new AppleCardPanel
            {
                Location = new Point(0, y),
                Size = new Size(w, rowH * 5 + 8),
                DrawRowDividers = true,
                DividerLeftInset = 58,
            };

            // Adv Row 1: Strata <-> DeepSeek Harness Local Bridge
            var rowBridge = new AppleSetupRow
            {
                Location = new Point(0, 4),
                Size = new Size(w, rowH),
                Glyph = "⇄",
                GlyphColor = AppleTheme.Current.Green,
                Title = "Strata ↔ DeepSeek Harness Local Bridge",
                Subtitle = _appsSnap.StrataBridgeConfigured
                    ? $"Wired to {AppInstallerService.StrataLocalBaseUrl} ({_appsSnap.StrataBridgeModelCount} model entries in cordis.patch.yml)"
                    : "Connects DeepSeek Harness directly to Strata's local OpenAI API (127.0.0.1:47831)",
                BadgeText = _appsSnap.StrataBridgeConfigured ? "Connected" : "Not Wired",
                BadgeTone = _appsSnap.StrataBridgeConfigured ? AppleBadgeTone.Green : AppleBadgeTone.Orange,
                ShowBadgeDot = true,
            };
            rowBridge.ConfigureButtons(
                primaryText: _appsSnap.StrataBridgeConfigured ? "Sync Models" : "Connect Now",
                primaryVariant: _appsSnap.StrataBridgeConfigured ? AppleButtonVariant.Secondary : AppleButtonVariant.Success,
                primaryEnabled: !_isBusy);
            rowBridge.PrimaryClicked += (_, _) =>
            {
                var res = _appInstaller.EnsureStrataDshBridge(_prefs.PreferredDshProfile, _strataSnap.Models, AppendLog);
                RefreshAllState(showToast: false, allowAutoSelect: false);
                _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
            };
            advCard.Controls.Add(rowBridge);

            // Adv Row 2: Starter Pack + DSH Plugin Hub
            bool allPluginsInstalled = _dshSnap.InstalledStarterCount >= _dshSnap.TotalStarterCount && _dshSnap.TotalStarterCount > 0;
            var rowPack = new AppleSetupRow
            {
                Location = new Point(0, 4 + rowH),
                Size = new Size(w, rowH),
                Glyph = "✦",
                GlyphColor = AppleTheme.Current.Orange,
                Title = $"DSH Starter Pack ({_dshSnap.TotalStarterCount}) & Live Plugin Hub",
                Subtitle = "LIME Style UI, Save Token, Context, Ops, Better Sidebar, Free Search, Rewind, Skills, Fastsh + 7,900+ Hub plugins",
                BadgeText = $"{_dshSnap.InstalledStarterCount} / {_dshSnap.TotalStarterCount} Active",
                BadgeTone = allPluginsInstalled ? AppleBadgeTone.Green : AppleBadgeTone.Orange,
                ShowBadgeDot = true,
            };
            rowPack.ConfigureButtons(
                primaryText: allPluginsInstalled ? "Plugin Hub" : "Enable All",
                primaryVariant: allPluginsInstalled ? AppleButtonVariant.Secondary : AppleButtonVariant.Success,
                primaryEnabled: !_isBusy && _dshSnap.IsDshInstalled,
                secondaryText: "Manage",
                secondaryEnabled: !_isBusy);
            rowPack.PrimaryClicked += async (_, _) =>
            {
                if (allPluginsInstalled)
                {
                    _pluginsSubTabIndex = 1;
                    _mainTabs.SelectedIndex = 1;
                }
                else
                {
                    await InstallAllStarterPluginsAsync();
                }
            };
            rowPack.SecondaryClicked += (_, _) => { _pluginsSubTabIndex = 0; _mainTabs.SelectedIndex = 1; };
            advCard.Controls.Add(rowPack);

            // Adv Row 3: MCP Servers & Skills Hub
            var rowMcpSkills = new AppleSetupRow
            {
                Location = new Point(0, 4 + rowH * 2),
                Size = new Size(w, rowH),
                Glyph = "⬡",
                GlyphColor = AppleTheme.Current.Green,
                Title = "MCP Servers & Skills Hub",
                Subtitle = "1-click MCP toggles for Godot, Unity, Blender, Figma, REA, Roblox Studio, Unreal + Skills.sh installer & creator",
                BadgeText = $"{_mcpSnap.ActiveCount} MCP • {_installedSkills.Count} Skills",
                BadgeTone = (_mcpSnap.ActiveCount > 0 || _installedSkills.Count > 0) ? AppleBadgeTone.Green : AppleBadgeTone.Blue,
                ShowBadgeDot = true,
            };
            rowMcpSkills.ConfigureButtons(
                primaryText: "MCP Servers",
                primaryVariant: AppleButtonVariant.Secondary,
                primaryEnabled: !_isBusy,
                secondaryText: "Skills Hub",
                secondaryEnabled: !_isBusy);
            rowMcpSkills.PrimaryClicked += (_, _) => _mainTabs.SelectedIndex = 3;
            rowMcpSkills.SecondaryClicked += (_, _) => _mainTabs.SelectedIndex = 2;
            advCard.Controls.Add(rowMcpSkills);

            // Adv Row 4: ComfyUI Offline 3D Pack (FLUX + Hunyuan3D / TRELLIS.2 PBR + DSH Bridge)
            var comfyBridgePlugin = _dshSnap.Plugins.FirstOrDefault(p => p.PackageName.Equals("dsh-comfyui-bridge", StringComparison.OrdinalIgnoreCase));
            bool comfyBridgeActive = comfyBridgePlugin is { IsInstalled: true, IsEnabled: true };
            bool comfyFull3DReady = comfyInstalled && _appsSnap.ComfyTextTo3DReady && comfyBridgeActive;
            string comfyModelStatus = _appsSnap.ComfyTextTo3DReady
                ? (_appsSnap.ComfyHasTrellis2
                    ? "Offline 3D Ready (FLUX + TRELLIS.2 PBR" + (_appsSnap.ComfyHasHunyuan3D ? " + Hunyuan3D 2.1)" : ")")
                    : "Offline Text-to-3D Ready (FLUX + Hunyuan3D 2.1)")
                : (_appsSnap.ComfyHasTrellis2
                    ? "TRELLIS.2 PBR ✓  •  Click Setup 3D Pack to add FLUX Schnell"
                    : (_appsSnap.ComfyHasHunyuan3D
                        ? "Hunyuan3D 2.1 ✓  •  Click Setup 3D Pack to add FLUX Schnell"
                        : "Click Setup 3D Pack for 100% offline Text-to-3D (zero login)"));

            var rowComfyPack = new AppleSetupRow
            {
                Location = new Point(0, 4 + rowH * 3),
                Size = new Size(w, rowH),
                Glyph = "🧊",
                GlyphColor = AppleTheme.Current.InfoBlue,
                Title = "ComfyUI 3D Pack & Autonomous Bridge",
                Subtitle = $"{comfyModelStatus}  •  DSH Bridge: {(comfyBridgeActive ? "Active" : "Off")}",
                BadgeText = comfyFull3DReady ? "3D Ready" : (comfyBridgeActive ? "Bridge Ready" : "Optional"),
                BadgeTone = comfyFull3DReady ? AppleBadgeTone.Green : (comfyBridgeActive ? AppleBadgeTone.Blue : AppleBadgeTone.Neutral),
                ShowBadgeDot = comfyFull3DReady || comfyBridgeActive,
            };
            rowComfyPack.ConfigureButtons(
                primaryText: comfyFull3DReady ? "Reinstall" : "Setup 3D Pack",
                primaryVariant: comfyFull3DReady ? AppleButtonVariant.Secondary : AppleButtonVariant.Success,
                primaryEnabled: !_isBusy,
                secondaryText: _appsSnap.ComfyHasTrellis2 ? (comfyBridgeActive ? null : "Bridge") : "TRELLIS.2",
                secondaryEnabled: !_isBusy);
            rowComfyPack.PrimaryClicked += async (_, _) =>
            {
                if (!comfyFull3DReady)
                    await SetupFullOfflineTextTo3DPackAsync();
                else
                    await InstallOrUpdateComfyUiAsync();
            };
            rowComfyPack.SecondaryClicked += async (_, _) =>
            {
                if (_appsSnap.ComfyHasTrellis2 && !comfyBridgeActive)
                    await InstallComfyUiBridgePluginAsync();
                else
                    await InstallTrellis2WithUiAsync();
            };
            advCard.Controls.Add(rowComfyPack);

            // Adv Row 5: Runtime Versions & Reinstall (Strata / DeepSeek Harness)
            var rowRuntimes = new AppleSetupRow
            {
                Location = new Point(0, 4 + rowH * 4),
                Size = new Size(w, rowH),
                Glyph = "⚙",
                GlyphColor = AppleTheme.Current.Purple,
                Title = "Runtime Versions & Reinstall",
                Subtitle = $"Strata v{_appsSnap.StrataVersion ?? "—"}  •  DeepSeek Harness v{_appsSnap.DshVersion ?? "—"}  •  Downgrade, switch DSH builds, or reinstall Strata",
                BadgeText = (strataUpdateAvail || dshUpdateAvail) ? "Update Ready" : "Up to Date",
                BadgeTone = (strataUpdateAvail || dshUpdateAvail) ? AppleBadgeTone.Blue : AppleBadgeTone.Green,
                ShowBadgeDot = strataUpdateAvail || dshUpdateAvail,
            };
            rowRuntimes.ConfigureButtons(
                primaryText: _appsSnap.DshInstalled ? "Versions ▾" : "Install DSH",
                primaryVariant: AppleButtonVariant.Secondary,
                primaryEnabled: !_isBusy,
                secondaryText: strataUpdateAvail ? "Update" : "Reinstall",
                secondaryEnabled: !_isBusy);
            rowRuntimes.PrimaryClicked += async (_, _) =>
            {
                if (_appsSnap.DshInstalled)
                    await ShowDshVersionMenuAsync(rowRuntimes);
                else
                    await InstallOrUpdateDshAsync();
            };
            rowRuntimes.SecondaryClicked += async (_, _) => await InstallOrUpdateStrataAsync();
            advCard.Controls.Add(rowRuntimes);

            scroll.Controls.Add(advCard);
            y = advCard.Bottom + 12;
        }

        // 6. Collapsible Drawer 2: Performance & diagnostics
        string optSub = _doctorResults is { Count: > 0 } docChecks
            ? $"Detected: {_hardware.TierLabel}  •  Stack Doctor: {docChecks.Count(x => x.Severity != DoctorSeverity.Ok)} issue(s) across {docChecks.Count} checks"
            : $"Detected: {_hardware.TierLabel}  •  1-click GPU tuning presets & Stack Doctor diagnostics";

        var optToggle = CreateCollapsibleSectionToggle(
            "Performance & diagnostics",
            optSub,
            _setupShowOptimizer,
            w,
            () =>
            {
                _setupShowOptimizer = !_setupShowOptimizer;
                RebuildActiveMainTab();
            });
        optToggle.Location = new Point(0, y);
        scroll.Controls.Add(optToggle);
        y = optToggle.Bottom + 10;

        if (_setupShowOptimizer)
        {
            var lblOpt = CreateSectionLabel("SMART STRATA HARDWARE AUTO-OPTIMIZER", Math.Max(180, w - 406));
            lblOpt.Location = new Point(6, y);
            scroll.Controls.Add(lblOpt);

            var btnOptimizeNow = new AppleButton
            {
                Text = "⚡ Auto-Optimize for This PC",
                Variant = AppleButtonVariant.Success,
                CornerRadius = 7f,
                FontSizePt = 7.9f,
                Size = new Size(184, 24),
                Location = new Point(w - 184, y - 3),
                Enabled = !_isBusy,
            };
            btnOptimizeNow.Click += async (_, _) => await RunHardwareAutoOptimizeStrataAsync(use8GbTurbo: false);
            scroll.Controls.Add(btnOptimizeNow);

            var btn8GbTurbo = new AppleButton
            {
                Text = "🚀 Auto-Optimize for Small Cards",
                Variant = AppleButtonVariant.Secondary,
                CornerRadius = 7f,
                FontSizePt = 7.9f,
                Size = new Size(210, 24),
                Location = new Point(btnOptimizeNow.Left - 216, y - 3),
                Enabled = !_isBusy,
            };
            btn8GbTurbo.Click += async (_, _) => await RunHardwareAutoOptimizeStrataAsync(use8GbTurbo: true);
            scroll.Controls.Add(btn8GbTurbo);
            y += 24;

            var optCard = new AppleCardPanel
            {
                Location = new Point(0, y),
                Size = new Size(w, 168),
                DrawRowDividers = false,
            };
            optCard.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                var p = AppleTheme.Current;

                using var tf = AppleTheme.MakeFont(9.3f, FontStyle.Bold);
                using var bf = AppleTheme.MakeFont(8.1f, FontStyle.Regular);
                using var mf = AppleTheme.MakeFont(8.1f, FontStyle.Bold);

                TextRenderer.DrawText(g, $"Detected Profile: {_hardware.TierLabel}", tf, new Rectangle(14, 10, w - 28, 20), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, $"Best Models for Your PC: {_hardware.RecommendedModelsSummary}", bf, new Rectangle(14, 32, w - 28, 18), p.InfoBlue,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                string tuningLine1 = $"• VRAM Reserve: {_hardware.RecommendedVramReserveMib} MiB   • CPU Pool Workers: {_hardware.RecommendedPoolWorkers}   • KV Cache: int8 ({_hardware.RecommendedKvResident:N0} resident / {_hardware.RecommendedMaxContext:N0} max)";
                string tuningLine2 = $"• PLE Table: {(_hardware.RecommendPleIoRam ? "Locked in RAM (--ple-io ram)" : "Memory-Mapped (safe <32 GB RAM)")}   • Tail Skip Rank: {_hardware.RecommendedTailSkipRank}   • Route Prior: {(_hardware.RecommendRoutePrior ? "ON (1.5)" : "OFF (Full Accuracy)")}";
                string tuningLine3 = $"• Speed & Reliability: Async Swaps, Adaptive Fetch, KV Grow, Coupled Draft, 4-bit MTP, Loop Recovery, Prevent Sleep, Agent Compaction Cache";

                TextRenderer.DrawText(g, tuningLine1, bf, new Rectangle(14, 58, w - 28, 18), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, tuningLine2, bf, new Rectangle(14, 79, w - 28, 18), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, tuningLine3, bf, new Rectangle(14, 100, w - 28, 18), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                string actionHint = _strataSnap.Models.Count > 0
                    ? $"Applies safely with .bak backups to all {_strataSnap.Models.Count} installed Strata model{(_strataSnap.Models.Count == 1 ? "" : "s")} + pre-saves optimal presets for all 9 catalog families."
                    : "Pre-saves optimal hardware presets for all 9 Strata model families — auto-applies once you download a model in Strata!";
                TextRenderer.DrawText(g, actionHint, mf, new Rectangle(14, 130, w - 28, 24), p.Green,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            scroll.Controls.Add(optCard);
            y = optCard.Bottom + 12;

            // Stack Doctor Diagnostics Header + Results
            var lblDoc = CreateSectionLabel("STACK DOCTOR DIAGNOSTICS", Math.Max(180, w - 150));
            lblDoc.Location = new Point(6, y);
            scroll.Controls.Add(lblDoc);

            var btnRunDoc = new AppleButton
            {
                Text = "🩺 Run Stack Doctor",
                Variant = AppleButtonVariant.Secondary,
                CornerRadius = 7f,
                FontSizePt = 7.9f,
                Size = new Size(138, 24),
                Location = new Point(w - 138, y - 3),
                Enabled = !_isBusy,
            };
            btnRunDoc.Click += async (_, _) => await RunDoctorCheckAsync();
            scroll.Controls.Add(btnRunDoc);
            y += 24;

            if (_doctorResults is { Count: > 0 } checks)
            {
                int dRowH = 48;
                var docCard = new AppleCardPanel
                {
                    Location = new Point(0, y),
                    Size = new Size(w, checks.Count * dRowH + 8),
                    DrawRowDividers = true,
                    DividerLeftInset = 14,
                };

                int dy = 4;
                foreach (var item in checks)
                {
                    var captured = item;
                    var row = new Panel { Location = new Point(0, dy), Size = new Size(w, dRowH), BackColor = Color.Transparent };
                    int rightLim = w - 14;
                    if (!string.IsNullOrEmpty(item.FixActionId) && !string.IsNullOrEmpty(item.FixButtonLabel))
                    {
                        var btnFix = new AppleButton
                        {
                            Text = item.FixButtonLabel,
                            Variant = item.Severity == DoctorSeverity.Error ? AppleButtonVariant.Primary : AppleButtonVariant.Secondary,
                            CornerRadius = 7f,
                            FontSizePt = 7.7f,
                            Size = new Size(116, 26),
                            Location = new Point(w - 130, 11),
                            Enabled = !_isBusy,
                        };
                        btnFix.Click += async (_, _) => await ExecuteDoctorFixAsync(captured.FixActionId!);
                        row.Controls.Add(btnFix);
                        rightLim = btnFix.Left - 10;
                    }

                    row.Paint += (_, pe) =>
                    {
                        var g = pe.Graphics;
                        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                        var pal = AppleTheme.Current;
                        var (icon, col) = captured.Severity switch
                        {
                            DoctorSeverity.Ok => (VectorIconKind.CheckCircle, pal.Green),
                            DoctorSeverity.Warning => (VectorIconKind.AlertTriangle, pal.Orange),
                            _ => (VectorIconKind.AlertTriangle, pal.Red),
                        };
                        VectorIcons.Draw(g, icon, new RectangleF(14, 16, 16, 16), col, 1.65f);
                        using var tf = AppleTheme.MakeFont(8.5f, FontStyle.Bold);
                        using var sf = AppleTheme.MakeFont(7.6f, FontStyle.Regular);
                        int tw = Math.Max(80, rightLim - 40);
                        TextRenderer.DrawText(g, captured.Title, tf, new Rectangle(38, 6, tw, 18), pal.TextPrimary,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                        TextRenderer.DrawText(g, captured.Detail, sf, new Rectangle(38, 25, tw, 16), pal.TextSecondary,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    };

                    docCard.Controls.Add(row);
                    dy += dRowH;
                }
                scroll.Controls.Add(docCard);
            }
            else
            {
                var docHintCard = new AppleCardPanel
                {
                    Location = new Point(0, y),
                    Size = new Size(w, 46),
                    DrawRowDividers = false,
                };
                docHintCard.Paint += (_, pe) =>
                {
                    var g = pe.Graphics;
                    g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                    using var sf = AppleTheme.MakeFont(8.1f, FontStyle.Regular);
                    TextRenderer.DrawText(g, "Click 'Run Stack Doctor' to verify Strata, DSH bridge, plugins, MCP runtimes, and backup hygiene.",
                        sf, new Rectangle(16, 0, w - 32, 46), AppleTheme.Current.TextSecondary,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                };
                scroll.Controls.Add(docHintCard);
            }
        }

        _contentHost.Controls.Add(scroll);
    }

    // ==================== v2.0 LAUNCH STACK, DOCTOR & PROFILE SHARING ====================
    private async Task LaunchLocalAiStackAsync()
    {
        if (_isBusy) return;
        await OpenHarnessAsync();
    }

    private async Task RunDoctorCheckAsync()
    {
        if (_isBusy) return;
        SetBusy(true, "Running Local AI Stack Doctor diagnostics…", indeterminate: true);
        try
        {
            _doctorResults = await LimeDoctorService.RunDiagnosticsAsync(_appsSnap, _dshSnap, _mcpSnap, _strataSnap);
            _setupShowOptimizer = true;
            int issues = _doctorResults.Count(x => x.Severity != DoctorSeverity.Ok);
            RebuildActiveMainTab();
            _statusBanner.ShowMessage(
                issues == 0
                    ? $"Stack Doctor: All {_doctorResults.Count} checks passed cleanly!"
                    : $"Stack Doctor found {issues} item{(issues == 1 ? "" : "s")} needing attention — see auto-fix buttons below.",
                issues == 0 ? AppleBadgeTone.Green : AppleBadgeTone.Orange);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task ExecuteDoctorFixAsync(string fixId)
    {
        switch (fixId)
        {
            case "install_strata":
                await InstallOrUpdateStrataAsync();
                break;
            case "launch_strata":
                await ExecuteRestartOnlyAsync();
                break;
            case "fix_bridge":
                var bRes = _appInstaller.EnsureStrataDshBridge(_prefs.PreferredDshProfile, _strataSnap.Models, AppendLog);
                RefreshAllState(showToast: false, allowAutoSelect: false);
                _statusBanner.ShowMessage(bRes.Message, bRes.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
                break;
            case "open_plugins":
                _mainTabs.SelectedIndex = 1;
                break;
            case "install_runtimes":
                SetBusy(true, "Installing missing MCP runtimes (Node.js / uv)…", indeterminate: true);
                try
                {
                    var activeCfgs = _mcpSnap.Servers.Where(s => s.IsInDsh).Select(s => s.Config).ToList();
                    foreach (var cfg in activeCfgs)
                        await _mcpService.EnsureMcpPrerequisitesAsync(cfg, AppendLog);
                    _statusBanner.ShowMessage("MCP prerequisite runtime check & install finished.", AppleBadgeTone.Green);
                }
                finally { SetBusy(false); }
                break;
            case "prune_baks":
                int removed = 0;
                try
                {
                    if (Directory.Exists(_strataSnap.DataDir))
                    {
                        var groups = Directory.EnumerateFiles(_strataSnap.DataDir, "*.bak", SearchOption.AllDirectories)
                            .GroupBy(f => Path.GetDirectoryName(f) ?? "");
                        foreach (var grp in groups)
                        {
                            foreach (var old in grp.OrderByDescending(File.GetLastWriteTimeUtc).Skip(1))
                            {
                                File.Delete(old);
                                removed++;
                            }
                        }
                    }
                }
                catch { }
                _statusBanner.ShowMessage($"Pruned {removed} old .bak backup file(s) while keeping the newest backup per folder.", AppleBadgeTone.Green);
                break;
        }
        await RunDoctorCheckAsync();
    }

    private void ExportProfileBundleWithUi()
    {
        using var sfd = new SaveFileDialog
        {
            Title = "Export Shareable LIME Harness Setup",
            Filter = "LIME Profile Bundle (*.limeprofile.zip)|*.limeprofile.zip",
            FileName = $"my-lime-setup-{DateTime.Now:yyyyMMdd}.limeprofile.zip",
        };
        if (sfd.ShowDialog(this) != DialogResult.OK) return;

        var res = ProfileBundleService.ExportProfileBundle(sfd.FileName, _dshSnap, _mcpSnap, _prefs, _installedSkills, _hardware);
        _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
    }

    private void ImportProfileBundleWithUi()
    {
        using var ofd = new OpenFileDialog
        {
            Title = "Import LIME Harness Setup Bundle",
            Filter = "LIME Profile Bundle (*.limeprofile.zip;*.zip)|*.limeprofile.zip;*.zip",
        };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;

        var (ok, manifest, _, msg) = ProfileBundleService.ImportProfileBundle(ofd.FileName);
        if (!ok || manifest is null)
        {
            _statusBanner.ShowMessage(msg, AppleBadgeTone.Red);
            return;
        }

        // Stage imported MCP servers & merge saved Strata catalog presets
        foreach (var mcp in manifest.McpServers)
        {
            _pendingMcpRemovals.Remove(mcp.ServerName);
            _pendingMcpUpserts[mcp.ServerName] = mcp.Clone();
        }
        foreach (var kv in manifest.SavedCatalogPresets)
            _prefs.SavedCatalogPresets[kv.Key] = kv.Value.Clone();
        UserPrefsService.Save(_prefs);

        RefreshAllState(showToast: false, allowAutoSelect: false);
        _statusBanner.ShowMessage(msg, AppleBadgeTone.Green);
    }

    // ==================== SETUP & AUTO-OPTIMIZER ACTIONS ====================
    private async Task InstallOrUpdateStrataAsync()
    {
        if (_isBusy) return;
        if (!RequireOnline("Strata download")) return;
        bool strataWasRunning = _strataHost.IsOwnedByLimeHub;
        SetBusy(true, "Fetching latest Strata Desktop release…", indeterminate: true);
        try
        {
            if (strataWasRunning)
                await _strataHost.StopAsync(AppendLog);
            var res = await _appInstaller.DownloadAndInstallStrataAsync(_appsSnap.StrataLatest, UpdateProgressSafe, AppendLog);
            if (res.Success && strataWasRunning)
                await _strataHost.EnsureStartedAsync(AppendLog);
            RefreshAllState(showToast: false, allowAutoSelect: true);
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task InstallOrUpdateDshAsync()
    {
        if (_isBusy) return;
        if (!RequireOnline("DeepSeek Harness download")) return;

        var target = _appsSnap.DshLatest ?? await _appInstaller.FetchLatestDshReleaseAsync();
        if (target is not null && _appsSnap.DshInstalled)
        {
            await SwitchDshVersionAsync(target);
            return;
        }

        SetBusy(true, "Fetching latest DeepSeek Harness release…", indeterminate: true);
        try
        {
            var res = await _appInstaller.DownloadAndInstallDshAsync(target, UpdateProgressSafe, AppendLog);
            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task InstallOrUpdateComfyUiAsync()
    {
        if (_isBusy) return;
        if (!RequireOnline("ComfyUI Desktop download")) return;
        SetBusy(true, "Downloading official ComfyUI Desktop Windows installer…", progressPct: 5f);
        try
        {
            var res = await _appInstaller.DownloadAndInstallComfyUiAsync(_appsSnap.ComfyUiLatest, UpdateProgressSafe, AppendLog);
            if (res.Success && _dshSnap.IsDshInstalled)
            {
                var bridge = _dshSnap.Plugins.FirstOrDefault(p => p.PackageName.Equals("dsh-comfyui-bridge", StringComparison.OrdinalIgnoreCase));
                if (bridge is not null && (!bridge.IsInstalled || !bridge.IsEnabled))
                {
                    UpdateProgressSafe(96f, "Installing seamless DSH ComfyUI Bridge plugin…");
                    if (!bridge.IsInstalled)
                        await _dshService.InstallStarterPluginAsync(bridge, _dshSnap, _prefs.PluginInstallSource, AppendLog);
                    else
                        _dshService.SetPluginEnabled(bridge, _dshSnap, enabled: true);
                }
            }
            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task LaunchOrRestartComfyUiWithUiAsync()
    {
        if (_isBusy) return;
        var runtime = ComfyUiHostService.ResolveRuntime();
        bool useHeadless = runtime.SupportsHeadless;
        bool alreadyRunning = _comfyHost.IsRunning || _liveTelemetry.ComfyUiOnline;

        SetBusy(true,
            useHeadless
                ? (alreadyRunning ? "Restarting headless ComfyUI backend…" : "Starting headless ComfyUI backend (127.0.0.1:8000)…")
                : "Launching ComfyUI Desktop…",
            indeterminate: true);
        try
        {
            OperationResult res;
            if (useHeadless)
            {
                res = alreadyRunning
                    ? await _comfyHost.RestartAsync(AppendLog)
                    : await _comfyHost.EnsureStartedAsync(AppendLog);
            }
            else
            {
                res = await _appInstaller.LaunchOrRestartComfyUiAsync(_appsSnap);
            }

            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task InstallComfyUiBridgePluginAsync()
    {
        if (_isBusy) return;
        var bridge = _dshSnap.Plugins.FirstOrDefault(p => p.PackageName.Equals("dsh-comfyui-bridge", StringComparison.OrdinalIgnoreCase));
        if (bridge is null) return;

        SetBusy(true, "Installing DSH ComfyUI Bridge plugin…", indeterminate: true);
        try
        {
            OperationResult res;
            if (!bridge.IsInstalled)
                res = await _dshService.InstallStarterPluginAsync(bridge, _dshSnap, _prefs.PluginInstallSource, AppendLog);
            else
                res = _dshService.SetPluginEnabled(bridge, _dshSnap, enabled: true);

            if (res.Success && _dshHost.IsRunning)
                await RefreshEmbeddedChatAfterApplyAsync();

            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage(
                res.Success
                    ? "Installed & enabled DSH ComfyUI Bridge v2.0! Run /comfyui inside DeepSeek Harness to verify."
                    : res.Message,
                res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task SetupFullOfflineTextTo3DPackAsync()
    {
        if (_isBusy) return;
        var steps = new List<string>();
        if (!_appsSnap.ComfyUiInstalled)
            steps.Add("Install official ComfyUI Desktop for Windows (~215 MB)");
        if (!_appsSnap.ComfyHasHunyuan3D)
            steps.Add("Download Hunyuan3D 2.1 offline 3D model (~6.9 GB, zero sign-in)");
        if (!_appsSnap.ComfyHasFluxSchnell)
            steps.Add("Download FLUX.1 [schnell] FP8 offline concept-image model (~16.1 GB, zero sign-in)");
        var bridge = _dshSnap.Plugins.FirstOrDefault(p => p.PackageName.Equals("dsh-comfyui-bridge", StringComparison.OrdinalIgnoreCase));
        if (bridge is not null && (!bridge.IsInstalled || !bridge.IsEnabled))
            steps.Add("Install & enable autonomous dsh-comfyui-bridge v2.0 plugin in DeepSeek Harness");

        if (steps.Count == 0)
        {
            _statusBanner.ShowMessage("Offline Text-to-3D Pack (ComfyUI + FLUX Schnell + Hunyuan3D 2.1 + DSH Bridge) is already ready!", AppleBadgeTone.Green);
            return;
        }

        if (!ConfirmApplyAndRestart(
            "Setup 100% Offline Text-to-3D Pack",
            steps,
            affectsStrata: false,
            affectsDsh: bridge is not null && (!bridge.IsInstalled || !bridge.IsEnabled),
            confirmButtonText: "Download & Setup"))
            return;

        bool needsOnline = !_appsSnap.ComfyUiInstalled || !_appsSnap.ComfyHasHunyuan3D || !_appsSnap.ComfyHasFluxSchnell;
        if (needsOnline && !RequireOnline("Offline Text-to-3D Pack download"))
            return;

        SetBusy(true, "Setting up 100% Offline Text-to-3D Pack…", progressPct: 4f);
        try
        {
            if (!_appsSnap.ComfyUiInstalled)
            {
                var cRes = await _appInstaller.DownloadAndInstallComfyUiAsync(_appsSnap.ComfyUiLatest, (pct, msg) => UpdateProgressSafe(4f + pct * 0.15f, msg), AppendLog);
                if (!cRes.Success)
                {
                    _statusBanner.ShowMessage(cRes.Message, AppleBadgeTone.Red);
                    return;
                }
                _appsSnap = _appInstaller.ScanInstalledApps(_prefs.PreferredDshProfile);
            }

            if (!_appsSnap.ComfyHasHunyuan3D || !_appsSnap.ComfyHasFluxSchnell)
            {
                var mRes = await _appInstaller.DownloadOfflineTextTo3DPackAsync(_appsSnap, (pct, msg) => UpdateProgressSafe(20f + pct * 0.70f, msg), AppendLog);
                if (!mRes.Success)
                {
                    _statusBanner.ShowMessage(mRes.Message, AppleBadgeTone.Red);
                    return;
                }
            }

            if (_dshSnap.IsDshInstalled)
            {
                bridge = _dshSnap.Plugins.FirstOrDefault(p => p.PackageName.Equals("dsh-comfyui-bridge", StringComparison.OrdinalIgnoreCase));
                if (bridge is not null)
                {
                    UpdateProgressSafe(93f, "Installing autonomous DSH ComfyUI Bridge v2.0…");
                    if (!bridge.IsInstalled)
                        await _dshService.InstallStarterPluginAsync(bridge, _dshSnap, _prefs.PluginInstallSource, AppendLog);
                    else
                        _dshService.SetPluginEnabled(bridge, _dshSnap, enabled: true);

                    if (_dshHost.IsRunning)
                    {
                        UpdateProgressSafe(97f, "Reloading DeepSeek Harness to load ComfyUI Bridge…");
                        await RefreshEmbeddedChatAfterApplyAsync();
                    }
                }
            }

            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage(
                "Offline Text-to-3D Pack Ready! Just ask Qwen4 in DeepSeek Harness to create any 3D model — DSH & ComfyUI handle everything automatically!",
                AppleBadgeTone.Green);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task InstallTrellis2WithUiAsync()
    {
        if (_isBusy) return;
        if (!RequireOnline("TRELLIS.2 PBR install")) return;

        if (!ConfirmApplyAndRestart(
            "Install Microsoft TRELLIS.2 (4B Full PBR)",
            [
                "Clones PozzettiAndrea/ComfyUI-TRELLIS2 into ComfyUI custom_nodes",
                "Installs isolated CUDA wheels (cumesh, flex_gemm, o_voxel, flash-attn, sageattention)",
                "Enables dsh-comfyui-bridge v2.3.0 (auto-prioritizes TRELLIS.2 2048px PBR)",
                "Restarts ComfyUI Desktop to load all 24 TRELLIS.2 PBR nodes",
            ],
            affectsStrata: false,
            affectsDsh: _dshSnap.IsDshInstalled,
            confirmButtonText: "Install TRELLIS.2 PBR"))
            return;

        SetBusy(true, "Installing Microsoft TRELLIS.2 (4B Full PBR)…", progressPct: 5f);
        try
        {
            if (!_appsSnap.ComfyUiInstalled)
            {
                var cRes = await _appInstaller.DownloadAndInstallComfyUiAsync(_appsSnap.ComfyUiLatest, (pct, msg) => UpdateProgressSafe(5f + pct * 0.15f, msg), AppendLog);
                if (!cRes.Success)
                {
                    _statusBanner.ShowMessage(cRes.Message, AppleBadgeTone.Red);
                    return;
                }
                _appsSnap = _appInstaller.ScanInstalledApps(_prefs.PreferredDshProfile);
            }

            var tRes = await _appInstaller.InstallTrellis2PackAsync(_appsSnap, (pct, msg) => UpdateProgressSafe(20f + pct * 0.65f, msg), AppendLog);
            if (!tRes.Success)
            {
                _statusBanner.ShowMessage(tRes.Message, AppleBadgeTone.Red);
                return;
            }

            if (_dshSnap.IsDshInstalled)
            {
                var bridge = _dshSnap.Plugins.FirstOrDefault(p => p.PackageName.Equals("dsh-comfyui-bridge", StringComparison.OrdinalIgnoreCase));
                if (bridge is not null)
                {
                    UpdateProgressSafe(88f, "Enabling autonomous DSH ComfyUI Bridge v2.3 (TRELLIS.2 PBR)…");
                    if (!bridge.IsInstalled)
                        await _dshService.InstallStarterPluginAsync(bridge, _dshSnap, _prefs.PluginInstallSource, AppendLog);
                    else
                        _dshService.SetPluginEnabled(bridge, _dshSnap, enabled: true);

                    if (_dshHost.IsRunning)
                        await RefreshEmbeddedChatAfterApplyAsync();
                }
            }

            UpdateProgressSafe(95f, "Restarting ComfyUI backend to load TRELLIS.2 PBR nodes…");
            if (ComfyUiHostService.ResolveRuntime().SupportsHeadless)
                await _comfyHost.RestartAsync(AppendLog);
            else
                await _appInstaller.LaunchOrRestartComfyUiAsync(_appsSnap);

            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage("TRELLIS.2 (4B Full PBR) is live! DSH will now generate 2048px PBR-textured 3D models automatically.", AppleBadgeTone.Green);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task RunHardwareAutoOptimizeStrataAsync(bool use8GbTurbo = false)
    {
        if (_isBusy) return;
        var profile = use8GbTurbo ? HardwareAdvisorService.BuildLowVram8GbProfile(_hardware) : _hardware;
        string label = use8GbTurbo ? "Auto-Optimize for Small Cards (6–8 GB VRAM)" : profile.PrimaryGpu.Name;

        if (!ConfirmApplyAndRestart(
            $"Apply {label} to Strata",
            [
                $"Optimize all {_strataSnap.Models.Count} installed Strata model config(s) with .bak backups",
                $"Apply {profile.RecommendedVramReserveMib} MiB VRAM reserve, {profile.RecommendedPoolWorkers} CPU workers, int8 KV ({profile.RecommendedKvResident:N0}), Tail Skip {profile.RecommendedTailSkipRank}",
                $"Save optimal presets for all {StrataService.AllStrataModelCatalog.Count} Strata model families",
            ],
            affectsStrata: _strataSnap.Models.Count > 0,
            affectsDsh: false,
            confirmButtonText: "Apply & Restart"))
            return;

        SetBusy(true, $"Optimizing Strata settings for {label}…", indeterminate: true);
        try
        {
            int applied = 0;
            int failed = 0;
            string? firstError = null;

            await Task.Run(() =>
            {
                foreach (var model in _strataSnap.Models)
                {
                    var res = _strataService.ApplyHardwareOptimalSettings(model, profile, _strataSnap);
                    AppendLog($"[Optimizer] {model.DisplayName} ({model.QuantTag}): {res.Message}");
                    if (res.Success) applied++;
                    else { failed++; firstError ??= res.Message; }
                }

                foreach (var entry in StrataService.AllStrataModelCatalog)
                {
                    _prefs.SavedCatalogPresets.TryGetValue(entry.CatalogKey, out var existingPreset);
                    var virt = _strataService.CreateVirtualCatalogModel(entry, existingPreset);
                    var opt = HardwareAdvisorService.BuildOptimalTweakState(_strataService, virt, profile, virt.CurrentState);
                    _prefs.SavedCatalogPresets[entry.CatalogKey] = opt;
                }
                UserPrefsService.Save(_prefs);
                AppendLog($"[Optimizer] Saved {label} presets for all {StrataService.AllStrataModelCatalog.Count} Strata catalog model families.");
            });

            if (applied > 0 && _strataHost.IsOwnedByLimeHub)
            {
                _statusBanner.ShowMessage("Refreshing the local Strata engine to apply changes…", AppleBadgeTone.Blue);
                await RestartOwnedStrataAsync();
                _strataNeedsRestart = false;
            }
            else if (applied > 0)
            {
                _strataNeedsRestart = false;
            }

            RefreshAllState(showToast: false, allowAutoSelect: false);

            if (failed > 0)
            {
                _statusBanner.ShowMessage($"Optimized {applied} model(s), {failed} failed: {firstError}", AppleBadgeTone.Orange);
            }
            else if (applied > 0)
            {
                _statusBanner.ShowMessage(
                    $"Optimized {applied} Strata model{(applied == 1 ? "" : "s")} + all 9 catalog presets for {label}!",
                    AppleBadgeTone.Green);
            }
            else
            {
                _statusBanner.ShowMessage(
                    $"Saved {label} presets for all 9 Strata model families ({profile.RecommendedVramReserveMib} MiB reserve, Tail Skip {profile.RecommendedTailSkipRank}).",
                    AppleBadgeTone.Green);
            }
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task RunUltimateAutoSetupAsync()
    {
        if (_isBusy) return;
        if (!RequireOnline("Auto-Setup (downloads Strata, DSH and plugins)")) return;

        if (!ConfirmApplyAndRestart(
            "Run LIME Harness Auto-Setup",
            [
                "Install Strata Desktop & DeepSeek Harness Desktop if missing",
                "Wire Strata local OpenAI API bridge (127.0.0.1:47831) into DeepSeek Harness",
                "Install missing Starter Pack plugins (English default + remove non-English plugin files)",
                $"Optimize Strata settings for {_hardware.PrimaryGpu.Name} ({_hardware.PrimaryGpu.VramGb:0.#} GB VRAM)",
            ],
            affectsStrata: true,
            affectsDsh: true,
            confirmButtonText: "Setup & Refresh"))
            return;

        bool dshWasRunning = _dshHost.IsRunning;
        bool strataWasRunning = _strataHost.IsOwnedByLimeHub;

        SetBusy(true, "Starting LIME Harness Auto-Setup…", progressPct: 5f);
        AppendLog("=== Starting LIME Harness Ultimate Auto-Setup ===");

        try
        {
            var summarySteps = new List<string>();

            if (!_appsSnap.StrataInstalled)
            {
                UpdateProgressSafe(10f, "Step 1/5: Installing Strata Desktop…");
                var res = await _appInstaller.DownloadAndInstallStrataAsync(_appsSnap.StrataLatest, (pct, msg) => UpdateProgressSafe(10f + pct * 0.20f, msg), AppendLog);
                if (!res.Success)
                {
                    _statusBanner.ShowMessage($"Strata install failed: {res.Message}", AppleBadgeTone.Red);
                    return;
                }
                summarySteps.Add("Strata installed");
            }
            else
            {
                AppendLog($"[Setup] Strata Desktop v{_appsSnap.StrataVersion} already installed.");
            }

            if (!_appsSnap.DshInstalled)
            {
                UpdateProgressSafe(32f, "Step 2/5: Installing DeepSeek Harness Desktop…");
                var res = await _appInstaller.DownloadAndInstallDshAsync(_appsSnap.DshLatest, (pct, msg) => UpdateProgressSafe(32f + pct * 0.22f, msg), AppendLog);
                if (!res.Success)
                {
                    _statusBanner.ShowMessage($"DeepSeek Harness install failed: {res.Message}", AppleBadgeTone.Red);
                    return;
                }
                summarySteps.Add("DeepSeek Harness installed");
            }
            else
            {
                AppendLog($"[Setup] DeepSeek Harness v{_appsSnap.DshVersion} already installed.");
            }

            _strataSnap = _strataService.ScanEnvironment();
            _dshSnap = _dshService.ScanEnvironment(_prefs.PreferredDshProfile);
            _appsSnap = _appInstaller.ScanInstalledApps(_prefs.PreferredDshProfile);

            UpdateProgressSafe(56f, "Step 3/5: Connecting DeepSeek Harness to Strata API…");
            var bridgeRes = _appInstaller.EnsureStrataDshBridge(_prefs.PreferredDshProfile, _strataSnap.Models, AppendLog);
            if (bridgeRes.Success) summarySteps.Add("Strata bridge wired");

            var missingPlugins = _dshSnap.Plugins
                .Where(p => !p.IsCustomThirdParty && !p.IsInstalled && (!(p.StarterDef?.IsOptional ?? false) || _appsSnap.ComfyUiInstalled))
                .ToList();
            if (missingPlugins.Count > 0 && _dshSnap.IsDshInstalled)
            {
                int done = 0;
                int okCount = 0;
                foreach (var pl in missingPlugins)
                {
                    done++;
                    float pct = 60f + (done * 28f / missingPlugins.Count);
                    UpdateProgressSafe(pct, $"Step 4/5: Installing {pl.DisplayName} ({done}/{missingPlugins.Count})…");
                    var pr = await _dshService.InstallStarterPluginAsync(pl, _dshSnap, _prefs.PluginInstallSource, AppendLog);
                    if (pr.Success) okCount++;
                }
                _dshNeedsRestart = true;
                summarySteps.Add($"{okCount}/{missingPlugins.Count} plugins installed");
            }
            else
            {
                AppendLog($"[Setup] All {_dshSnap.InstalledStarterCount} Starter Pack plugins already installed.");
            }

            UpdateProgressSafe(92f, $"Step 5/5: Auto-optimizing Strata for {_hardware.PrimaryGpu.Name}…");
            int optCount = 0;
            await Task.Run(() =>
            {
                foreach (var model in _strataSnap.Models)
                {
                    var r = _strataService.ApplyHardwareOptimalSettings(model, _hardware, _strataSnap);
                    AppendLog($"[Optimizer] {model.DisplayName}: {r.Message}");
                    if (r.Success) optCount++;
                }
                foreach (var entry in StrataService.AllStrataModelCatalog)
                {
                    _prefs.SavedCatalogPresets.TryGetValue(entry.CatalogKey, out var existingPreset);
                    var virt = _strataService.CreateVirtualCatalogModel(entry, existingPreset);
                    _prefs.SavedCatalogPresets[entry.CatalogKey] = HardwareAdvisorService.BuildOptimalTweakState(_strataService, virt, _hardware, virt.CurrentState);
                }
                UserPrefsService.Save(_prefs);
            });
            if (optCount > 0)
            {
                _strataNeedsRestart = _strataHost.IsOwnedByLimeHub;
                summarySteps.Add($"{optCount} Strata models tuned");
            }

            // Enforce English defaults & clear non-English plugin bloat
            DshPluginService.EnforceEnglishAndCleanNonEnglishFiles(_dshSnap.ProfileDir, AppendLog);

            // Cleanly restart Strata / DSH if they were running
            if (optCount > 0 && strataWasRunning)
            {
                UpdateProgressSafe(96f, "Refreshing the local Strata engine to apply new settings…");
                await RestartOwnedStrataAsync();
                _strataNeedsRestart = false;
            }
            if (dshWasRunning)
            {
                UpdateProgressSafe(98f, "Reloading DeepSeek Harness to load plugins…");
                await RefreshEmbeddedChatAfterApplyAsync();
            }

            UpdateProgressSafe(100f, "LIME Harness Auto-Setup complete!");
            AppendLog("=== LIME Harness Ultimate Auto-Setup Finished ===");

            RefreshAllState(showToast: false, allowAutoSelect: true);
            string summary = summarySteps.Count > 0 ? string.Join(" • ", summarySteps) : "Everything already installed & optimized";
            _statusBanner.ShowMessage($"LIME Harness Setup Complete — {summary}!", AppleBadgeTone.Green);
        }
        finally
        {
            SetBusy(false);
        }
        if (!IsDisposed && _prefs.AutoStartStackOnLaunch && _appsSnap.StrataInstalled && _appsSnap.DshInstalled)
            await OpenHarnessAsync();
    }

    // Plugins that speed up sessions or add zero prompt/tool/hook token overhead in Max Speed:
    private static readonly HashSet<string> SpeedSafeAndAcceleratorPlugins = new(StringComparer.OrdinalIgnoreCase)
    {
        "dsh-claude-style",      // Pure CSS UI skin (0 token overhead)
        "dsh-plugin-save-token", // Reversible tool-output compressor (cuts prompt tokens & speeds up TTFT)
        "dsh-ops",               // Rust-powered fast file search/read & shell tools
        "dsh-context",           // Context insight & /context pruning to keep KV cache slim
    };

    private void SaveCurrentStateIntoProfile(string profileKey)
    {
        CaptureCurrentAppProfileSettings(profileKey);
        var snap = GetOrCreateAppProfileSettings(profileKey);
        snap.EnabledPluginPackages = _dshSnap.Plugins
            .Where(p => p.IsInstalled && p.IsEnabled && p.Kind != DshPluginKind.NativeFastsh)
            .Select(p => p.PackageName)
            .ToList();
        snap.DshAgentPreset = profileKey.Equals("max-speed", StringComparison.OrdinalIgnoreCase) ? "minimal" : "standard";
        UserPrefsService.Save(_prefs);
    }

    private void OpenCreateCustomSetupProfileDialog()
    {
        if (_isBusy) return;
        using var dlg = new Form
        {
            Text = "Create Profile",
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.CenterParent,
            ShowInTaskbar = false,
            Size = new Size(420, 178),
            BackColor = AppleTheme.Current.WindowBackground,
            KeyPreview = true,
        };
        var p = AppleTheme.Current;
        dlg.HandleCreated += (_, _) => DwmHelper.ApplyModernBorderWindow(dlg.Handle, p.IsDark, p.WindowBorder);
        dlg.Paint += (_, e) =>
        {
            using var pen = new Pen(p.WindowBorder, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, dlg.Width - 1, dlg.Height - 1);
            using var tf = AppleTheme.MakeFont(11.0f, FontStyle.Bold);
            using var sf = AppleTheme.MakeFont(8.1f, FontStyle.Regular);
            TextRenderer.DrawText(e.Graphics, "Create Custom Profile", tf, new Rectangle(20, 16, 380, 24), p.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, "Clones your current Strata settings, enabled plugins & DSH context preset.", sf, new Rectangle(20, 42, 380, 18), p.TextSecondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        };

        var wrap = new AppleRoundedInputPanel { Location = new Point(20, 72), Size = new Size(380, 32), CornerRadius = 9f, FillColor = p.CardBackground };
        var tb = new TextBox { Location = new Point(11, 7), Size = new Size(358, 20), Font = AppleTheme.MakeFont(9.0f), PlaceholderText = "e.g. Coding, Game Dev, Ultra Quality…" };
        wrap.AttachTextBox(tb);
        dlg.Controls.Add(wrap);

        var btnCancel = new AppleButton { Text = "Cancel", Variant = AppleButtonVariant.Secondary, CornerRadius = 8f, Size = new Size(92, 32), Location = new Point(204, 124) };
        btnCancel.Click += (_, _) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };
        var btnCreate = new AppleButton { Text = "Create", Variant = AppleButtonVariant.Primary, CornerRadius = 8f, Size = new Size(98, 32), Location = new Point(302, 124) };
        btnCreate.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(tb.Text)) return;
            dlg.DialogResult = DialogResult.OK;
            dlg.Close();
        };
        dlg.KeyDown += (_, ke) =>
        {
            if (ke.KeyCode == Keys.Escape) { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); }
            else if (ke.KeyCode == Keys.Enter && !string.IsNullOrWhiteSpace(tb.Text)) { dlg.DialogResult = DialogResult.OK; dlg.Close(); }
        };
        dlg.Controls.Add(btnCancel);
        dlg.Controls.Add(btnCreate);

        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        string cleanName = tb.Text.Trim();
        if (cleanName.Equals("default", StringComparison.OrdinalIgnoreCase) ||
            cleanName.Equals("max-speed", StringComparison.OrdinalIgnoreCase) ||
            cleanName.Equals("max speed", StringComparison.OrdinalIgnoreCase))
        {
            _statusBanner.ShowMessage("Choose a custom name other than Default or Max Speed.", AppleBadgeTone.Orange);
            return;
        }

        // Snapshot current active profile first, then clone into the new named profile
        SaveCurrentStateIntoProfile(_prefs.ActiveSetupProfile);
        SaveCurrentStateIntoProfile(cleanName);
        _prefs.ActiveSetupProfile = cleanName;
        UserPrefsService.Save(_prefs);
        RebuildActiveMainTab();
        _statusBanner.ShowMessage($"Created and activated profile '{cleanName}'.", AppleBadgeTone.Green);
    }

    private void DeleteCustomSetupProfile(string profileName)
    {
        if (_isBusy) return;
        if (profileName.Equals("default", StringComparison.OrdinalIgnoreCase) ||
            profileName.Equals("max-speed", StringComparison.OrdinalIgnoreCase))
            return;

        _prefs.AppProfiles.Remove(profileName);
        _prefs.ActiveSetupProfile = "default";
        UserPrefsService.Save(_prefs);
        RebuildActiveMainTab();
        _statusBanner.ShowMessage($"Deleted custom profile '{profileName}' and returned to Default.", AppleBadgeTone.Blue);
    }

    private async Task SwitchSetupProfileByKeyAsync(string targetKey)
    {
        if (_isBusy) return;

        bool isMaxSpeed = targetKey.Equals("max-speed", StringComparison.OrdinalIgnoreCase);
        bool isDefault = targetKey.Equals("default", StringComparison.OrdinalIgnoreCase);
        string targetDisplay = isMaxSpeed ? "Max Speed" : (isDefault ? "Default" : targetKey);

        var dshBundles = _dshSnap.Plugins
            .Where(p => p.IsInstalled && p.Kind != DshPluginKind.NativeFastsh)
            .ToList();

        List<DshPluginItemState> toDisable;
        List<DshPluginItemState> toEnable;
        string targetDshPreset;

        if (isMaxSpeed)
        {
            toDisable = dshBundles.Where(p => p.IsEnabled && !SpeedSafeAndAcceleratorPlugins.Contains(p.PackageName)).ToList();
            toEnable = dshBundles.Where(p => !p.IsEnabled && SpeedSafeAndAcceleratorPlugins.Contains(p.PackageName)).ToList();
            targetDshPreset = "minimal";
        }
        else if (isDefault)
        {
            toDisable = [];
            toEnable = dshBundles.Where(p => !p.IsEnabled).ToList();
            targetDshPreset = "standard";
        }
        else
        {
            _prefs.AppProfiles.TryGetValue(targetKey, out var customSnap);
            var desired = new HashSet<string>(customSnap?.EnabledPluginPackages ?? [], StringComparer.OrdinalIgnoreCase);
            toDisable = customSnap is not null && customSnap.EnabledPluginPackages.Count > 0
                ? dshBundles.Where(p => p.IsEnabled && !desired.Contains(p.PackageName)).ToList()
                : [];
            toEnable = customSnap is not null && customSnap.EnabledPluginPackages.Count > 0
                ? dshBundles.Where(p => !p.IsEnabled && desired.Contains(p.PackageName)).ToList()
                : [];
            targetDshPreset = string.IsNullOrWhiteSpace(customSnap?.DshAgentPreset) || customSnap.DshAgentPreset.Equals("qwen38", StringComparison.OrdinalIgnoreCase)
                ? "standard"
                : customSnap.DshAgentPreset;
        }

        var summary = new List<string>();
        if (isMaxSpeed)
        {
            summary.Add($"Strata → Enable Max Speed tweaks across {_strataSnap.Models.Count} installed model(s)");
            summary.Add("DeepSeek Harness → Switch default context preset to 'minimal'");
            summary.Add(toDisable.Count > 0
                ? $"Plugins → Disable {toDisable.Count} token-slowing plugin(s); keep LIME Style, Save Token, Ops & Context"
                : "Plugins → Speed-safe plugins active");
        }
        else if (isDefault)
        {
            summary.Add("Strata → Reset tuning for all installed models and clear catalog presets. Custom profiles are kept.");
            summary.Add("DeepSeek Harness → Use native Standard mode (no Qwen38 override)");
            summary.Add(toEnable.Count > 0
                ? $"Plugins → Enable all {toEnable.Count} shipped starter plugin(s)"
                : "Plugins → All shipped plugins already enabled");
        }
        else
        {
            summary.Add($"Strata → Restore saved settings for custom profile '{targetDisplay}'");
            summary.Add($"DeepSeek Harness → Set context preset to '{targetDshPreset}' & apply saved plugin list");
        }

        if (!ConfirmApplyAndRestart(
            $"Switch to {targetDisplay} Profile",
            summary,
            affectsStrata: _strataSnap.Models.Count > 0,
            affectsDsh: true,
            confirmButtonText: $"Apply {targetDisplay}"))
        {
            RebuildActiveMainTab();
            return;
        }

        if (!ConfirmDiscardEngineDraft()) return;
        CloseEngineEditor();
        SetBusy(true, $"Applying {targetDisplay} profile…", indeterminate: true);
        try
        {
            // Snapshot current active profile before switching away
            SaveCurrentStateIntoProfile(_prefs.ActiveSetupProfile);

            if (isMaxSpeed)
            {
                // 1. Apply Max Speed tweaks to every installed Strata model
                foreach (var model in _strataSnap.Models)
                {
                    var hwRes = _strataService.ApplyHardwareOptimalSettings(model, _hardware, _strataSnap);
                    AppendLog($"[Max Speed Profile] {hwRes.Message}");

                    var maxState = _strataService.BuildMaxSpeedState(model, HardwareAdvisorService.BuildOptimalTweakState(
                        _strataService, model, _hardware, model.CurrentState));
                    foreach (var feat in StrataService.AllFeatures.Where(f => f.Tab == FeatureTab.Speed && _strataService.IsFeatureSupported(f, model)))
                        maxState.Flags[feat.Id] = true;

                    var twRes = _strataService.ApplyTweakState(model, maxState, _strataSnap);
                    AppendLog($"[Max Speed Profile] {twRes.Message}");
                }
            }
            else if (isDefault)
            {
                foreach (var model in _strataSnap.Models.Where(m => !m.IsVirtualCatalogProfile))
                {
                    var stock = _strataService.BuildStockState(model);
                    var result = _strataService.ApplyTweakState(model, stock, _strataSnap, resetOverrides: true);
                    AppendLog($"[Default Profile] {result.Message}");
                    if (!result.Success)
                    {
                        RefreshAllState(showToast: false, allowAutoSelect: false);
                        _statusBanner.ShowMessage($"Reset incomplete. {result.Message}", AppleBadgeTone.Orange);
                        return;
                    }
                }
                _prefs.SavedCatalogPresets.Clear();
            }
            else if (_prefs.AppProfiles.TryGetValue(targetKey, out var savedSnap) && savedSnap.StrataModelConfigs.Count > 0)
            {
                foreach (var model in _strataSnap.Models)
                {
                    var full = Path.GetFullPath(model.FilePath);
                    if (savedSnap.StrataModelConfigs.TryGetValue(full, out var rawJson))
                    {
                        var res = _strataService.ApplyProfileConfigSnapshot(model, rawJson);
                        AppendLog($"[{targetDisplay} Profile] {res.Message}");
                    }
                }
            }

            // 2. Apply plugin enable/disable states
            foreach (var pl in toDisable)
            {
                var res = _dshService.SetPluginEnabled(pl, _dshSnap, enabled: false);
                AppendLog($"[{targetDisplay} Profile] {res.Message}");
            }
            foreach (var pl in toEnable)
            {
                var res = _dshService.SetPluginEnabled(pl, _dshSnap, enabled: true);
                AppendLog($"[{targetDisplay} Profile] {res.Message}");
            }

            // 3. Apply DSH default context preset ("minimal" for Max Speed, native "standard" for Default) & clean plugin languages
            if (!string.IsNullOrWhiteSpace(_dshSnap.ProfileDir))
            {
                DshPluginService.SetDshAgentPresetDefault(_dshSnap.ProfileDir, targetDshPreset, AppendLog);
                DshPluginService.RepairLimeStyleComposerGlitch(_dshSnap.ProfileDir, AppendLog);
                DshPluginService.EnforceEnglishAndCleanNonEnglishFiles(_dshSnap.ProfileDir, AppendLog);
            }

            _prefs.ActiveSetupProfile = targetKey;
            UserPrefsService.Save(_prefs);

            // 4. Restart running apps cleanly
            if (_strataSnap.Models.Count > 0 && _strataHost.IsOwnedByLimeHub)
            {
                _statusBanner.ShowMessage("Refreshing the local Strata engine…", AppleBadgeTone.Blue);
                var sr = await RestartOwnedStrataAsync();
                AppendLog($"[Profile] {sr.Message}");
            }

            if (_dshHost.IsRunning)
            {
                _statusBanner.ShowMessage("Reloading DeepSeek Harness…", AppleBadgeTone.Blue);
                var dr = await RefreshEmbeddedChatAfterApplyAsync();
                AppendLog($"[Profile] {dr.Message}");
            }

            _pendingPluginToggles.Clear();
            _pendingStrataHwProfile = null;
            _pendingStrataPresetName = null;
            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage(
                isMaxSpeed
                    ? $"Max Speed active — Strata Max Speed, DSH 'minimal' context & {toDisable.Count} slow plugin(s) off."
                    : (isDefault
                        ? $"Default active — stock Strata settings and standard DSH mode."
                        : $"Switched to custom profile '{targetDisplay}'."),
                AppleBadgeTone.Green);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task ShowDshVersionMenuAsync(Control anchor)
    {
        if (_isBusy || anchor.IsDisposed) return;
        if (ApplePopupHelper.IsOpenFor(anchor))
        {
            ApplePopupHelper.ToggleMenu(anchor, () => new ContextMenuStrip());
            return;
        }

        _statusBanner.ShowMessage("Checking available DeepSeek Harness versions…", AppleBadgeTone.Blue);
        var versions = await _appInstaller.FetchAvailableDshVersionsAsync(_appsSnap.DshLatest);

        // User may have switched tabs or closed the window while probing remote versions!
        if (IsDisposed || anchor.IsDisposed || !anchor.IsHandleCreated || !anchor.Visible)
            return;

        ApplePopupHelper.ToggleMenu(anchor, () =>
        {
            var menu = new ContextMenuStrip
            {
                Renderer = new AppleMenuRenderer(),
                ShowImageMargin = false,
                Font = AppleTheme.MakeFont(8.4f),
            };

            var launchItem = new ToolStripMenuItem(_appsSnap.DshRunning ? "Restart DeepSeek Harness" : "Launch DeepSeek Harness");
            launchItem.Click += async (_, _) => await ReloadLimeChatAsync();
            menu.Items.Add(launchItem);
            menu.Items.Add(new ToolStripSeparator());

            if (versions.Count == 0)
            {
                var empty = new ToolStripMenuItem("No remote or cached versions found") { Enabled = false };
                menu.Items.Add(empty);
            }
            else
            {
                string currentVer = _appsSnap.DshVersion ?? "";
                foreach (var v in versions)
                {
                    var captured = v;
                    bool isCurrent = !string.IsNullOrEmpty(currentVer) &&
                                     string.Equals(currentVer, v.Version, StringComparison.OrdinalIgnoreCase);
                    bool isLatest = _appsSnap.DshLatest is not null &&
                                    string.Equals(_appsSnap.DshLatest.Version, v.Version, StringComparison.OrdinalIgnoreCase);
                    string tag = isCurrent
                        ? "  (Installed)"
                        : (isLatest ? "  (Latest)" : (v.ReleaseDate == "Cached on PC" ? "  (Cached on PC)" : ""));
                    var mi = new ToolStripMenuItem($"v{v.Version}{tag}");
                    mi.Click += async (_, _) => await SwitchDshVersionAsync(captured);
                    menu.Items.Add(mi);
                }
            }

            menu.Items.Add(new ToolStripSeparator());
            var browseItem = new ToolStripMenuItem("Browse local DSH installer (.exe)…");
            browseItem.Click += async (_, _) => await InstallLocalDshInstallerFromDialogAsync();
            menu.Items.Add(browseItem);
            return menu;
        }, new Point(Math.Max(0, anchor.Width - 220), anchor.Height + 2));
    }

    private async Task SwitchDshVersionAsync(ReleaseAssetInfo target)
    {
        if (_isBusy) return;
        string current = _appsSnap.DshVersion ?? "unknown";
        var willBreak = DshPluginService.FindIncompatiblePluginsForDshVersion(_dshSnap, target.Version);

        var bullets = new List<string>
        {
            $"Current installed version: v{current}  →  Target version: v{target.Version}",
        };

        if (willBreak.Count > 0)
        {
            string names = string.Join(", ", willBreak.Take(6).Select(x => x.Plugin.DisplayName));
            if (willBreak.Count > 6) names += $" +{willBreak.Count - 6} more";
            bullets.Add($"WARNING: {willBreak.Count} installed plugin{(willBreak.Count == 1 ? "" : "s")} may NOT work on DeepSeek Harness v{target.Version}: {names}.");
            bullets.Add("You can update plugins afterwards in Plugins & Hub, or downgrade DeepSeek Harness back anytime using 'Versions ▾'.");
        }
        else
        {
            bullets.Add($"All {_dshSnap.Plugins.Count(p => p.IsInstalled)} installed plugin(s) are compatible with DeepSeek Harness v{target.Version}.");
        }

        bullets.Add("DeepSeek Harness Desktop will close cleanly while the installer runs silently. Your ~/.dsh profiles, plugins, skills & MCPs are preserved.");

        bool confirmed = ConfirmApplyAndRestart(
            willBreak.Count > 0
                ? $"Plugin Compatibility Warning — Switch DSH to v{target.Version}?"
                : $"Switch DeepSeek Harness to v{target.Version}?",
            bullets,
            affectsStrata: false,
            affectsDsh: true,
            confirmButtonText: $"Install v{target.Version}");
        if (!confirmed) return;

        bool dshWasRunning = _dshHost.IsRunning;
        SetBusy(true, $"Installing DeepSeek Harness v{target.Version}…", progressPct: 5f);
        try
        {
            if (dshWasRunning)
                await _dshHost.StopAsync(AppendLog);
            var res = await _appInstaller.DownloadAndInstallDshAsync(
                target,
                (pct, msg) => UpdateProgressSafe(pct, msg),
                AppendLog);
            if (res.Success && dshWasRunning)
                await RefreshEmbeddedChatAfterApplyAsync();
            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task InstallLocalDshInstallerFromDialogAsync()
    {
        if (_isBusy) return;
        using var ofd = new OpenFileDialog
        {
            Title = "Select DeepSeek Harness Windows Installer (.exe)",
            Filter = "DSH Installer (*.exe)|*deepseek-harness*.exe;*.exe|All files (*.*)|*.*",
            InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
        };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;

        bool confirmed = ConfirmApplyAndRestart(
            "Install Selected DeepSeek Harness Build?",
            [
                $"Installer: {Path.GetFileName(ofd.FileName)}",
                "DeepSeek Harness Desktop will close cleanly and install this build silently.",
            ],
            affectsStrata: false,
            affectsDsh: true,
            confirmButtonText: "Install Build");
        if (!confirmed) return;

        bool dshWasRunning = _dshHost.IsRunning;
        SetBusy(true, $"Installing {Path.GetFileName(ofd.FileName)}…", indeterminate: true);
        try
        {
            if (dshWasRunning)
                await _dshHost.StopAsync(AppendLog);
            var res = await _appInstaller.InstallLocalDshInstallerAsync(
                ofd.FileName,
                (pct, msg) => UpdateProgressSafe(pct, msg),
                AppendLog);
            if (res.Success && dshWasRunning)
                await RefreshEmbeddedChatAfterApplyAsync();
            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }
}
