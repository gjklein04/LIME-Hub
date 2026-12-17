using System.Diagnostics;
using System.Drawing.Text;
using System.Text.Json;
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
    private AppleButton? _chatQualityBtn;
    private AppleButton? _chatUnloadBtn;
    private AppleButton? _chatMoreBtn;
    private WebView2? _chatWebView;
    private bool _chatFullWidth;
    private bool _chatManualProviderOverride;
    private (string Provider, string Model)? _lastObservedChatRoute;
    private string? _lastSyncedStrataAliasKey;
    private string? _lastTelemetryStrataModelId;

    private (string? ModelId, string? DisplayLabel, bool IsLoading, int? MaxContext) ResolveRunningStrataModelInfo()
    {
        string? modelId = null;
        string? displayLabel = null;
        bool isLoading = false;

        if (_strataNativeState?.ActiveOrLoadingInstance is { } inst)
        {
            modelId = !string.IsNullOrWhiteSpace(inst.Model) ? inst.Model : inst.ApiModelId;
            displayLabel = !string.IsNullOrWhiteSpace(inst.Label)
                ? inst.Label
                : (!string.IsNullOrWhiteSpace(inst.ApiModelId) ? inst.ApiModelId : inst.Model);
            isLoading = inst.Status.Equals("loading", StringComparison.OrdinalIgnoreCase);
        }
        else if (_strataSnap.LoadedModel is { } lm && !string.IsNullOrWhiteSpace(lm.ModelId))
        {
            modelId = lm.ModelId;
            isLoading = string.Equals(lm.State, "loading", StringComparison.OrdinalIgnoreCase);
            var matchedCfg = _strataSnap.Models.FirstOrDefault(m => m.IsCurrentlyLoaded && !m.IsVirtualCatalogProfile)
                ?? FindStrataModelConfigForCatalogId(lm.ModelId);
            displayLabel = matchedCfg is not null
                ? $"{matchedCfg.DisplayName} {matchedCfg.QuantTag}".Trim()
                : lm.ModelId;
        }
        else if (!string.IsNullOrWhiteSpace(_liveTelemetry.StrataApiModelId))
        {
            modelId = _liveTelemetry.StrataApiModelId;
            var matchedCfg = FindStrataModelConfigForCatalogId(modelId);
            displayLabel = matchedCfg is not null
                ? $"{matchedCfg.DisplayName} {matchedCfg.QuantTag}".Trim()
                : modelId;
        }

        int? maxContext = null;
        if (!string.IsNullOrWhiteSpace(modelId))
        {
            var cfg = FindStrataModelConfigForCatalogId(modelId)
                ?? _strataSnap.Models.FirstOrDefault(m => m.IsCurrentlyLoaded && !m.IsVirtualCatalogProfile);
            if (cfg is not null)
            {
                try
                {
                    var engineSettings = _strataService.ReadModelEngineSettings(cfg);
                    if (!string.IsNullOrWhiteSpace(engineSettings.MaxContext) &&
                        int.TryParse(engineSettings.MaxContext.Trim(), System.Globalization.NumberStyles.Integer,
                            System.Globalization.CultureInfo.InvariantCulture, out int parsedCtx) &&
                        parsedCtx > 0)
                    {
                        maxContext = parsedCtx;
                    }
                }
                catch { /* Best-effort */ }
            }
        }

        return (modelId, displayLabel, isLoading, maxContext);
    }

    private (string Provider, string Model) ObserveExternalChatProviderChange()
    {
        var current = DshHostService.ReadActiveDefaultProviderModel(_prefs.PreferredDshProfile);
        if (_lastObservedChatRoute is { } prev &&
            (!string.Equals(current.Provider, prev.Provider, StringComparison.OrdinalIgnoreCase) ||
             !string.Equals(current.Model, prev.Model, StringComparison.OrdinalIgnoreCase)))
        {
            if (!string.Equals(current.Provider, "strata", StringComparison.OrdinalIgnoreCase))
            {
                // User explicitly switched to Unsloth or another provider inside the DeepSeek Harness UI.
                _chatManualProviderOverride = true;
                SendMedia(new { type = "lime-route", local = false });
            }
            else
            {
                // User returned to Strata inside the DeepSeek Harness UI.
                _chatManualProviderOverride = false;
                SendMedia(new { type = "lime-route", local = true });
            }
        }
        _lastObservedChatRoute = current;
        return current;
    }

    /// <summary>
    /// Automatically keeps LIME Chat defaulted to whichever model is currently running (or loading) in Strata,
    /// while respecting explicit manual overrides to Unsloth or other providers during the session.
    /// </summary>
    private void SyncChatDefaultToRunningStrata(bool forceDefaultToStrata = false)
    {
        var (runningModelId, runningLabel, _, maxCtx) = ResolveRunningStrataModelInfo();

        // Keep the `lime-active-model` display label & context window synced with Strata's active model
        string aliasKey = $"{runningLabel ?? ""}|{maxCtx?.ToString() ?? ""}";
        if (!string.Equals(aliasKey, _lastSyncedStrataAliasKey, StringComparison.Ordinal))
        {
            _lastSyncedStrataAliasKey = aliasKey;
            AppInstallerService.SyncActiveStrataModelAliasToDsh(
                _prefs.PreferredDshProfile,
                runningLabel,
                maxCtx,
                AppendLog);
        }

        var current = ObserveExternalChatProviderChange();
        if (_isBusy && !forceDefaultToStrata)
            return;

        if (_chatManualProviderOverride && !forceDefaultToStrata)
            return;

        bool strataHasActiveModel = !string.IsNullOrWhiteSpace(runningModelId);
        if (!strataHasActiveModel)
            return;

        bool alreadyStrataAuto =
            string.Equals(current.Provider, "strata", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(current.Model, "lime-active-model", StringComparison.OrdinalIgnoreCase);

        if (alreadyStrataAuto)
        {
            _lastObservedChatRoute = ("strata", "lime-active-model");
            return;
        }

        var result = _dshHost.SwitchActiveProviderModel(_prefs.PreferredDshProfile, "strata", "lime-active-model");
        if (result.Success)
        {
            _lastObservedChatRoute = ("strata", "lime-active-model");
            SendMedia(new { type = "lime-route", local = true });
            AppendLog($"[Chat] Auto-selected running Strata model ({runningLabel ?? runningModelId}) as default.");
        }
        else
        {
            AppendLog($"[Chat] {result.Message}");
        }
    }
    private bool _chatWebViewInitialized;
    private bool _chatStarting;
    private string? _chatNavigatedUrl;
    private bool _chatAuthRetryAttempted;
    private bool _chatNeedsAuthRecovery;
    private string? _lastChatStatusSignature;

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
            TextRenderer.DrawText(g, "LIME Hub", titleF, new Rectangle(4, 0, 92, _chatTopBar.Height), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        };

        _chatModelBadge = new AppleBadge
        {
            Text = "Local · No Model Loaded",
            Tone = AppleBadgeTone.Orange,
            ShowDot = true,
            Cursor = Cursors.Hand,
            Location = new Point(100, 12),
        };
        _chatModelBadge.Click += (_, _) => ShowChatModelPickerMenu(_chatModelBadge);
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
            Text = "Choose model   ▾",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 14f,
            FontSizePt = 9.2f,
            Size = new Size(148, 34),
        };
        _chatSwitchModelBtn.Click += (_, _) => ShowChatModelPickerMenu(_chatSwitchModelBtn);

        _chatQualityBtn = new AppleButton
        {
            Text = "⚡ Auto · Balanced ▾",
            Variant = AppleButtonVariant.Subtle,
            CornerRadius = 14f,
            FontSizePt = 8.4f,
            Size = new Size(144, 30),
        };
        _chatQualityBtn.Click += (_, _) => ShowChatQualityMenu(_chatQualityBtn);
        _toolTip.SetToolTip(_chatQualityBtn, "Adaptive Effort (pairs with Strata Loop bypass), Sampling Preset, Auto-Verify, Project Memory & Log Pruner");
        _chatTopBar.Controls.Add(_chatQualityBtn);
        UpdateChatQualityButtonLabel();

        _chatTopBar.Resize += (_, _) => LayoutChatTopBar();

        // Keep all LIME integration scripts on the separate Harness surface.
        _chatWebView = new WebView2
        {
            Dock = DockStyle.Fill,
            Visible = false,
            DefaultBackgroundColor = AppleTheme.Current.CanvasBackground,
        };

        CreateHarnessWindow();
        _chatSplashPanel = new DoubleBufferedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = AppleTheme.Current.CanvasBackground,
        };

        _chatSplashStartBtn = new AppleButton
        {
            Text = "Open DeepSeek Harness",
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 10f,
            FontSizePt = 9.4f,
            Size = new Size(220, 42),
        };
        _chatSplashStartBtn.Click += async (_, _) => await OpenHarnessAsync();

        _chatSplashStatus = new Label
        {
            Text = "Open DeepSeek Harness to start the local services.",
            ForeColor = AppleTheme.Current.TextSecondary,
            BackColor = Color.Transparent,
            Font = AppleTheme.MakeFont(9.2f, FontStyle.Regular),
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(560, 48),
        };

        _hubCard = new AppleCardPanel { DrawRowDividers = false };
        _hubCard.Paint += PaintHubCard;
        _hubCard.Controls.AddRange([_chatSplashStatus, _chatSplashStartBtn, _chatSwitchModelBtn]);
        _hubProjects = StudioButton(_hubCard, "Projects", 0, 0, 106, () => OpenStudioChat("projects"));
        _hubHardware = StudioButton(_hubCard, "Hardware", 0, 0, 106, () => _mainTabs.SelectedIndex = 5);
        _chatSplashPanel.Controls.Add(_hubCard);
        _chatSplashPanel.Resize += (_, _) => LayoutChatSplash();

        _chatPersistentContainer.Controls.Add(_chatSplashPanel);
        _chatPersistentContainer.Controls.Add(_chatTopBar);
        _canvasHost.Controls.Add(_chatPersistentContainer);
        _chatPersistentContainer.BringToFront();

        UpdateChatComfyStatusPill();
        LayoutChatTopBar();
        LayoutChatSplash();
    }

    private void UpdateChatQualityButtonLabel()
    {
        if (_chatQualityBtn is null || _chatQualityBtn.IsDisposed) return;
        string effortLabel = (_prefs.ChatEffortMode ?? "auto").Trim().ToLowerInvariant() switch
        {
            "off" => "Fast",
            "low" => "Low",
            "medium" => "Med",
            "high" => "Deep",
            _ => "Auto",
        };
        string samplingLabel = (_prefs.ChatSamplingPreset ?? "balanced").Trim().ToLowerInvariant() switch
        {
            "code" => "Code",
            "creative" => "Creative",
            _ => "Balanced",
        };
        string text = $"⚡ {effortLabel} · {samplingLabel} ▾";
        _chatQualityBtn.Text = text;
        using var f = AppleTheme.MakeFont(8.4f, FontStyle.Bold);
        int measured = TextRenderer.MeasureText(text, f).Width + 24;
        _chatQualityBtn.Width = Math.Clamp(measured, 118, 168);
        LayoutChatTopBar();
    }

    private void ApplyChatQualityPrefs(string? toastMessage = null)
    {
        UserPrefsService.Save(_prefs);
        UpdateChatQualityButtonLabel();
        var res = _dshHost.ApplyChatQualitySettings(
            _prefs.PreferredDshProfile,
            _prefs.ChatEffortMode,
            _prefs.ChatSamplingPreset,
            _prefs.ChatAutoVerifyOnEdit,
            _prefs.ChatProjectMemoryEnabled,
            _prefs.ChatToolOutputPrunerEnabled);
        AppendLog($"[Quality] {res.Message}");
        if (!string.IsNullOrEmpty(toastMessage))
        {
            _statusBanner.ShowMessage(
                res.Success ? toastMessage : res.Message,
                res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Orange);
        }
    }

    private void SetDirectReplies(bool enabled)
    {
        _prefs.ChatDirectReplies = enabled;
        UserPrefsService.Save(_prefs);
        var bridge = _dshSnap.Plugins.FirstOrDefault(p => p.PackageName == "dsh-lime-strata-sync");
        bool ready = bridge is { IsInstalled: true, IsEnabled: true } &&
            Version.TryParse(bridge.InstalledVersion?.TrimStart('v', '^', '~'), out var version) && version >= new Version(2, 1);
        _statusBanner.ShowMessage(!enabled ? "Direct replies off." : ready
            ? "Direct replies on for Strata chats. Model responses may vary."
            : "Preference saved. Install or update LIME Strata Sync to 2.1 in Plugins, then reload Chat.",
            enabled && !ready ? AppleBadgeTone.Orange : AppleBadgeTone.Green);
    }

    private void ShowChatQualityMenu(Control anchor)
    {
        ApplePopupHelper.ToggleMenu(anchor, () =>
        {
            var menu = new ContextMenuStrip { Renderer = new AppleMenuRenderer(), ShowImageMargin = false };
            string curEffort = (_prefs.ChatEffortMode ?? "auto").Trim().ToLowerInvariant();
            string curSampling = (_prefs.ChatSamplingPreset ?? "balanced").Trim().ToLowerInvariant();

            void AddHeader(string title) => menu.Items.Add(new ToolStripMenuItem(title) { Enabled = false });

            AddHeader("THINKING EFFORT (STRATA LOOP BYPASS)");
            (string Key, string Label)[] efforts =
            [
                ("auto", "Auto — Adaptive (Fast Q&A · Deep Code)"),
                ("off", "Off — Instant Single-Pass (Loop Bypass)"),
                ("low", "Low — Quick Reasoning"),
                ("medium", "Medium — Balanced"),
                ("high", "High — Deep Reasoning"),
            ];
            foreach (var (key, label) in efforts)
            {
                string captured = key;
                var item = new ToolStripMenuItem(label) { Checked = curEffort == key };
                item.Click += (_, _) =>
                {
                    _prefs.ChatEffortMode = captured;
                    ApplyChatQualityPrefs($"Reasoning effort set to {label.Split('—')[0].Trim()}.");
                };
                menu.Items.Add(item);
            }

            menu.Items.Add(new ToolStripSeparator());
            AddHeader("SAMPLING PRESET (ZERO LATENCY COST)");
            (string Key, string Label)[] samplings =
            [
                ("code", "Code — Temp 0.2 (Sharp & Deterministic)"),
                ("balanced", "Balanced — Temp 0.6 (General & Chat)"),
                ("creative", "Creative — Temp 0.85 (Writing & Ideas)"),
            ];
            foreach (var (key, label) in samplings)
            {
                string captured = key;
                var item = new ToolStripMenuItem(label) { Checked = curSampling == key };
                item.Click += (_, _) =>
                {
                    _prefs.ChatSamplingPreset = captured;
                    ApplyChatQualityPrefs($"Sampling preset set to {label.Split('—')[0].Trim()}.");
                };
                menu.Items.Add(item);
            }

            menu.Items.Add(new ToolStripSeparator());
            AddHeader("QUALITY ACCELERATORS (BUILT-IN)");

            var direct = new ToolStripMenuItem("Direct replies · All Strata models") { Checked = _prefs.ChatDirectReplies };
            direct.Click += (_, _) => SetDirectReplies(!_prefs.ChatDirectReplies);
            menu.Items.Add(direct);

            var verifyItem = new ToolStripMenuItem("Auto-Verify Edits (/verify via fastsh)") { Checked = _prefs.ChatAutoVerifyOnEdit };
            verifyItem.Click += (_, _) =>
            {
                _prefs.ChatAutoVerifyOnEdit = !_prefs.ChatAutoVerifyOnEdit;
                ApplyChatQualityPrefs($"Auto-Verify Edits {(_prefs.ChatAutoVerifyOnEdit ? "enabled" : "disabled")}.");
            };
            menu.Items.Add(verifyItem);

            var memItem = new ToolStripMenuItem("Local Project Memory (/memory · BM25)") { Checked = _prefs.ChatProjectMemoryEnabled };
            memItem.Click += (_, _) =>
            {
                _prefs.ChatProjectMemoryEnabled = !_prefs.ChatProjectMemoryEnabled;
                ApplyChatQualityPrefs($"Local Project Memory {(_prefs.ChatProjectMemoryEnabled ? "enabled" : "disabled")}.");
            };
            menu.Items.Add(memItem);

            var pruneItem = new ToolStripMenuItem("Log Pruner & JSON/<think> Repair") { Checked = _prefs.ChatToolOutputPrunerEnabled };
            pruneItem.Click += (_, _) =>
            {
                _prefs.ChatToolOutputPrunerEnabled = !_prefs.ChatToolOutputPrunerEnabled;
                ApplyChatQualityPrefs($"Log Pruner & JSON Repair {(_prefs.ChatToolOutputPrunerEnabled ? "enabled" : "disabled")}.");
            };
            menu.Items.Add(pruneItem);

            menu.Items.Add(new ToolStripSeparator());
            var openMcps = new ToolStripMenuItem("⬡ AI Quality MCPs (Context7 · Serena AST · Playwright)…");
            openMcps.Click += (_, _) =>
            {
                _mcpSubTabIndex = 0;
                _mainTabs.SelectedIndex = 3;
            };
            menu.Items.Add(openMcps);

            return menu;
        });
    }

    private void UpdateChatTheme()
    {
        if (_chatPersistentContainer is null || _chatPersistentContainer.IsDisposed) return;
        var p = AppleTheme.Current;
        _chatPersistentContainer.BackColor = p.CanvasBackground;
        if (_chatTopBar is { IsDisposed: false }) _chatTopBar.BackColor = p.CanvasBackground;
        if (_chatSplashPanel is { IsDisposed: false }) _chatSplashPanel.BackColor = p.CanvasBackground;
        if (_harnessWindow is { IsDisposed: false }) _harnessWindow.BackColor = p.CanvasBackground;
        _hubCard?.Invalidate(true);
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
            right = _chatMoreBtn.Left - 10;
        }
        if (_chatUnloadBtn is not null && _chatUnloadBtn.Visible)
        {
            _chatUnloadBtn.Location = new Point(right - _chatUnloadBtn.Width, y);
            right = _chatUnloadBtn.Left - 10;
        }
        if (_chatQualityBtn is not null)
        {
            _chatQualityBtn.Location = new Point(right - _chatQualityBtn.Width, y);
            right = _chatQualityBtn.Left - 10;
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
        if (_hubCard == null || _chatSplashStatus == null || _chatSplashStartBtn == null) return;
        int w = Math.Min(780, Math.Max(500, _chatSplashPanel.ClientSize.Width - 40));
        const int h = 482;
        _hubCard.Bounds = new Rectangle((_chatSplashPanel.ClientSize.Width-w)/2,
            Math.Max(10, (_chatSplashPanel.ClientSize.Height-h)/2), w, h);
        _chatSwitchModelBtn!.Location = new Point(w-172,38);
        _chatSplashStatus.Bounds = new Rectangle(16,352,w-32,56);
        _chatSplashStartBtn.Location = new Point(w/2-110,416);
        _hubProjects!.Location = new Point(w/2-228,420);
        _hubHardware!.Location = new Point(w/2+122,420);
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

        if (!_chatStarting && !_appsSnap.DshInstalled)
            SetChatSplashStatus("Install DeepSeek Harness to start chatting.", true);
        else if (!_chatStarting && !_dshHost.IsRunning && !_chatNeedsAuthRecovery)
            SetChatSplashStatus("Open DeepSeek Harness to start the local services.", true);
    }

    private void HideChatTab()
    {
        if (_chatPersistentContainer is not null && !_chatPersistentContainer.IsDisposed)
            _chatPersistentContainer.Visible = false;
        _contentHost.Visible = true;
    }

    private bool IsDshUpdateAvailable() =>
        _appsSnap.DshInstalled &&
        _appsSnap.DshLatest is not null &&
        !string.IsNullOrWhiteSpace(_appsSnap.DshLatest.Version) &&
        !string.Equals(_appsSnap.DshVersion, _appsSnap.DshLatest.Version, StringComparison.OrdinalIgnoreCase);

    private void ShowChatDefaultBanner()
    {
        if (InvokeRequired)
        {
            try { BeginInvoke(ShowChatDefaultBanner); } catch { /* Shutting down */ }
            return;
        }

        var (dshProvider, dshModel) = DshHostService.ReadActiveDefaultProviderModel(_prefs.PreferredDshProfile);
        bool isUnsloth = string.Equals(dshProvider, "unsloth", StringComparison.OrdinalIgnoreCase);
        bool isDeepSeekCloud = !string.IsNullOrWhiteSpace(dshProvider) &&
                               dshProvider.StartsWith("deepseek", StringComparison.OrdinalIgnoreCase);

        string statePrefix = _dshHost.IsRunning
            ? "LIME Harness Ready"
            : (_chatStarting ? "Starting LIME Harness…" : "LIME Harness");
        string updatePart = IsDshUpdateAvailable()
            ? $" · DSH v{_appsSnap.DshLatest!.Version} update available"
            : "";

        if (isUnsloth)
        {
            _statusBanner.ShowMessage($"{statePrefix} · Unsloth · {dshModel}{updatePart}", AppleBadgeTone.Blue);
        }
        else if (isDeepSeekCloud)
        {
            string cloudModel = string.IsNullOrWhiteSpace(dshModel) ? "deepseek-chat" : dshModel;
            _statusBanner.ShowMessage(
                $"{statePrefix} · DeepSeek Cloud: {cloudModel}{updatePart}",
                AppleBadgeTone.Blue);
        }
        else
        {
            var (_, runningLabel, isLoading, _) = ResolveRunningStrataModelInfo();
            string loaded = !string.IsNullOrWhiteSpace(runningLabel)
                ? (isLoading ? $"Loading {runningLabel}…" : runningLabel)
                : "Select Model";
            _statusBanner.ShowMessage(
                $"{statePrefix} · Local Strata: {loaded} (Auto Default){updatePart}",
                _dshHost.IsRunning ? AppleBadgeTone.Green : AppleBadgeTone.Blue);
        }
    }

    private void UpdateChatActiveModelHeader()
    {
        if (InvokeRequired)
        {
            try { BeginInvoke(UpdateChatActiveModelHeader); } catch { /* Shutting down */ }
            return;
        }

        if (_chatModelBadge is null || _chatModelBadge.IsDisposed) return;
        _hubCard?.Invalidate();

        _hubModel = ResolveRunningStrataModelInfo();
        var (_, runningLabel, isLoading, _) = _hubModel;
        if (_mainTabs.SelectedIndex == 8 && CountTotalPendingChanges() == 0)
            _btnBottomPrimary.Enabled = !_isBusy && !_chatStarting && !isLoading && _hubModel.ModelId != null;
        string? loadedName = !string.IsNullOrWhiteSpace(runningLabel) ? runningLabel : null;
        string vramPart = _liveTelemetry.HasGpuMetrics
            ? $" · {_liveTelemetry.VramUsedGb:0.0}/{_liveTelemetry.VramTotalGb:0.#} GB"
            : "";

        var (dshProvider, dshModel) = _chatStarting
            ? DshHostService.ReadActiveDefaultProviderModel(_prefs.PreferredDshProfile)
            : ObserveExternalChatProviderChange();
        bool isUnsloth = string.Equals(dshProvider, "unsloth", StringComparison.OrdinalIgnoreCase);
        bool isDeepSeekCloud = !string.IsNullOrWhiteSpace(dshProvider) &&
                               dshProvider.StartsWith("deepseek", StringComparison.OrdinalIgnoreCase);

        string tooltipText;
        if (isUnsloth)
        {
            _chatModelBadge.Text = $"Unsloth · {Path.GetFileName(dshModel)}";
            _chatModelBadge.Tone = AppleBadgeTone.Blue;
            if (_chatUnloadBtn is not null) _chatUnloadBtn.Visible = false;
            tooltipText = !string.IsNullOrWhiteSpace(loadedName)
                ? $"Unsloth · {dshModel} (manual override). Local Strata running: {loadedName}{vramPart}. Click to switch back to Strata default."
                : $"Unsloth · {dshModel} (manual override). Click to switch models or return to Strata default.";
        }
        else if (isDeepSeekCloud)
        {
            string cloudModel = string.IsNullOrWhiteSpace(dshModel) ? "deepseek-chat" : dshModel;
            _chatModelBadge.Text = $"DeepSeek Cloud: {cloudModel}";
            _chatModelBadge.Tone = AppleBadgeTone.Blue;
            if (_chatUnloadBtn is not null) _chatUnloadBtn.Visible = !string.IsNullOrWhiteSpace(loadedName);
            tooltipText = !string.IsNullOrWhiteSpace(loadedName)
                ? $"Chat is using DeepSeek Cloud ({cloudModel}). Local Strata model still in VRAM: {loadedName}{vramPart}. Click to switch back to Strata default."
                : $"Chat is using DeepSeek Cloud ({cloudModel}). Click to switch back to Local Strata (no login required).";
        }
        else if (!string.IsNullOrWhiteSpace(loadedName) && isLoading)
        {
            _chatModelBadge.Text = "Strata · Loading model…";
            _chatModelBadge.Tone = AppleBadgeTone.Blue;
            if (_chatUnloadBtn is not null) _chatUnloadBtn.Visible = false;
            tooltipText = $"Loading local Strata model ({loadedName}) — Chat will use it automatically once ready.";
        }
        else if (!string.IsNullOrWhiteSpace(loadedName))
        {
            _chatModelBadge.Text = "Chat · Auto (Strata)";
            _chatModelBadge.Tone = AppleBadgeTone.Green;
            if (_chatUnloadBtn is not null) _chatUnloadBtn.Visible = true;
            tooltipText = $"Auto-synced with running Strata model: {loadedName}{vramPart}. Click to switch models or use Unsloth.";
        }
        else if (isLoading)
        {
            _chatModelBadge.Text = "Strata · Loading Model…";
            _chatModelBadge.Tone = AppleBadgeTone.Blue;
            if (_chatUnloadBtn is not null) _chatUnloadBtn.Visible = false;
            tooltipText = "Loading local Strata model (no login needed)…";
        }
        else if (_liveTelemetry.StrataApiOnline || _strataHost.IsOwnedByLimeHub)
        {
            _chatModelBadge.Text = "Strata · Choose a model";
            _chatModelBadge.Tone = AppleBadgeTone.Orange;
            if (_chatUnloadBtn is not null) _chatUnloadBtn.Visible = false;
            tooltipText = "Local Strata engine is ready — click to pick a local model (no login needed).";
        }
        else
        {
            _chatModelBadge.Text = "Strata · Engine Stopped";
            _chatModelBadge.Tone = AppleBadgeTone.Neutral;
            if (_chatUnloadBtn is not null) _chatUnloadBtn.Visible = false;
            tooltipText = "Strata engine is stopped — click to load a local model or switch provider.";
        }

        _toolTip.SetToolTip(_chatModelBadge, tooltipText);
        _chatModelBadgePreferredWidth = _chatModelBadge.Width;
        LayoutChatTopBar();

        string sig = $"{dshProvider}|{dshModel}|{loadedName}|{isLoading}|{_dshHost.IsRunning}|{IsDshUpdateAvailable()}";
        if (!string.Equals(sig, _lastChatStatusSignature, StringComparison.Ordinal))
        {
            _lastChatStatusSignature = sig;
            if (_mainTabs.SelectedIndex == 8 && !_isBusy && !_chatStarting && CountTotalPendingChanges() == 0)
                ShowChatDefaultBanner();
        }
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
            menu.Items.Add("Open workflow editor in LIME", null, async (_, _) => await OpenComfyEditorAsync());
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

            var reloadChat = new ToolStripMenuItem("↻ Reload DeepSeek Harness");
            reloadChat.Click += async (_, _) => await RestartEmbeddedDshAndReloadChatAsync();
            menu.Items.Add(reloadChat);

            var focus = new ToolStripMenuItem("Full-width chat")
            {
                Enabled = _chatWebViewInitialized,
                Checked = _chatFullWidth
            };
            focus.Click += async (_, _) =>
            {
                _chatFullWidth = !_chatFullWidth;
                await SyncChatEmbedThemeAsync();
            };
            menu.Items.Add(focus);
            menu.Items.Add("Repeated thinking · recovery", null, (_, _) => OpenModelSection(2));
            menu.Items.Add("Loop adapter · 2 steps", null, (_, _) => OpenModelSection(1));

            const string swarm = "lime-swarm";
            bool exists = Directory.Exists(Path.Combine(SkillsHubService.GlobalDshSkillsDir, swarm))
                || Directory.Exists(Path.Combine(SkillsHubService.GlobalAgentsSkillsDir, swarm));
            var install = new ToolStripMenuItem(exists ? "LIME Swarm · /lime-swarm" : "Install LIME Swarm skill");
            install.Click += (_, _) =>
            {
                string help = "Use Chat → Swarm for the live team and per-bee models.\nFor the standalone skill, try /lime-swarm Review this change for regressions.\nManage or disable the skill in Skills Hub.";
                if (!exists && !Directory.Exists(Path.Combine(SkillsHubService.GlobalDshSkillsDir, swarm)))
                {
                    var result = _skillsService.SaveCustomSkill(swarm,
                        "On explicit /lime-swarm requests, run a sequential 1-at-a-time Coordinator swarm for single-GPU local PCs.",
                        "", """
                        Use only for an explicit swarm request. Ask for the objective if missing.
                        Run strictly ONE role at a time in sequence — do NOT launch parallel subagents
                        or concurrent tool calls, because this PC runs a single local GPU model.
                        Begin with the Coordinator alone. Inspect the project read-only and define scope.
                        Start with no specialists. Choose the first unblocked project task. Name a bee
                        for the expertise it requires. Give it a deliverable, context and success check.
                        Reuse a bee by title where possible. Create new roles only for missing expertise.
                        Each specialist returns findings and evidence to the Coordinator. Integrate
                        each result before choosing the next assignment. Respect read-only requests.
                        Once integrated, ask a Reviewer to check the complete result.
                        Route issues through the Coordinator for up to two rounds of corrections
                        and review. The Coordinator summarizes evidence and any unresolved issues.
                        """, saveToDshDir: true);
                    if (result.Success) QueueChatRefresh();
                    help = result.Success ? "Chat will refresh to discover the new skill.\n" + help : result.Message;
                }
                MessageBox.Show(this, help, "LIME Swarm");
            };
            menu.Items.Add(install);

            menu.Items.Add("Check for Harness updates", null, async (_, _) => await CheckOrUpdateDshFromChatAsync());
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
        _harnessReady = false;
        _chatAuthRetryAttempted = false;
        _chatNeedsAuthRecovery = false;

        EnsureChatContainerCreated();
        if (_chatSplashStartBtn is { IsDisposed: false })
            _chatSplashStartBtn.Text = "Open DeepSeek Harness";
        if (autoSwitchToChat && _mainTabs.SelectedIndex != 8)
            _mainTabs.SelectedIndex = 8;

        _showWhenReady = true;
        // Kick off headless ComfyUI silently in the background so Chat opens immediately without waiting
        _ = EnsureComfyUiBackgroundAsync();

        SetChatSplashStatus("1 of 3   ·   Starting Strata and restoring your model…", startBtnEnabled: false);
        try
        {
            // 1. Start headless Strata host if runtime is available (or attach to an already-running Strata host)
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
                    await RestoreStrataSessionAsync();
                }
            }
            else if (await _strataHost.IsHostReachableAsync())
            {
                _strataNativeState = await _strataHost.GetNativeStateAsync(refresh: true);
                RememberReadyStrataModel();
            }

            // 2. Ensure auto-model bridge (lime-active-model) is wired into the active DSH profile
            SetChatSplashStatus("2 of 3   ·   Connecting the active model and plugins…", startBtnEnabled: false);
            _appInstaller.EnsureStrataDshBridge(_prefs.PreferredDshProfile, _strataSnap.Models, AppendLog);

            // Default Chat automatically to whichever model is running/loading in Strata before DSH starts
            // (respecting any explicit manual Unsloth/other override the user already selected this session).
            SyncChatDefaultToRunningStrata(forceDefaultToStrata: !_chatManualProviderOverride);
            _dshHost.ApplyChatQualitySettings(
                _prefs.PreferredDshProfile,
                _prefs.ChatEffortMode,
                _prefs.ChatSamplingPreset,
                _prefs.ChatAutoVerifyOnEdit,
                _prefs.ChatProjectMemoryEnabled,
                _prefs.ChatToolOutputPrunerEnabled);

            // 3. Start headless DeepSeek Harness server for the active profile (loads ALL installed DSH plugins!)
            SetChatSplashStatus("3 of 3   ·   Opening DeepSeek Harness…", startBtnEnabled: false);
            var dshRes = await _dshHost.EnsureStartedAsync(_prefs.PreferredDshProfile, AppendLog);
            if (!dshRes.Success || string.IsNullOrEmpty(_dshHost.CurrentUrl))
            {
                SetChatSplashStatus(
                    $"Could not start DeepSeek Harness: {dshRes.Message}\nOpen Setup to install or repair runtimes.",
                    startBtnEnabled: true);
                _statusBanner.ShowMessage(dshRes.Message, AppleBadgeTone.Orange);
                return;
            }

            // 4. Initialize WebView2 and navigate to the embedded DSH URL
            bool navOk = await NavigateChatWebViewAsync(_dshHost.CurrentUrl);
            if (navOk)
            {
                _dshNeedsRestart = false;
                if (_chatWebView is not null) _chatWebView.Visible = true;
                UpdateChatActiveModelHeader();
                UpdateChatComfyStatusPill();
                ShowChatDefaultBanner();
            }
        }
        catch (Exception ex)
        {
            SetChatSplashStatus($"Startup error: {ex.Message}", startBtnEnabled: true);
            _statusBanner.ShowMessage($"DeepSeek Harness failed: {ex.Message}", AppleBadgeTone.Red);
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
                // Create the native parent before initializing a hidden WebView.
                _ = _harnessWindow!.Handle;
                _ = _chatWebView.Handle;
                string userDataDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "LimeHub",
                    "WebView2");
                Directory.CreateDirectory(userDataDir);

                var env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
                await _chatWebView.EnsureCoreWebView2Async(env);

                _chatWebView.CoreWebView2.Settings.AreDevToolsEnabled = true;
                _chatWebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
                await _chatWebView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
                    BuildLimeHarnessEmbedScript(AppleTheme.Current.IsDark));
                SetupProjectAssets(_chatWebView.CoreWebView2);
                var modules = new[] { "ChatLab.js", "ChatGuides.js", "PromptEnhancer.js", "SwarmMemory.js", "GpuQueue.js", "Citrus.js", "ChatContext.js" };
                var guides = new[] { "visual", "interface", "game", "engineering", "research" }
                    .ToDictionary(id => id, id => ChatResource($"lime-{id}.md"));
                var script = ChatResource("ChatTools.js").Replace("/* LIME_MODULES */", string.Join("\n", modules.Select(ChatResource)))
                    .Replace("/* LIME_GUIDES */ {}", JsonSerializer.Serialize(guides));
                await _chatWebView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(script);

                _chatWebView.KeyDown += (_, ke) =>
                {
                    if (ke.KeyData != (Keys.Control | Keys.K)) return;
                    ke.Handled = ke.SuppressKeyPress = true;
                    BeginInvoke(OpenCommandPalette);
                };
                _chatWebView.CoreWebView2.WebMessageReceived += ChatWebView_WebMessageReceived;
                _chatWebView.CoreWebView2.NavigationStarting += (_,_) =>
                {
                    ClearSwarm();
                    _projectWatch?.Dispose();
                    _projectWatch = null;
                    _review = null;
                    _enhancing?.Cancel();
                    _libraryLoaded = false;
                    _lastHeartbeat = default;
                };
                _chatWebView.CoreWebView2.NavigationCompleted += ChatWebView_NavigationCompleted;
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
                _chatWebView.ZoomFactor = _prefs.ChatScale / 100d;
                _chatWebViewInitialized = true;
            }

            _workflowPanel?.Hide();
            _chatNavigatedUrl = url;
            _chatWebView.CoreWebView2.Navigate(url);
            return true;
        }
        catch (Exception ex)
        {
            SetChatSplashStatus(
                $"WebView2 could not initialize ({ex.Message}).\nInstall Microsoft Edge WebView2 Runtime to view DeepSeek Harness.",
                startBtnEnabled: true);
            return false;
        }
    }

    private async Task SyncChatEmbedThemeAsync()
    {
        if (!_chatWebViewInitialized || _chatWebView is null || _chatWebView.IsDisposed)
            return;

        try
        {
            var core = _chatWebView.CoreWebView2;
            if (core is null) return;
            string isDarkLiteral = AppleTheme.Current.IsDark ? "true" : "false";
            await core.ExecuteScriptAsync($"document.documentElement.toggleAttribute('data-lime-focus', {_chatFullWidth.ToString().ToLowerInvariant()}); if (window.__limeApplyTheme) window.__limeApplyTheme({isDarkLiteral});");
        }
        catch
        {
            // Ignore transient script errors while WebView2 navigates or shuts down
        }
    }

    private bool FreeSearchEnabled => !NetworkGuard.OfflineMode &&
        _dshSnap.ActiveProfile.Equals(_dshHost.ActiveProfile, StringComparison.OrdinalIgnoreCase) &&
        _dshSnap.Plugins.Any(p => p.PackageName == "dsh-free-search" && p.IsInstalled && p.IsEnabled && !p.IsHostIncompatible);

    private async Task SendSearchStatusAsync()
    {
        bool active = FreeSearchEnabled && await _dshHost.StageContextAsync("""{"probe":true}""");
        if (!IsDisposed) SendMedia(new { type = "lime-search-status", active = active && FreeSearchEnabled });
    }

    private async Task SendChatContextAsync(string ticket, JsonElement message)
    {
        // The WebView can retain old state while Offline Mode or the profile changes.
        bool cancel = message.TryGetProperty("cancel", out var c) && c.ValueKind == JsonValueKind.True;
        string? topic = FreeSearchEnabled && message.TryGetProperty("topic", out var q) && q.ValueKind == JsonValueKind.String
            ? q.GetString() : null;
        string request = cancel ? JsonSerializer.Serialize(new { ticket, cancel }) : JsonSerializer.Serialize(new
        {
            ticket, topic,
            enhance = message.TryGetProperty("enhance", out var enhance) && enhance.ValueKind == JsonValueKind.True,
            session = message.GetProperty("session").GetString(),
            text = message.GetProperty("text").GetString(),
            context = message.GetProperty("context").GetString()
        });
        var ok = await _dshHost.StageContextAsync(request);
        if (!IsDisposed) SendMedia(new { type = "lime-context-ready", ticket, ok });
    }

    private void ChatWebView_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            if (!Uri.TryCreate(_chatNavigatedUrl, UriKind.Absolute, out var chat) ||
                !Uri.TryCreate(e.Source, UriKind.Absolute, out var source) ||
                !chat.IsLoopback || chat.GetLeftPart(UriPartial.Authority) != source.GetLeftPart(UriPartial.Authority)) return;
            string rawJson = e.WebMessageAsJson;
            if (string.IsNullOrWhiteSpace(rawJson)) return;

            using var doc = JsonDocument.Parse(rawJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return;
            if (!doc.RootElement.TryGetProperty("type", out var typeProp)) return;

            string? msgType = typeProp.GetString();
            if (msgType == "lime-quick-commands") { BeginInvoke(OpenCommandPalette); return; }
            if (msgType == "lime-search-status") { _ = SendSearchStatusAsync(); return; }
            if (msgType == "lime-context")
            {
                var ticket = doc.RootElement.GetProperty("ticket").GetString();
                if (Guid.TryParse(ticket, out _)) _ = SendChatContextAsync(ticket, doc.RootElement.Clone());
                return;
            }
            if (msgType == "lime-studio-ready")
            {
                _ = LibraryAsync();
                SendMedia(new {type="lime-gpu-media",busy=_mediaActive || _sendingMedia});
                return;
            }
            if (msgType == "lime-lab")
            {
                var request=doc.RootElement.Clone();
                BeginInvoke(()=>_ = ProjectRequestAsync(request));
                return;
            }
            if (msgType == "lime-enhance") { _ = EnhanceAsync(doc.RootElement.Clone()); return; }
            if (msgType == "lime-enhance-cancel") { _enhancing?.Cancel(); return; }
            if (msgType == "lime-swarm-route")
            {
                _ = PrepareBeeAsync(doc.RootElement.Clone());
                return;
            }
            if (msgType == "lime-swarm-cancel")
            {
                if (doc.RootElement.GetProperty("run").GetString() == _swarmRun) ClearSwarm();
                return;
            }
            if (msgType == "lime-project-models")
            {
                SendMedia(new { type = "lime-project-models", models = (_strataNativeState?.Catalog ?? [])
                    .Where(m => m.IsReady && m.IsInstalled).Select(m => new { id = m.ModelId, label = m.Label }) });
                return;
            }
            if (msgType == "lime-project-load")
            {
                string? id = doc.RootElement.GetProperty("id").GetString();
                var model = _strataNativeState?.Catalog.FirstOrDefault(m => m.ModelId == id && m.IsReady && m.IsInstalled);
                if (model != null) BeginInvoke(async () =>
                {
                    if (_isBusy || _chatGenerating || _mediaActive || CountTotalPendingChanges() > 0)
                    {
                        SendMedia(new { type = "lime-notice", message = "Finish the current task and save pending edits before switching." });
                        return;
                    }
                    if (MessageBox.Show(ChatDialogOwner, $"Load {model.Label} in Strata and switch Chat? This can unload other models.",
                        "Project model",MessageBoxButtons.OKCancel) == DialogResult.OK)
                        await LoadStrataModelAndSyncChatAsync(model.ModelId, model.Label);
                });
                return;
            }
            if (msgType == "lime-project-files")
            {
                BeginInvoke(() =>
                {
                    using var pick = new OpenFileDialog { Title = "Add local paths to project notes", Multiselect = true };
                    if (pick.ShowDialog(ChatDialogOwner) == DialogResult.OK)
                        SendMedia(new { type = "lime-project-files", files = pick.FileNames.Take(20) });
                });
                return;
            }
            if (msgType == "lime-library-save" && doc.RootElement.TryGetProperty("library", out var library)
                && library.ValueKind == JsonValueKind.Object)
            {
                _ = LibraryAsync(library.GetRawText());
                return;
            }
            if (msgType == "lime-export")
            {
                var text = doc.RootElement.GetProperty("text").GetString() ?? "";
                bool markdown = doc.RootElement.GetProperty("markdown").GetBoolean();
                BeginInvoke(() => ExportStudioText(text, markdown));
                return;
            }
            if (msgType == "lime-dictate")
            {
                var session = doc.RootElement.GetProperty("session").GetString() ?? "";
                BeginInvoke(() => _ = DictateAsync(session));
                return;
            }
            if (msgType == "lime-activity")
            {
                _lastHeartbeat = DateTime.UtcNow;
                _chatGenerating = doc.RootElement.GetProperty("busy").GetBoolean();
                if (_chatGenerating) _lastChatActivity = _lastHeartbeat;
                return;
            }
            if (msgType == "lime-folder") { BeginInvoke(PickChatFolder); return; }
            if (msgType == "lime-media-setup" && doc.RootElement.TryGetProperty("mode", out var workflow))
            {
                _ = SetupMediaAsync(workflow.GetString() ?? "");
                return;
            }
            if (msgType == "lime-media-pick") { PickMediaImages(); return; }
            if (msgType == "lime-media-recent" && doc.RootElement.TryGetProperty("name", out var output))
            {
                if (_recentImages.TryGetValue(output.GetString() ?? "", out var file)) SelectMediaImages([file]);
                return;
            }
            if (msgType == "lime-media-run") { _ = RunMediaAsync(doc.RootElement.Clone()); return; }
            if (msgType == "lime-comfy-editor") { _ = OpenComfyEditorAsync(); return; }
            if (msgType == "lime-comfy-status") { _ = ReportComfyQueueAsync(); return; }
            if (string.Equals(msgType, "lime-ready", StringComparison.OrdinalIgnoreCase))
            {
                _ = SyncChatEmbedThemeAsync();
                UpdateChatActiveModelHeader();
            }
            else if (string.Equals(msgType, "lime-provider-check", StringComparison.OrdinalIgnoreCase))
            {
                UpdateChatActiveModelHeader();
            }
        }
        catch
        {
            // Never throw from WebView2 message callbacks
        }
    }

    private async void ChatWebView_NavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (IsDisposed || _chatWebView is null || _chatWebView.IsDisposed)
            return;

        try
        {
            if (!e.IsSuccess)
            {
                if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                    HarnessNavigationFailed($"Could not open DeepSeek Harness ({e.WebErrorStatus}). Try reconnecting.");
                return;
            }
            await SyncChatEmbedThemeAsync();

            var core = _chatWebView.CoreWebView2;
            if (core is null) return;

            string? authCheck = await core.ExecuteScriptAsync(
                "(function(){try{var t=(document.body&&document.body.innerText)?document.body.innerText:'';return t.toLowerCase().indexOf('dsh web authentication required')!==-1;}catch(_){return false;}})()");

            if (string.Equals(authCheck, "true", StringComparison.OrdinalIgnoreCase))
            {
                string? currentUrl = _dshHost.CurrentUrl;
                if (!_chatAuthRetryAttempted &&
                    !string.IsNullOrWhiteSpace(currentUrl) &&
                    currentUrl.Contains("token=", StringComparison.OrdinalIgnoreCase))
                {
                    _chatAuthRetryAttempted = true;
                    AppendLog("[Chat] Detected unauthenticated DSH web response — auto-retrying tokenized URL once…");
                    _chatNavigatedUrl = currentUrl;
                    core.Navigate(currentUrl);
                    return;
                }

                _chatNeedsAuthRecovery = true;
                AppendLog("[Chat] Embedded DSH session authentication still required after retry — showing recovery panel.");
                HarnessNavigationFailed("Your local session expired. Reconnect to get a fresh session.");
            }
            else
            {
                _chatNeedsAuthRecovery = false;
                _harnessReady = true;
                SetChatSplashStatus("Manage models and plugins here. Keep LIME running while using DeepSeek Harness.", true);
                if (_showWhenReady) ShowHarnessWindow();
                UpdateChatActiveModelHeader();
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing && !_harnessReady)
                HarnessNavigationFailed("Could not finish opening DeepSeek Harness. Reconnect to retry.");
            AppendLog("[DSH] Navigation failed: " + ex.GetType().Name);
        }
    }

    private static string BuildLimeHarnessEmbedScript(bool isDark)
    {
        using var logo = typeof(MainForm).Assembly.GetManifestResourceStream("LimeHub.png")!;
        using var buffer = new MemoryStream();
        logo.CopyTo(buffer);
        string limeIcon = Convert.ToBase64String(buffer.ToArray());
        string initialDark = isDark ? "true" : "false";
        return $$"""
        (function () {
          if (top !== self) return;
          if (window.__limeHarnessEmbedInstalled) {
            if (window.__limeApplyTheme) window.__limeApplyTheme({{initialDark}});
            return;
          }
          window.__limeHarnessEmbedInstalled = true;

          // Embedded LIME Harness is always a desktop WebView2 host. Opt out of dsh-pocket's
          // phone mobile-nav override (which otherwise activates at <=1023px and collides with
          // dsh-claude-style's 56px sidebar track, crushing _centerCol into a 56px left strip).
          try {
            if (window.localStorage) {
              window.localStorage.setItem('dsh-pocket.layout', 'desktop');
            }
          } catch (_) {}

          var STYLE_ID = 'lime-hub-harness-skin';
          var BRAND_TEST_RE = /\bDeepSeek\s+Harness\b/i;
          var BRAND_RE = /\bDeepSeek\s+Harness\b/gi;
          var SKIP_TAGS = { SCRIPT: true, STYLE: true, TEXTAREA: true, INPUT: true, PRE: true, CODE: true };
          var currentDark = {{initialDark}};
          var isMutatingBrand = false;
          var brandTimer = null;
          var providerTimer = null;
          var lastProviderPing = 0;
          var readyPosted = false;

          var SKIN_CSS = [
            '#root { width:100%; min-width:0; height:100dvh; }',
            '#root [style*="grid-template-columns"]:has(> [data-rightbar-col]) { width:100%; min-width:0; box-sizing:border-box; }',
            '#root [class$="_centerCol"] { box-sizing:border-box; padding-inline-end:var(--lime-hive-space, 0px); }',
            // Always expose the native expand icon on the compact rail. Expanded navigation floats over Chat.
            '#root [data-sidebar-toggle] [class*="_railMark"] { display:none !important; }',
            '#root [data-sidebar-toggle] [class*="_panelIcon"] { display:block !important; opacity:1 !important; visibility:visible !important; transform:none !important; }',
            '#root [data-sidebar-collapsed] [data-sidebar-toggle], #root [data-sidebar-opener] { color:var(--lime-link) !important; background:var(--lime-accent-soft) !important; border-radius:10px; }',
            '#root [class$="_sidebarCol"] button[class*="_newSession"], #root [data-composer-card] button[aria-label="Add files or run commands"] { background:var(--lime-input) !important; color:var(--lime-text) !important; }',
            '#root [class$="_sidebarCol"] button[class*="_newSession"]:hover, #root [data-composer-card] button[aria-label="Add files or run commands"]:hover { background:var(--lime-accent-soft) !important; }',
            'html:not([data-lime-focus]) #root [class$="_frame"][data-lime-sidebar-peek="open"]:not([data-sidebar-drawer]) { grid-template-columns:var(--lime-peek-columns, 56px minmax(0,1fr) minmax(0,0px)) !important; transition:none !important; }',
            'html:not([data-lime-focus]) #root [class$="_frame"][data-lime-sidebar-peek="open"]:not([data-sidebar-drawer]) > [class$="_sidebarCol"] { position:absolute; grid-area:auto; inset:0 auto 0 0; z-index:40; width:max-content; box-shadow:6px 0 24px rgba(0, 0, 0, 0.28); }',
            'html:not([data-lime-focus]) #root [class$="_frame"][data-lime-sidebar-peek="open"]:not([data-sidebar-drawer]) > [class$="_handle"][data-side="sidebar"] { display:none; }',
            // Defense-in-depth: if dsh-pocket ever stamps data-mobile-nav="frame" alongside dsh-claude-style at 768-1023px, keep column 1 full-width so _centerCol can never collapse to 56px.
            'html:not([data-lime-focus]) body[data-dsh-claude-style] #root [class$="_frame"][data-mobile-nav="frame"]:not([data-sidebar-drawer]) { grid-template-columns:minmax(0,1fr) 0px 0px !important; }',
            'html[data-lime-focus] #root [class$="_frame"]:has(> [class$="_centerCol"]) { display:grid !important; width:100% !important; grid-template-columns:0 minmax(0,1fr) 0 !important; }',
            'html[data-lime-focus] #root [class$="_frame"]:has(> [class$="_centerCol"]) > :is([class$="_sidebarCol"],[class$="_rightbarCol"],[class$="_handle"],[data-shell-leading],[data-sidebar-mask]) { display:none !important; }',
            'html[data-lime-focus] #root [class$="_centerCol"] { grid-area:1 / 2 !important; min-width:0; width:100% !important; box-sizing:border-box; }',
            'html[data-lime-focus] #root [class$="_centerCol"] :is([class$="_mainPanel"],[class$="_scrollBody"],[class$="_composerSeat"],[class*="_composerStack"],[class$="_viewArea"],[class$="_column"]) { min-width:0 !important; width:100% !important; max-width:100% !important; box-sizing:border-box; }',
            ':root[data-lime-theme="dark"] {',
            '  color-scheme: dark;',
            '  --lime-canvas: #0B0D10;',
            '  --lime-surface: #12151A;',
            '  --lime-input: #191D24;',
            '  --lime-border: rgba(255, 255, 255, 0.08);',
            '  --lime-border-focus: rgba(74, 222, 128, 0.45);',
            '  --lime-accent: #22C55E;',
            '  --lime-accent-bright: #4ADE80;',
            '  --lime-accent-soft: rgba(34, 197, 94, 0.16);',
            '  --lime-text: #F3F5F8;',
            '  --lime-text-muted: #9AA3B2;',
            '  --lime-scroll-thumb: #2A313C;',
            '  --lime-scroll-hover: #4ADE80;',
            '  --dsw-specific-sidebar-fill: var(--lime-surface);',
            '  --background: #0B0D10;',
            '  --bg-primary: #0B0D10;',
            '  --bg-secondary: #12151A;',
            '  --bg-tertiary: #191D24;',
            '  --surface: #12151A;',
            '  --card: #12151A;',
            '  --sidebar-background: #12151A;',
            '  --input: #191D24;',
            '  --primary: #22C55E;',
            '  --accent: #4ADE80;',
            '  --ring: #4ADE80;',
            '}',
            ':root[data-lime-theme="light"] {',
            '  color-scheme: light;',
            '  --lime-canvas: #F5F6F8;',
            '  --lime-surface: #FFFFFF;',
            '  --lime-input: #FFFFFF;',
            '  --lime-border: rgba(15, 23, 42, 0.10);',
            '  --lime-border-focus: rgba(22, 163, 74, 0.45);',
            '  --lime-accent: #16A34A;',
            '  --lime-accent-bright: #22C55E;',
            '  --lime-accent-soft: rgba(22, 163, 74, 0.12);',
            '  --lime-text: #14181F;',
            '  --lime-text-muted: #5A6475;',
            '  --lime-scroll-thumb: #C8CFD9;',
            '  --lime-scroll-hover: #16A34A;',
            '  --dsw-specific-sidebar-fill: var(--lime-surface);',
            '  --background: #F5F6F8;',
            '  --bg-primary: #F5F6F8;',
            '  --bg-secondary: #FFFFFF;',
            '  --bg-tertiary: #FFFFFF;',
            '  --surface: #FFFFFF;',
            '  --card: #FFFFFF;',
            '  --sidebar-background: #FFFFFF;',
            '  --input: #FFFFFF;',
            '  --primary: #16A34A;',
            '  --accent: #16A34A;',
            '  --ring: #16A34A;',
            '}',
            // Use the desktop app mark in DSH's brand slots, keeping its sidebar toggle intact.
            ':root { --lime-mark: url("data:image/png;base64,{{limeIcon}}"); }',
            '[data-slot="sidebar.brand.mark"] > svg, [data-slot="conversation.hero.brand.mark"] > svg { display:none !important; }',
            '[data-slot="sidebar.brand.mark"]::before, [data-slot="conversation.hero.brand.mark"]::before { content:""; display:inline-block; width:26px; height:26px; background:var(--lime-mark) center/contain no-repeat; vertical-align:middle; }',
            '[data-slot="sidebar.brand.name"] > * { display:none !important; }',
            '[data-slot="sidebar.brand.name"]::before { content:"LIME Harness"; font:600 15px "Segoe UI",sans-serif; color:var(--lime-text); }',
            '[data-slot="conversation.hero.brand.mark"]::before { width:40px; height:40px; }',
            '[class*="_headline"]:has([data-slot="conversation.hero.brand.mark"]) [class*="_titleGroup"] > span { display:none; }',
            '[class*="_headline"]:has([data-slot="conversation.hero.brand.mark"]) [class*="_titleGroup"]::before { content:"LIME Harness"; font-weight:600; }',
            '[data-composer-card] button[aria-label="Send message"] { background:var(--lime-action) !important; color:var(--lime-action-text) !important; }',
            // Bind the DSH and bundled skin palettes to the host's live theme.
            ':root[data-lime-theme="dark"] { --lime-link:#67e996; --lime-action:#4ade80; --lime-action-hover:#86efac; --lime-action-text:#082711; }',
            ':root[data-lime-theme="light"] { --lime-link:#116633; --lime-action:#15783c; --lime-action-hover:#116633; --lime-action-text:#fff; }',
            ':root[data-lime-theme], :root[data-lime-theme] body, :root[data-lime-theme] body #root {',
            '  --dsw-alias-bg-base: var(--lime-canvas) !important;',
            '  --dsh-claude-canvas: var(--lime-canvas) !important;',
            '  --dsh-tone-canvas: var(--lime-canvas) !important;',
            '  --dsw-alias-bg-layer-1: var(--lime-surface) !important;',
            '  --dsw-alias-bg-overlay: var(--lime-surface) !important;',
            '  --dsw-specific-sidebar-fill: var(--lime-surface) !important;',
            '  --dsh-claude-card: var(--lime-surface) !important;',
            '  --dsh-claude-sidebar-canvas: var(--lime-surface) !important;',
            '  --dsh-tone-overlay: var(--lime-surface) !important;',
            '  --dsw-specific-input-major: var(--lime-input) !important;',
            '  --dsw-alias-bg-layer-2: var(--lime-input) !important;',
            '  --dsw-alias-label-primary: var(--lime-text) !important;',
            '  --dsh-tone-canvas-ink: var(--lime-text) !important;',
            '  --dsw-alias-label-secondary: var(--lime-text-muted) !important;',
            '  --dsw-alias-label-tertiary: var(--lime-text-muted) !important;',
            '  --dsw-alias-label-caption: var(--lime-text-muted) !important;',
            '  --dsw-alias-brand-primary: var(--lime-accent) !important;',
            '  --dsw-alias-state-business-primary: var(--lime-accent) !important;',
            '  --dsw-alias-button-primary-fill: var(--lime-accent) !important;',
            '  --dsh-tone-accent: var(--lime-accent) !important;',
            '  --dsw-focus-ring-color: var(--lime-accent) !important;',
            '  --dsh-claude-hover-bg: var(--lime-accent-soft) !important;',
            '  --dsw-alias-interactive-bg-hover: var(--lime-accent-soft) !important;',
            '  --dsw-alias-border-l1: var(--lime-border) !important;',
            '  --dsw-alias-border-l2: var(--lime-border) !important;',
            '  --dsw-alias-border-l3: var(--lime-border) !important;',
            '  --dsh-claude-divider: var(--lime-border) !important;',
            '  --dsw-alias-link: var(--lime-link) !important;',
            '  --dsw-alias-brand-text: var(--lime-link) !important;',
            '  --dsh-claude-link: var(--lime-link) !important;',
            '  --dsw-font-family: "Segoe UI Variable", "Segoe UI", sans-serif !important;',
            '  accent-color: var(--lime-accent);',
            '}',
            'html[data-lime-theme] #root :is([class$="_mainPanel"],[class$="_scrollBody"],[class$="_composerSeat"]) { background-color:var(--lime-canvas) !important; }',
            'html[data-lime-theme] #root [class*="_composerStack"] { box-shadow:none !important; outline:none !important; }',
            'html[data-lime-theme] #root [data-composer-card]:focus-within { box-shadow:0 0 0 1px var(--lime-border-focus) !important; }',
            'html[data-lime-theme] #root :is([data-dsh-claude-home-panel],.dsh-claude-home-panel,.dsh-claude-crab,.dsh-claude-deepy,.dsh-claude-whalegirl) { display:none !important; }',
            'html[data-lime-theme] :is([role="dialog"],[role="menu"],[role="listbox"]) { color:var(--lime-text); background-color:var(--lime-surface) !important; border:1px solid var(--lime-border); border-radius:14px; }',
            'html[data-lime-theme] [data-menu-material] { --dsw-menu-surface-fill:var(--lime-surface) !important; --dsw-menu-backdrop-filter:none !important; }',
            'html[data-lime-theme] #root :is(aside,[class$="_sidebarCol"]) :is([aria-current="page"],[aria-selected="true"]) { background:var(--lime-accent-soft) !important; color:var(--lime-link) !important; }',
            'html[data-lime-theme] #root :is(button,a):focus-visible { outline:2px solid var(--lime-link); outline-offset:2px; }',
            'html, body, #root, #app {',
            '  background-color: var(--lime-canvas) !important;',
            '  color: var(--lime-text);',
            '}',
            'aside, [data-sidebar], #root [class$="_sidebarCol"] {',
            '  background-color: var(--lime-surface) !important;',
            '  border-color: var(--lime-border) !important;',
            '}',
            'textarea, input[type="text"], input[type="search"], input[type="url"], input[type="email"], input[type="password"], [contenteditable="true"] {',
            '  background-color: var(--lime-input);',
            '  border-color: var(--lime-border);',
            '  caret-color: var(--lime-accent-bright);',
            '}',
            'textarea:focus, input:focus, [contenteditable="true"]:focus {',
            '  outline-color: var(--lime-accent);',
            '  border-color: var(--lime-border-focus) !important;',
            '  box-shadow: 0 0 0 2px var(--lime-accent-soft) !important;',
            '}',
            'a, button[data-active="true"], [aria-current="page"] {',
            '  accent-color: var(--lime-accent);',
            '}',
            '::selection {',
            '  background: var(--lime-accent-soft);',
            '  color: inherit;',
            '}',
            '* {',
            '  scrollbar-width: thin;',
            '  scrollbar-color: var(--lime-scroll-thumb) transparent;',
            '}',
            '::-webkit-scrollbar {',
            '  width: 6px;',
            '  height: 6px;',
            '}',
            '::-webkit-scrollbar-track {',
            '  background: transparent;',
            '}',
            '::-webkit-scrollbar-thumb {',
            '  background-color: var(--lime-scroll-thumb);',
            '  border-radius: 999px;',
            '}',
            '::-webkit-scrollbar-thumb:hover {',
            '  background-color: var(--lime-scroll-hover);',
            '}'
          ].join('\n');

          function postToHost(payload) {
            try {
              if (window.chrome && window.chrome.webview && typeof window.chrome.webview.postMessage === 'function') {
                window.chrome.webview.postMessage(payload);
              }
            } catch (_) {}
          }

          function ensureStyleElement() {
            var host = document.head || document.documentElement;
            if (!host) return;
            var el = document.getElementById(STYLE_ID);
            if (!el) {
              el = document.createElement('style');
              el.id = STYLE_ID;
              el.type = 'text/css';
              el.textContent = SKIN_CSS;
              host.appendChild(el);
            } else if (el.textContent !== SKIN_CSS) {
              el.textContent = SKIN_CSS;
            }
          }

          function applyTheme(isDarkFlag) {
            currentDark = !!isDarkFlag;
            var mode = currentDark ? 'dark' : 'light';
            var root = document.documentElement;
            if (root) {
              root.dataset.limeTheme = mode;
              root.style.colorScheme = mode;
              if (root.classList) {
                root.classList.toggle('dark', currentDark);
                root.classList.toggle('light', !currentDark);
              }
            }
            ensureStyleElement();
          }

          window.__limeApplyTheme = applyTheme;

          function replaceBrandString(text) {
            if (!text || !BRAND_TEST_RE.test(text)) return text;
            BRAND_RE.lastIndex = 0;
            return text.replace(BRAND_RE, 'LIME Harness');
          }

          function rebrandTitle() {
            try {
              if (!document.title) {
                document.title = 'LIME Harness';
                return;
              }
              var next = replaceBrandString(document.title);
              if (next !== document.title) {
                document.title = next;
              }
            } catch (_) {}
          }

          function shouldSkipElement(el) {
            if (!el || el.nodeType !== 1) return false;
            if (SKIP_TAGS[el.tagName]) return true;
            if (el.isContentEditable) return true;
            if (el.closest && el.closest('pre,code,textarea,input,[contenteditable="true"]')) return true;
            return false;
          }

          function rebrandElementAttributes(el) {
            if (!el || el.nodeType !== 1 || shouldSkipElement(el)) return;
            var attrs = ['title', 'aria-label', 'placeholder', 'alt'];
            for (var i = 0; i < attrs.length; i++) {
              var attr = attrs[i];
              var val = el.getAttribute(attr);
              if (val) {
                var next = replaceBrandString(val);
                if (next !== val) el.setAttribute(attr, next);
              }
            }
          }

          function rebrandDom() {
            if (isMutatingBrand) return;
            isMutatingBrand = true;
            try {
              ensureStyleElement();
              rebrandTitle();
              var root = document.body || document.documentElement;
              if (!root || !document.createTreeWalker) return;

              var walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
              var node;
              while ((node = walker.nextNode())) {
                var parent = node.parentElement;
                if (!parent || shouldSkipElement(parent)) continue;
                var val = node.nodeValue;
                if (!val) continue;
                var next = replaceBrandString(val);
                if (next !== val) {
                  node.nodeValue = next;
                }
              }

              var labeled = root.querySelectorAll('[title],[aria-label],[placeholder],[alt]');
              for (var j = 0; j < labeled.length; j++) {
                rebrandElementAttributes(labeled[j]);
              }
            } catch (_) {
            } finally {
              isMutatingBrand = false;
            }
          }

          function scheduleRebrand() {
            if (brandTimer !== null) return;
            brandTimer = window.setTimeout(function () {
              brandTimer = null;
              rebrandDom();
            }, 200);
          }

          function scheduleProviderCheck() {
            var now = Date.now();
            if (now - lastProviderPing < 1200) {
              if (providerTimer === null) {
                providerTimer = window.setTimeout(function () {
                  providerTimer = null;
                  lastProviderPing = Date.now();
                  postToHost({ type: 'lime-provider-check' });
                }, 1200);
              }
              return;
            }
            lastProviderPing = now;
            postToHost({ type: 'lime-provider-check' });
          }

          function notifyReadyOnce() {
            if (readyPosted) return;
            readyPosted = true;
            postToHost({ type: 'lime-ready', title: document.title || 'LIME Harness' });
          }

          function startObservers() {
            applyTheme(currentDark);
            rebrandDom();
            notifyReadyOnce();

            if (typeof MutationObserver === 'function' && document.documentElement) {
              var obs = new MutationObserver(function () {
                if (!isMutatingBrand) scheduleRebrand();
              });
              obs.observe(document.documentElement, {
                childList: true,
                subtree: true
              });
            }

            document.addEventListener('click', function () { scheduleProviderCheck(); }, true);
            document.addEventListener('change', function () { scheduleProviderCheck(); }, true);
            window.addEventListener('hashchange', function () {
              scheduleRebrand();
              scheduleProviderCheck();
            });
            window.addEventListener('popstate', function () {
              scheduleRebrand();
              scheduleProviderCheck();
            });
          }

          applyTheme(currentDark);
          if (document.readyState === 'loading') {
            document.addEventListener('DOMContentLoaded', startObservers, { once: true });
          } else {
            startObservers();
          }
        })();
        """;
    }

    private int _chatRefreshGeneration;

    private async void QueueChatRefresh()
    {
        int generation = ++_chatRefreshGeneration;
        do
        {
            await Task.Delay(650);
            if (IsDisposed || Disposing || generation != _chatRefreshGeneration) return;
        } while (_chatStarting || _isBusy);
        await RefreshEmbeddedChatAfterApplyAsync();
    }

    private Task<OperationResult> RestartOwnedStrataAsync() =>
        _strataHost.IsOwnedByLimeHub ? _strataHost.RestartAsync(AppendLog) :
            Task.FromResult(new OperationResult(true, "Saved for the next local engine start."));

    private async Task<OperationResult> RefreshEmbeddedChatAfterApplyAsync()
    {
        ++_chatRefreshGeneration;
        if (_chatStarting)
        {
            QueueChatRefresh();
            return new(true, "Chat refresh queued.");
        }
        if (!_dshHost.IsRunning && !_chatWebViewInitialized)
            return new(true, "Changes will load when you open Chat.");
        _dshNeedsRestart = true;
        try { await RestartEmbeddedDshAndReloadChatAsync(); }
        catch (Exception ex) { AppendLog($"[Chat] {ex.Message}"); }
        return _dshNeedsRestart
            ? new(false, "Changes saved. DeepSeek Harness could not reload. Use Reload DeepSeek Harness to retry.")
            : new(true, "DeepSeek Harness refreshed.");
    }

    private async Task RestartEmbeddedDshAndReloadChatAsync()
    {
        if (_chatStarting) return;
        _chatStarting = true;
        _harnessReady = false;
        _chatAuthRetryAttempted = false;
        _chatNeedsAuthRecovery = false;
        try
        {
            EnsureChatContainerCreated();
            if (_chatSplashStartBtn is { IsDisposed: false })
                _chatSplashStartBtn.Text = "Open DeepSeek Harness";
            _showWhenReady |= _harnessWindow?.Visible == true;
            if (_chatWebView is not null) _chatWebView.Visible = false;
            SetChatSplashStatus("Reloading DeepSeek Harness & plugins…", startBtnEnabled: false);

            _appInstaller.EnsureStrataDshBridge(_prefs.PreferredDshProfile, _strataSnap.Models, AppendLog);
            SyncChatDefaultToRunningStrata(forceDefaultToStrata: !_chatManualProviderOverride);
            _dshHost.ApplyChatQualitySettings(
                _prefs.PreferredDshProfile,
                _prefs.ChatEffortMode,
                _prefs.ChatSamplingPreset,
                _prefs.ChatAutoVerifyOnEdit,
                _prefs.ChatProjectMemoryEnabled,
                _prefs.ChatToolOutputPrunerEnabled);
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
                if (_chatWebView is not null) _chatWebView.Visible = true;
                if (_mainTabs.SelectedIndex == 8) ShowChatDefaultBanner();
            }
        }
        finally
        {
            _chatStarting = false;
            UpdateChatActiveModelHeader();
            UpdateChatComfyStatusPill();
        }
    }

    private sealed record LocalModelRow(string Id, string Label, string Provider, bool Loaded, bool Loading, bool Selected);

    private void ShowChatModelPickerMenu(Control anchor)
    {
        int width = Math.Min(400, Screen.FromControl(anchor).WorkingArea.Width - 36);
        Point offset = ReferenceEquals(anchor, _chatModelBadge)
            ? new Point(0, anchor.Height + 6)
            : new Point(Math.Min(0, anchor.Width - width), anchor.Height + 6);

        ApplePopupHelper.ToggleMenu(anchor, () =>
        {
            var p = AppleTheme.Current;
            var menu = new ContextMenuStrip { Renderer = new AppleMenuRenderer(), ShowImageMargin = false };
            var (provider, model) = ObserveExternalChatProviderChange();
            bool isStrataProvider = string.Equals(provider, "strata", StringComparison.OrdinalIgnoreCase);
            bool isUnslothProvider = string.Equals(provider, "unsloth", StringComparison.OrdinalIgnoreCase);
            var active = _strataNativeState?.ActiveOrLoadingInstance;
            var rows = new List<LocalModelRow>();
            foreach (var m in _strataNativeState?.Catalog.Where(x => x.IsInstalled && x.IsReady) ?? [])
            {
                bool ready = m.IsLoaded && string.Equals(m.LoadedStatus, "ready", StringComparison.OrdinalIgnoreCase);
                bool loading = m.IsLoaded && string.Equals(m.LoadedStatus, "loading", StringComparison.OrdinalIgnoreCase);
                bool matchesActive = active is not null &&
                    (string.Equals(active.Id, m.LoadedInstanceId, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(active.Model, m.ModelId, StringComparison.OrdinalIgnoreCase));
                bool selected = isStrataProvider && (ready || loading) &&
                    (matchesActive || string.Equals(model, m.ModelId, StringComparison.OrdinalIgnoreCase));
                rows.Add(new(m.ModelId, m.Label, "Strata", ready, loading, selected));
            }
            if (rows.Count == 0)
            {
                foreach (var m in _strataSnap.Models.Where(x => !x.IsVirtualCatalogProfile && File.Exists(x.FilePath)))
                {
                    bool loading = m.IsCurrentlyLoaded && string.Equals(m.LoadedState, "loading", StringComparison.OrdinalIgnoreCase);
                    bool ready = m.IsCurrentlyLoaded && !loading;
                    rows.Add(new(m.ModelName, m.DisplayName + " " + m.QuantTag, "Strata", ready, loading,
                        m.IsCurrentlyLoaded && isStrataProvider));
                }
            }
            if (isUnslothProvider && !string.IsNullOrWhiteSpace(model))
            {
                rows.Add(new(model, model, "Unsloth", false, false, true));
            }

            var panel = new Panel { Size = new Size(width, 320), BackColor = p.CardBackground };
            var headerLabel = new Label
            {
                Text = "INSTALLED LOCAL MODELS",
                Bounds = new Rectangle(14, 10, width - 28, 16),
                Font = AppleTheme.MakeFont(7.2f, FontStyle.Bold),
                ForeColor = p.TextTertiary,
                BackColor = Color.Transparent,
            };
            var searchHost = new AppleRoundedInputPanel
            {
                Bounds = new Rectangle(12, 30, width - 24, 32),
                CornerRadius = 9f,
                FillColor = p.CanvasBackground,
            };
            var search = new TextBox
            {
                PlaceholderText = "Search installed models…",
                Bounds = new Rectangle(10, 6, searchHost.Width - 20, 20),
                Font = AppleTheme.MakeFont(8.8f),
            };
            searchHost.AttachTextBox(search);

            const int listTop = 68;
            var list = new ListBox
            {
                Bounds = new Rectangle(6, listTop, width - 12, 240),
                BorderStyle = BorderStyle.None,
                BackColor = p.CardBackground,
                ForeColor = p.TextPrimary,
                DrawMode = DrawMode.OwnerDrawFixed,
                IntegralHeight = false,
                ItemHeight = 48,
                DisplayMember = nameof(LocalModelRow.Label),
            };
            var empty = new Label
            {
                Bounds = list.Bounds,
                ForeColor = p.TextSecondary,
                Font = AppleTheme.MakeFont(8.4f),
                TextAlign = ContentAlignment.MiddleCenter,
            };
            panel.Controls.AddRange([headerLabel, searchHost, list, empty]);
            menu.Items.Add(new ToolStripControlHost(panel) { Padding = Padding.Empty, Margin = Padding.Empty, AutoSize = false, Size = panel.Size });
            if (!isStrataProvider || _chatManualProviderOverride)
            {
                var (_, runningLabel, _, _) = ResolveRunningStrataModelInfo();
                string returnLabel = !string.IsNullOrWhiteSpace(runningLabel)
                    ? $"↩ Use running Strata model ({runningLabel})"
                    : "↩ Follow Strata automatically (Default)";
                menu.Items.Add(returnLabel, null, async (_, _) => await ReturnChatToStrataDefaultAsync());
            }
            if (_strataNativeState?.ActiveOrLoadingInstance is not null)
                menu.Items.Add("Edit running Strata model…", null, (_, _) => EditRunningModel());
            menu.Items.Add("Browse and download models…", null, (_, _) => OpenModelSection(4));
            void Filter()
            {
                var prior = list.SelectedItem;
                list.BeginUpdate();
                list.Items.Clear();
                foreach (var entry in rows.Where(x => (x.Label + " " + x.Provider).Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(x => x.Selected).ThenByDescending(x => x.Loaded).ThenByDescending(x => x.Loading).ThenBy(x => x.Label))
                    list.Items.Add(entry);
                if (list.Items.Count > 0) list.SelectedIndex = prior != null && list.Items.Contains(prior) ? list.Items.IndexOf(prior) : 0;
                list.EndUpdate();
                empty.Text = rows.Count == 0 ? "No local models yet. Browse below to install one." : "No matching installed models";
                empty.Visible = list.Items.Count == 0;
                list.Visible = list.Items.Count != 0;
                if (list.Items.Count == 0) empty.BringToFront();
                panel.Height = listTop + 8 + 48 * Math.Clamp(list.Items.Count, 1, 5);
                list.Height = empty.Height = panel.Height - listTop - 8;
                menu.Items[0].Height = panel.Height;
                menu.PerformLayout();
                menu.Invalidate();
            }
            list.DrawItem += (_, e) =>
            {
                if (e.Index < 0 || list.Items[e.Index] is not LocalModelRow item) return;
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                var b = e.Bounds;
                using (var bg = new SolidBrush(p.CardBackground))
                    g.FillRectangle(bg, b);
                if (e.State.HasFlag(DrawItemState.Selected))
                {
                    var pill = new RectangleF(b.X + 4, b.Y + 2, b.Width - 8, b.Height - 4);
                    using var path = AppleTheme.RoundedRect(pill, 9f);
                    using var fill = new SolidBrush(AppleTheme.WithAlpha(p.AccentBlue, p.IsDark ? 42 : 24));
                    g.FillPath(fill, path);
                }
                var dotColor = item.Selected ? p.Green : ((item.Loaded || item.Loading) ? p.AccentBlue : p.TextTertiary);
                using (var dotBrush = new SolidBrush(dotColor))
                    g.FillEllipse(dotBrush, b.X + 14, b.Y + 19, 8, 8);
                var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
                using var titleFont = AppleTheme.MakeFont(9.0f, FontStyle.Bold);
                using var subFont = AppleTheme.MakeFont(7.8f, FontStyle.Regular);
                TextRenderer.DrawText(g, item.Label, titleFont, new Rectangle(b.X + 30, b.Y + 5, b.Width - 62, 20), p.TextPrimary, flags);
                string statusText = item.Provider == "Strata"
                    ? (item.Selected
                        ? (item.Loading ? "  ·  Loading (Auto Default)" : "  ·  Active (Auto Default)")
                        : item.Loaded ? "  ·  Running in Strata" : item.Loading ? "  ·  Loading…" : "  ·  Installed")
                    : (item.Selected ? "  ·  Active (Override)" : "  ·  Available");
                TextRenderer.DrawText(g, item.Provider + statusText,
                    subFont, new Rectangle(b.X + 30, b.Y + 25, b.Width - 52, 18), item.Selected ? p.AccentBlue : p.TextSecondary, flags);
                if (item.Selected)
                {
                    using var checkFont = AppleTheme.MakeFont(10.0f, FontStyle.Bold);
                    TextRenderer.DrawText(g, "✓", checkFont, new Rectangle(b.Right - 30, b.Y, 24, b.Height), p.AccentBlue,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
            };
            async Task SelectModel()
            {
                if (list.SelectedItem is not LocalModelRow selected) return;
                menu.Close();
                if (selected.Selected) return;
                if (selected.Provider == "Strata") await LoadStrataModelAndSyncChatAsync(selected.Id, selected.Label);
                else await SwitchChatProviderAsync("unsloth", selected.Id, "Unsloth · " + selected.Label);
            }
            search.TextChanged += (_, _) => Filter();
            list.MouseClick += async (_, e) => { if (e.Button == MouseButtons.Left && list.IndexFromPoint(e.Location) >= 0) await SelectModel(); };
            search.KeyDown += (_, e) => { if (e.KeyCode == Keys.Down && list.Items.Count > 0) { e.SuppressKeyPress = true; list.Focus(); } };
            foreach (Control input in new Control[] { search, list })
                input.KeyDown += async (_, e) =>
                {
                    if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await SelectModel(); }
                    if (e.KeyCode == Keys.Escape) menu.Close();
                };
            Filter();
            menu.Opened += async (_, _) =>
            {
                search.Focus();
                var available = await DshHostService.GetInstalledUnslothModelsAsync(_prefs.PreferredDshProfile);
                if (menu.IsDisposed || !menu.Visible || available.Length == 0) return;
                var existingUnsloth = new HashSet<string>(
                    rows.Where(r => r.Provider == "Unsloth").Select(r => r.Id),
                    StringComparer.OrdinalIgnoreCase);
                bool added = false;
                foreach (var id in available)
                {
                    if (!existingUnsloth.Add(id)) continue;
                    rows.Add(new LocalModelRow(id, id, "Unsloth", false, false,
                        isUnslothProvider && string.Equals(model, id, StringComparison.OrdinalIgnoreCase)));
                    added = true;
                }
                if (added) Filter();
            };
            return menu;
        }, offset);
    }

    private async Task SwitchChatProviderAsync(string provider, string modelId, string displayLabel)
    {
        if (_isBusy) return;
        SetBusy(true, $"Switching Chat to {displayLabel}…", indeterminate: true);
        try
        {
            var res = await Task.Run(() =>
                _dshHost.SwitchActiveProviderModel(_prefs.PreferredDshProfile, provider, modelId));
            if (res.Success)
            {
                _chatManualProviderOverride = !string.Equals(provider, "strata", StringComparison.OrdinalIgnoreCase);
                SendMedia(new { type = "lime-route", local = !_chatManualProviderOverride });
                _lastObservedChatRoute = (provider, modelId);
            }
            AppendLog($"[Chat] {res.Message}");
            UpdateChatActiveModelHeader();
            _statusBanner.ShowMessage(
                res.Success
                    ? $"Selected {displayLabel} (manual override — pick any Strata model anytime to return to auto default)."
                    : res.Message,
                res.Success ? AppleBadgeTone.Blue : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task ReturnChatToStrataDefaultAsync()
    {
        if (_isBusy) return;
        _chatManualProviderOverride = false;
        SendMedia(new { type = "lime-route", local = true });

        var (runningModelId, runningLabel, _, _) = ResolveRunningStrataModelInfo();
        if (!string.IsNullOrWhiteSpace(runningModelId))
        {
            await LoadStrataModelAndSyncChatAsync(runningModelId, runningLabel ?? runningModelId);
            return;
        }

        if (_strataNativeState?.StartupModel(_prefs) is { } firstReady)
        {
            await LoadStrataModelAndSyncChatAsync(firstReady.ModelId, firstReady.Label);
            return;
        }

        SetBusy(true, "Returning Chat to automatic Strata default…", indeterminate: true);
        try
        {
            var res = await Task.Run(() =>
                _dshHost.SwitchActiveProviderModel(_prefs.PreferredDshProfile, "strata", "lime-active-model"));
            if (res.Success)
                _lastObservedChatRoute = ("strata", "lime-active-model");
            SyncChatDefaultToRunningStrata(forceDefaultToStrata: true);
            UpdateChatActiveModelHeader();
            _statusBanner.ShowMessage(
                res.Success
                    ? "Chat is now set to follow whichever model runs in Strata automatically."
                    : res.Message,
                res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task CheckOrUpdateDshFromChatAsync()
    {
        if (_isBusy) return;
        if (!RequireOnline("DeepSeek Harness update check")) return;

        await RefreshOnlineReleasesAsync(silent: true);
        if (IsDisposed) return;

        var latest = _appsSnap.DshLatest;
        if (latest is null)
        {
            _statusBanner.ShowMessage("Could not fetch the latest DeepSeek Harness release right now.", AppleBadgeTone.Orange);
            return;
        }

        if (_appsSnap.DshInstalled &&
            !string.IsNullOrWhiteSpace(_appsSnap.DshVersion) &&
            string.Equals(_appsSnap.DshVersion, latest.Version, StringComparison.OrdinalIgnoreCase))
        {
            _statusBanner.ShowMessage($"DeepSeek Harness v{_appsSnap.DshVersion} is already up to date.", AppleBadgeTone.Green);
            return;
        }

        await InstallOrUpdateDshAsync();
        if (!IsDisposed && _mainTabs.SelectedIndex == 8)
        {
            UpdateChatActiveModelHeader();
            ShowChatDefaultBanner();
        }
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

            _chatManualProviderOverride = false;

            bool alreadyActiveOrLoading = _strataNativeState?.ActiveOrLoadingInstance is { } currentInst &&
                                          (string.Equals(currentInst.Model, modelId, StringComparison.OrdinalIgnoreCase) ||
                                           string.Equals(currentInst.ApiModelId, modelId, StringComparison.OrdinalIgnoreCase));
            bool alreadyReady = _strataNativeState?.ActiveReadyInstance is { } ready &&
                                (string.Equals(ready.Model, modelId, StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(ready.ApiModelId, modelId, StringComparison.OrdinalIgnoreCase));

            OperationResult res;
            if (alreadyActiveOrLoading)
            {
                res = new OperationResult(true, $"Switched Chat to Local Strata: {displayName} (Auto Default).");
            }
            else
            {
                res = await _strataHost.LoadModelAsync(modelId, unloadOthersFirst: true);
            }

            if (res.Success)
            {
                SendMedia(new { type = "lime-route", local = true });
                res = _dshHost.SwitchActiveProviderModel(_prefs.PreferredDshProfile, "strata", "lime-active-model");
                if (res.Success)
                    _lastObservedChatRoute = ("strata", "lime-active-model");
            }
            _strataNativeState = await _strataHost.GetNativeStateAsync(refresh: true);
            RememberReadyStrataModel();
            SyncChatDefaultToRunningStrata(forceDefaultToStrata: true);
            UpdateChatActiveModelHeader();
            _statusBanner.ShowMessage(
                res.Success
                    ? (alreadyReady
                        ? $"Switched Chat to Local Strata: {displayName} (Auto Default)."
                        : $"Loading {displayName} — Chat automatically routes to Local Strata once ready!")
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
            if (state.ActiveOrLoadingInstance is not { } inst) return;
            var unloaded = await _strataHost.UnloadInstanceAsync(inst.Id);
            if (!unloaded.Success) { _statusBanner.ShowMessage(unloaded.Message, AppleBadgeTone.Red); return; }

            _strataNativeState = await _strataHost.GetNativeStateAsync(refresh: true);
            SyncChatDefaultToRunningStrata();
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
        _hubCard?.Invalidate();
        if (_chatSplashStatus is not null && !_chatSplashStatus.IsDisposed)
        {
            _chatSplashStatus.Text = text;
            _toolTip.SetToolTip(_chatSplashStatus, text);
        }
        if (_chatSplashStartBtn is not null && !_chatSplashStartBtn.IsDisposed)
        {
            _chatSplashStartBtn.Enabled = startBtnEnabled;
            _chatSplashStartBtn.Text = !_appsSnap.DshInstalled ? "Open setup" :
                !startBtnEnabled ? "Starting…" : _chatNeedsAuthRecovery ? "Reconnect" : "Open DeepSeek Harness";
        }
    }
}
