using System.Drawing.Text;
using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    private StrataNativeStateSnapshot? _strataNativeState;
    private bool _refreshingStrataNative;
    private bool _strataShowEngineSettings;
    private bool _strataShowModelSettings;
    private string? _strataSelectedSettingsModelId;
    private StrataModelEngineSettings? _strataEditingEngineSettings;
    private string? _strataEditingEngineSettingsModelId;

    private async Task RefreshStrataNativeStateAsync(bool forceRefresh = false)
    {
        if (_refreshingStrataNative) return;
        _refreshingStrataNative = true;
        try
        {
            var next = await _strataHost.GetNativeStateAsync(refresh: forceRefresh);
            _strataNativeState = next;
            PreferReadyStrata();
            UpdateChatActiveModelHeader();

            if (_mainTabs.SelectedIndex == 4 && _strataSubTabIndex == 4 && !_isBusy)
            {
                RebuildStrataSubTabContent(preserveScroll: true);
            }
        }
        catch { /* Host offline */ }
        finally
        {
            _refreshingStrataNative = false;
        }
    }

    /// <summary>
    /// Clean Strata Models Manager (Installed, Active & Catalog Downloads front-and-center)
    /// with Engine Settings & Storage neatly tucked inside a 1-click collapsible drawer.
    /// Driven directly over loopback HTTP (/api/native/*) against LIME Harness's headless Strata App Host.
    /// </summary>
    private void BuildStrataDownloadsAndRunSubTab(ScrollableContentPanel scroll)
    {
        var state = _strataNativeState;
        bool online = state?.HostReachable == true;
        var rt = BundledRuntimeService.ResolveStrataRuntime();

        int catalogCount = state?.Catalog.Count ?? 0;
        var installedRealModels = _strataSnap.Models.Where(m => !m.IsVirtualCatalogProfile && File.Exists(m.FilePath)).ToList();
        int estH = 74 + (state?.ActiveJob is not null ? 76 : 0) + 28 + Math.Max(1, catalogCount) * 58 + 70
            + (installedRealModels.Count > 0 ? 58 + (_strataShowModelSettings ? 710 : 0) : 0)
            + (_strataShowEngineSettings ? 280 : 0);
        int w = InnerWidthFor(scroll, estH);
        int y = 0;

        // 1. Compact Headless Strata Host Status Bar
        var hostCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, 64),
            DrawRowDividers = false,
        };

        int rightX = w - 12;
        var btnRefreshCat = new AppleButton
        {
            Text = "↻ Refresh",
            Variant = AppleButtonVariant.Subtle,
            CornerRadius = 8f,
            FontSizePt = 8.0f,
            Size = new Size(84, 28),
            Location = new Point(rightX - 84, 18),
            Enabled = !_isBusy && online,
        };
        btnRefreshCat.Click += async (_, _) => await RefreshStrataNativeStateAsync(forceRefresh: true);
        hostCard.Controls.Add(btnRefreshCat);
        rightX = btnRefreshCat.Left - 6;

        if (online)
        {
            var btnStopHost = new AppleButton
            {
                Text = "Stop Host",
                Variant = AppleButtonVariant.Danger,
                CornerRadius = 8f,
                FontSizePt = 8.0f,
                Size = new Size(86, 28),
                Location = new Point(rightX - 86, 18),
                Enabled = !_isBusy && _strataHost.IsOwnedByLimeHub,
            };
            btnStopHost.Click += async (_, _) =>
            {
                await _strataHost.StopAsync(AppendLog);
                _strataNativeState = null;
                UpdateChatActiveModelHeader();
                RebuildStrataSubTabContent();
                _statusBanner.ShowMessage("Stopped headless Strata host.", AppleBadgeTone.Neutral);
            };
            hostCard.Controls.Add(btnStopHost);
            rightX = btnStopHost.Left - 6;
        }
        else
        {
            var btnStartHost = new AppleButton
            {
                Text = "🚀 Start Strata Engine",
                Variant = AppleButtonVariant.Primary,
                CornerRadius = 8f,
                FontSizePt = 8.2f,
                Size = new Size(156, 30),
                Location = new Point(rightX - 156, 17),
                Enabled = !_isBusy && rt.IsAvailable,
            };
            btnStartHost.Click += async (_, _) =>
            {
                SetBusy(true, "Starting headless Strata host inside LIME Harness…", indeterminate: true);
                try
                {
                    var res = await _strataHost.EnsureStartedAsync(AppendLog);
                    _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
                    if (res.Success)
                        _strataNativeState = await _strataHost.GetNativeStateAsync(refresh: true);
                    UpdateChatActiveModelHeader();
                }
                finally
                {
                    SetBusy(false);
                    RebuildStrataSubTabContent();
                }
            };
            hostCard.Controls.Add(btnStartHost);
            rightX = btnStartHost.Left - 6;
        }

        hostCard.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;
            int maxW = Math.Max(160, rightX - 20);
            using var tf = AppleTheme.MakeFont(9.2f, FontStyle.Bold);
            using var sf = AppleTheme.MakeFont(7.8f, FontStyle.Regular);
            string title = online
                ? $"Strata Engine Online ({state?.EngineBackend ?? "local"} {state?.EngineVersion ?? rt.Version ?? ""})".Trim()
                : (rt.IsAvailable ? $"Strata Engine Stopped ({rt.SourceLabel})" : "Strata Runtime Not Found");
            string sub = online
                ? $"Headless 127.0.0.1:47831  •  {(state?.ActiveReadyInstance is { } inst ? $"Active: {inst.Label}" : "No model loaded yet")}"
                : (rt.IsAvailable
                    ? "Start the embedded headless engine to download, load, and run local AI models."
                    : "Run Auto-Setup on the Setup tab or build the unified bundle to include Strata.");
            TextRenderer.DrawText(g, title, tf, new Rectangle(16, 10, maxW, 20), online ? p.Green : p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, sub, sf, new Rectangle(16, 32, maxW, 20), p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        scroll.Controls.Add(hostCard);
        y = hostCard.Bottom + 12;

        // 2. Active Background Job Banner (Downloads / Loads / Updates)
        if (state?.ActiveJob is { } job)
        {
            var jobCard = new AppleCardPanel
            {
                Location = new Point(0, y),
                Size = new Size(w, 64),
                DrawRowDividers = false,
            };

            var btnCancelJob = new AppleButton
            {
                Text = "Cancel",
                Variant = AppleButtonVariant.Danger,
                CornerRadius = 8f,
                FontSizePt = 8.0f,
                Size = new Size(76, 28),
                Location = new Point(w - 88, 18),
                Enabled = !_isBusy,
            };
            btnCancelJob.Click += async (_, _) =>
            {
                var res = await _strataHost.CancelJobAsync(job.Id);
                _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Orange : AppleBadgeTone.Red);
                await RefreshStrataNativeStateAsync(forceRefresh: true);
            };
            jobCard.Controls.Add(btnCancelJob);

            jobCard.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                var p = AppleTheme.Current;
                using var tf = AppleTheme.MakeFont(9.0f, FontStyle.Bold);
                using var sf = AppleTheme.MakeFont(7.9f, FontStyle.Regular);
                string pct = job.ProgressPct is double pr ? $" ({pr:0.#}%)" : "";
                TextRenderer.DrawText(g, $"Running: {job.Kind} {job.Model ?? ""}{pct}".Trim(), tf,
                    new Rectangle(16, 10, w - 116, 20), p.AccentBlue,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, string.IsNullOrWhiteSpace(job.Summary) ? "Working…" : job.Summary, sf,
                    new Rectangle(16, 33, w - 116, 20), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            scroll.Controls.Add(jobCard);
            y = jobCard.Bottom + 12;
        }

        if (!online)
        {
            if (installedRealModels.Count > 0)
            {
                y = AppendPerModelEngineSettingsSection(scroll, installedRealModels, w, y);
            }
            // Trigger one background check if the host may already be up
            if (!_refreshingStrataNative)
                _ = RefreshStrataNativeStateAsync(forceRefresh: false);
            return;
        }

        // 3. Installed Models & Model Catalog Downloads — Front-and-Center!
        var catalog = state?.Catalog ?? [];
        int installedCount = catalog.Count(c => c.IsReady || c.IsInstalled);
        var modelsHdr = CreateSectionLabel($"INSTALLED & CATALOG MODELS ({installedCount} READY • {catalog.Count} TOTAL)", w);
        modelsHdr.Location = new Point(4, y);
        scroll.Controls.Add(modelsHdr);
        y += 20;

        if (catalog.Count == 0)
        {
            var emptyCard = new AppleCardPanel
            {
                Location = new Point(0, y),
                Size = new Size(w, 60),
                DrawRowDividers = false,
            };
            emptyCard.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                using var sf = AppleTheme.MakeFont(8.6f, FontStyle.Regular);
                TextRenderer.DrawText(g, "Strata is still scanning its catalog. Click Refresh in a moment.", sf,
                    new Rectangle(16, 10, w - 32, 40), AppleTheme.Current.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
            scroll.Controls.Add(emptyCard);
            y = emptyCard.Bottom + 14;
        }
        else
        {
            // Order: Loaded first -> Installed/Ready -> Available to download
            var ordered = catalog
                .OrderByDescending(c => c.IsLoaded)
                .ThenByDescending(c => c.IsReady)
                .ThenByDescending(c => c.IsInstalled)
                .ThenBy(c => c.FamilyName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            const int rowH = 58;
            var listCard = new AppleCardPanel
            {
                Location = new Point(0, y),
                Size = new Size(w, ordered.Count * rowH + 6),
                DrawRowDividers = true,
            };

            int rowY = 3;
            foreach (var entry in ordered)
            {
                var captured = entry;
                var rowPanel = new DoubleBufferedPanel
                {
                    Location = new Point(0, rowY),
                    Size = new Size(w, rowH),
                    BackColor = Color.Transparent,
                };

                int btnRight = w - 12;

                if (captured.IsLoaded && !string.IsNullOrEmpty(captured.LoadedInstanceId))
                {
                    var btnChat = new AppleButton
                    {
                        Text = "Open Chat",
                        Variant = AppleButtonVariant.Primary,
                        CornerRadius = 7.5f,
                        FontSizePt = 7.9f,
                        Size = new Size(84, 28),
                        Location = new Point(btnRight - 84, 15),
                    };
                    btnChat.Click += (_, _) => _mainTabs.SelectedIndex = 8;
                    rowPanel.Controls.Add(btnChat);
                    btnRight = btnChat.Left - 6;

                    var btnUnload = new AppleButton
                    {
                        Text = "Unload",
                        Variant = AppleButtonVariant.Danger,
                        CornerRadius = 7.5f,
                        FontSizePt = 7.9f,
                        Size = new Size(70, 28),
                        Location = new Point(btnRight - 70, 15),
                        Enabled = !_isBusy,
                    };
                    btnUnload.Click += async (_, _) =>
                    {
                        var res = await _strataHost.UnloadInstanceAsync(captured.LoadedInstanceId!);
                        _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
                        await RefreshStrataNativeStateAsync(forceRefresh: true);
                    };
                    rowPanel.Controls.Add(btnUnload);
                    btnRight = btnUnload.Left - 6;

                    var matchingCfg = FindStrataModelConfigForCatalogId(captured.ModelId);
                    if (matchingCfg is not null)
                    {
                        var btnSettings = new AppleButton
                        {
                            Text = "⚙ Settings",
                            Variant = AppleButtonVariant.Subtle,
                            CornerRadius = 7.5f,
                            FontSizePt = 7.8f,
                            Size = new Size(80, 28),
                            Location = new Point(btnRight - 80, 15),
                            Enabled = !_isBusy,
                        };
                        btnSettings.Click += (_, _) => OpenModelSettingsForConfig(matchingCfg);
                        rowPanel.Controls.Add(btnSettings);
                        btnRight = btnSettings.Left - 8;
                    }
                }
                else if (captured.IsReady)
                {
                    var btnLoad = new AppleButton
                    {
                        Text = "▶ Start Model",
                        Variant = AppleButtonVariant.Primary,
                        CornerRadius = 7.5f,
                        FontSizePt = 7.9f,
                        Size = new Size(102, 28),
                        Location = new Point(btnRight - 102, 15),
                        Enabled = !_isBusy,
                    };
                    btnLoad.Click += async (_, _) =>
                    {
                        await LoadStrataModelAndSyncChatAsync(captured.ModelId, captured.Label);
                        await RefreshStrataNativeStateAsync(forceRefresh: true);
                    };
                    rowPanel.Controls.Add(btnLoad);
                    btnRight = btnLoad.Left - 6;

                    var matchingCfg = FindStrataModelConfigForCatalogId(captured.ModelId);
                    if (matchingCfg is not null)
                    {
                        var btnSettings = new AppleButton
                        {
                            Text = "⚙ Settings",
                            Variant = AppleButtonVariant.Subtle,
                            CornerRadius = 7.5f,
                            FontSizePt = 7.8f,
                            Size = new Size(80, 28),
                            Location = new Point(btnRight - 80, 15),
                            Enabled = !_isBusy,
                        };
                        btnSettings.Click += (_, _) => OpenModelSettingsForConfig(matchingCfg);
                        rowPanel.Controls.Add(btnSettings);
                        btnRight = btnSettings.Left - 6;
                    }

                    var btnRemove = new AppleButton
                    {
                        Text = "Remove",
                        Variant = AppleButtonVariant.Subtle,
                        CornerRadius = 7.5f,
                        FontSizePt = 7.8f,
                        Size = new Size(68, 28),
                        Location = new Point(btnRight - 68, 15),
                        Enabled = !_isBusy,
                    };
                    btnRemove.Click += async (_, _) =>
                    {
                        if (MessageBox.Show(this, $"Delete downloaded files for {captured.Label}?", "Remove Strata Model",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                        var res = await _strataHost.RemoveModelAsync(captured.ModelId);
                        _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Orange : AppleBadgeTone.Red);
                        await RefreshStrataNativeStateAsync(forceRefresh: true);
                    };
                    rowPanel.Controls.Add(btnRemove);
                    btnRight = btnRemove.Left - 8;
                }
                else
                {
                    var btnDownload = new AppleButton
                    {
                        Text = "↓ Download",
                        Variant = AppleButtonVariant.Secondary,
                        CornerRadius = 7.5f,
                        FontSizePt = 7.9f,
                        Size = new Size(98, 28),
                        Location = new Point(btnRight - 98, 15),
                        Enabled = !_isBusy && NetworkGuard.IsOnline,
                    };
                    btnDownload.Click += async (_, _) =>
                    {
                        var res = await _strataHost.StartDownloadModelAsync(captured.FamilyId, captured.ModelId);
                        _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
                        await RefreshStrataNativeStateAsync(forceRefresh: true);
                    };
                    rowPanel.Controls.Add(btnDownload);
                    btnRight = btnDownload.Left - 8;
                }

                var statusBadge = new AppleBadge
                {
                    Text = captured.IsLoaded
                        ? (string.Equals(captured.LoadedStatus, "loading", StringComparison.OrdinalIgnoreCase) ? "Loading…" : "Active")
                        : (captured.IsReady ? "Ready" : (captured.IsInstalled ? "Partial" : "Download")),
                    Tone = captured.IsLoaded
                        ? AppleBadgeTone.Green
                        : (captured.IsReady ? AppleBadgeTone.Blue : AppleBadgeTone.Neutral),
                    ShowDot = captured.IsLoaded,
                };
                statusBadge.Location = new Point(btnRight - statusBadge.Width, 17);
                rowPanel.Controls.Add(statusBadge);
                int textMaxW = Math.Max(140, statusBadge.Left - 24);

                rowPanel.Paint += (_, e) =>
                {
                    var g = e.Graphics;
                    g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                    var p = AppleTheme.Current;
                    using var tf = AppleTheme.MakeFont(8.8f, FontStyle.Bold);
                    using var sf = AppleTheme.MakeFont(7.7f, FontStyle.Regular);
                    string sizeTxt = captured.DiskGb is double dgb ? $"{dgb:0.1} GB"
                        : (captured.DownloadGb is double dl ? $"~{dl:0.1} GB download" : "");
                    string visTxt = captured.SupportsVision ? "  •  Vision" : "";
                    string extra = !string.IsNullOrWhiteSpace(captured.Summary) ? $"  •  {captured.Summary}" : "";
                    string meta = $"{captured.FamilyName}{(string.IsNullOrEmpty(sizeTxt) ? "" : "  •  " + sizeTxt)}{visTxt}{extra}";

                    TextRenderer.DrawText(g, captured.Label, tf, new Rectangle(16, 9, textMaxW, 20), p.TextPrimary,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    TextRenderer.DrawText(g, meta, sf, new Rectangle(16, 30, textMaxW, 18), p.TextSecondary,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                };

                listCard.Controls.Add(rowPanel);
                rowY += rowH;
            }

            scroll.Controls.Add(listCard);
            y = listCard.Bottom + 14;
        }

        // 3.5 Collapsible Drawer: Per-Model Engine Settings (Context Length, KV, VRAM, Thinking)
        if (installedRealModels.Count > 0)
        {
            y = AppendPerModelEngineSettingsSection(scroll, installedRealModels, w, y);
        }

        // 4. Collapsible Drawer: Engine Settings & Storage (Collapsed by default)
        string srcLabel = string.IsNullOrWhiteSpace(state?.DownloadSource) ? "Auto" : state!.DownloadSource!;
        string ramLabel = state?.RamReserveGib is double ramGb ? $"{ramGb:0.#} GiB" : "Auto";
        string engineSub = $"Auto-load: {(state?.AutoLoadEnabled == true ? "ON" : "OFF")}  •  Cache Spread: {(state?.PromptCacheSpreadEnabled == true ? "ON" : "OFF")}  •  Mirror: {srcLabel}  •  RAM Reserve: {ramLabel}";

        var engineToggle = CreateCollapsibleSectionToggle(
            "Engine Settings & Storage",
            engineSub,
            _strataShowEngineSettings,
            w,
            () =>
            {
                _strataShowEngineSettings = !_strataShowEngineSettings;
                RebuildStrataSubTabContent(preserveScroll: true);
            });
        engineToggle.Location = new Point(0, y);
        scroll.Controls.Add(engineToggle);
        y = engineToggle.Bottom + 10;

        if (_strataShowEngineSettings)
        {
            var settingsCard = new AppleCardPanel
            {
                Location = new Point(0, y),
                Size = new Size(w, 256),
                DrawRowDividers = true,
                DividerLeftInset = 16,
            };

            // Row 1: Auto-load last used model
            var cbAutoLoad = new AppleCheckBox
            {
                Location = new Point(4, 4),
                Size = new Size(w - 8, 48),
                Title = "Auto-load last used model on Strata startup",
                Subtitle = "Automatically reloads your previous model into VRAM when LIME Harness starts",
                BadgeText = state?.AutoLoadEnabled == true ? "ON" : "OFF",
                BadgeTone = state?.AutoLoadEnabled == true ? AppleBadgeTone.Green : AppleBadgeTone.Neutral,
                Enabled = !_isBusy,
            };
            cbAutoLoad.SetCheckedSilent(state?.AutoLoadEnabled == true);
            cbAutoLoad.CheckedChanged += async (_, _) =>
            {
                if (_suppressEvents) return;
                var res = await _strataHost.SaveAutoLoadAsync(cbAutoLoad.Checked);
                if (state is not null && res.Success) state.AutoLoadEnabled = cbAutoLoad.Checked;
                _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
            };
            settingsCard.Controls.Add(cbAutoLoad);

            // Row 2: Prompt Cache Spread
            var cbSpread = new AppleCheckBox
            {
                Location = new Point(4, 52),
                Size = new Size(w - 8, 48),
                Title = "Prompt Cache Spread",
                Subtitle = "Distributes prompt KV cache efficiently across long multi-turn agent sessions",
                BadgeText = state?.PromptCacheSpreadEnabled == true ? "ON" : "OFF",
                BadgeTone = state?.PromptCacheSpreadEnabled == true ? AppleBadgeTone.Green : AppleBadgeTone.Neutral,
                Enabled = !_isBusy,
            };
            cbSpread.SetCheckedSilent(state?.PromptCacheSpreadEnabled == true);
            cbSpread.CheckedChanged += async (_, _) =>
            {
                if (_suppressEvents) return;
                var res = await _strataHost.SavePromptCacheSpreadAsync(cbSpread.Checked);
                if (state is not null && res.Success) state.PromptCacheSpreadEnabled = cbSpread.Checked;
                _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
            };
            settingsCard.Controls.Add(cbSpread);

            // Row 3: Model Download Source
            var sourceRow = new Panel
            {
                Location = new Point(0, 100),
                Size = new Size(w, 48),
                BackColor = Color.Transparent,
            };
            var pillSource = new AppleOptionPill
            {
                LabelPrefix = "Mirror",
                SelectedValue = string.IsNullOrWhiteSpace(state?.DownloadSource) ? "auto" : state!.DownloadSource!,
                Options = [("auto", "Auto"), ("huggingface", "Hugging Face"), ("modelscope", "ModelScope")],
                Enabled = !_isBusy,
            };
            pillSource.Location = new Point(w - pillSource.Width - 16, (48 - pillSource.Height) / 2);
            pillSource.ValueSelected += async (_, val) =>
            {
                var res = await _strataHost.SaveDownloadSourceAsync(val);
                if (state is not null && res.Success) state.DownloadSource = val;
                _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
            };
            sourceRow.Controls.Add(pillSource);
            sourceRow.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                var p = AppleTheme.Current;
                int maxW = Math.Max(140, pillSource.Left - 24);
                using var tf = AppleTheme.MakeFont(8.8f, FontStyle.Bold);
                using var sf = AppleTheme.MakeFont(7.7f, FontStyle.Regular);
                TextRenderer.DrawText(g, "Model Download Source", tf, new Rectangle(16, 6, maxW, 18), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, "Choose Hugging Face or ModelScope mirror for catalog downloads.", sf, new Rectangle(16, 25, maxW, 16), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            settingsCard.Controls.Add(sourceRow);

            // Row 4: System RAM Reserve
            var ramRow = new Panel
            {
                Location = new Point(0, 148),
                Size = new Size(w, 48),
                BackColor = Color.Transparent,
            };
            string selectedRamVal = state?.RamReserveGib is double curRam && curRam > 0
                ? Math.Round(curRam).ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                : "auto";
            var pillRam = new AppleOptionPill
            {
                LabelPrefix = "Reserve",
                SelectedValue = selectedRamVal,
                Options = [("auto", "Auto"), ("2", "2 GiB"), ("4", "4 GiB"), ("6", "6 GiB"), ("8", "8 GiB"), ("12", "12 GiB"), ("16", "16 GiB")],
                Enabled = !_isBusy,
            };
            pillRam.Location = new Point(w - pillRam.Width - 16, (48 - pillRam.Height) / 2);
            pillRam.ValueSelected += async (_, val) =>
            {
                double? gib = val == "auto" ? null : double.Parse(val, System.Globalization.CultureInfo.InvariantCulture);
                var res = await _strataHost.SaveRamReserveAsync(gib);
                if (state is not null && res.Success) state.RamReserveGib = gib;
                _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
            };
            ramRow.Controls.Add(pillRam);
            ramRow.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                var p = AppleTheme.Current;
                int maxW = Math.Max(140, pillRam.Left - 24);
                using var tf = AppleTheme.MakeFont(8.8f, FontStyle.Bold);
                using var sf = AppleTheme.MakeFont(7.7f, FontStyle.Regular);
                TextRenderer.DrawText(g, "System RAM Reserve", tf, new Rectangle(16, 6, maxW, 18), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, "Memory kept free for Windows & apps when Strata offloads layers to RAM.", sf, new Rectangle(16, 25, maxW, 16), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            settingsCard.Controls.Add(ramRow);

            // Row 5: Storage Folder & Engine Update
            var engineRow = new Panel
            {
                Location = new Point(0, 196),
                Size = new Size(w, 56),
                BackColor = Color.Transparent,
            };
            var btnUpdateEngine = new AppleButton
            {
                Text = "⬆ Update Engine",
                Variant = AppleButtonVariant.Secondary,
                CornerRadius = 8f,
                FontSizePt = 8.0f,
                Size = new Size(122, 28),
                Location = new Point(w - 136, 14),
                Enabled = !_isBusy,
            };
            btnUpdateEngine.Click += async (_, _) =>
            {
                var res = await _strataHost.UpdateEngineAsync();
                _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
                await RefreshStrataNativeStateAsync(forceRefresh: true);
            };
            engineRow.Controls.Add(btnUpdateEngine);

            var btnOpenDir = new AppleButton
            {
                Text = "Open Folder",
                Variant = AppleButtonVariant.Subtle,
                CornerRadius = 8f,
                FontSizePt = 8.0f,
                Size = new Size(94, 28),
                Location = new Point(btnUpdateEngine.Left - 100, 14),
                Enabled = !string.IsNullOrWhiteSpace(state?.DownloadDirectory),
            };
            btnOpenDir.Click += (_, _) => OpenFolderSafe(state?.DownloadDirectory);
            engineRow.Controls.Add(btnOpenDir);

            engineRow.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                var p = AppleTheme.Current;
                int maxW = Math.Max(140, btnOpenDir.Left - 24);
                using var tf = AppleTheme.MakeFont(8.8f, FontStyle.Bold);
                using var sf = AppleTheme.MakeFont(7.7f, FontStyle.Regular);
                string freeStr = state?.DownloadFreeBytes is long fb && fb > 0
                    ? $"  •  {fb / (1024d * 1024d * 1024d):0.#} GB free"
                    : "";
                TextRenderer.DrawText(g, "Model Storage & Inference Engine", tf, new Rectangle(16, 8, maxW, 18), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, $"{state?.DownloadDirectory ?? "default"}{freeStr}", sf, new Rectangle(16, 28, maxW, 18), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            settingsCard.Controls.Add(engineRow);

            scroll.Controls.Add(settingsCard);
        }
    }

    private void OpenModelSettingsForConfig(StrataModelConfig cfg)
    {
        _strataSelectedSettingsModelId = cfg.ModelName;
        _strataEditingEngineSettings = _strataService.ReadModelEngineSettings(cfg);
        _strataEditingEngineSettingsModelId = cfg.ModelName;
        _strataShowModelSettings = true;
        if (_mainTabs.SelectedIndex != 4)
            _mainTabs.SelectedIndex = 4;
        if (_strataSubTabIndex != 4)
        {
            _strataSubTabIndex = 4;
            RebuildActiveMainTab();
        }
        else
        {
            RebuildStrataSubTabContent(preserveScroll: false);
        }
    }

    private StrataModelConfig? FindStrataModelConfigForCatalogId(string? catalogModelId)
    {
        if (string.IsNullOrWhiteSpace(catalogModelId)) return null;
        string needle = catalogModelId.Trim();
        var reals = _strataSnap.Models.Where(m => !m.IsVirtualCatalogProfile && File.Exists(m.FilePath)).ToList();
        if (reals.Count == 0) return null;

        static string ConfigStem(StrataModelConfig m)
        {
            string stem = Path.GetFileNameWithoutExtension(m.FileName);
            return stem.StartsWith("strata-", StringComparison.OrdinalIgnoreCase) ? stem[7..] : stem;
        }

        static string Norm(string s) => s.Replace("-", "").Replace("_", "").Replace(".", "").ToLowerInvariant();

        return reals.FirstOrDefault(m => m.ModelName.Equals(needle, StringComparison.OrdinalIgnoreCase))
            ?? reals.FirstOrDefault(m => ConfigStem(m).Equals(needle, StringComparison.OrdinalIgnoreCase))
            ?? reals.FirstOrDefault(m => m.ModelName.EndsWith("-" + needle, StringComparison.OrdinalIgnoreCase)
                                      || m.ModelName.EndsWith("_" + needle, StringComparison.OrdinalIgnoreCase))
            ?? reals.FirstOrDefault(m => Norm(m.ModelName) == Norm(needle) || Norm(ConfigStem(m)) == Norm(needle));
    }

    private string? FindLoadedCatalogModelIdForConfig(StrataModelConfig cfg)
    {
        if (_strataNativeState is null) return null;
        string stem = Path.GetFileNameWithoutExtension(cfg.FileName);
        if (stem.StartsWith("strata-", StringComparison.OrdinalIgnoreCase)) stem = stem[7..];

        bool Matches(string? candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate)) return false;
            string c = candidate.Trim();
            return c.Equals(cfg.ModelName, StringComparison.OrdinalIgnoreCase)
                || c.Equals(stem, StringComparison.OrdinalIgnoreCase)
                || cfg.ModelName.EndsWith("-" + c, StringComparison.OrdinalIgnoreCase)
                || cfg.ModelName.EndsWith("_" + c, StringComparison.OrdinalIgnoreCase);
        }

        var inst = _strataNativeState.Instances.FirstOrDefault(i =>
            !i.Status.Equals("error", StringComparison.OrdinalIgnoreCase) &&
            (Matches(i.Model) || Matches(i.ApiModelId)));
        if (inst is not null && !string.IsNullOrWhiteSpace(inst.Model))
            return inst.Model;

        var cat = _strataNativeState.Catalog.FirstOrDefault(c => c.IsLoaded && Matches(c.ModelId));
        return cat?.ModelId;
    }

    private StrataModelConfig ResolveModelSettingsTarget(List<StrataModelConfig> installedRealModels)
    {
        if (!string.IsNullOrWhiteSpace(_strataSelectedSettingsModelId))
        {
            var picked = installedRealModels.FirstOrDefault(m =>
                m.ModelName.Equals(_strataSelectedSettingsModelId, StringComparison.OrdinalIgnoreCase));
            if (picked is not null) return picked;
        }

        if (_strataNativeState?.ActiveReadyInstance is { } activeInst)
        {
            var activeCfg = FindStrataModelConfigForCatalogId(activeInst.Model)
                ?? FindStrataModelConfigForCatalogId(activeInst.ApiModelId);
            if (activeCfg is not null) return activeCfg;
        }

        if (_activeModel is { IsVirtualCatalogProfile: false } activeModel && File.Exists(activeModel.FilePath))
            return activeModel;

        return installedRealModels.FirstOrDefault(m => m.IsCurrentlyLoaded) ?? installedRealModels[0];
    }

    private static string FormatStrataTokensShort(string? val)
    {
        if (string.IsNullOrWhiteSpace(val)) return "Auto";
        if (int.TryParse(val.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int n) && n > 0)
            return n % 1024 == 0 ? $"{n / 1024}K" : $"{n:N0}";
        return val.Trim();
    }

    private static string BuildCompactModelSettingsSummary(StrataModelConfig model, StrataModelEngineSettings s)
    {
        var parts = new List<string>
        {
            $"{model.DisplayName}",
            $"Context: {FormatStrataTokensShort(s.MaxContext)}",
            $"KV: {(string.IsNullOrWhiteSpace(s.KvQuant) ? "Auto" : s.KvQuant)}" +
                (string.IsNullOrWhiteSpace(s.KvResident) ? "" : $" ({FormatStrataTokensShort(s.KvResident)} res)"),
            $"VRAM Reserve: {(string.IsNullOrWhiteSpace(s.VramReserveMib) ? "Auto" : s.VramReserveMib + " MiB")}",
        };
        if (!string.IsNullOrWhiteSpace(s.Thinking))
            parts.Add($"Thinking: {s.Thinking}");
        else if (!string.IsNullOrWhiteSpace(s.Effort))
            parts.Add($"Effort: {s.Effort}");
        return string.Join("  •  ", parts);
    }

    private static (string Value, string Display)[] WithCustomOption(
        (string Value, string Display)[] presets,
        string? currentValue,
        Func<string, string> formatCustom)
    {
        string cur = (currentValue ?? "").Trim();
        if (string.IsNullOrEmpty(cur) || presets.Any(o => o.Value.Equals(cur, StringComparison.OrdinalIgnoreCase)))
            return presets;
        return [.. presets, (cur, formatCustom(cur))];
    }

    private int AppendPerModelEngineSettingsSection(
        ScrollableContentPanel scroll,
        List<StrataModelConfig> installedRealModels,
        int w,
        int y)
    {
        var targetModel = ResolveModelSettingsTarget(installedRealModels);
        _strataSelectedSettingsModelId = targetModel.ModelName;

        if (_strataEditingEngineSettings is null ||
            !string.Equals(_strataEditingEngineSettingsModelId, targetModel.ModelName, StringComparison.OrdinalIgnoreCase))
        {
            _strataEditingEngineSettings = _strataService.ReadModelEngineSettings(targetModel);
            _strataEditingEngineSettingsModelId = targetModel.ModelName;
        }

        var draft = _strataEditingEngineSettings;
        string summary = BuildCompactModelSettingsSummary(targetModel, draft);

        var toggle = CreateCollapsibleSectionToggle(
            "Model Settings (Context Length, KV, VRAM, Thinking)",
            summary,
            _strataShowModelSettings,
            w,
            () =>
            {
                _strataShowModelSettings = !_strataShowModelSettings;
                RebuildStrataSubTabContent(preserveScroll: true);
            });
        toggle.Location = new Point(0, y);
        scroll.Controls.Add(toggle);
        y = toggle.Bottom + 10;

        if (!_strataShowModelSettings)
            return y;

        const int rowH = 46;
        const int footerH = 56;
        int totalRows = 13; // Model picker + 12 settings rows
        var card = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, totalRows * rowH + footerH + 6),
            DrawRowDividers = true,
            DividerLeftInset = 16,
        };

        int ry = 3;

        void AddOptionRow(
            string title,
            string subtitle,
            string labelPrefix,
            string selectedValue,
            (string Value, string Display)[] options,
            Action<string> onSelected,
            bool highlightTitle = false)
        {
            var row = new Panel
            {
                Location = new Point(0, ry),
                Size = new Size(w, rowH),
                BackColor = Color.Transparent,
            };
            var pill = new AppleOptionPill
            {
                LabelPrefix = labelPrefix,
                SelectedValue = selectedValue,
                Options = options,
                Enabled = !_isBusy,
            };
            pill.Location = new Point(w - pill.Width - 16, (rowH - pill.Height) / 2);
            pill.ValueSelected += (_, val) =>
            {
                onSelected(val);
                RebuildStrataSubTabContent(preserveScroll: true);
            };
            row.Controls.Add(pill);
            row.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                var p = AppleTheme.Current;
                int maxW = Math.Max(140, pill.Left - 24);
                using var tf = AppleTheme.MakeFont(8.8f, FontStyle.Bold);
                using var sf = AppleTheme.MakeFont(7.6f, FontStyle.Regular);
                TextRenderer.DrawText(g, title, tf, new Rectangle(16, 5, maxW, 18), highlightTitle ? p.AccentBlue : p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, subtitle, sf, new Rectangle(16, 24, maxW, 16), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            card.Controls.Add(row);
            ry += rowH;
        }

        // Row 1: Target Installed Model Picker
        var modelOptions = installedRealModels
            .Select(m => (m.ModelName, string.IsNullOrWhiteSpace(m.QuantTag) ? m.DisplayName : $"{m.DisplayName} ({m.QuantTag})"))
            .ToArray();
        AddOptionRow(
            "Target Model",
            $"Edits {targetModel.FileName} (preserves all pack, loop & control-vector flags)",
            "Model",
            targetModel.ModelName,
            modelOptions,
            val =>
            {
                var next = installedRealModels.FirstOrDefault(m => m.ModelName.Equals(val, StringComparison.OrdinalIgnoreCase));
                if (next is not null)
                {
                    _strataSelectedSettingsModelId = next.ModelName;
                    _strataEditingEngineSettings = _strataService.ReadModelEngineSettings(next);
                    _strataEditingEngineSettingsModelId = next.ModelName;
                }
            });

        // Row 2: Context Length (prominent top setting!)
        var ctxOptions = WithCustomOption(
            [
                ("", "Auto"),
                ("8192", "8192 (8K)"),
                ("16384", "16384 (16K)"),
                ("32768", "32768 (32K)"),
                ("65536", "65536 (64K)"),
                ("131072", "131072 (128K)"),
                ("262144", "262144 (256K)"),
            ],
            draft.MaxContext,
            v => $"{v} ({FormatStrataTokensShort(v)})");
        AddOptionRow(
            "Context Length (--max-context)",
            "Maximum conversation token window — also syncs to embedded LIME Chat",
            "Context",
            draft.MaxContext,
            ctxOptions,
            val => draft.MaxContext = val,
            highlightTitle: true);

        // Row 3: KV Quantization
        AddOptionRow(
            "KV Cache Quantization (--kv)",
            "Lower precision saves VRAM for longer context windows (int8 recommended)",
            "KV",
            draft.KvQuant,
            [("", "Auto"), ("int8", "int8"), ("fp16", "fp16"), ("q4", "q4")],
            val => draft.KvQuant = val);

        // Row 4: Resident KV
        var kvResOptions = WithCustomOption(
            [
                ("", "Auto"),
                ("8192", "8192 (8K)"),
                ("16384", "16384 (16K)"),
                ("32768", "32768 (32K)"),
                ("65536", "65536 (64K)"),
                ("131072", "131072 (128K)"),
            ],
            draft.KvResident,
            v => $"{v} ({FormatStrataTokensShort(v)})");
        AddOptionRow(
            "Resident KV Window (--kv-resident)",
            "Tokens of KV cache kept hot in GPU VRAM before paging to system RAM",
            "Resident",
            draft.KvResident,
            kvResOptions,
            val => draft.KvResident = val);

        // Row 5: VRAM Reserve
        var vramOptions = WithCustomOption(
            [
                ("", "Auto"),
                ("256", "256 MiB"),
                ("512", "512 MiB"),
                ("768", "768 MiB"),
                ("1024", "1024 MiB"),
                ("2048", "2048 MiB"),
                ("4096", "4096 MiB"),
            ],
            draft.VramReserveMib,
            v => $"{v} MiB");
        AddOptionRow(
            "VRAM Reserve (--vram-reserve-mib)",
            "GPU memory headroom kept free for display, WebView2 & other apps",
            "Reserve",
            draft.VramReserveMib,
            vramOptions,
            val => draft.VramReserveMib = val);

        // Row 6: Resource Profile
        AddOptionRow(
            "Resource Profile",
            "Controls how aggressively Strata allocates GPU/RAM buffers for this model",
            "Profile",
            string.IsNullOrWhiteSpace(draft.ResourceProfile) ? "auto" : draft.ResourceProfile,
            [("auto", "Auto"), ("performance", "Performance"), ("balanced", "Balanced"), ("conservative", "Conservative")],
            val => draft.ResourceProfile = val);

        // Row 7: Prefill Chunk
        var prefillOptions = WithCustomOption(
            [("", "Auto"), ("1024", "1024"), ("2048", "2048"), ("4096", "4096"), ("8192", "8192")],
            draft.PrefillChunk,
            v => v);
        AddOptionRow(
            "Prefill Chunk (--prefill)",
            "Prompt ingestion batch size — larger chunks speed up long prompts",
            "Prefill",
            draft.PrefillChunk,
            prefillOptions,
            val => draft.PrefillChunk = val);

        // Row 8: CPU Pool Workers
        var workerOptions = WithCustomOption(
            [("", "Auto"), ("4", "4"), ("8", "8"), ("12", "12"), ("14", "14"), ("16", "16"), ("24", "24"), ("32", "32")],
            draft.PoolWorkers,
            v => v);
        AddOptionRow(
            "CPU Pool Workers (--pool-workers)",
            "Worker threads for RAM-offloaded MoE experts & CPU compute",
            "Workers",
            draft.PoolWorkers,
            workerOptions,
            val => draft.PoolWorkers = val);

        // Row 9: Thinking Mode
        AddOptionRow(
            "Thinking Mode",
            "Enable or disable chain-of-thought reasoning traces by default",
            "Thinking",
            draft.Thinking,
            [("", "Auto"), ("on", "On"), ("off", "Off")],
            val => draft.Thinking = val);

        // Row 10: Reasoning Effort
        AddOptionRow(
            "Reasoning Effort",
            "Default depth of thinking budget for reasoning-capable models",
            "Effort",
            draft.Effort,
            [("", "Auto"), ("off", "Off"), ("low", "Low"), ("medium", "Medium"), ("high", "High")],
            val => draft.Effort = val);

        // Row 11: Speculative Drafting
        AddOptionRow(
            "Speculative Drafting",
            "Multi-token prediction / draft head backend for faster decode throughput",
            "Drafting",
            draft.Drafting,
            [("", "Auto"), ("off", "Off"), ("mtp", "MTP"), ("dflash2", "DFlash2")],
            val => draft.Drafting = val);

        // Row 12: Speculative Tokens
        var specOptions = WithCustomOption(
            [("", "Auto"), ("2", "2"), ("3", "3"), ("4", "4")],
            draft.SpecTokens,
            v => v);
        AddOptionRow(
            "Speculative Tokens (--spec)",
            "Number of lookahead tokens verified per forward pass when drafting",
            "Spec",
            draft.SpecTokens,
            specOptions,
            val => draft.SpecTokens = val);

        // Row 13: Vision Sidecar
        AddOptionRow(
            "Vision Sidecar",
            draft.SupportsVisionConfig
                ? "Image understanding sidecar placement (CPU saves VRAM, GPU is faster)"
                : "Optional vision sidecar override for vision-capable Strata models",
            "Vision",
            draft.VisionMode,
            [("", "Auto"), ("cpu", "On — CPU"), ("gpu", "On — GPU"), ("off", "Off")],
            val => draft.VisionMode = val);

        // Footer row: Save & Reload Model + Reset Auto
        var footer = new Panel
        {
            Location = new Point(0, ry),
            Size = new Size(w, footerH),
            BackColor = Color.Transparent,
        };

        var btnSave = new AppleButton
        {
            Text = "Save & Reload Model",
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 8f,
            FontSizePt = 8.2f,
            Size = new Size(156, 30),
            Location = new Point(w - 172, 13),
            Enabled = !_isBusy,
        };
        btnSave.Click += async (_, _) => await SaveModelEngineSettingsAndReloadAsync(targetModel, draft.Clone());
        footer.Controls.Add(btnSave);

        var btnResetAuto = new AppleButton
        {
            Text = "Reset Auto",
            Variant = AppleButtonVariant.Subtle,
            CornerRadius = 8f,
            FontSizePt = 8.0f,
            Size = new Size(92, 30),
            Location = new Point(btnSave.Left - 100, 13),
            Enabled = !_isBusy,
        };
        btnResetAuto.Click += (_, _) =>
        {
            _strataEditingEngineSettings = new StrataModelEngineSettings { SupportsVisionConfig = draft.SupportsVisionConfig };
            RebuildStrataSubTabContent(preserveScroll: true);
        };
        footer.Controls.Add(btnResetAuto);

        footer.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;
            int maxW = Math.Max(120, btnResetAuto.Left - 24);
            using var sf = AppleTheme.MakeFont(7.6f, FontStyle.Regular);
            TextRenderer.DrawText(g, "Saves with .bak backup and reloads headlessly if active in Strata.", sf,
                new Rectangle(16, 0, maxW, footerH), p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        card.Controls.Add(footer);

        scroll.Controls.Add(card);
        return card.Bottom + 14;
    }

    private async Task SaveModelEngineSettingsAndReloadAsync(StrataModelConfig targetModel, StrataModelEngineSettings draft)
    {
        if (_isBusy) return;
        SetBusy(true, $"Saving engine settings for {targetModel.DisplayName}…", indeterminate: true);
        try
        {
            var saveRes = _strataService.SaveModelEngineSettings(targetModel, draft);
            AppendLog($"[Strata Settings] {saveRes.Message}");
            if (!saveRes.Success)
            {
                _statusBanner.ShowMessage(saveRes.Message, AppleBadgeTone.Red);
                return;
            }

            bool syncedCtx = false;
            if (!string.IsNullOrWhiteSpace(draft.MaxContext) &&
                int.TryParse(draft.MaxContext.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int ctxVal) &&
                ctxVal > 0)
            {
                syncedCtx = AppInstallerService.SyncStrataContextWindowToDsh(
                    _prefs.PreferredDshProfile,
                    targetModel.ModelName,
                    ctxVal,
                    AppendLog);
            }

            _strataSnap = _strataService.ScanEnvironment();
            var refreshedCfg = _strataSnap.Models.FirstOrDefault(m =>
                !m.IsVirtualCatalogProfile && m.ModelName.Equals(targetModel.ModelName, StringComparison.OrdinalIgnoreCase))
                ?? targetModel;
            _strataEditingEngineSettings = _strataService.ReadModelEngineSettings(refreshedCfg);
            _strataEditingEngineSettingsModelId = refreshedCfg.ModelName;

            string? loadedModelId = FindLoadedCatalogModelIdForConfig(refreshedCfg);
            if (!string.IsNullOrWhiteSpace(loadedModelId) && (_strataHost.IsOwnedByLimeHub || _strataNativeState?.HostReachable == true))
            {
                _statusBanner.ShowMessage($"Reloading {refreshedCfg.DisplayName} headlessly with new settings…", AppleBadgeTone.Blue);
                var loadRes = await _strataHost.LoadModelAsync(loadedModelId, unloadOthersFirst: true);
                AppendLog($"[Strata Settings] Reload {loadedModelId}: {loadRes.Message}");
                _strataNativeState = await _strataHost.GetNativeStateAsync(refresh: true);
                UpdateChatActiveModelHeader();

                string ctxNote = syncedCtx ? $" · Chat context synced ({FormatStrataTokensShort(draft.MaxContext)})" : "";
                _statusBanner.ShowMessage(
                    loadRes.Success
                        ? $"Saved {refreshedCfg.DisplayName} settings & reloaded model{ctxNote}."
                        : $"Saved {refreshedCfg.DisplayName} settings, but reload reported: {loadRes.Message}",
                    loadRes.Success ? AppleBadgeTone.Green : AppleBadgeTone.Orange);
            }
            else
            {
                string ctxNote = syncedCtx ? $" · Chat context synced ({FormatStrataTokensShort(draft.MaxContext)})" : "";
                _statusBanner.ShowMessage(
                    $"Saved {refreshedCfg.DisplayName} engine settings{ctxNote}. Start the model to apply.",
                    AppleBadgeTone.Green);
            }

            RefreshAllState(showToast: false, allowAutoSelect: false);
        }
        finally
        {
            SetBusy(false);
            if (_mainTabs.SelectedIndex == 4 && _strataSubTabIndex == 4)
                RebuildStrataSubTabContent(preserveScroll: true);
        }
    }
}
