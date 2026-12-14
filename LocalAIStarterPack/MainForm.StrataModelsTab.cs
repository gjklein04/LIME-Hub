using System.Drawing.Text;
using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    private StrataNativeStateSnapshot? _strataNativeState;
    private bool _refreshingStrataNative;

    private async Task RefreshStrataNativeStateAsync(bool forceRefresh = false)
    {
        if (_refreshingStrataNative) return;
        _refreshingStrataNative = true;
        try
        {
            var next = await _strataHost.GetNativeStateAsync(refresh: forceRefresh);
            _strataNativeState = next;
            UpdateChatActiveModelHeader();

            if (_mainTabs.SelectedIndex == 4 && _strataSubTabIndex == 4 && !_isBusy)
            {
                RebuildStrataSubTabContent();
            }
        }
        catch { /* Host offline */ }
        finally
        {
            _refreshingStrataNative = false;
        }
    }

    /// <summary>
    /// Full Strata Model Downloader, Engine Start/Stop/Unload & Global Settings panel inside LIME Hub.
    /// Driven directly over loopback HTTP (/api/native/*) against LIME Hub's headless Strata App Host.
    /// </summary>
    private void BuildStrataDownloadsAndRunSubTab(ScrollableContentPanel scroll)
    {
        var state = _strataNativeState;
        bool online = state?.HostReachable == true;
        var rt = BundledRuntimeService.ResolveStrataRuntime();

        int catalogCount = state?.Catalog.Count ?? 0;
        int estH = 110 + (state?.ActiveJob is not null ? 78 : 0) + 170 + Math.Max(1, catalogCount) * 62 + 80;
        int w = InnerWidthFor(scroll, estH);
        int y = 0;

        // 1. Headless Strata Host Control Card
        var hostCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, 72),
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
            Location = new Point(rightX - 84, 22),
            Enabled = !_isBusy && online,
        };
        btnRefreshCat.Click += async (_, _) => await RefreshStrataNativeStateAsync(forceRefresh: true);
        hostCard.Controls.Add(btnRefreshCat);
        rightX = btnRefreshCat.Left - 6;

        if (online)
        {
            var btnUpdateEngine = new AppleButton
            {
                Text = "⬆ Update Engine",
                Variant = AppleButtonVariant.Secondary,
                CornerRadius = 8f,
                FontSizePt = 8.0f,
                Size = new Size(118, 28),
                Location = new Point(rightX - 118, 22),
                Enabled = !_isBusy,
            };
            btnUpdateEngine.Click += async (_, _) =>
            {
                var res = await _strataHost.UpdateEngineAsync();
                _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
                await RefreshStrataNativeStateAsync(forceRefresh: true);
            };
            hostCard.Controls.Add(btnUpdateEngine);
            rightX = btnUpdateEngine.Left - 6;

            var btnStopHost = new AppleButton
            {
                Text = "Stop Host",
                Variant = AppleButtonVariant.Danger,
                CornerRadius = 8f,
                FontSizePt = 8.0f,
                Size = new Size(86, 28),
                Location = new Point(rightX - 86, 22),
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
                Text = "🚀 Start Strata Host",
                Variant = AppleButtonVariant.Primary,
                CornerRadius = 8f,
                FontSizePt = 8.2f,
                Size = new Size(146, 30),
                Location = new Point(rightX - 146, 21),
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
            using var tf = AppleTheme.MakeFont(9.4f, FontStyle.Bold);
            using var sf = AppleTheme.MakeFont(7.9f, FontStyle.Regular);
            string title = online
                ? $"Strata Headless Engine Online ({state?.EngineBackend ?? "local"} {state?.EngineVersion ?? rt.Version ?? ""})".Trim()
                : (rt.IsAvailable ? $"Strata Headless Host Stopped ({rt.SourceLabel})" : "Strata Runtime Not Found");
            string sub = online
                ? $"API: http://127.0.0.1:47831  •  Models Folder: {state?.DownloadDirectory ?? "default"}"
                : (rt.IsAvailable
                    ? "Start the embedded headless host to download, load, unload, and configure models directly from LIME Hub."
                    : "Run Auto-Setup on the Setup tab or build the unified bundle to include Strata.");
            TextRenderer.DrawText(g, title, tf, new Rectangle(16, 12, maxW, 22), online ? p.Green : p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, sub, sf, new Rectangle(16, 36, maxW, 20), p.TextSecondary,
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

        // 3. Global Strata Settings Card (Auto-Load, Prompt Cache Spread, Download Source)
        var settingsHdr = CreateSectionLabel("STRATA GLOBAL SETTINGS", w);
        settingsHdr.Location = new Point(0, y);
        scroll.Controls.Add(settingsHdr);
        y += 20;

        var settingsCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, 134),
            DrawRowDividers = true,
        };

        var cbAutoLoad = new AppleCheckBox
        {
            Text = "Auto-load last used model on Strata startup",
            Subtitle = "Automatically reloads your previous model into VRAM when LIME Hub starts",
            Checked = state?.AutoLoadEnabled == true,
            Location = new Point(16, 8),
            Size = new Size(w - 32, 38),
        };
        cbAutoLoad.CheckedChanged += async (_, _) =>
        {
            var res = await _strataHost.SaveAutoLoadAsync(cbAutoLoad.Checked);
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        };
        settingsCard.Controls.Add(cbAutoLoad);

        var cbSpread = new AppleCheckBox
        {
            Text = "Prompt Cache Spread",
            Subtitle = "Distributes prompt KV cache efficiently across long multi-turn agent sessions",
            Checked = state?.PromptCacheSpreadEnabled == true,
            Location = new Point(16, 48),
            Size = new Size(w - 32, 38),
        };
        cbSpread.CheckedChanged += async (_, _) =>
        {
            var res = await _strataHost.SavePromptCacheSpreadAsync(cbSpread.Checked);
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        };
        settingsCard.Controls.Add(cbSpread);

        var pillSource = new AppleOptionPill
        {
            LabelPrefix = "Download Mirror",
            SelectedValue = string.IsNullOrWhiteSpace(state?.DownloadSource) ? "auto" : state!.DownloadSource!,
            Options = [("auto", "Auto"), ("huggingface", "Hugging Face"), ("modelscope", "ModelScope")],
        };
        pillSource.Location = new Point(w - pillSource.Width - 16, 96);
        pillSource.ValueSelected += async (_, val) =>
        {
            var res = await _strataHost.SaveDownloadSourceAsync(val);
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        };
        settingsCard.Controls.Add(pillSource);

        settingsCard.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;
            using var sf = AppleTheme.MakeFont(8.4f, FontStyle.Regular);
            TextRenderer.DrawText(g, "Model Download Source (Hugging Face / ModelScope)", sf,
                new Rectangle(16, 94, Math.Max(140, pillSource.Left - 24), 30), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };

        scroll.Controls.Add(settingsCard);
        y = settingsCard.Bottom + 14;

        // 4. Live Model Catalog & Installed Models (Download / Start / Unload / Remove)
        var catalog = state?.Catalog ?? [];
        var modelsHdr = CreateSectionLabel($"MODELS — DOWNLOAD, START & MANAGE ({catalog.Count})", w);
        modelsHdr.Location = new Point(0, y);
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
            return;
        }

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
                    ? (string.Equals(captured.LoadedStatus, "loading", StringComparison.OrdinalIgnoreCase) ? "Loading…" : "Loaded")
                    : (captured.IsReady ? "Ready" : (captured.IsInstalled ? "Partial" : "Cloud")),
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
    }
}
