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
    private AppleButton? _chatSwitchModelBtn;
    private AppleButton? _chatUnloadBtn;
    private AppleButton? _chatReloadBtn;
    private AppleButton? _chatManageStrataBtn;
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

        // Top 46px Active Model & Controls Strip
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
            TextRenderer.DrawText(g, "LIME Chat", titleF, new Rectangle(4, 0, 96, _chatTopBar.Height), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        };

        _chatModelBadge = new AppleBadge
        {
            Text = "No Model Loaded",
            Tone = AppleBadgeTone.Orange,
            ShowDot = true,
            Location = new Point(104, 11),
        };
        _chatTopBar.Controls.Add(_chatModelBadge);

        _chatManageStrataBtn = new AppleButton
        {
            Text = "⚙ Models",
            Variant = AppleButtonVariant.Subtle,
            CornerRadius = 8f,
            FontSizePt = 8.1f,
            Size = new Size(88, 28),
        };
        _chatManageStrataBtn.Click += (_, _) =>
        {
            _strataSubTabIndex = 4; // Downloads & Run
            _mainTabs.SelectedIndex = 4;
        };
        _chatTopBar.Controls.Add(_chatManageStrataBtn);

        _chatReloadBtn = new AppleButton
        {
            Text = "↻ Reload",
            Variant = AppleButtonVariant.Subtle,
            CornerRadius = 8f,
            FontSizePt = 8.1f,
            Size = new Size(84, 28),
        };
        _chatReloadBtn.Click += async (_, _) => await RestartEmbeddedDshAndReloadChatAsync();
        _chatTopBar.Controls.Add(_chatReloadBtn);

        _chatUnloadBtn = new AppleButton
        {
            Text = "Unload",
            Variant = AppleButtonVariant.Danger,
            CornerRadius = 8f,
            FontSizePt = 8.1f,
            Size = new Size(72, 28),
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
            Size = new Size(122, 28),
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

        // Clean LIME Splash Panel shown before embedded DSH + Strata are started
        _chatSplashPanel = new DoubleBufferedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = AppleTheme.Current.CanvasBackground,
        };

        _chatSplashStartBtn = new AppleButton
        {
            Text = "🚀 Start Embedded AI Chat (Strata + DSH)",
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 10f,
            FontSizePt = 9.4f,
            Size = new Size(310, 42),
        };
        _chatSplashStartBtn.Click += async (_, _) => await StartEmbeddedStackAndOpenChatAsync(autoSwitchToChat: true);

        _chatSplashStatus = new Label
        {
            Text = "Runs Strata (local model engine) and DeepSeek Harness (with all installed plugins, skills & MCPs) directly inside LIME Hub.",
            ForeColor = AppleTheme.Current.TextSecondary,
            BackColor = Color.Transparent,
            Font = AppleTheme.MakeFont(9.0f, FontStyle.Regular),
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

        LayoutChatTopBar();
        LayoutChatSplash();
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

        if (_chatManageStrataBtn is not null)
        {
            _chatManageStrataBtn.Location = new Point(right - _chatManageStrataBtn.Width, y);
            right = _chatManageStrataBtn.Left - 6;
        }
        if (_chatReloadBtn is not null)
        {
            _chatReloadBtn.Location = new Point(right - _chatReloadBtn.Width, y);
            right = _chatReloadBtn.Left - 6;
        }
        if (_chatUnloadBtn is not null && _chatUnloadBtn.Visible)
        {
            _chatUnloadBtn.Location = new Point(right - _chatUnloadBtn.Width, y);
            right = _chatUnloadBtn.Left - 6;
        }
        if (_chatSwitchModelBtn is not null)
        {
            _chatSwitchModelBtn.Location = new Point(right - _chatSwitchModelBtn.Width, y);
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
            _chatModelBadge.Text = $"Auto Model: {loadedName}{vramPart}";
            _chatModelBadge.Tone = isLoading ? AppleBadgeTone.Blue : AppleBadgeTone.Green;
            if (_chatUnloadBtn is not null) _chatUnloadBtn.Visible = true;
        }
        else if (_liveTelemetry.StrataApiOnline || _strataHost.IsOwnedByLimeHub)
        {
            _chatModelBadge.Text = "Strata Ready · Click Switch Model to Load";
            _chatModelBadge.Tone = AppleBadgeTone.Orange;
            if (_chatUnloadBtn is not null) _chatUnloadBtn.Visible = false;
        }
        else
        {
            _chatModelBadge.Text = "Engine Stopped";
            _chatModelBadge.Tone = AppleBadgeTone.Neutral;
            if (_chatUnloadBtn is not null) _chatUnloadBtn.Visible = false;
        }

        LayoutChatTopBar();
    }

    private async Task StartEmbeddedStackAndOpenChatAsync(bool autoSwitchToChat)
    {
        if (_chatStarting) return;
        _chatStarting = true;

        EnsureChatContainerCreated();
        if (autoSwitchToChat && _mainTabs.SelectedIndex != 8)
            _mainTabs.SelectedIndex = 8;

        SetChatSplashStatus("1/3 Starting headless Strata model host (127.0.0.1:47831)…", startBtnEnabled: false);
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
                    // Auto-load the first ready model if nothing is loaded yet and auto-load is desired
                    if (_strataNativeState.ActiveReadyInstance is null &&
                        _strataNativeState.Instances.Count == 0 &&
                        _strataNativeState.Catalog.FirstOrDefault(c => c.IsReady) is { } firstReady)
                    {
                        SetChatSplashStatus($"Loading {firstReady.Label} into Strata engine…", startBtnEnabled: false);
                        await _strataHost.LoadModelAsync(firstReady.ModelId, unloadOthersFirst: false);
                    }
                }
            }

            // 2. Ensure auto-model bridge (lime-active-model) is wired into ~/.dsh/profiles/desktop/cordis.patch.yml
            SetChatSplashStatus("2/3 Wiring automatic loaded-model bridge & plugins…", startBtnEnabled: false);
            _appInstaller.EnsureStrataDshBridge(_prefs.PreferredDshProfile, _strataSnap.Models, AppendLog);

            // 3. Start headless DeepSeek Harness server for the active profile (loads ALL installed DSH plugins!)
            SetChatSplashStatus("3/3 Booting embedded DeepSeek Harness + all plugins…", startBtnEnabled: false);
            var dshRes = await _dshHost.EnsureStartedAsync(_prefs.PreferredDshProfile, AppendLog);
            if (!dshRes.Success || string.IsNullOrEmpty(_dshHost.CurrentUrl))
            {
                SetChatSplashStatus(
                    $"Could not start embedded DeepSeek Harness: {dshRes.Message}\nOpen Setup tab to install or bundle runtimes.",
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
                _statusBanner.ShowMessage("Embedded Chat ready — DeepSeek Harness & Strata running inside LIME Hub!", AppleBadgeTone.Green);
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
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(args.Uri) { UseShellExecute = true });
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
            SetChatSplashStatus("Reloading embedded DeepSeek Harness & plugins…", startBtnEnabled: false);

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
                _statusBanner.ShowMessage("Embedded DeepSeek Harness reloaded cleanly with latest plugins & settings.", AppleBadgeTone.Green);
            }
        }
        finally
        {
            _chatStarting = false;
            UpdateChatActiveModelHeader();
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
                var empty = new ToolStripMenuItem("No installed models yet — download one in Strata & Models") { Enabled = false };
                menu.Items.Add(empty);
            }

            menu.Items.Add(new ToolStripSeparator());
            var openModels = new ToolStripMenuItem("⬇ Download or Manage Models in Strata…");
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
            BeginInvoke(() => SetChatSplashStatus(text, startBtnEnabled));
            return;
        }
        if (_chatSplashStatus is not null && !_chatSplashStatus.IsDisposed)
            _chatSplashStatus.Text = text;
        if (_chatSplashStartBtn is not null && !_chatSplashStartBtn.IsDisposed)
            _chatSplashStartBtn.Enabled = startBtnEnabled;
    }
}
