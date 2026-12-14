using System.Diagnostics;
using System.Drawing.Text;
using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    private Panel? _chatPersistentContainer;
    private Panel? _chatTopBar;
    private Panel? _chatSplashPanel;
    private Label? _chatSplashStatus;
    private AppleButton? _chatSplashStartBtn;
    private AppleBadge? _chatModelBadge;
    private int _chatModelBadgePreferredWidth;
    private AppleBadge? _chatComfyBadge;
    private AppleButton? _chatSwitchModelBtn;
    private AppleButton? _chatUnloadBtn;
    private AppleButton? _chatMoreBtn;
    private WebView2? _chatWebView;
    private bool _chatWebViewInitialized;
    private bool _chatStarting;
    private string? _chatNavigatedUrl;

    /// <summary>
    /// Ensures the persistent embedded DeepSeek Harness Chat container exists inside _canvasHost.
    /// Kept alive across tab switches so active agent runs, streaming responses, and DSH plugins never disconnect!
    /// </summary>
    private void EnsureChatContainerCreated()
    {
        if (_chatPersistentContainer is not null && !_chatPersistentContainer.IsDisposed)
            return;

        _chatPersistentContainer = new DoubleBufferedPanel
        {
            Location = new Point(12, 12),
            Size = new Size(Math.Max(460, _canvasHost.Width - 24), Math.Max(300, _canvasHost.Height - 24)),
            Visible = false,
            BackColor = AppleTheme.Current.CanvasBackground,
        };

        // Top 46px Active Model & Minimal Controls Strip
        _chatTopBar = new DoubleBufferedPanel
        {
            Dock = DockStyle.Top,
            Height = 46,
            BackColor = AppleTheme.Current.CanvasBackground,
        };
        _chatTopBar.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;
            using var pen = new Pen(p.CardDivider, 1f);
            g.DrawLine(pen, 0, _chatTopBar.Height - 1, _chatTopBar.Width, _chatTopBar.Height - 1);
            using var titleF = AppleTheme.MakeFont(10.0f, FontStyle.Bold);
            TextRenderer.DrawText(g, "LIME Chat", titleF, new Rectangle(4, 0, 92, _chatTopBar.Height), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        };

        _chatModelBadge = new AppleBadge
        {
            Text = "No Model Loaded",
            Tone = AppleBadgeTone.Orange,
            ShowDot = true,
            Location = new Point(100, 12),
        };
        _chatModelBadgePreferredWidth = _chatModelBadge.Width;
        _chatTopBar.Controls.Add(_chatModelBadge);

        _chatComfyBadge = new AppleBadge
        {
            Text = "ComfyUI Off",
            Tone = AppleBadgeTone.Neutral,
            ShowDot = true,
            Visible = false,
            Cursor = Cursors.Hand,
            Location = new Point(240, 12),
        };
        _chatComfyBadge.Click += (_, _) => ShowChatComfyMenu(_chatComfyBadge);
        _chatTopBar.Controls.Add(_chatComfyBadge);

        _chatMoreBtn = new AppleButton
        {
            Text = "⋯",
            Variant = AppleButtonVariant.Subtle,
            CornerRadius = 8f,
            FontSizePt = 11.0f,
            Size = new Size(34, 28),
        };
        _chatMoreBtn.Click += (_, _) => ShowChatMoreMenu(_chatMoreBtn);
        _chatTopBar.Controls.Add(_chatMoreBtn);

        _chatUnloadBtn = new AppleButton
        {
            Text = "Unload",
            Variant = AppleButtonVariant.Danger,
            CornerRadius = 8f,
            FontSizePt = 8.1f,
            Size = new Size(68, 28),
            Visible = false,
        };
        _chatUnloadBtn.Click += async (_, _) => await UnloadActiveStrataModelFromChatAsync();
        _chatTopBar.Controls.Add(_chatUnloadBtn);

        _chatSwitchModelBtn = new AppleButton
        {
            Text = "Switch Model ▾",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 8f,
            FontSizePt = 8.1f,
            Size = new Size(118, 28),
        };
        _chatSwitchModelBtn.Click += (_, _) => ShowChatModelPickerMenu(_chatSwitchModelBtn);
        _chatTopBar.Controls.Add(_chatSwitchModelBtn);

        _chatTopBar.Resize += (_, _) => LayoutChatTopBar();

        // Embedded WebView2 host for full DeepSeek Harness UI + all installed Cordis plugins
        _chatWebView = new WebView2
        {
            Dock = DockStyle.Fill,
            Visible = false,
            DefaultBackgroundColor = AppleTheme.Current.CanvasBackground,
        };

        // Clean LIME Splash Panel shown while embedded DSH + Strata + background services boot
        _chatSplashPanel = new DoubleBufferedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = AppleTheme.Current.CanvasBackground,
        };

        _chatSplashStartBtn = new AppleButton
        {
            Text = "🚀 Start AI Chat",
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 10f,
            FontSizePt = 9.4f,
            Size = new Size(220, 42),
        };
        _chatSplashStartBtn.Click += async (_, _) => await StartEmbeddedStackAndOpenChatAsync(autoSwitchToChat: true);

        _chatSplashStatus = new Label
        {
            Text = "Starting Strata, Embedded AI Chat & background services…",
            ForeColor = AppleTheme.Current.TextSecondary,
            BackColor = Color.Transparent,
            Font = AppleTheme.MakeFont(9.2f, FontStyle.Regular),
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(560, 48),
        };

        _chatSplashPanel.Controls.Add(_chatSplashStatus);
        _chatSplashPanel.Controls.Add(_chatSplashStartBtn);
        _chatSplashPanel.Resize += (_, _) => LayoutChatSplash();

        _chatPersistentContainer.Controls.Add(_chatWebView);
        _chatPersistentContainer.Controls.Add(_chatSplashPanel);
        _chatPersistentContainer.Controls.Add(_chatTopBar);
        _canvasHost.Controls.Add(_chatPersistentContainer);
        _chatPersistentContainer.BringToFront();

        UpdateChatComfyStatusPill();
        LayoutChatTopBar();
        LayoutChatSplash();
    }

    private void UpdateChatTheme()
    {
        if (_chatPersistentContainer is null || _chatPersistentContainer.IsDisposed) return;
        var p = AppleTheme.Current;
        _chatPersistentContainer.BackColor = p.CanvasBackground;
        if (_chatTopBar is { IsDisposed: false }) _chatTopBar.BackColor = p.CanvasBackground;
        if (_chatSplashPanel is { IsDisposed: false }) _chatSplashPanel.BackColor = p.CanvasBackground;
        if (_chatSplashStatus is { IsDisposed: false }) _chatSplashStatus.ForeColor = p.TextSecondary;
        if (_chatWebView is { IsDisposed: false })
        {
            try { _chatWebView.DefaultBackgroundColor = p.CanvasBackground; } catch { /* Ignore */ }
        }
    }

    private void LayoutChatContainer()
    {
        if (_chatPersistentContainer is null || _chatPersistentContainer.IsDisposed) return;
        _chatPersistentContainer.Bounds = new Rectangle(
            12,
            12,
            Math.Max(460, _canvasHost.Width - 24),
            Math.Max(300, _canvasHost.Height - 24));
        LayoutChatTopBar();
        LayoutChatSplash();
    }

    private void LayoutChatTopBar()
    {
        if (_chatTopBar is null || _chatTopBar.IsDisposed) return;
        int right = _chatTopBar.Width - 4;
        const int y = 9;

        if (_chatMoreBtn is not null)
        {
            _chatMoreBtn.Location = new Point(right - _chatMoreBtn.Width, y);
            right = _chatMoreBtn.Left - 6;
        }
        if (_chatUnloadBtn is not null && _chatUnloadBtn.Visible)
        {
            _chatUnloadBtn.Location = new Point(right - _chatUnloadBtn.Width, y);
            right = _chatUnloadBtn.Left - 6;
        }
        if (_chatSwitchModelBtn is not null)
        {
            _chatSwitchModelBtn.Location = new Point(right - _chatSwitchModelBtn.Width, y);
            right = _chatSwitchModelBtn.Left - 10;
        }

        if (_chatModelBadge is not null)
        {
            int comfyReserve = (_chatComfyBadge is { Visible: true }) ? (_chatComfyBadge.Width + 8) : 0;
            int maxModelW = Math.Max(92, right - 100 - comfyReserve);
            int targetW = _chatModelBadgePreferredWidth > 0
                ? Math.Min(_chatModelBadgePreferredWidth, maxModelW)
                : Math.Min(_chatModelBadge.Width, maxModelW);
            _chatModelBadge.Location = new Point(100, 12);
            _chatModelBadge.Width = targetW;

            if (_chatComfyBadge is { Visible: true })
            {
                _chatComfyBadge.Location = new Point(_chatModelBadge.Right + 8, 12);
            }
        }
    }

    private void LayoutChatSplash()
    {
        if (_chatSplashPanel is null || _chatSplashPanel.IsDisposed) return;
        int cx = _chatSplashPanel.Width / 2;
        int cy = _chatSplashPanel.Height / 2;
        if (_chatSplashStatus is not null)
        {
            _chatSplashStatus.Width = Math.Min(580, Math.Max(300, _chatSplashPanel.Width - 48));
            _chatSplashStatus.Location = new Point(cx - _chatSplashStatus.Width / 2, cy - 58);
        }
        if (_chatSplashStartBtn is not null)
        {
            _chatSplashStartBtn.Location = new Point(cx - _chatSplashStartBtn.Width / 2, cy + 4);
        }
    }

    private void ShowChatTab()
    {
        EnsureChatContainerCreated();
        LayoutChatContainer();
        UpdateChatActiveModelHeader();
        UpdateChatComfyStatusPill();

        if (_chatPersistentContainer is not null)
        {
            _chatPersistentContainer.BackColor = AppleTheme.Current.CanvasBackground;
            _chatPersistentContainer.Visible = true;
            _chatPersistentContainer.BringToFront();
        }
        _contentHost.Visible = false;

        // Auto-start embedded stack when runtimes are installed and not started yet
        if (!_chatStarting && !_dshHost.IsRunning && _appsSnap.DshInstalled)
        {
            _ = StartEmbeddedStackAndOpenChatAsync(autoSwitchToChat: false);
        }
        else if (!_chatStarting && !_dshHost.IsRunning && !_appsSnap.DshInstalled)
        {
            SetChatSplashStatus("DeepSeek Harness isn't installed yet. Open Setup to auto-install your local AI stack.", startBtnEnabled: true);
        }
    }

    private void HideChatTab()
    {
        if (_chatPersistentContainer is not null && !_chatPersistentContainer.IsDisposed)
            _chatPersistentContainer.Visible = false;
        _contentHost.Visible = true;
    }

    private void UpdateChatActiveModelHeader()
    {
        if (_chatModelBadge is null || _chatModelBadge.IsDisposed) return;

        var readyInst = _strataNativeState?.ActiveReadyInstance;
        string? loadedName = readyInst?.Label ?? readyInst?.ApiModelId ?? _strataSnap.LoadedModel?.ModelId ?? _liveTelemetry.StrataApiModelId;
        bool isLoading = _strataNativeState?.Instances.Any(i => i.Status.Equals("loading", StringComparison.OrdinalIgnoreCase)) == true
            || string.Equals(_strataSnap.LoadedModel?.State, "loading", StringComparison.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(loadedName))
        {
            string vramPart = _liveTelemetry.HasGpuMetrics
                ? $" · {_liveTelemetry.VramUsedGb:0.0}/{_liveTelemetry.VramTotalGb:0.#} GB"
                : "";
            _chatModelBadge.Text = $"{loadedName}{vramPart}";
            _chatModelBadge.Tone = isLoading ? AppleBadgeTone.Blue : AppleBadgeTone.Green;
            if (_chatUnloadBtn is not null) _chatUnloadBtn.Visible = true;
        }
        else if (_liveTelemetry.StrataApiOnline || _strataHost.IsOwnedByLimeHub)
        {
            _chatModelBadge.Text = "Strata Ready · Select Model";
            _chatModelBadge.Tone = AppleBadgeTone.Orange;
            if (_chatUnloadBtn is not null) _chatUnloadBtn.Visible = false;
        }
        else
        {
            _chatModelBadge.Text = "Engine Stopped";
            _chatModelBadge.Tone = AppleBadgeTone.Neutral;
            if (_chatUnloadBtn is not null) _chatUnloadBtn.Visible = false;
        }

        _chatModelBadgePreferredWidth = _chatModelBadge.Width;
        LayoutChatTopBar();
    }

    private void UpdateChatComfyStatusPill()
    {
        if (InvokeRequired)
        {
            try { BeginInvoke(UpdateChatComfyStatusPill); } catch { /* Shutting down */ }
            return;
        }

        if (_chatComfyBadge is null || _chatComfyBadge.IsDisposed) return;

        bool isStarting = _comfyHost.IsStarting;
        bool isRunning = _comfyHost.IsRunning || _liveTelemetry.ComfyUiOnline || _appsSnap.ComfyUiRunning;
        bool show = _appsSnap.ComfyUiInstalled || isStarting || isRunning;

        _chatComfyBadge.Visible = show;
        if (show)
        {
            if (isStarting)
            {
                _chatComfyBadge.Text = "ComfyUI Starting…";
                _chatComfyBadge.Tone = AppleBadgeTone.Blue;
            }
            else if (isRunning)
            {
                _chatComfyBadge.Text = "ComfyUI Ready";
                _chatComfyBadge.Tone = AppleBadgeTone.Green;
            }
            else
            {
                _chatComfyBadge.Text = "ComfyUI Off";
                _chatComfyBadge.Tone = AppleBadgeTone.Neutral;
            }
        }

        LayoutChatTopBar();
    }

    private void ShowChatComfyMenu(Control anchor)
    {
        ApplePopupHelper.ToggleMenu(anchor, () =>
        {
            var menu = new ContextMenuStrip { Renderer = new AppleMenuRenderer(), ShowImageMargin = false };
            string targetUrl = _comfyHost.CurrentUrl ?? _liveTelemetry.ComfyUiUrl ?? ComfyUiHostService.BaseUrl;
            bool isRunning = _comfyHost.IsRunning || _liveTelemetry.ComfyUiOnline;

            var openItem = new ToolStripMenuItem($"Open ComfyUI in Browser ({targetUrl.Replace("http://", "", StringComparison.OrdinalIgnoreCase)})");
            openItem.Click += (_, _) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo(targetUrl) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    _statusBanner.ShowMessage($"Could not open ComfyUI in browser: {ex.Message}", AppleBadgeTone.Red);
                }
            };
            menu.Items.Add(openItem);

            var startRestartItem = new ToolStripMenuItem("Start / Restart Headless ComfyUI");
            startRestartItem.Click += async (_, _) => await StartOrRestartHeadlessComfyUiWithUiAsync(forceRestart: isRunning || _comfyHost.IsStarting);
            menu.Items.Add(startRestartItem);

            var stopItem = new ToolStripMenuItem("Stop ComfyUI")
            {
                Enabled = _comfyHost.IsOwnedByLimeHub || _comfyHost.IsRunning || _comfyHost.IsStarting,
            };
            stopItem.Click += async (_, _) => await StopHeadlessComfyUiWithUiAsync();
            menu.Items.Add(stopItem);

            return menu;
        });
    }

    private void ShowChatMoreMenu(Control anchor)
    {
        ApplePopupHelper.ToggleMenu(anchor, () =>
        {
            var menu = new ContextMenuStrip { Renderer = new AppleMenuRenderer(), ShowImageMargin = false };

            var reloadChat = new ToolStripMenuItem("↻ Reload Embedded Chat");
            reloadChat.Click += async (_, _) => await RestartEmbeddedDshAndReloadChatAsync();
            menu.Items.Add(reloadChat);

            var manageModels = new ToolStripMenuItem("⚙ Manage Models");
            manageModels.Click += (_, _) =>
            {
                _strataSubTabIndex = 4; // Downloads & Run
                _mainTabs.SelectedIndex = 4;
            };
            menu.Items.Add(manageModels);

            var restartStrata = new ToolStripMenuItem("⚡ Restart Strata Engine");
            restartStrata.Click += async (_, _) => await ExecuteRestartOnlyAsync();
            menu.Items.Add(restartStrata);

            bool hasComfy = _appsSnap.ComfyUiInstalled || _comfyHost.IsRunning || _comfyHost.IsStarting || ComfyUiHostService.ResolveRuntime().IsAvailable;
            if (hasComfy)
            {
                menu.Items.Add(new ToolStripSeparator());
                var restartComfy = new ToolStripMenuItem("◆ Restart ComfyUI");
                restartComfy.Click += async (_, _) => await RestartHeadlessComfyUiWithUiAsync();
                menu.Items.Add(restartComfy);
            }

            return menu;
        });
    }

    private async Task EnsureComfyUiBackgroundAsync()
    {
        try
        {
            if (!_prefs.AutoStartComfyUi) return;
            if (_comfyHost.IsRunning || _comfyHost.IsStarting) return;

            var rt = await Task.Run(ComfyUiHostService.ResolveRuntime);
            if (!rt.IsAvailable) return;

            AppendLog($"[ComfyUI] Auto-starting headless ComfyUI in background ({rt.SourceLabel})…");
            var res = await _comfyHost.EnsureStartedAsync(AppendLog);
            if (!IsDisposed && IsHandleCreated)
            {
                BeginInvoke(() =>
                {
                    _appsSnap.ComfyUiInstalled = true;
                    _appsSnap.ComfyUiRunning = _comfyHost.IsRunning || _liveTelemetry.ComfyUiOnline;
                    UpdateChatComfyStatusPill();
                    if (res.Success)
                        AppendLog($"[ComfyUI] Headless server ready at {_comfyHost.CurrentUrl}");
                    else
                        AppendLog($"[ComfyUI] Background auto-start note: {res.Message}");
                });
            }
        }
        catch (Exception ex)
        {
            AppendLog($"[ComfyUI] Background startup error: {ex.Message}");
        }
    }

    private Task RestartHeadlessComfyUiWithUiAsync() => StartOrRestartHeadlessComfyUiWithUiAsync(forceRestart: true);

    private async Task StartOrRestartHeadlessComfyUiWithUiAsync(bool forceRestart)
    {
        var rt = await Task.Run(ComfyUiHostService.ResolveRuntime);
        if (!rt.IsAvailable)
        {
            _statusBanner.ShowMessage("ComfyUI is not installed yet — install it from the Setup tab.", AppleBadgeTone.Orange);
            return;
        }

        _statusBanner.ShowMessage(
            forceRestart ? "Restarting headless ComfyUI (127.0.0.1:8000)…" : "Starting headless ComfyUI (127.0.0.1:8000)…",
            AppleBadgeTone.Blue);
        UpdateChatComfyStatusPill();

        var res = forceRestart
            ? await _comfyHost.RestartAsync(AppendLog)
            : await _comfyHost.EnsureStartedAsync(AppendLog);

        if (IsDisposed) return;

        _appsSnap.ComfyUiInstalled = true;
        _appsSnap.ComfyUiRunning = _comfyHost.IsRunning || _liveTelemetry.ComfyUiOnline;
        UpdateChatComfyStatusPill();
        _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Orange);
        if (_mainTabs.SelectedIndex == 0 && !_isBusy)
            RebuildActiveMainTab();
    }

    private async Task StopHeadlessComfyUiWithUiAsync()
    {
        _statusBanner.ShowMessage("Stopping headless ComfyUI…", AppleBadgeTone.Blue);
        await _comfyHost.StopAsync(AppendLog);
        if (IsDisposed) return;

        _liveTelemetry.ComfyUiOnline = false;
        _liveTelemetry.ComfyUiUrl = null;
        _appsSnap.ComfyUiRunning = AppInstallerService.IsProcessRunning("ComfyUI");
        UpdateChatComfyStatusPill();
        _statusBanner.ShowMessage("Stopped headless ComfyUI background host.", AppleBadgeTone.Green);
        if (_mainTabs.SelectedIndex == 0 && !_isBusy)
            RebuildActiveMainTab();
    }

    private async Task StartEmbeddedStackAndOpenChatAsync(bool autoSwitchToChat)
    {
        if (_chatStarting) return;
        _chatStarting = true;

        EnsureChatContainerCreated();
        if (autoSwitchToChat && _mainTabs.SelectedIndex != 8)
            _mainTabs.SelectedIndex = 8;

        // Kick off headless ComfyUI silently in the background so Chat opens immediately without waiting
        _ = EnsureComfyUiBackgroundAsync();

        SetChatSplashStatus("Starting Strata, Embedded AI Chat & background services…\n1/3 Starting headless Strata model engine (127.0.0.1:47831)…", startBtnEnabled: false);
        try
        {
            // 1. Start headless Strata host if runtime is available
            var strataRt = BundledRuntimeService.ResolveStrataRuntime();
            if (strataRt.IsAvailable)
            {
                var sRes = await _strataHost.EnsureStartedAsync(AppendLog);
                if (!sRes.Success)
                {
                    AppendLog($"[Chat] Strata host warning: {sRes.Message}");
                }
                else
                {
                    _strataNativeState = await _strataHost.GetNativeStateAsync(refresh: true);
                    // Auto-load the first ready model if nothing is loaded yet
                    if (_strataNativeState.ActiveReadyInstance is null &&
                        _strataNativeState.Instances.Count == 0 &&
                        _strataNativeState.Catalog.FirstOrDefault(c => c.IsReady) is { } firstReady)
                    {
                        SetChatSplashStatus($"Starting Strata, Embedded AI Chat & background services…\nLoading {firstReady.Label} into Strata…", startBtnEnabled: false);
                        await _strataHost.LoadModelAsync(firstReady.ModelId, unloadOthersFirst: false);
                    }
                }
            }

            // 2. Ensure auto-model bridge (lime-active-model) is wired into the active DSH profile
            SetChatSplashStatus("Starting Strata, Embedded AI Chat & background services…\n2/3 Wiring automatic model bridge & plugins…", startBtnEnabled: false);
            _appInstaller.EnsureStrataDshBridge(_prefs.PreferredDshProfile, _strataSnap.Models, AppendLog);

            // 3. Start headless DeepSeek Harness server for the active profile (loads ALL installed DSH plugins!)
            SetChatSplashStatus("Starting Strata, Embedded AI Chat & background services…\n3/3 Opening Embedded AI Chat…", startBtnEnabled: false);
            var dshRes = await _dshHost.EnsureStartedAsync(_prefs.PreferredDshProfile, AppendLog);
            if (!dshRes.Success || string.IsNullOrEmpty(_dshHost.CurrentUrl))
            {
                SetChatSplashStatus(
                    $"Could not start Embedded AI Chat: {dshRes.Message}\nOpen Setup to install or repair runtimes.",
                    startBtnEnabled: true);
                _statusBanner.ShowMessage(dshRes.Message, AppleBadgeTone.Orange);
                return;
            }

            // 4. Initialize WebView2 and navigate to the embedded DSH URL
            bool navOk = await NavigateChatWebViewAsync(_dshHost.CurrentUrl);
            if (navOk)
            {
                _dshNeedsRestart = false;
                if (_chatSplashPanel is not null) _chatSplashPanel.Visible = false;
                if (_chatWebView is not null) _chatWebView.Visible = true;
                UpdateChatActiveModelHeader();
                UpdateChatComfyStatusPill();
                _statusBanner.ShowMessage("Embedded AI Chat ready — Strata & background services running inside LIME Hub.", AppleBadgeTone.Green);
            }
        }
        catch (Exception ex)
        {
            SetChatSplashStatus($"Startup error: {ex.Message}", startBtnEnabled: true);
            _statusBanner.ShowMessage($"Embedded Chat failed: {ex.Message}", AppleBadgeTone.Red);
        }
        finally
        {
            _chatStarting = false;
            RefreshAllState(showToast: false, allowAutoSelect: false);
        }
    }

    private async Task<bool> NavigateChatWebViewAsync(string url)
    {
        if (_chatWebView is null || _chatWebView.IsDisposed) return false;
        try
        {
            if (!_chatWebViewInitialized)
            {
                string userDataDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "LimeHub",
                    "WebView2");
                Directory.CreateDirectory(userDataDir);

                var env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
                await _chatWebView.EnsureCoreWebView2Async(env);

                _chatWebView.CoreWebView2.Settings.AreDevToolsEnabled = true;
                _chatWebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
                _chatWebView.CoreWebView2.NewWindowRequested += (_, args) =>
                {
                    // Open external web links in user's browser instead of spawning stray popups
                    if (!string.IsNullOrWhiteSpace(args.Uri) &&
                        !args.Uri.StartsWith("http://127.0.0.1:", StringComparison.OrdinalIgnoreCase))
                    {
                        args.Handled = true;
                        try
                        {
                            Process.Start(new ProcessStartInfo(args.Uri) { UseShellExecute = true });
                        }
                        catch { /* Ignore */ }
                    }
                };
                _chatWebViewInitialized = true;
            }

            _chatNavigatedUrl = url;
            _chatWebView.CoreWebView2.Navigate(url);
            return true;
        }
        catch (Exception ex)
        {
            SetChatSplashStatus(
                $"WebView2 could not initialize ({ex.Message}).\nInstall Microsoft Edge WebView2 Runtime to view the embedded Chat tab.",
                startBtnEnabled: true);
            return false;
        }
    }

    private async Task RestartEmbeddedDshAndReloadChatAsync()
    {
        if (_chatStarting) return;
        _chatStarting = true;
        try
        {
            EnsureChatContainerCreated();
            if (_chatSplashPanel is not null) _chatSplashPanel.Visible = true;
            if (_chatWebView is not null) _chatWebView.Visible = false;
            SetChatSplashStatus("Reloading Embedded AI Chat & plugins…", startBtnEnabled: false);

            _appInstaller.EnsureStrataDshBridge(_prefs.PreferredDshProfile, _strataSnap.Models, AppendLog);
            var res = await _dshHost.RestartAsync(_prefs.PreferredDshProfile, AppendLog);
            if (!res.Success || string.IsNullOrEmpty(_dshHost.CurrentUrl))
            {
                SetChatSplashStatus($"Reload failed: {res.Message}", startBtnEnabled: true);
                _statusBanner.ShowMessage(res.Message, AppleBadgeTone.Red);
                return;
            }

            if (await NavigateChatWebViewAsync(_dshHost.CurrentUrl))
            {
                _dshNeedsRestart = false;
                if (_chatSplashPanel is not null) _chatSplashPanel.Visible = false;
                if (_chatWebView is not null) _chatWebView.Visible = true;
                _statusBanner.ShowMessage("Embedded AI Chat reloaded cleanly with latest plugins & settings.", AppleBadgeTone.Green);
            }
        }
        finally
        {
            _chatStarting = false;
            UpdateChatActiveModelHeader();
            UpdateChatComfyStatusPill();
        }
    }

    private void ShowChatModelPickerMenu(Control anchor)
    {
        ApplePopupHelper.ToggleMenu(anchor, () =>
        {
            var menu = new ContextMenuStrip { Renderer = new AppleMenuRenderer(), ShowImageMargin = false };
            var readyModels = _strataNativeState?.Catalog.Where(c => c.IsReady).ToList() ?? [];

            if (readyModels.Count > 0)
            {
                foreach (var entry in readyModels)
                {
                    var captured = entry;
                    string prefix = entry.IsLoaded ? "● " : "   ";
                    string suffix = entry.IsLoaded ? " (Loaded)" : "";
                    var item = new ToolStripMenuItem($"{prefix}{entry.Label}{suffix}");
                    item.Click += async (_, _) => await LoadStrataModelAndSyncChatAsync(captured.ModelId, captured.Label);
                    menu.Items.Add(item);
                }
            }
            else if (_strataSnap.Models.Count > 0)
            {
                foreach (var m in _strataSnap.Models)
                {
                    var captured = m;
                    string prefix = m.IsCurrentlyLoaded ? "● " : "   ";
                    var item = new ToolStripMenuItem($"{prefix}{m.DisplayName} ({m.QuantTag})");
                    item.Click += async (_, _) => await LoadStrataModelAndSyncChatAsync(captured.ModelName, captured.DisplayName);
                    menu.Items.Add(item);
                }
            }
            else
            {
                var empty = new ToolStripMenuItem("No installed models yet — download one in Models") { Enabled = false };
                menu.Items.Add(empty);
            }

            menu.Items.Add(new ToolStripSeparator());
            var openModels = new ToolStripMenuItem("⬇ Download or Manage Models…");
            openModels.Click += (_, _) =>
            {
                _strataSubTabIndex = 4;
                _mainTabs.SelectedIndex = 4;
            };
            menu.Items.Add(openModels);

            return menu;
        });
    }

    private async Task LoadStrataModelAndSyncChatAsync(string modelId, string displayName)
    {
        if (_isBusy) return;
        SetBusy(true, $"Loading {displayName} in Strata (Chat will auto-switch)…", indeterminate: true);
        try
        {
            var up = await _strataHost.EnsureStartedAsync(AppendLog);
            if (!up.Success)
            {
                _statusBanner.ShowMessage(up.Message, AppleBadgeTone.Red);
                return;
            }

            var res = await _strataHost.LoadModelAsync(modelId, unloadOthersFirst: true);
            _strataNativeState = await _strataHost.GetNativeStateAsync(refresh: true);
            UpdateChatActiveModelHeader();
            _statusBanner.ShowMessage(
                res.Success
                    ? $"Loading {displayName} — Chat automatically routes to it once ready!"
                    : res.Message,
                res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task UnloadActiveStrataModelFromChatAsync()
    {
        if (_isBusy) return;
        SetBusy(true, "Unloading active Strata model to free VRAM…", indeterminate: true);
        try
        {
            var state = await _strataHost.GetNativeStateAsync(refresh: false);
            foreach (var inst in state.Instances)
                await _strataHost.UnloadInstanceAsync(inst.Id);

            _strataNativeState = await _strataHost.GetNativeStateAsync(refresh: true);
            UpdateChatActiveModelHeader();
            _statusBanner.ShowMessage("Unloaded Strata model and freed GPU VRAM.", AppleBadgeTone.Green);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetChatSplashStatus(string text, bool startBtnEnabled)
    {
        if (InvokeRequired)
        {
            try { BeginInvoke(() => SetChatSplashStatus(text, startBtnEnabled)); } catch { /* Shutting down */ }
            return;
        }
        if (_chatSplashStatus is not null && !_chatSplashStatus.IsDisposed)
            _chatSplashStatus.Text = text;
        if (_chatSplashStartBtn is not null && !_chatSplashStartBtn.IsDisposed)
            _chatSplashStartBtn.Enabled = startBtnEnabled;
    }
}
