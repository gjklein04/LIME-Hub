using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    private StrataNativeStateSnapshot? _strataNativeState;
    private bool _refreshingStrataNative;
    private bool _strataShowEngineSettings;
    private bool? _strataShowInstallCatalog;
    private string? _expandedSettingsPath;
    private bool _engineDraftChanged;

    private bool ConfirmDiscardEngineDraft() =>
        !_engineDraftChanged || MessageBox.Show(this,
            $"Discard unsaved settings for {Path.GetFileName(_expandedSettingsPath)}?",
            "Unsaved model settings", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private void CloseEngineEditor()
    {
        _expandedSettingsPath = null;
        _strataEditingEngineSettings = null;
        _strataEditingEngineSettingsPath = null;
        _engineDraftChanged = false;
    }

    private StrataModelEngineSettings? _strataEditingEngineSettings;
    private string? _strataEditingEngineSettingsPath;
    private bool _scrollToExpandedSettingsPending;
    private Control? _expandedSettingsScrollTarget;

    private async Task RefreshStrataNativeStateAsync(bool forceRefresh = false)
    {
        if (_refreshingStrataNative) return;
        _refreshingStrataNative = true;
        try
        {
            bool wasOnline = _strataNativeState?.HostReachable == true;
            var next = await _strataHost.GetNativeStateAsync(refresh: forceRefresh);
            _strataNativeState = next;

            if (forceRefresh && next.Catalog.Any(c => (c.IsReady || c.IsLoaded) && FindStrataModelConfigForCatalogId(c.ModelId) is null))
            {
                _strataSnap = _strataService.ScanEnvironment();
            }

            SyncChatDefaultToRunningStrata();
            UpdateChatActiveModelHeader();

            if (_mainTabs.SelectedIndex == 4 && _strataSubTabIndex == 4 && !_isBusy)
            {
                if (!wasOnline && next.HostReachable && !string.IsNullOrWhiteSpace(_expandedSettingsPath))
                    _scrollToExpandedSettingsPending = true;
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
    /// Clean Strata Models Manager:
    /// 1. Top: Compact Strata Host status bar, active job banner, and collapsible Engine Settings & Storage drawer.
    /// 2. Middle: Separate collapsible Install Other Models section (downloadable catalog grouped by family).
    /// 3. Bottom: Installed Models section with inline per-model Engine Settings expanding directly beneath each model.
    /// </summary>
    private void BuildStrataDownloadsAndRunSubTab(ScrollableContentPanel scroll)
    {
        _expandedSettingsScrollTarget = null;

        var state = _strataNativeState;
        bool online = state?.HostReachable == true;
        var rt = BundledRuntimeService.ResolveStrataRuntime();

        var installedRealModels = _strataSnap.Models
            .Where(m => !m.IsVirtualCatalogProfile && File.Exists(m.FilePath))
            .ToList();

        var catalog = state?.Catalog ?? [];
        var installedEntries = catalog
            .Where(c => c.IsLoaded || c.IsReady)
            .OrderByDescending(c => c.IsLoaded)
            .ThenBy(c => c.FamilyName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var availableEntries = catalog
            .Where(c => !c.IsLoaded && !c.IsReady)
            .OrderBy(c => c.FamilyName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.DownloadGb ?? c.DiskGb ?? double.MaxValue)
            .ThenBy(c => c.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var availableByFamily = availableEntries
            .GroupBy(c => string.IsNullOrWhiteSpace(c.FamilyName) ? "Other Models" : c.FamilyName.Trim(), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();

        bool hasInstalled = online ? installedEntries.Count > 0 : installedRealModels.Count > 0;
        bool showInstallCatalog = _strataShowInstallCatalog ?? !hasInstalled;
        bool hasAnyExpanded = !string.IsNullOrWhiteSpace(_expandedSettingsPath);

        int estH = 76
            + (state?.ActiveJob is not null ? 76 : 0)
            + (online ? 58 + (_strataShowEngineSettings ? 268 : 0) : 0)
            + (online ? 58 + (showInstallCatalog ? Math.Max(64, availableByFamily.Count * 28 + availableEntries.Count * 54 + 12) : 0) : 0)
            + 28 + Math.Max(1, online ? installedEntries.Count : installedRealModels.Count) * 58
            + (hasAnyExpanded ? 660 : 0)
            + 24;
        int w = InnerWidthFor(scroll, estH);
        int y = 0;

        // ==================== 1. TOP: HOST STATUS BAR + ACTIVE JOB + ENGINE SETTINGS & STORAGE ====================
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
                Text = rt.IsAvailable ? "Start Strata" : "Open setup",
                Variant = AppleButtonVariant.Primary,
                CornerRadius = 8f,
                FontSizePt = 8.2f,
                Size = new Size(156, 30),
                Location = new Point(rightX - 156, 17),
                Enabled = !_isBusy,
            };
            btnStartHost.Click += async (_, _) =>
            {
                if (!rt.IsAvailable) { _mainTabs.SelectedIndex = 0; return; }
                SetBusy(true, "Starting headless Strata host inside LIME Harness…", indeterminate: true);
                try
                {
                    var res = await _strataHost.EnsureStartedAsync(AppendLog);
                    _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
                    if (res.Success)
                    {
                        _strataNativeState = await _strataHost.GetNativeStateAsync(refresh: true);
                        SyncChatDefaultToRunningStrata();
                    }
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
                    : "Open Setup to install the model engine.");
            TextRenderer.DrawText(g, title, tf, new Rectangle(16, 10, maxW, 20), online ? p.Green : p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, sub, sf, new Rectangle(16, 32, maxW, 20), p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        scroll.Controls.Add(hostCard);
        y = hostCard.Bottom + 10;

        // Active Background Job Banner (Downloads / Loads / Updates)
        if (state?.ActiveJob is { } job)
        {
            var jobCard = new AppleCardPanel
            {
                Location = new Point(0, y),
                Size = new Size(w, 66),
                DrawRowDividers = false,
            };

            var btnCancelJob = new AppleButton
            {
                Text = "Cancel",
                Variant = AppleButtonVariant.Danger,
                CornerRadius = 8f,
                FontSizePt = 8.0f,
                Size = new Size(76, 28),
                Location = new Point(w - 88, 17),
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
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var p = AppleTheme.Current;
                using var tf = AppleTheme.MakeFont(9.0f, FontStyle.Bold);
                using var sf = AppleTheme.MakeFont(7.9f, FontStyle.Regular);
                string pct = job.ProgressPct is double pr ? $" ({pr:0.#}%)" : "";
                TextRenderer.DrawText(g, $"Running: {job.Kind} {job.Model ?? ""}{pct}".Trim(), tf,
                    new Rectangle(16, 8, w - 116, 20), p.AccentBlue,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, string.IsNullOrWhiteSpace(job.Summary) ? "Working…" : job.Summary, sf,
                    new Rectangle(16, 29, w - 116, 18), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                var trackRect = new RectangleF(16, 53, Math.Max(40, w - 32), 4.5f);
                using (var trackPath = AppleTheme.RoundedRect(trackRect, 2.2f))
                using (var trackBrush = new SolidBrush(p.CardDivider))
                    g.FillPath(trackBrush, trackPath);

                double ratio = job.ProgressPct is double pVal ? Math.Clamp(pVal / 100.0, 0.03, 1.0) : 0.25;
                var fillRect = new RectangleF(trackRect.X, trackRect.Y, (float)(trackRect.Width * ratio), trackRect.Height);
                using (var fillPath = AppleTheme.RoundedRect(fillRect, 2.2f))
                using (var fillBrush = new SolidBrush(p.AccentBlue))
                    g.FillPath(fillBrush, fillPath);
            };
            scroll.Controls.Add(jobCard);
            y = jobCard.Bottom + 10;
        }

        // Compact Collapsible Engine Settings & Storage Drawer (at Top, collapsed by default)
        if (online)
        {
            y = AppendEngineSettingsDrawer(scroll, state, w, y);
        }

        // ==================== 2. MIDDLE: SEPARATE INSTALL OTHER MODELS SECTION ====================
        if (online)
        {
            string famPreview = availableByFamily.Count > 0
                ? string.Join(", ", availableByFamily.Select(g => g.Key).Take(4))
                    + (availableByFamily.Count > 4 ? $" +{availableByFamily.Count - 4} more" : "")
                : "All catalog models are already installed";

            string installTitle = hasInstalled ? $"Download more models ({availableEntries.Count})" : "Download your first model";
            string installSub = NetworkGuard.OfflineMode ? "Downloads are off. Open Settings to leave offline mode." : availableEntries.Count > 0
                ? $"Browse & download by family: {famPreview}"
                : famPreview;

            var installToggle = CreateCollapsibleSectionToggle(
                installTitle,
                installSub,
                showInstallCatalog,
                w,
                () =>
                {
                    _strataShowInstallCatalog = !showInstallCatalog;
                    RebuildStrataSubTabContent(preserveScroll: true);
                });
            installToggle.Location = new Point(0, y);
            scroll.Controls.Add(installToggle);
            y = installToggle.Bottom + 10;

            if (showInstallCatalog)
            {
                if (catalog.Count == 0)
                {
                    var scanningCard = new AppleCardPanel
                    {
                        Location = new Point(0, y),
                        Size = new Size(w, 56),
                        DrawRowDividers = false,
                    };
                    scanningCard.Paint += (_, e) =>
                    {
                        var g = e.Graphics;
                        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                        using var sf = AppleTheme.MakeFont(8.4f, FontStyle.Regular);
                        TextRenderer.DrawText(g, "Strata is still scanning its catalog. Click Refresh in a moment.", sf,
                            new Rectangle(16, 8, w - 32, 40), AppleTheme.Current.TextSecondary,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                    };
                    scroll.Controls.Add(scanningCard);
                    y = scanningCard.Bottom + 14;
                }
                else if (availableEntries.Count == 0)
                {
                    var allDoneCard = new AppleCardPanel
                    {
                        Location = new Point(0, y),
                        Size = new Size(w, 52),
                        DrawRowDividers = false,
                    };
                    allDoneCard.Paint += (_, e) =>
                    {
                        var g = e.Graphics;
                        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                        using var sf = AppleTheme.MakeFont(8.4f, FontStyle.Regular);
                        TextRenderer.DrawText(g, "All available Strata catalog models are already installed below.", sf,
                            new Rectangle(16, 6, w - 32, 40), AppleTheme.Current.TextSecondary,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                    };
                    scroll.Controls.Add(allDoneCard);
                    y = allDoneCard.Bottom + 14;
                }
                else
                {
                    const int famHdrH = 28;
                    const int catRowH = 54;
                    int totalCatalogH = 6 + availableByFamily.Count * famHdrH + availableEntries.Count * catRowH;

                    var catalogCard = new AppleCardPanel
                    {
                        Location = new Point(0, y),
                        Size = new Size(w, totalCatalogH),
                        DrawRowDividers = true,
                        DividerLeftInset = 16,
                    };

                    int cy = 3;
                    foreach (var famGroup in availableByFamily)
                    {
                        string famTitle = famGroup.Key;
                        int famCount = famGroup.Count();

                        var famBand = new DoubleBufferedPanel
                        {
                            Location = new Point(1, cy),
                            Size = new Size(w - 2, famHdrH),
                            BackColor = Color.Transparent,
                        };
                        famBand.Paint += (_, e) =>
                        {
                            var g = e.Graphics;
                            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                            var p = AppleTheme.Current;
                            using var bg = new SolidBrush(Color.FromArgb(p.IsDark ? 36 : 22, p.TextTertiary));
                            g.FillRectangle(bg, 0, 0, famBand.Width, famBand.Height);
                            using var hf = AppleTheme.MakeFont(7.6f, FontStyle.Bold);
                            TextRenderer.DrawText(g, $"{famTitle.ToUpperInvariant()}  •  {famCount} MODEL{(famCount == 1 ? "" : "S")}",
                                hf, new Rectangle(15, 0, famBand.Width - 30, famBand.Height), p.TextSecondary,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                        };
                        catalogCard.Controls.Add(famBand);
                        cy += famHdrH;

                        foreach (var entry in famGroup)
                        {
                            var captured = entry;
                            var rowPanel = new DoubleBufferedPanel
                            {
                                Location = new Point(0, cy),
                                Size = new Size(w, catRowH),
                                BackColor = Color.Transparent,
                            };

                            int btnRight = w - 12;

                            var btnDownload = new AppleButton
                            {
                                Text = captured.IsInstalled ? "↓ Resume" : "↓ Download",
                                Variant = AppleButtonVariant.Secondary,
                                CornerRadius = 7.5f,
                                FontSizePt = 7.9f,
                                Size = new Size(98, 28),
                                Location = new Point(btnRight - 98, (catRowH - 28) / 2),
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

                            if (captured.IsInstalled && !captured.IsReady)
                            {
                                var partialBadge = new AppleBadge
                                {
                                    Text = "Partial",
                                    Tone = AppleBadgeTone.Orange,
                                };
                                partialBadge.Location = new Point(btnRight - partialBadge.Width, (catRowH - partialBadge.Height) / 2);
                                rowPanel.Controls.Add(partialBadge);
                                btnRight = partialBadge.Left - 6;
                            }

                            if (captured.SupportsVision)
                            {
                                var visionBadge = new AppleBadge
                                {
                                    Text = "Vision",
                                    Tone = AppleBadgeTone.Blue,
                                };
                                visionBadge.Location = new Point(btnRight - visionBadge.Width, (catRowH - visionBadge.Height) / 2);
                                rowPanel.Controls.Add(visionBadge);
                                btnRight = visionBadge.Left - 6;
                            }

                            string sizeBadgeTxt = captured.DownloadGb is double dlGb
                                ? $"~{dlGb:0.1} GB"
                                : (captured.DiskGb is double dGb ? $"{dGb:0.1} GB" : "");
                            if (!string.IsNullOrEmpty(sizeBadgeTxt))
                            {
                                var sizeBadge = new AppleBadge
                                {
                                    Text = sizeBadgeTxt,
                                    Tone = AppleBadgeTone.Neutral,
                                };
                                sizeBadge.Location = new Point(btnRight - sizeBadge.Width, (catRowH - sizeBadge.Height) / 2);
                                rowPanel.Controls.Add(sizeBadge);
                                btnRight = sizeBadge.Left - 8;
                            }

                            int textMaxW = Math.Max(140, btnRight - 16);
                            rowPanel.Paint += (_, e) =>
                            {
                                var g = e.Graphics;
                                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                                var p = AppleTheme.Current;
                                using var tf = AppleTheme.MakeFont(8.7f, FontStyle.Bold);
                                using var sf = AppleTheme.MakeFont(7.6f, FontStyle.Regular);
                                string meta = !string.IsNullOrWhiteSpace(captured.Summary)
                                    ? captured.Summary
                                    : $"{captured.FamilyName}{(string.IsNullOrEmpty(sizeBadgeTxt) ? "" : "  •  " + sizeBadgeTxt + " download")}";
                                TextRenderer.DrawText(g, captured.Label, tf, new Rectangle(16, 7, textMaxW, 20), p.TextPrimary,
                                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                                TextRenderer.DrawText(g, meta, sf, new Rectangle(16, 28, textMaxW, 18), p.TextSecondary,
                                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                            };

                            catalogCard.Controls.Add(rowPanel);
                            cy += catRowH;
                        }
                    }

                    scroll.Controls.Add(catalogCard);
                    y = catalogCard.Bottom + 14;
                }
            }
        }

        // ==================== 3. BOTTOM: INSTALLED MODELS (WITH INLINE PER-MODEL SETTINGS) ====================
        int installedCount = online ? installedEntries.Count : installedRealModels.Count;
        var installedHdr = CreateSectionLabel($"INSTALLED MODELS ({installedCount})", w);
        installedHdr.Location = new Point(4, y);
        scroll.Controls.Add(installedHdr);
        y += 22;

        if (online)
        {
            if (installedEntries.Count == 0)
            {
                var emptyCard = new AppleCardPanel
                {
                    Location = new Point(0, y),
                    Size = new Size(w, 58),
                    DrawRowDividers = false,
                };
                emptyCard.Paint += (_, e) =>
                {
                    var g = e.Graphics;
                    g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                    using var sf = AppleTheme.MakeFont(8.5f, FontStyle.Regular);
                    TextRenderer.DrawText(g, "No models installed yet. Expand 'Install Other Models' above to download a local model.", sf,
                        new Rectangle(16, 9, w - 32, 40), AppleTheme.Current.TextSecondary,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                };
                scroll.Controls.Add(emptyCard);
                y = emptyCard.Bottom + 14;
            }
            else
            {
                y = AppendOnlineInstalledModelsCard(scroll, installedEntries, w, y);
            }
        }
        else
        {
            if (installedRealModels.Count > 0)
            {
                y = AppendOfflineInstalledModelsCard(scroll, installedRealModels, w, y);
            }
            else
            {
                var offlineCard = new AppleCardPanel
                {
                    Location = new Point(0, y),
                    Size = new Size(w, 56),
                    DrawRowDividers = false,
                };
                offlineCard.Paint += (_, e) =>
                {
                    var g = e.Graphics;
                    g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                    using var sf = AppleTheme.MakeFont(8.4f, FontStyle.Regular);
                    TextRenderer.DrawText(g, "Start the Strata Engine above to browse and manage local models.", sf,
                        new Rectangle(16, 8, w - 32, 40), AppleTheme.Current.TextSecondary,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                };
                scroll.Controls.Add(offlineCard);
                y = offlineCard.Bottom + 14;
            }

            // Trigger one background check if the host may already be up
            if (!_refreshingStrataNative)
                _ = RefreshStrataNativeStateAsync(forceRefresh: false);
        }

        // Bottom breathing room inside scroll container
        scroll.Controls.Add(new Panel { Location = new Point(0, y), Size = new Size(1, 10), BackColor = Color.Transparent });
    }

    private int AppendEngineSettingsDrawer(ScrollableContentPanel scroll, StrataNativeStateSnapshot? state, int w, int y)
    {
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

        if (!_strataShowEngineSettings)
            return y;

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
            ? Math.Round(curRam).ToString("0", CultureInfo.InvariantCulture)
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
            double? gib = val == "auto" ? null : double.Parse(val, CultureInfo.InvariantCulture);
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
        return settingsCard.Bottom + 12;
    }

    private int AppendOnlineInstalledModelsCard(
        ScrollableContentPanel scroll,
        List<StrataNativeCatalogSize> installedEntries,
        int w,
        int y)
    {
        const int rowH = 58;
        var listCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, 6),
            DrawRowDividers = true,
            DividerLeftInset = 14,
        };

        int itemY = 3;
        foreach (var entry in installedEntries)
        {
            var captured = entry;
            var matchingCfg = FindStrataModelConfigForCatalogId(captured.ModelId);
            bool isExpanded = matchingCfg is not null && IsSettingsExpandedForModel(matchingCfg);

            var itemGroup = new DoubleBufferedPanel
            {
                Location = new Point(0, itemY),
                Size = new Size(w, rowH),
                BackColor = Color.Transparent,
            };

            var rowPanel = new DoubleBufferedPanel
            {
                Location = new Point(0, 0),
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
                    Size = new Size(68, 28),
                    Location = new Point(btnRight - 68, 15),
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

                if (matchingCfg is not null)
                {
                    int sw = isExpanded ? 92 : 82;
                    var btnSettings = new AppleButton
                    {
                        Text = isExpanded ? "Close settings" : "⚙ Settings",
                        Variant = isExpanded ? AppleButtonVariant.Secondary : AppleButtonVariant.Subtle,
                        CornerRadius = 7.5f,
                        FontSizePt = 7.8f,
                        Size = new Size(sw, 28),
                        Location = new Point(btnRight - sw, 15),
                        Enabled = !_isBusy,
                    };
                    btnSettings.Click += (_, _) => ToggleInlineModelSettings(matchingCfg);
                    rowPanel.Controls.Add(btnSettings);
                    btnRight = btnSettings.Left - 8;
                }
            }
            else
            {
                var btnLoad = new AppleButton
                {
                    Text = "▶ Load",
                    Variant = AppleButtonVariant.Primary,
                    CornerRadius = 7.5f,
                    FontSizePt = 7.9f,
                    Size = new Size(76, 28),
                    Location = new Point(btnRight - 76, 15),
                    Enabled = !_isBusy,
                };
                btnLoad.Click += async (_, _) =>
                {
                    await LoadStrataModelAndSyncChatAsync(captured.ModelId, captured.Label);
                    await RefreshStrataNativeStateAsync(forceRefresh: true);
                };
                rowPanel.Controls.Add(btnLoad);
                btnRight = btnLoad.Left - 6;

                if (matchingCfg is not null)
                {
                    int sw = isExpanded ? 92 : 82;
                    var btnSettings = new AppleButton
                    {
                        Text = isExpanded ? "Close settings" : "⚙ Settings",
                        Variant = isExpanded ? AppleButtonVariant.Secondary : AppleButtonVariant.Subtle,
                        CornerRadius = 7.5f,
                        FontSizePt = 7.8f,
                        Size = new Size(sw, 28),
                        Location = new Point(btnRight - sw, 15),
                        Enabled = !_isBusy,
                    };
                    btnSettings.Click += (_, _) => ToggleInlineModelSettings(matchingCfg);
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
                    if (IsSettingsExpandedForModel(matchingCfg))
                        CloseEngineEditor();
                    var res = await _strataHost.RemoveModelAsync(captured.ModelId);
                    _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Orange : AppleBadgeTone.Red);
                    await RefreshStrataNativeStateAsync(forceRefresh: true);
                };
                rowPanel.Controls.Add(btnRemove);
                btnRight = btnRemove.Left - 8;
            }

            var statusBadge = new AppleBadge
            {
                Text = captured.IsLoaded
                    ? (string.Equals(captured.LoadedStatus, "loading", StringComparison.OrdinalIgnoreCase) ? "Loading…" : "Active")
                    : "Ready",
                Tone = captured.IsLoaded ? AppleBadgeTone.Green : AppleBadgeTone.Blue,
                ShowDot = captured.IsLoaded,
            };
            statusBadge.Location = new Point(btnRight - statusBadge.Width, 17);
            rowPanel.Controls.Add(statusBadge);
            int textMaxW = Math.Max(120, statusBadge.Left - 24);

            rowPanel.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var p = AppleTheme.Current;

                if (captured.IsLoaded)
                {
                    using var wash = new SolidBrush(Color.FromArgb(p.IsDark ? 24 : 15, p.Green));
                    g.FillRectangle(wash, 1, 0, rowPanel.Width - 2, rowPanel.Height);
                    using var accentBar = new SolidBrush(p.Green);
                    using var barPath = AppleTheme.RoundedRect(new RectangleF(4, 10, 3.5f, rowPanel.Height - 20), 1.75f);
                    g.FillPath(accentBar, barPath);
                }

                using var tf = AppleTheme.MakeFont(8.8f, FontStyle.Bold);
                using var sf = AppleTheme.MakeFont(7.7f, FontStyle.Regular);
                string sizeTxt = captured.DiskGb is double dgb ? $"{dgb:0.1} GB"
                    : (captured.DownloadGb is double dl ? $"~{dl:0.1} GB" : "");
                string visTxt = captured.SupportsVision ? "  •  Vision" : "";
                string extra = !string.IsNullOrWhiteSpace(captured.Summary) ? $"  •  {captured.Summary}" : "";
                string meta = $"{captured.FamilyName}{(string.IsNullOrEmpty(sizeTxt) ? "" : "  •  " + sizeTxt)}{visTxt}{extra}";

                TextRenderer.DrawText(g, captured.Label, tf, new Rectangle(16, 9, textMaxW, 20), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, meta, sf, new Rectangle(16, 30, textMaxW, 18), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };

            itemGroup.Controls.Add(rowPanel);

            int groupH = rowH;
            if (isExpanded && matchingCfg is not null)
            {
                var subCard = BuildInlineModelSettingsSubCard(matchingCfg, w - 28);
                subCard.Location = new Point(14, rowH + 2);
                itemGroup.Controls.Add(subCard);
                groupH = subCard.Bottom + 12;
                _expandedSettingsScrollTarget = itemGroup;
            }

            itemGroup.Size = new Size(w, groupH);
            listCard.Controls.Add(itemGroup);
            itemY += groupH;
        }

        listCard.Size = new Size(w, itemY + 3);
        scroll.Controls.Add(listCard);
        return listCard.Bottom + 14;
    }

    private int AppendOfflineInstalledModelsCard(
        ScrollableContentPanel scroll,
        List<StrataModelConfig> installedRealModels,
        int w,
        int y)
    {
        const int rowH = 58;
        var listCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, 6),
            DrawRowDividers = true,
            DividerLeftInset = 14,
        };

        int itemY = 3;
        foreach (var cfg in installedRealModels)
        {
            var capturedCfg = cfg;
            bool isExpanded = IsSettingsExpandedForModel(capturedCfg);

            var itemGroup = new DoubleBufferedPanel
            {
                Location = new Point(0, itemY),
                Size = new Size(w, rowH),
                BackColor = Color.Transparent,
            };

            var rowPanel = new DoubleBufferedPanel
            {
                Location = new Point(0, 0),
                Size = new Size(w, rowH),
                BackColor = Color.Transparent,
            };

            int btnRight = w - 12;
            int sw = isExpanded ? 92 : 82;
            var btnSettings = new AppleButton
            {
                Text = isExpanded ? "Close settings" : "⚙ Settings",
                Variant = isExpanded ? AppleButtonVariant.Secondary : AppleButtonVariant.Subtle,
                CornerRadius = 7.5f,
                FontSizePt = 7.8f,
                Size = new Size(sw, 28),
                Location = new Point(btnRight - sw, 15),
                Enabled = !_isBusy,
            };
            btnSettings.Click += (_, _) => ToggleInlineModelSettings(capturedCfg);
            rowPanel.Controls.Add(btnSettings);
            btnRight = btnSettings.Left - 8;

            var statusBadge = new AppleBadge
            {
                Text = "Installed",
                Tone = AppleBadgeTone.Neutral,
            };
            statusBadge.Location = new Point(btnRight - statusBadge.Width, 17);
            rowPanel.Controls.Add(statusBadge);
            int textMaxW = Math.Max(120, statusBadge.Left - 24);

            rowPanel.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                var p = AppleTheme.Current;
                using var tf = AppleTheme.MakeFont(8.8f, FontStyle.Bold);
                using var sf = AppleTheme.MakeFont(7.7f, FontStyle.Regular);
                string title = string.IsNullOrWhiteSpace(capturedCfg.QuantTag)
                    ? capturedCfg.DisplayName
                    : $"{capturedCfg.DisplayName} ({capturedCfg.QuantTag})";
                string meta = $"{capturedCfg.FamilyBadge}  •  {capturedCfg.FileName}";
                TextRenderer.DrawText(g, title, tf, new Rectangle(16, 9, textMaxW, 20), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, meta, sf, new Rectangle(16, 30, textMaxW, 18), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };

            itemGroup.Controls.Add(rowPanel);

            int groupH = rowH;
            if (isExpanded)
            {
                var subCard = BuildInlineModelSettingsSubCard(capturedCfg, w - 28);
                subCard.Location = new Point(14, rowH + 2);
                itemGroup.Controls.Add(subCard);
                groupH = subCard.Bottom + 12;
                _expandedSettingsScrollTarget = itemGroup;
            }

            itemGroup.Size = new Size(w, groupH);
            listCard.Controls.Add(itemGroup);
            itemY += groupH;
        }

        listCard.Size = new Size(w, itemY + 3);
        scroll.Controls.Add(listCard);
        return listCard.Bottom + 14;
    }

    private bool IsSettingsExpandedForModel(StrataModelConfig? cfg) =>
        cfg is not null && string.Equals(_expandedSettingsPath, cfg.FilePath, StringComparison.OrdinalIgnoreCase);

    private void ToggleInlineModelSettings(StrataModelConfig cfg)
    {
        if (IsSettingsExpandedForModel(cfg))
        {
            if (!ConfirmDiscardEngineDraft()) return;
            CloseEngineEditor();
            _scrollToExpandedSettingsPending = false;
            RebuildStrataSubTabContent(preserveScroll: true);
            return;
        }

        if (!TrySetEditingTarget(cfg)) return;
        _expandedSettingsPath = cfg.FilePath;
        _strataEditingEngineSettings = _strataService.ReadModelEngineSettings(cfg);
        _strataEditingEngineSettingsPath = cfg.FilePath;
        _scrollToExpandedSettingsPending = true;
        RebuildStrataSubTabContent(preserveScroll: false);
    }

    private void OpenModelSettingsForConfig(StrataModelConfig cfg)
    {
        if (!TrySetEditingTarget(cfg)) return;
        _expandedSettingsPath = cfg.FilePath;
        _scrollToExpandedSettingsPending = true;

        if (_mainTabs.SelectedIndex != 4)
        {
            _strataSubTabIndex = 4;
            _mainTabs.SelectedIndex = 4;
        }
        else if (_strataSubTabIndex != 4)
        {
            _strataSubTabIndex = 4;
            RebuildActiveMainTab();
        }
        else
        {
            RebuildStrataSubTabContent(preserveScroll: false);
        }
    }

    private void ScrollExpandedModelSettingsIntoView(ScrollableContentPanel scroll)
    {
        if (!_scrollToExpandedSettingsPending) return;
        _scrollToExpandedSettingsPending = false;
        var target = _expandedSettingsScrollTarget;
        if (target is null || target.IsDisposed || scroll.IsDisposed) return;

        void ApplyScroll()
        {
            if (scroll.IsDisposed || target.IsDisposed) return;
            scroll.PerformLayout();
            int contentTop = GetControlContentTopInScroll(scroll, target);
            int desiredY = Math.Max(0, contentTop - 12);
            scroll.AutoScrollPosition = new Point(0, desiredY);
            scroll.PerformLayout();
        }

        if (scroll.IsHandleCreated)
        {
            ApplyScroll();
            scroll.BeginInvoke(ApplyScroll);
        }
        else
        {
            scroll.HandleCreated += (_, _) =>
            {
                if (!scroll.IsDisposed) scroll.BeginInvoke(ApplyScroll);
            };
        }
    }

    private static int GetControlContentTopInScroll(ScrollableContentPanel scroll, Control target)
    {
        int y = 0;
        Control? cur = target;
        while (cur is not null && cur != scroll)
        {
            y += cur.Top;
            cur = cur.Parent;
        }
        return y - scroll.AutoScrollPosition.Y;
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

    private static string FormatStrataTokensShort(string? val)
    {
        if (string.IsNullOrWhiteSpace(val)) return "Auto";
        if (int.TryParse(val.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n > 0)
        {
            if (n >= 1_048_576 && n % 1_048_576 == 0) return $"{n / 1_048_576}M";
            if (n % 1024 == 0) return $"{n / 1024}K";
            return $"{n:N0}";
        }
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

    private static (string Value, string Display)[] BuildTokenWindowOptions(int? detectedMaxContext, string? currentValue, bool includeDetectedMaxEntry)
    {
        (int Tokens, string Display)[] standard =
        [
            (8192, "8192 (8K)"),
            (16384, "16384 (16K)"),
            (32768, "32768 (32K)"),
            (65536, "65536 (64K)"),
            (131072, "131072 (128K)"),
            (262144, "262144 (256K)"),
            (524288, "524288 (512K)"),
            (1048576, "1048576 (1M)"),
        ];

        var list = new List<(string Value, string Display)> { ("", "Auto") };
        foreach (var (tok, disp) in standard)
        {
            if (detectedMaxContext is not int maxCtx || maxCtx < 8192 || tok <= maxCtx)
                list.Add((tok.ToString(CultureInfo.InvariantCulture), disp));
        }

        if (includeDetectedMaxEntry &&
            detectedMaxContext is int exactMax &&
            exactMax >= 8192 &&
            !list.Any(o => o.Value.Equals(exactMax.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)))
        {
            string maxVal = exactMax.ToString(CultureInfo.InvariantCulture);
            list.Add((maxVal, $"{maxVal} ({FormatStrataTokensShort(maxVal)}, Max)"));
        }

        return WithCustomOption(
            list.ToArray(),
            currentValue,
            v => $"{v} ({FormatStrataTokensShort(v)})");
    }

    private Control BuildInlineModelSettingsSubCard(StrataModelConfig targetModel, int w)
    {
        if (_strataEditingEngineSettings is null ||
            !string.Equals(_strataEditingEngineSettingsPath, targetModel.FilePath, StringComparison.OrdinalIgnoreCase))
        {
            _strataEditingEngineSettings = _strataService.ReadModelEngineSettings(targetModel);
            _strataEditingEngineSettingsPath = targetModel.FilePath;
        }

        var draft = _strataEditingEngineSettings;

        const int hdrH = 76;
        const int rowH = 44;
        const int footerH = 54;
        const int settingsCount = 12;
        int totalH = hdrH + settingsCount * rowH + footerH + 8;

        var subCard = new DoubleBufferedPanel
        {
            Size = new Size(w, totalH),
            BackColor = Color.Transparent,
        };

        var recoveryLink = new AppleButton
        {
            Text = "Repeated thinking", Bounds = new Rectangle(16, 37, 152, 30),
            Variant = AppleButtonVariant.Secondary, Enabled = !_isBusy,
        };
        recoveryLink.Click += (_, _) => OpenModelSection(2);
        subCard.Controls.Add(recoveryLink);
        if (targetModel.SupportsLoop)
        {
            var loopLink = new AppleButton
            {
                Text = "Loop (2 steps)", Bounds = new Rectangle(176, 37, 132, 30),
                Variant = AppleButtonVariant.Secondary, Enabled = !_isBusy,
            };
            loopLink.Click += (_, _) => OpenModelSection(1);
            subCard.Controls.Add(loopLink);
        }

        subCard.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;

            var rect = new RectangleF(0.5f, 0.5f, subCard.Width - 1.5f, subCard.Height - 1.5f);
            using (var path = AppleTheme.RoundedRect(rect, 10f))
            {
                using var fill = new SolidBrush(p.CanvasBackground);
                g.FillPath(fill, path);

                using var border = new Pen(p.CardBorder, 1f);
                g.DrawPath(border, path);
            }

            // Subtle left accent stripe visually anchoring the settings sub-card to its model row
            using (var barPath = AppleTheme.RoundedRect(new RectangleF(4.5f, 8f, 3f, subCard.Height - 16f), 1.5f))
            using (var barBrush = new SolidBrush(Color.FromArgb(190, p.AccentBlue)))
                g.FillPath(barBrush, barPath);

            // Header bar inside attached sub-card
            using var hf = AppleTheme.MakeFont(8.0f, FontStyle.Bold);
            string hdrText = $"EDITING   {EditingLabel(targetModel)}   •   {targetModel.FileName}";
            TextRenderer.DrawText(g, hdrText, hf, new Rectangle(16, 4, subCard.Width - 32, 28), p.AccentBlue,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            // Row dividers
            using var divPen = new Pen(p.CardDivider, 1f);
            int divY = hdrH + 2;
            g.DrawLine(divPen, 16, divY, subCard.Width - 14, divY);
            for (int i = 1; i <= settingsCount; i++)
            {
                int ly = hdrH + 2 + i * rowH;
                g.DrawLine(divPen, 16, ly, subCard.Width - 14, ly);
            }
        };

        int ry = hdrH + 3;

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
            pill.Location = new Point(w - pill.Width - 14, (rowH - pill.Height) / 2);
            pill.ValueSelected += (_, val) =>
            {
                _engineDraftChanged = true;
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
                using var tf = AppleTheme.MakeFont(8.6f, FontStyle.Bold);
                using var sf = AppleTheme.MakeFont(7.5f, FontStyle.Regular);
                TextRenderer.DrawText(g, title, tf, new Rectangle(16, 4, maxW, 18), highlightTitle ? p.AccentBlue : p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, subtitle, sf, new Rectangle(16, 23, maxW, 16), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            subCard.Controls.Add(row);
            ry += rowH;
        }

        // Row 1: Context Length (up to 1M when supported or unknown)
        var ctxOptions = BuildTokenWindowOptions(draft.DetectedMaxContext, draft.MaxContext, includeDetectedMaxEntry: true);
        string ctxSub = draft.DetectedMaxContext is int detMax && detMax > 0
            ? $"Model max: {FormatStrataTokensShort(detMax.ToString(CultureInfo.InvariantCulture))} ({detMax:N0} tok) — also syncs to embedded LIME Chat"
            : "Maximum conversation token window (up to 1M when supported) — also syncs to LIME Chat";
        AddOptionRow(
            "Context Length (--max-context)",
            ctxSub,
            "Context",
            draft.MaxContext,
            ctxOptions,
            val => draft.MaxContext = val,
            highlightTitle: true);

        // Row 2: KV Quantization
        AddOptionRow(
            "KV Cache Quantization (--kv)",
            "Lower precision saves VRAM for longer context windows (int8 recommended)",
            "KV",
            draft.KvQuant,
            [("", "Auto"), ("int8", "int8"), ("fp16", "fp16"), ("q4", "q4")],
            val => draft.KvQuant = val);

        // Row 3: Resident KV (up to 256K / 512K / 1M when supported)
        var kvResOptions = BuildTokenWindowOptions(draft.DetectedMaxContext, draft.KvResident, includeDetectedMaxEntry: false);
        AddOptionRow(
            "Resident KV Window (--kv-resident)",
            "Tokens of KV cache kept hot in GPU VRAM before paging to system RAM",
            "Resident",
            draft.KvResident,
            kvResOptions,
            val => draft.KvResident = val);

        // Row 4: VRAM Reserve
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

        // Row 5: Resource Profile
        AddOptionRow(
            "Resource Profile",
            "Controls how aggressively Strata allocates GPU/RAM buffers for this model",
            "Profile",
            string.IsNullOrWhiteSpace(draft.ResourceProfile) ? "auto" : draft.ResourceProfile,
            [("auto", "Auto"), ("performance", "Performance"), ("balanced", "Balanced"), ("conservative", "Conservative")],
            val => draft.ResourceProfile = val);

        // Row 6: Prefill Chunk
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

        // Row 7: CPU Pool Workers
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

        // Row 8: Thinking Mode
        AddOptionRow(
            "Thinking Mode",
            "Enable or disable chain-of-thought reasoning traces by default",
            "Thinking",
            draft.Thinking,
            [("", "Auto"), ("on", "On"), ("off", "Off")],
            val => draft.Thinking = val);

        // Row 9: Reasoning Effort
        AddOptionRow(
            "Reasoning Effort",
            "Default depth of thinking budget for reasoning-capable models",
            "Effort",
            draft.Effort,
            [("", "Auto"), ("off", "Off"), ("low", "Low"), ("medium", "Medium"), ("high", "High")],
            val => draft.Effort = val);

        // Row 10: Speculative Drafting
        AddOptionRow(
            "Speculative Drafting",
            "Multi-token prediction / draft head backend for faster decode throughput",
            "Drafting",
            draft.Drafting,
            [("", "Auto"), ("off", "Off"), ("mtp", "MTP"), ("dflash2", "DFlash2")],
            val => draft.Drafting = val);

        // Row 11: Speculative Tokens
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

        // Row 12: Vision Sidecar
        AddOptionRow(
            "Vision Sidecar",
            draft.SupportsVisionConfig
                ? "Image understanding sidecar placement (CPU saves VRAM, GPU is faster)"
                : "Optional vision sidecar override for vision-capable Strata models",
            "Vision",
            draft.VisionMode,
            [("", "Auto"), ("cpu", "On — CPU"), ("gpu", "On — GPU"), ("off", "Off")],
            val => draft.VisionMode = val);

        // Footer row: Reset Auto + Save & Reload Model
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
            FontSizePt = 8.1f,
            Size = new Size(154, 30),
            Location = new Point(w - 168, 12),
            Enabled = !_isBusy,
        };
        btnSave.Click += async (_, _) => await SaveModelEngineSettingsAndReloadAsync(targetModel, draft.Clone());
        footer.Controls.Add(btnSave);

        var btnResetAuto = new AppleButton
        {
            Text = "Reset Auto",
            Variant = AppleButtonVariant.Subtle,
            CornerRadius = 8f,
            FontSizePt = 7.9f,
            Size = new Size(90, 30),
            Location = new Point(btnSave.Left - 98, 12),
            Enabled = !_isBusy,
        };
        btnResetAuto.Click += (_, _) =>
        {
            _engineDraftChanged = true;
            _strataEditingEngineSettings = new StrataModelEngineSettings
            {
                SupportsVisionConfig = draft.SupportsVisionConfig,
                DetectedMaxContext = draft.DetectedMaxContext,
            };
            RebuildStrataSubTabContent(preserveScroll: true);
        };
        footer.Controls.Add(btnResetAuto);

        footer.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;
            int maxW = Math.Max(110, btnResetAuto.Left - 24);
            using var sf = AppleTheme.MakeFont(8.5f, FontStyle.Bold);
            TextRenderer.DrawText(g, $"Saving to   {EditingLabel(targetModel)}", sf,
                new Rectangle(16, 0, maxW, footerH), p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        subCard.Controls.Add(footer);

        return subCard;
    }

    private async Task SaveModelEngineSettingsAndReloadAsync(StrataModelConfig targetModel, StrataModelEngineSettings draft)
    {
        if (_isBusy) return;
        if (!IsSettingsExpandedForModel(targetModel) || !ConfirmApplyAndRestart(
            $"Save settings for {EditingLabel(targetModel)}?",
            [targetModel.FilePath, "A backup will be saved. The model will reload if running."],
            affectsStrata: targetModel.IsCurrentlyLoaded, affectsDsh: false, confirmButtonText: "Save settings")) return;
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

            _engineDraftChanged = false;
            bool syncedCtx = false;
            if (!string.IsNullOrWhiteSpace(draft.MaxContext) &&
                int.TryParse(draft.MaxContext.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int ctxVal) &&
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
                !m.IsVirtualCatalogProfile && m.FilePath.Equals(targetModel.FilePath, StringComparison.OrdinalIgnoreCase))
                ?? targetModel;
            _strataEditingEngineSettings = _strataService.ReadModelEngineSettings(refreshedCfg);
            _strataEditingEngineSettingsPath = refreshedCfg.FilePath;

            string? loadedModelId = FindLoadedCatalogModelIdForConfig(refreshedCfg);
            if (!string.IsNullOrWhiteSpace(loadedModelId) && (_strataHost.IsOwnedByLimeHub || _strataNativeState?.HostReachable == true))
            {
                _statusBanner.ShowMessage($"Reloading {refreshedCfg.DisplayName} headlessly with new settings…", AppleBadgeTone.Blue);
                var loadRes = await _strataHost.LoadModelAsync(loadedModelId, unloadOthersFirst: true);
                AppendLog($"[Strata Settings] Reload {loadedModelId}: {loadRes.Message}");
                _strataNativeState = await _strataHost.GetNativeStateAsync(refresh: true);
                SyncChatDefaultToRunningStrata();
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
                    $"Saved {refreshedCfg.DisplayName} engine settings{ctxNote}. Load the model to apply.",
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
