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
    /// Driven directly over loopback HTTP (/api/native/*) against LIME Hub's headless Strata App Host.
    /// </summary>
    private void BuildStrataDownloadsAndRunSubTab(ScrollableContentPanel scroll)
    {
        var state = _strataNativeState;
        bool online = state?.HostReachable == true;
        var rt = BundledRuntimeService.ResolveStrataRuntime();

        int catalogCount = state?.Catalog.Count ?? 0;
        int estH = 74 + (state?.ActiveJob is not null ? 76 : 0) + 28 + Math.Max(1, catalogCount) * 58 + 70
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
                SetBusy(true, "Starting headless Strata host inside LIME Hub…", indeterminate: true);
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
                    btnRight = btnUnload.Left - 8;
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
                Subtitle = "Automatically reloads your previous model into VRAM when LIME Hub starts",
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
}
