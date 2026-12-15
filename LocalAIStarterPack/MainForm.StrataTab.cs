using System.Diagnostics;
using System.Drawing.Text;
using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    private ScrollableContentPanel? _strataTabScroll;
    private bool _strataShowAdvancedTweaks;

    // Display order for the expanded Strata sub-tab bar (maps UI index -> internal _strataSubTabIndex)
    private static readonly int[] StrataSubTabOrder = [4, 0, 1, 2, 3];

    private StudioPageHeaderControl? _modelHeader;
    private string _librarySubtitle = "";

    private static string EditingLabel(StrataModelConfig model) =>
        string.IsNullOrWhiteSpace(model.QuantTag) ? model.DisplayName : $"{model.DisplayName} · {model.QuantTag}";

    private void UpdateEditingHeader()
    {
        if (_modelHeader is not { IsDisposed: false } header) return;
        var target = _strataSubTabIndex == 4
            ? (IsSettingsExpandedForModel(_activeModel) ? _activeModel : null)
            : _activeModel;
        string running = _strataNativeState?.ActiveOrLoadingInstance?.Label ?? _strataSnap.LoadedModel?.ModelId ?? "None";
        header.Title = target is null ? LocalizationService.T("header.models", "Models")
            : $"{(target.IsVirtualCatalogProfile ? "Editing preset" : "Editing")} · {EditingLabel(target)}";
        header.Subtitle = target is null ? _librarySubtitle : $"Running · {running}     |     File · {target.FileName}";
        header.Invalidate();
    }

    // ==================== TAB 4: MODELS & STRATA ENGINE TWEAKS ====================
    private StrataModelConfig? RunningModelConfig()
    {
        if (_strataNativeState?.ActiveOrLoadingInstance is { } instance)
            return FindStrataModelConfigForCatalogId(instance.Model)
                ?? FindStrataModelConfigForCatalogId(instance.ApiModelId);
        return FindStrataModelConfigForCatalogId(_liveTelemetry.StrataApiModelId)
            ?? _strataSnap.Models.FirstOrDefault(m => m.IsCurrentlyLoaded && !m.IsVirtualCatalogProfile);
    }

    private void EditRunningModel()
    {
        if (_isBusy) return;
        if (RunningModelConfig() is { } target)
            OpenModelSettingsForConfig(target);
        else
        {
            OpenModelSection(4);
            _statusBanner.ShowMessage("Select Edit next to an installed model to choose its settings.", AppleBadgeTone.Orange);
        }
    }

    private bool SelectRunningForTuning()
    {
        if (!_prefs.AutoFollowLoadedModel) return true;
        if (RunningModelConfig() is { } model) return TrySetEditingTarget(model);
        if (_strataNativeState?.ActiveOrLoadingInstance == null && string.IsNullOrWhiteSpace(_liveTelemetry.StrataApiModelId)) return true;
        _statusBanner.ShowMessage("Could not match the running model. Choose Edit next to the model you want.", AppleBadgeTone.Orange);
        return false;
    }

    private void OpenModelSection(int tab, bool keepTarget = false)
    {
        if (tab == 4 && _expandedSettingsPath != null)
        {
            if (!ConfirmDiscardEngineDraft()) return;
            CloseEngineEditor();
        }
        if (!keepTarget && tab != 4 && !SelectRunningForTuning()) return;
        _strataSubTabIndex = tab;
        _strataShowAdvancedTweaks = tab != 4;
        if (_mainTabs.SelectedIndex != 4) _mainTabs.SelectedIndex = 4;
        else
        {
            RebuildActiveMainTab();
            ShowDefaultBannerForActiveTab();
        }
    }

    private void BuildStrataTweakerTab()
    {
        int y = 0;
        bool showAdvanced = _strataShowAdvancedTweaks || _strataSubTabIndex != 4;

        if (!showAdvanced)
        {
            // Keep common troubleshooting actions visible outside advanced settings.
            const string simpleSub = "Load a model for Chat or edit its settings.";

            var btnAdvanced = new AppleButton
            {
                Text = "Presets & tuning",
                Variant = AppleButtonVariant.Subtle,
                CornerRadius = 8f,
                FontSizePt = 8.0f,
                Size = new Size(136, 34),
                Location = new Point(CardWidth - 136, 11),
                Enabled = !_isBusy,
            };
            btnAdvanced.Click += (_, _) => OpenModelSection(0, keepTarget: _expandedSettingsPath != null);

            bool editing = _expandedSettingsPath != null;
            var recovery = new AppleButton
            {
                Text = editing ? "‹ All models" : "Loop recovery",
                Variant = AppleButtonVariant.Secondary,
                Bounds = new Rectangle(btnAdvanced.Left - 136, 11, 124, 34),
                Enabled = !_isBusy,
            };
            recovery.Click += (_, _) => OpenModelSection(editing ? 4 : 2);
            _contentHost.Controls.Add(recovery);

            var simpleHeader = new StudioPageHeaderControl
            {
                Location = new Point(0, y),
                Size = new Size(Math.Max(180, recovery.Left - 12), 56),
                Title = LocalizationService.T("header.models", "Models"),
                Subtitle = simpleSub,
            };
            _modelHeader = simpleHeader;
            _librarySubtitle = simpleSub;
            _contentHost.Controls.Add(simpleHeader);
            _contentHost.Controls.Add(btnAdvanced);
            y += 70;

            _strataTabScroll = new ScrollableContentPanel
            {
                Location = new Point(0, y),
                Size = new Size(CardWidth, Math.Max(140, _contentHost.Height - y)),
                AutoScroll = true,
                BackColor = AppleTheme.Current.CanvasBackground,
            };
            _contentHost.Controls.Add(_strataTabScroll);

            RebuildStrataSubTabContent();
            return;
        }

        _librarySubtitle = "Choose Edit next to an installed model.";
        var btnCollapseTweaks = new AppleButton
        {
            Text = "Done",
            Variant = AppleButtonVariant.Subtle,
            CornerRadius = 8f,
            FontSizePt = 7.9f,
            Size = new Size(92, 28),
            Location = new Point(CardWidth - 92, 13),
            Enabled = !_isBusy,
        };
        btnCollapseTweaks.Click += (_, _) =>
        {
            _strataShowAdvancedTweaks = false;
            _strataSubTabIndex = 4;
            RebuildActiveMainTab();
        };

        var btnSwitch = new AppleButton
        {
            Text = "Change model",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 8f,
            FontSizePt = 8.1f,
            Size = new Size(120, 32),
            Enabled = !_isBusy,
        };
        btnSwitch.Location = new Point(btnCollapseTweaks.Left - btnSwitch.Width - 12, 13);
        btnSwitch.Click += (_, _) => ShowStrataModelSwitcherMenu(btnSwitch);

        // 1. Page Header (sized strictly left of right-side controls so buttons are never occluded)
        var pageHeader = new StudioPageHeaderControl
        {
            Location = new Point(0, y),
            Size = new Size(Math.Max(160, btnSwitch.Left - 12), 56),
        };
        _contentHost.Controls.Add(pageHeader);
        _contentHost.Controls.Add(btnSwitch);
        _modelHeader = pageHeader;
        _contentHost.Controls.Add(btnCollapseTweaks);
        y += 60;

        // 3. Full Strata Sub-Tab Segmented Switcher (Models first, then all engine tweak tabs)
        int selectedUiIndex = Array.IndexOf(StrataSubTabOrder, Math.Clamp(_strataSubTabIndex, 0, 4));
        if (selectedUiIndex < 0) selectedUiIndex = 0;

        var subTabs = new AppleSegmentedControl
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, 38),
            Items = ["Library", "Presets", "Loop & ESP", "Recovery", "Profiles"],
            SelectedIndex = selectedUiIndex,
        };
        subTabs.SelectedIndexChanged += (_, _) =>
        {
            int idx = Math.Clamp(subTabs.SelectedIndex, 0, StrataSubTabOrder.Length - 1);
            _strataShowAdvancedTweaks = true;
            if (idx == 0)
            {
                OpenModelSection(4);
                return;
            }
            if (_strataSubTabIndex == 4 && _expandedSettingsPath == null && !SelectRunningForTuning())
            {
                RebuildActiveMainTab();
                return;
            }
            _strataSubTabIndex = StrataSubTabOrder[idx];
            RebuildActiveMainTab();
        };
        _contentHost.Controls.Add(subTabs);
        y = subTabs.Bottom + 16;

        // 4. Full-height Scrollable Strata Sub-Tab Host
        _strataTabScroll = new ScrollableContentPanel
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, Math.Max(140, _contentHost.Height - y)),
            AutoScroll = true,
            BackColor = AppleTheme.Current.CanvasBackground,
        };
        _contentHost.Controls.Add(_strataTabScroll);

        RebuildStrataSubTabContent();
    }

    private void WireFeatureInfoButton(AppleCheckBox cb, StrataFeatureDefinition feat)
    {
        cb.ShowInfoButton = true;
        cb.InfoClicked += (_, _) => ToggleInlineDetail(
            $"strata:{feat.Id}",
            cb,
            width =>
            {
                var panel = new InlineStrataInfo(width, feat);
                panel.Dismissed += (_, _) => CollapseInlineDetail();
                return panel;
            });
    }

    private void RebuildStrataSubTabContent(bool preserveScroll = false)
    {
        if (_strataTabScroll is null || _strataTabScroll.IsDisposed) return;

        int savedScrollY = preserveScroll && _strataTabScroll.IsHandleCreated
            ? Math.Max(0, -_strataTabScroll.AutoScrollPosition.Y)
            : 0;

        _suppressEvents = true;
        _strataTabScroll.SuspendLayout();
        try
        {
            _strataTabScroll.AutoScrollPosition = Point.Empty;
            while (_strataTabScroll.Controls.Count > 0) _strataTabScroll.Controls[0].Dispose();
            _visibleStrataCheckBoxes.Clear();

            if (_strataSubTabIndex == 4)
            {
                BuildStrataDownloadsAndRunSubTab(_strataTabScroll);
                return;
            }

            var model = _activeModel;
            if (model is null) return;

            switch (_strataSubTabIndex)
            {
                case 0: BuildStrataSpeedSubTab(_strataTabScroll, model); break;
                case 1: BuildStrataEspAndLoopSubTab(_strataTabScroll, model); break;
                case 2: BuildStrataHiddenAndAutoSubTab(_strataTabScroll, model); break;
                default: BuildStrataAllModelsSubTab(_strataTabScroll, model); break;
            }
        }
        finally
        {
            UpdateEditingHeader();
            _strataTabScroll.ResumeLayout(true);
            if (savedScrollY > 0 && !_strataTabScroll.IsDisposed)
                _strataTabScroll.AutoScrollPosition = new Point(0, savedScrollY);
            _suppressEvents = false;
        }
    }

    // --- STRATA SUB-TAB 0: SPEED ---
    private void BuildStrataSpeedSubTab(ScrollableContentPanel host, StrataModelConfig model)
    {
        var speedFeatures = StrataService.AllFeatures
            .Where(f => f.Tab == FeatureTab.Speed && _strataService.IsFeatureVisibleForModel(f, model))
            .ToList();

        const int rowH = 44;
        int estH = 28 + 64 + (speedFeatures.Count * rowH + 12) + 190;
        int w = InnerWidthFor(host, estH);
        int y = 0;

        int activeSpeed = speedFeatures.Count(f => _strataService.IsFeatureSupported(f, model) && _workingState.GetFlag(f.Id));
        string stagedTag = !string.IsNullOrEmpty(_pendingStrataPresetName) ? $"  •  STAGED: {_pendingStrataPresetName.ToUpperInvariant()}" : (HasPendingStrataChanges() ? "  •  UNSAVED" : "");
        var lblHeader = CreateSectionLabel($"PRESETS ({activeSpeed} OF {speedFeatures.Count} ON){stagedTag}", Math.Max(220, w - 130));
        lblHeader.Location = new Point(4, y + 3);
        host.Controls.Add(lblHeader);

        var btnSpeedTest = new AppleButton
        {
            Text = "⚡ Speed Test",
            Variant = AppleButtonVariant.Success,
            CornerRadius = 7f,
            FontSizePt = 7.9f,
            Size = new Size(106, 24),
            Location = new Point(w - 106, y),
            Enabled = !_isBusy,
        };
        btnSpeedTest.Click += async (_, _) => await RunStrataSpeedTestAsync();
        host.Controls.Add(btnSpeedTest);
        y += 28;

        // VODKA-style sleek horizontal segmented preset pill row (LIME Green active pill!)
        string[] presetLabels = ["Lossless Fast", "Best for My PC", "Small Cards", "Max Speed", "Stock"];
        int selectedPresetIdx = _pendingStrataPresetName switch
        {
            "Lossless Fast" => 0,
            "Best for My PC" => 1,
            "Small Cards" => 2,
            "Max Speed" => 3,
            "Stock" => 4,
            _ => -1,
        };
        var presetCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, 54),
            DrawRowDividers = false,
        };
        var pillGroup = new LimePillGroupControl
        {
            Items = presetLabels,
            SelectedIndex = selectedPresetIdx,
            Enabled = !_isBusy,
            Height = 32,
        };
        int pillW = w - 24;
        pillGroup.Size = new Size(pillW, 32);
        pillGroup.Location = new Point(w - pillW - 12, 11);
        pillGroup.ItemClicked += async (_, idx) =>
        {
            switch (idx)
            {
                case 0: await ApplyLosslessFastToActiveModelAsync(); break;
                case 1: await ApplyHardwareBestToActiveModelAsync(use8GbTurbo: false); break;
                case 2: await ApplyHardwareBestToActiveModelAsync(use8GbTurbo: true); break;
                case 3: await ApplySpeedPresetAsync(maxSpeed: true); break;
                case 4: await ApplySpeedPresetAsync(maxSpeed: false); break;
            }
        };
        presetCard.Controls.Add(pillGroup);
        host.Controls.Add(presetCard);
        y = presetCard.Bottom + 10;

        // Smart 8GB Turbo Guardrail when clicked on a 16 GB–24 GB+ GPU
        if (_showHighVram8GbNotice && _hardware.PrimaryGpu.VramGb >= 15.0)
        {
            var warnCard = new AppleCardPanel
            {
                Location = new Point(0, y),
                Size = new Size(w, 46),
                DrawRowDividers = false,
            };
            warnCard.Paint += (_, pe) =>
            {
                var g = pe.Graphics;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                var pal = AppleTheme.Current;
                VectorIcons.Draw(g, VectorIconKind.AlertTriangle, new RectangleF(12, 15, 16, 16), pal.Orange, 1.65f);
                using var bf = AppleTheme.MakeFont(7.8f, FontStyle.Bold);
                using var sf = AppleTheme.MakeFont(7.5f, FontStyle.Regular);
                TextRenderer.DrawText(g,
                    $"High-VRAM Guardrail: Your GPU has {_hardware.PrimaryGpu.VramGb:0.#} GB VRAM (Small Cards preset is built for 6–8 GB GPUs)",
                    bf, new Rectangle(34, 5, w - 46, 17), pal.Orange,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g,
                    "Small Cards caps GPU KV residency at 8,192 tokens & adds routing bias — Lossless Fast or Best for My PC is faster & more accurate on this GPU.",
                    sf, new Rectangle(34, 23, w - 46, 17), pal.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            host.Controls.Add(warnCard);
            y = warnCard.Bottom + 8;
        }

        var card = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, Math.Max(60, speedFeatures.Count * rowH + 8)),
            DrawRowDividers = true,
            DividerLeftInset = 14,
        };

        int fy = 4;
        foreach (var feat in speedFeatures)
        {
            bool supported = _strataService.IsFeatureSupported(feat, model);
            bool isOn = _workingState.GetFlag(feat.Id);
            bool modified = supported && (isOn != model.CurrentState.GetFlag(feat.Id));
            int extraRight = feat.Id == "speed_tail_skip" ? 84 : (feat.Id == "inkling_turbo" ? 106 : 0);

            var cb = new AppleCheckBox
            {
                Location = new Point(0, fy),
                Size = new Size(w, rowH),
                Title = feat.Title,
                Subtitle = feat.Subtitle,
                BadgeText = !supported ? "N/A" : (modified ? (isOn ? "ON *" : "OFF *") : (isOn ? "ON" : "OFF")),
                BadgeTone = !supported ? AppleBadgeTone.Orange : (modified ? AppleBadgeTone.Orange : (isOn ? AppleBadgeTone.Green : AppleBadgeTone.Neutral)),
                IsModifiedFromSaved = modified,
                RightExtraPadding = extraRight,
                Enabled = supported && !_isBusy,
            };
            cb.SetCheckedSilent(isOn);

            var captured = feat;
            cb.CheckedChanged += (_, _) => OnStrataFeatureToggled(captured, cb);
            WireFeatureInfoButton(cb, captured);
            card.Controls.Add(cb);
            _visibleStrataCheckBoxes[feat.Id] = cb;

            if (feat.Id == "speed_tail_skip" && supported)
            {
                var rankPill = new AppleOptionPill
                {
                    LabelPrefix = "Rank",
                    SelectedValue = _workingState.TailSkipRank,
                    Options = [("7", "7 (Rec)"), ("6", "6 (Fast)"), ("5", "5 (Faster)"), ("4", "4"), ("3", "3"), ("8", "8 (Safer)"), ("9", "9 (Safest)")],
                    Enabled = !_isBusy,
                };
                rankPill.Location = new Point(w - 14 - 48 - rankPill.Width, fy + (rowH - rankPill.Height) / 2);
                cb.RightExtraPadding = rankPill.Width + 14;
                rankPill.ValueSelected += async (_, val) =>
                {
                    _workingState.TailSkipRank = val;
                    _workingState.Flags["speed_tail_skip"] = true;
                    await CommitStrataWorkingStateAsync($"Tail Skip Rank {val}");
                };
                card.Controls.Add(rankPill);
                rankPill.BringToFront();
            }
            else if (feat.Id == "inkling_turbo" && supported)
            {
                var modePill = new AppleOptionPill
                {
                    SelectedValue = _workingState.InklingTurboMode,
                    Options = [("turbo", "Turbo (3%)"), ("turbo-max", "Max (16%)")],
                    Enabled = !_isBusy,
                };
                modePill.Location = new Point(w - 14 - 48 - modePill.Width, fy + (rowH - modePill.Height) / 2);
                cb.RightExtraPadding = modePill.Width + 14;
                modePill.ValueSelected += async (_, val) =>
                {
                    _workingState.InklingTurboMode = val;
                    _workingState.Flags["inkling_turbo"] = true;
                    await CommitStrataWorkingStateAsync($"Inkling {val}");
                };
                card.Controls.Add(modePill);
                modePill.BringToFront();
            }

            fy += rowH;
        }

        host.Controls.Add(card);
        y = card.Bottom + 10;

        // Visual VRAM Budget & Quant Fit Card
        var fitProfile = _pendingStrataHwProfile ?? _hardware;
        var fitCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, 76),
            DrawRowDividers = false,
        };
        var fitBar = new VramBudgetBarControl
        {
            Location = new Point(14, 9),
            Size = new Size(w - 28, 58),
            Estimate = LiveTelemetryService.EstimateVramFit(model, fitProfile, _workingState),
        };
        fitCard.Controls.Add(fitBar);
        host.Controls.Add(fitCard);
        y = fitCard.Bottom + 10;

        // Synced Per-Model Engine Settings Card (Context Length, KV, VRAM Reserve, Thinking, Vision)
        if (!model.IsVirtualCatalogProfile && File.Exists(model.FilePath))
        {
            var eng = _strataService.ReadModelEngineSettings(model);
            string engSub = BuildCompactModelSettingsSummary(model, eng);
            var engCard = new AppleCardPanel
            {
                Location = new Point(0, y),
                Size = new Size(w, 60),
                DrawRowDividers = false,
            };
            var btnEditEng = new AppleButton
            {
                Text = "⚙ Edit Settings",
                Variant = AppleButtonVariant.Secondary,
                CornerRadius = 8f,
                FontSizePt = 8.0f,
                Size = new Size(116, 30),
                Location = new Point(w - 130, 15),
                Enabled = !_isBusy,
            };
            btnEditEng.Click += (_, _) => OpenModelSettingsForConfig(model);
            engCard.Controls.Add(btnEditEng);
            engCard.Paint += (_, pe) =>
            {
                var g = pe.Graphics;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                var pal = AppleTheme.Current;
                int maxW = Math.Max(140, btnEditEng.Left - 24);
                using var tf = AppleTheme.MakeFont(9.0f, FontStyle.Bold);
                using var sf = AppleTheme.MakeFont(7.7f, FontStyle.Regular);
                TextRenderer.DrawText(g, "Model Engine Settings (Context Length, KV, VRAM, Thinking)", tf,
                    new Rectangle(14, 9, maxW, 20), pal.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, engSub, sf,
                    new Rectangle(14, 30, maxW, 18), pal.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            host.Controls.Add(engCard);
            y = engCard.Bottom + 10;
        }

        // Built-In Speed Benchmark History Card (shown once user runs Speed Test)
        if (_benchmarkHistory.Count > 0)
        {
            var recent = _benchmarkHistory.Take(5).ToList();
            var benchCard = new AppleCardPanel
            {
                Location = new Point(0, y),
                Size = new Size(w, 38 + recent.Count * 24 + 8),
                DrawRowDividers = false,
            };
            var btnCopyMd = new AppleButton
            {
                Text = "Copy Markdown",
                Variant = AppleButtonVariant.Secondary,
                CornerRadius = 6f,
                FontSizePt = 7.6f,
                Size = new Size(100, 22),
                Location = new Point(w - 112, 8),
            };
            btnCopyMd.Click += (_, _) =>
            {
                try
                {
                    Clipboard.SetText(StrataBenchmarkService.ExportHistoryMarkdown(_benchmarkHistory));
                    _statusBanner.ShowMessage("Copied benchmark results table as Markdown!", AppleBadgeTone.Green);
                }
                catch { }
            };
            benchCard.Controls.Add(btnCopyMd);

            benchCard.Paint += (_, pe) =>
            {
                var g = pe.Graphics;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                var pal = AppleTheme.Current;
                using var hf = AppleTheme.MakeFont(8.2f, FontStyle.Bold);
                using var rf = AppleTheme.MakeMonoFont(7.9f);
                TextRenderer.DrawText(g, $"LOCAL SPEED BENCHMARK HISTORY ({_benchmarkHistory.Count} RUN{(_benchmarkHistory.Count == 1 ? "" : "S")})",
                    hf, new Rectangle(14, 8, w - 130, 20), pal.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                int by = 36;
                foreach (var r in recent)
                {
                    string line = $"{r.Timestamp:HH:mm}  |  {r.PresetName,-14} |  {r.TokensPerSec,6:0.0} tok/s  |  TTFT {r.TtftMs,4} ms  |  {r.ModelName}";
                    TextRenderer.DrawText(g, line, rf, new Rectangle(14, by, w - 28, 22),
                        by == 36 ? pal.Green : pal.TextPrimary,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    by += 24;
                }
            };
            host.Controls.Add(benchCard);
        }
    }

    // --- STRATA SUB-TAB 1: ESP & LOOP ---
    private void BuildStrataEspAndLoopSubTab(ScrollableContentPanel host, StrataModelConfig model)
    {
        const int rowH = 54;
        const int stripH = 46;
        int estH = 210 + (rowH + stripH + 8) + 14 + 20 + (rowH + stripH + 2 * rowH + 8) + 24;
        int w = InnerWidthFor(host, estH);
        int y = 0;

        // Recurrent Looping Section
        var lblLoop = CreateSectionLabel("LOOP ADAPTER   /   OPTIONAL", 320);
        lblLoop.Location = new Point(6, y);
        host.Controls.Add(lblLoop);
        y += 20;

        var loopFeat = StrataService.AllFeatures.First(f => f.Id == "loop_enabled");
        bool loopSupported = model.SupportsLoop;
        bool loopOn = _workingState.GetFlag("loop_enabled");
        string? effectiveLoop = _strataService.ResolveEffectiveLoopAdapterPath(model, _strataSnap, _workingState.CustomLoopAdapterPath);

        bool canInstall = model.IsQwen4 && loopSupported && !model.IsVirtualCatalogProfile;
        bool missing = string.IsNullOrEmpty(effectiveLoop);
        string loopSub = !loopSupported
            ? $"Unavailable for {model.FamilyBadge} on {model.Backend}"
            : effectiveLoop == StrataLoopAdapter.BundledPath ? "Included with LIME · Qwen4-35B-A3B-Loop.safetensors"
            : !missing ? Path.GetFileName(effectiveLoop)!
            : model.IsVirtualCatalogProfile ? "Install this model before adding its adapter."
            : canInstall && NetworkGuard.OfflineMode ? "Choose Qwen4-35B-A3B-Loop.safetensors or leave offline mode."
            : canInstall ? "Download the official Strata adapter or choose an existing file."
            : "Choose a compatible Qwen3.8 adapter from disk.";

        var help = new AppleButton
        {
            Text = "Repeating thoughts? Open recovery — no file needed",
            Variant = AppleButtonVariant.Secondary,
            Location = new Point(0, y),
            Size = new Size(w, 32),
            Enabled = !_isBusy,
        };
        help.Click += (_, _) => OpenModelSection(2, keepTarget: true);
        host.Controls.Add(help);
        y += 42;

        var extraLoopChecks = StrataService.AllFeatures
            .Where(f => f.Tab == FeatureTab.EspLoop && f.Id is not "esp" and not "loop_enabled" && _strataService.IsFeatureVisibleForModel(f, model))
            .ToList();

        if (!loopSupported || !loopOn) extraLoopChecks.Clear();
        var loopCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, 8 + rowH + (loopSupported ? 40 : 0) + (loopSupported && loopOn ? stripH + extraLoopChecks.Count * rowH : 0)),
            DrawRowDividers = true,
            DividerLeftInset = 14,
        };

        int ly = 4;
        var cbLoop = new AppleCheckBox
        {
            Location = new Point(0, ly),
            Size = new Size(w, rowH),
            Title = $"Loop ({_workingState.LoopPasses} steps) · extra passes per token",
            Subtitle = loopSub,
            BadgeText = loopSupported ? (loopOn ? "ON" : "OFF") : "N/A",
            BadgeTone = !loopSupported ? AppleBadgeTone.Orange : (loopOn ? AppleBadgeTone.Green : AppleBadgeTone.Neutral),
            Enabled = !_isBusy && (loopOn || (loopSupported && !missing)),
        };
        cbLoop.SetCheckedSilent(loopOn);
        cbLoop.CheckedChanged += (_, _) => OnStrataFeatureToggled(loopFeat, cbLoop);
        WireFeatureInfoButton(cbLoop, loopFeat);
        loopCard.Controls.Add(cbLoop);
        _visibleStrataCheckBoxes["loop_enabled"] = cbLoop;

        ly += rowH;
        if (loopSupported)
        {
            var browse = new AppleButton
            {
                Text = "Choose file…", Variant = AppleButtonVariant.Secondary,
                Bounds = new Rectangle(12, ly + 5, 112, 28), Enabled = !_isBusy,
            };
            browse.Click += async (_, _) => await PickLoopAdapterForActiveModelAsync();
            loopCard.Controls.Add(browse);
            if (canInstall && (missing || !NetworkGuard.OfflineMode))
            {
                var install = new AppleButton
                {
                    Text = NetworkGuard.OfflineMode ? "Download settings"
                        : missing ? "Download Loop · 147 MB" : "Verify / repair Loop",
                    Variant = missing ? AppleButtonVariant.Primary : AppleButtonVariant.Secondary,
                    Bounds = new Rectangle(132, ly + 5, 190, 28),
                    Enabled = !_isBusy,
                };
                install.Click += async (_, _) =>
                {
                    if (_isBusy) return;
                    if (NetworkGuard.OfflineMode) OpenAdvancedSettings();
                    else await StageLoopAsync(model, effectiveLoop, install);
                };
                loopCard.Controls.Add(install);
            }
            if (!missing)
            {
                var reveal = new AppleButton
                {
                    Text = "Show folder", Variant = AppleButtonVariant.Subtle,
                    Bounds = new Rectangle(canInstall && !NetworkGuard.OfflineMode ? 330 : 132, ly + 5, 104, 28),
                };
                reveal.Click += (_, _) => OpenFolderSafe(Path.GetDirectoryName(effectiveLoop));
                _toolTip.SetToolTip(reveal, effectiveLoop);
                loopCard.Controls.Add(reveal);
            }
            ly += 40;
        }

        if (loopSupported && loopOn)
        {
            var loopStrip = new Panel { Location = new Point(0, ly), Size = new Size(w, stripH), BackColor = Color.Transparent };
            int lx = 14;
            int lsy = (stripH - 24) / 2;
            bool isQwen4 = model.Family is StrataModelFamily.Qwen4Gguf or StrataModelFamily.Qwen4Strata;

            var pillPasses = new AppleOptionPill
            {
                LabelPrefix = "Passes",
                SelectedValue = _workingState.LoopPasses,
                Options = isQwen4 ? [("2", "2 (Default)"), ("3", "3 (Deep)")] : [("2", "2"), ("3", "3"), ("4", "4")],
                Location = new Point(lx, lsy),
                Enabled = !_isBusy,
            };
            pillPasses.ValueSelected += async (_, val) => { _workingState.LoopPasses = val; await CommitStrataWorkingStateAsync($"Loop Passes {val}"); };
            loopStrip.Controls.Add(pillPasses);
            lx += pillPasses.Width + 8;

            if (isQwen4 && (model.Family == StrataModelFamily.Qwen4Gguf || _workingState.GetFlag("speed_qwen4_on_main")))
            {
                var pillCoda = new AppleOptionPill
                {
                    LabelPrefix = "Coda",
                    SelectedValue = _workingState.LoopCoda,
                    Options = [("auto", "auto"), ("universal", "universal"), ("compact", "compact")],
                    Location = new Point(lx, lsy),
                    Enabled = !_isBusy,
                };
                pillCoda.ValueSelected += async (_, val) => { _workingState.LoopCoda = val; await CommitStrataWorkingStateAsync($"Loop Coda {val}"); };
                loopStrip.Controls.Add(pillCoda);
                lx += pillCoda.Width + 8;
            }

            if (model.SupportsLoopCd)
            {
                var pillOmega = new AppleOptionPill
                {
                    LabelPrefix = "LoopCD ω",
                    SelectedValue = _workingState.LoopCdOmega,
                    Options = [("0.0", "Off"), ("0.25", "0.25"), ("0.5", "0.5"), ("0.75", "0.75")],
                    Location = new Point(lx, lsy),
                    Enabled = !_isBusy,
                };
                pillOmega.ValueSelected += async (_, val) => { _workingState.LoopCdOmega = val; await CommitStrataWorkingStateAsync($"LoopCD Omega {val}"); };
                loopStrip.Controls.Add(pillOmega);
            }

            loopCard.Controls.Add(loopStrip);
            ly += stripH;
        }

        foreach (var extra in extraLoopChecks)
        {
            bool sup = _strataService.IsFeatureSupported(extra, model);
            bool on = _workingState.GetFlag(extra.Id);
            var cb = new AppleCheckBox
            {
                Location = new Point(0, ly),
                Size = new Size(w, rowH),
                Title = extra.Title,
                Subtitle = extra.Subtitle,
                BadgeText = sup ? (on ? "ON" : "OFF") : "N/A",
                BadgeTone = !sup ? AppleBadgeTone.Orange : (on ? AppleBadgeTone.Green : AppleBadgeTone.Neutral),
                Enabled = sup && !_isBusy,
            };
            cb.SetCheckedSilent(on);
            var captured = extra;
            cb.CheckedChanged += (_, _) => OnStrataFeatureToggled(captured, cb);
            WireFeatureInfoButton(cb, captured);
            loopCard.Controls.Add(cb);
            _visibleStrataCheckBoxes[extra.Id] = cb;
            ly += rowH;
        }

        host.Controls.Add(loopCard);
        y = loopCard.Bottom + 14;

        var lblEsp = CreateSectionLabel("CONTROL VECTOR   /   THIS MODEL", 420);
        lblEsp.Location = new Point(6, y);
        host.Controls.Add(lblEsp);
        y += 20;

        var espFeat = StrataService.AllFeatures.First(f => f.Id == "esp");
        bool espSupported = model.CanApplyVector(_workingState) || model.CanRouteVectorToMain;
        bool espOn = _workingState.GetFlag("esp");
        string? effectiveVec = _strataService.ResolveEffectiveVectorPath(model, _strataSnap, _workingState.CustomVectorPath);
        bool bundled = effectiveVec == StrataService.Qwen4VectorPath || (effectiveVec != null && effectiveVec == _strataSnap.ShippedEspVectorPath);
        string espTitle = bundled ? "Reduce refusals (ESP)" : "Custom control vector";
        string espSub = !espSupported
            ? "This engine has no native vector support. Direct replies is available below."
            : effectiveVec == null ? $"Choose a {model.ExpectedVectorDim}-dimensional GGUF vector trained for this model."
            : bundled ? (model.CanApplyVector(_workingState)
                ? "Included · May change accuracy and weaken safety behavior."
                : "Included · Enabling also selects the main Strata engine. May reduce accuracy.")
            : Path.GetFileName(effectiveVec);

        var espCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, rowH + 8 + (espSupported && espOn ? stripH : 0)),
            DrawRowDividers = true,
            DividerLeftInset = 14,
        };

        var cbEsp = new AppleCheckBox
        {
            Location = new Point(0, 4),
            Size = new Size(w, rowH),
            Title = espTitle,
            Subtitle = espSub,
            BadgeText = espSupported ? (espOn ? "ON" : "OFF") : "N/A",
            BadgeTone = !espSupported ? AppleBadgeTone.Orange : (espOn ? AppleBadgeTone.Green : AppleBadgeTone.Neutral),
            RightExtraPadding = espSupported ? 122 : 0,
            Enabled = (espOn || espSupported) && !_isBusy,
        };
        cbEsp.SetCheckedSilent(espOn);
        cbEsp.CheckedChanged += (_, _) => OnStrataFeatureToggled(espFeat, cbEsp);
        WireFeatureInfoButton(cbEsp, espFeat);
        espCard.Controls.Add(cbEsp);
        _visibleStrataCheckBoxes["esp"] = cbEsp;

        if (espSupported)
        {
            var btnPickVec = new AppleButton
            {
                Text = "Choose GGUF…",
                Variant = AppleButtonVariant.Secondary,
                CornerRadius = 6f,
                FontSizePt = 7.7f,
                Size = new Size(108, 30),
                Location = new Point(w - 184, 4 + (rowH - 30) / 2),
                Enabled = !_isBusy,
            };
            btnPickVec.Click += async (_, _) => await PickVectorForActiveModelAsync();
            if (effectiveVec != null) _toolTip.SetToolTip(btnPickVec, effectiveVec);
            espCard.Controls.Add(btnPickVec);
            btnPickVec.BringToFront();
        }
        if (espSupported && espOn)
        {
            var strip = new Panel { Location = new Point(0, 4 + rowH), Size = new Size(w, stripH), BackColor = Color.Transparent };
            int sx = 14;
            int sy = (stripH - 24) / 2;

            var pillScale = new AppleOptionPill
            {
                LabelPrefix = "Scale",
                SelectedValue = _workingState.EspScale,
                Options = [("0.5", "0.5"), ("0.8", "0.8"), ("1.0", "1.0 (Default)"), ("1.2", "1.2"), ("1.5", "1.5")],
                Location = new Point(sx, sy),
                Enabled = !_isBusy,
            };
            pillScale.ValueSelected += async (_, val) => { _workingState.EspScale = val; await CommitStrataWorkingStateAsync($"ESP Scale {val}"); };
            strip.Controls.Add(pillScale);
            sx += pillScale.Width + 8;

            var pillMode = new AppleOptionPill
            {
                LabelPrefix = "Mode",
                SelectedValue = _workingState.EspMode,
                Options = [("project", "project"), ("add", "add")],
                Location = new Point(sx, sy),
                Enabled = !_isBusy,
            };
            pillMode.ValueSelected += async (_, val) => { _workingState.EspMode = val; await CommitStrataWorkingStateAsync($"ESP Mode {val}"); };
            strip.Controls.Add(pillMode);
            sx += pillMode.Width + 8;

            var (defS, defE) = model.DefaultControlVectorLayerRange;
            string curRange = $"{(string.IsNullOrWhiteSpace(_workingState.EspLayerStart) ? defS : _workingState.EspLayerStart)}-{(string.IsNullOrWhiteSpace(_workingState.EspLayerEnd) ? defE : _workingState.EspLayerEnd)}";
            (string, string)[] layerOpts = model.Family is StrataModelFamily.Qwen38FlashNext or StrataModelFamily.Qwen38Swift
                ? [("4-44", "4–44 (ESP)"), ("1-47", "1–47 (Full)"), ("8-40", "8–40 (Mid)"), ("12-36", "12–36 (Tight)")]
                : model.IsQwen4 ? [("12-29", "12–29 (Default)"), ("1-39", "1–39 (Full)"), ("8-34", "8–34")]
                : [("1-39", "1–39 (Full)"), ("4-36", "4–36 (Mid)"), ("8-32", "8–32 (Tight)"), ("1-38", "1–38")];

            var pillLayers = new AppleOptionPill
            {
                LabelPrefix = "Layers",
                SelectedValue = curRange,
                Options = layerOpts,
                Location = new Point(sx, sy),
                Enabled = !_isBusy,
            };
            pillLayers.ValueSelected += async (_, val) =>
            {
                var parts = val.Split('-');
                if (parts.Length == 2)
                {
                    _workingState.EspLayerStart = parts[0];
                    _workingState.EspLayerEnd = parts[1];
                    await CommitStrataWorkingStateAsync($"ESP Layers {parts[0]}–{parts[1]}");
                }
            };
            strip.Controls.Add(pillLayers);
            string? original = model.IsQwen4 ? StrataService.Qwen4VectorPath :
                model.UsesShippedEspVector ? _strataSnap.ShippedEspVectorPath : null;
            if (!bundled && File.Exists(original))
            {
                var restore = new AppleButton
                {
                    Text = "Use included", Variant = AppleButtonVariant.Secondary,
                    Bounds = new Rectangle(w - 132, 7, 116, 30), Enabled = !_isBusy
                };
                restore.Click += async (_, _) =>
                {
                    _workingState.CustomVectorPath = original;
                    (_workingState.EspLayerStart, _workingState.EspLayerEnd) = model.DefaultControlVectorLayerRange;
                    _workingState.EspMode = "project";
                    _workingState.EspScale = "1.0";
                    await CommitStrataWorkingStateAsync("Included vector selected");
                };
                strip.Controls.Add(restore);
            }
            espCard.Controls.Add(strip);
        }

        host.Controls.Add(espCard);
        var directCard = new AppleCardPanel { Bounds = new Rectangle(0, espCard.Bottom + 16, w, 68) };
        var direct = new AppleCheckBox
        {
            Bounds = new Rectangle(0, 4, w, 60),
            Title = "Direct replies · All Strata models in LIME Chat",
            Subtitle = "Prompt only. Ask for direct answers and fewer unnecessary refusals. No vector required.",
            Enabled = !_isBusy
        };
        direct.SetCheckedSilent(_prefs.ChatDirectReplies);
        direct.CheckedChanged += (_, _) => { if (!_suppressEvents) SetDirectReplies(direct.Checked); };
        directCard.Controls.Add(direct);
        host.Controls.Add(directCard);
    }

    // --- STRATA SUB-TAB 2: HIDDEN & AUTOMATION ---
    private void BuildStrataHiddenAndAutoSubTab(ScrollableContentPanel host, StrataModelConfig model)
    {
        var hiddenFeatures = StrataService.AllFeatures
            .Where(f => f.Tab == FeatureTab.Hidden && _strataService.IsFeatureVisibleForModel(f, model))
            .ToList();

        const int rowH = 42;
        const int autoRowH = 38;
        int estH = 142 + (hiddenFeatures.Count * rowH + 8) + 14 + 20 + (4 * autoRowH + 8) + 40;
        int w = InnerWidthFor(host, estH);
        int y = 0;

        var recommended = new AppleButton
        {
            Text = "Enable recovery and limit thinking · no download",
            Variant = AppleButtonVariant.Primary,
            Bounds = new Rectangle(0, y, w, 34),
            Enabled = !_isBusy && _pendingStrataPresetName != "Direct answers",
        };
        recommended.Click += async (_, _) =>
        {
            _workingState.Flags["reasoning_loop_recovery"] = true;
            _workingState.Flags["reasoning_close_retry"] = true;
            _workingState.Flags["stop_on_loop"] = false;
            if (_workingState.ThinkingBudget == 0) _workingState.ThinkingBudget = 4096;
            await CommitStrataWorkingStateAsync("Recovery and thinking limit staged");
        };
        host.Controls.Add(recommended);
        _toolTip.SetToolTip(recommended, "Enable recovery and auto-close. Limit thinking to 4,096 tokens if no limit is set.");
        y += 42;
        var action = new AppleOptionPill
        {
            LabelPrefix = "On repeat",
            Options = [("off", "Off"), ("recover", "Recover"), ("stop", "Stop")],
            SelectedValue = !_workingState.GetFlag("reasoning_loop_recovery") ? "off" : _workingState.GetFlag("stop_on_loop") ? "stop" : "recover",
            Location = new Point(4, y), Enabled = !_isBusy,
        };
        action.ValueSelected += async (_, value) =>
        {
            _workingState.Flags["reasoning_loop_recovery"] = value != "off";
            _workingState.Flags["stop_on_loop"] = value == "stop";
            await CommitStrataWorkingStateAsync("Recovery action staged");
        };
        host.Controls.Add(action);
        var budget = new AppleOptionPill
        {
            LabelPrefix = "Thinking limit",
            Options = WithCustomOption([("0", "Auto"), ("1024", "1,024"), ("2048", "2,048"),
                ("4096", "4,096"), ("8192", "8,192"), ("16384", "16,384")], _workingState.ThinkingBudget.ToString(), x => x),
            SelectedValue = _workingState.ThinkingBudget.ToString(),
            Location = new Point(action.Right + 10, y), Enabled = !_isBusy,
        };
        budget.ValueSelected += async (_, value) =>
        {
            _workingState.ThinkingBudget = int.Parse(value);
            await CommitStrataWorkingStateAsync("Thinking token limit staged");
        };
        host.Controls.Add(budget);
        y += 36;
        if (!model.IsVirtualCatalogProfile)
        {
            var recover = new AppleButton
            {
                Text = "Still repeating? Turn off thinking and the adapter",
                Variant = AppleButtonVariant.Secondary,
                Size = new Size(w, 32),
                Location = new Point(0, y),
                Enabled = !_isBusy && _pendingStrataPresetName != "Stock",
            };
            recover.Click += async (_, _) =>
            {
                _pendingStrataPresetName = "Direct answers";
                _workingState.Flags["stop_on_loop"] = false;
                _pendingStrataHwProfile = null;
                _workingState.Flags["reasoning_loop_recovery"] = true;
                _workingState.Flags["reasoning_close_retry"] = true;
                _workingState.Flags["loop_enabled"] = false;
                _workingState.Flags["loop_cd_thinking"] = false;
                _workingState.Flags["loop_direct_t1"] = false;
                await CommitStrataWorkingStateAsync("Direct answers staged • Thinking and effort off");
            };
            host.Controls.Add(recover);
            y += 44;
        }

        int activeCount = hiddenFeatures.Count(f => _workingState.GetFlag(f.Id));
        var lblHidden = CreateSectionLabel($"RECOVERY & SERVER ({activeCount} OF {hiddenFeatures.Count} ON)", 440);
        lblHidden.Location = new Point(6, y);
        host.Controls.Add(lblHidden);
        y += 20;

        var hiddenCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, hiddenFeatures.Count * rowH + 8),
            DrawRowDividers = true,
            DividerLeftInset = 14,
        };

        int hy = 4;
        foreach (var feat in hiddenFeatures)
        {
            bool isOn = _workingState.GetFlag(feat.Id);
            var cb = new AppleCheckBox
            {
                Location = new Point(0, hy),
                Size = new Size(w, rowH),
                Title = feat.Title,
                Subtitle = feat.Subtitle,
                BadgeText = isOn ? "ON" : "OFF",
                BadgeTone = isOn ? AppleBadgeTone.Green : AppleBadgeTone.Neutral,
                Enabled = !_isBusy,
            };
            cb.SetCheckedSilent(isOn);
            var captured = feat;
            cb.CheckedChanged += (_, _) => OnStrataFeatureToggled(captured, cb);
            WireFeatureInfoButton(cb, captured);
            hiddenCard.Controls.Add(cb);
            _visibleStrataCheckBoxes[feat.Id] = cb;
            hy += rowH;
        }
        host.Controls.Add(hiddenCard);
        y = hiddenCard.Bottom + 14;

        var lblAuto = CreateSectionLabel("AUTOMATION & LIVE SYNC", 320);
        lblAuto.Location = new Point(6, y);
        host.Controls.Add(lblAuto);
        y += 20;

        var autoCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, autoRowH + 8),
            DrawRowDividers = false,
            DividerLeftInset = 14,
        };

        var cbFollow = new AppleCheckBox
        {
            Location = new Point(0, 4),
            Size = new Size(w, autoRowH),
            Title = "Open tuning for the running Strata model",
            Subtitle = "You can still select a different model with Change model.",
            Enabled = !_isBusy,
        };
        cbFollow.SetCheckedSilent(_prefs.AutoFollowLoadedModel);
        cbFollow.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            _prefs.AutoFollowLoadedModel = cbFollow.Checked;
            UserPrefsService.Save(_prefs);
            if (_prefs.AutoFollowLoadedModel)
            {
                _lastAutoFollowedLoadedId = null;
                RefreshAllState(showToast: false, allowAutoSelect: true);
            }
        };

        autoCard.Controls.Add(cbFollow);
        host.Controls.Add(autoCard);
    }

    // --- STRATA SUB-TAB 3: ALL MODELS ---
    private void BuildStrataAllModelsSubTab(ScrollableContentPanel host, StrataModelConfig activeModel)
    {
        const int rowH = 52;
        int installedCount = _strataSnap.Models.Count;
        int catalogCount = StrataService.AllStrataModelCatalog.Count;
        int estH = 20 + Math.Max(1, installedCount) * rowH + 14 + 20 + catalogCount * rowH + 24;
        int w = InnerWidthFor(host, estH);
        int y = 0;

        var lblInst = CreateSectionLabel($"INSTALLED ON THIS PC ({installedCount})", 380);
        lblInst.Location = new Point(6, y);
        host.Controls.Add(lblInst);
        y += 20;

        var instCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, installedCount > 0 ? installedCount * rowH + 8 : 54),
            DrawRowDividers = true,
            DividerLeftInset = 14,
        };

        if (installedCount == 0)
        {
            instCard.Controls.Add(new Label
            {
                Text = "No local strata-*.json configs detected yet. Pick any catalog model below to pre-configure its preset!",
                Location = new Point(14, 10),
                Size = new Size(w - 28, 34),
                Font = AppleTheme.MakeFont(8.3f),
                ForeColor = AppleTheme.Current.TextSecondary,
                BackColor = Color.Transparent,
            });
        }
        else
        {
            int iy = 4;
            foreach (var m in _strataSnap.Models)
            {
                var captured = m;
                int activeTweaks = _strataService.CountActiveSupportedFeatures(m, m.CurrentState);
                string badge = m.IsCurrentlyLoaded
                    ? (string.Equals(m.LoadedState, "loading", StringComparison.OrdinalIgnoreCase) ? "Loading" : "LOADED")
                    : (!string.IsNullOrEmpty(m.VersionNote) ? m.VersionNote : $"{activeTweaks} active");
                AppleBadgeTone tone = m.IsCurrentlyLoaded
                    ? AppleBadgeTone.Green
                    : (!string.IsNullOrEmpty(m.VersionNote) ? AppleBadgeTone.Orange : (activeTweaks > 0 ? AppleBadgeTone.Blue : AppleBadgeTone.Neutral));

                var row = new AppleCatalogRow
                {
                    Location = new Point(0, iy),
                    Size = new Size(w, rowH),
                    Title = $"{m.DisplayName}  ({m.QuantTag})",
                    Subtitle = $"{m.FileName}  •  {m.FamilyBadge}  •  {activeTweaks} tweak{(activeTweaks == 1 ? "" : "s")} enabled",
                    BadgeText = badge,
                    BadgeTone = tone,
                    ShowBadgeDot = m.IsCurrentlyLoaded,
                    IsSelectedRow = !activeModel.IsVirtualCatalogProfile && activeModel.FilePath.Equals(m.FilePath, StringComparison.OrdinalIgnoreCase),
                };
                row.Click += (_, _) =>
                {
                    SelectStrataModel(captured);
                };
                instCard.Controls.Add(row);
                iy += rowH;
            }
        }

        host.Controls.Add(instCard);
        y = instCard.Bottom + 14;

        var lblCat = CreateSectionLabel("ALL AVAILABLE STRATA MODELS (PRE-CONFIGURE ANY FAMILY)", 480);
        lblCat.Location = new Point(6, y);
        host.Controls.Add(lblCat);
        y += 20;

        var catCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, catalogCount * rowH + 8),
            DrawRowDividers = true,
            DividerLeftInset = 14,
        };

        int cy = 4;
        foreach (var entry in StrataService.AllStrataModelCatalog)
        {
            var capturedEntry = entry;
            var installedMatch = _strataSnap.Models.FirstOrDefault(m =>
                StrataService.CatalogKeyForFamily(m).Equals(entry.CatalogKey, StringComparison.OrdinalIgnoreCase));
            bool hasPreset = _prefs.SavedCatalogPresets.TryGetValue(entry.CatalogKey, out var savedPreset);
            int presetActive = hasPreset && savedPreset is not null ? savedPreset.Flags.Values.Count(v => v) : 0;

            string badgeText;
            AppleBadgeTone badgeTone;
            bool showDot = false;
            if (installedMatch is { IsCurrentlyLoaded: true }) { badgeText = "LOADED"; badgeTone = AppleBadgeTone.Green; showDot = true; }
            else if (installedMatch is not null) { badgeText = "Installed"; badgeTone = AppleBadgeTone.Blue; }
            else if (presetActive > 0) { badgeText = $"Preset ({presetActive})"; badgeTone = AppleBadgeTone.Orange; }
            else { badgeText = "Configure"; badgeTone = AppleBadgeTone.Neutral; }

            var row = new AppleCatalogRow
            {
                Location = new Point(0, cy),
                Size = new Size(w, rowH),
                Title = $"{entry.DisplayName}  —  {entry.FamilyBadge}",
                Subtitle = entry.CapabilitiesSummary,
                BadgeText = badgeText,
                BadgeTone = badgeTone,
                ShowBadgeDot = showDot,
                IsSelectedRow = activeModel.IsVirtualCatalogProfile && activeModel.CatalogKey.Equals(entry.CatalogKey, StringComparison.OrdinalIgnoreCase),
            };
            row.Click += (_, _) =>
            {
                if (installedMatch is not null) SelectStrataModel(installedMatch);
                else
                {
                    _prefs.SavedCatalogPresets.TryGetValue(capturedEntry.CatalogKey, out var existingPreset);
                    SelectStrataModel(_strataService.CreateVirtualCatalogModel(capturedEntry, existingPreset));
                }
            };
            catCard.Controls.Add(row);
            cy += rowH;
        }

        host.Controls.Add(catCard);
    }

    // ==================== STRATA INTERACTION HELPERS ====================
    private void SyncActiveStrataModel(bool allowAutoSelect)
    {
        if (!_isBusy && HasPendingStrataChanges()) return;
        if (_expandedSettingsPath != null || (_mainTabs.SelectedIndex == 4 && _strataSubTabIndex != 4))
            allowAutoSelect = false;
        string? prevFilePath = _activeModel is { IsVirtualCatalogProfile: false } ? _activeModel.FilePath : null;
        string? prevCatalogKey = _activeModel is { IsVirtualCatalogProfile: true } ? _activeModel.CatalogKey : null;

        StrataModelConfig? chosen = null;

        if (_prefs.AutoFollowLoadedModel && allowAutoSelect && !string.IsNullOrEmpty(_strataSnap.LoadedModelConfigPath))
        {
            var loadedModel = _strataSnap.Models.FirstOrDefault(m =>
                m.FilePath.Equals(_strataSnap.LoadedModelConfigPath, StringComparison.OrdinalIgnoreCase));
            if (loadedModel is not null)
            {
                string loadedId = _strataSnap.LoadedModel?.ModelId ?? loadedModel.ModelName;
                if ((string.IsNullOrEmpty(prevFilePath) && string.IsNullOrEmpty(prevCatalogKey)) ||
                    !string.Equals(_lastAutoFollowedLoadedId, loadedId, StringComparison.OrdinalIgnoreCase))
                {
                    chosen = loadedModel;
                    _lastAutoFollowedLoadedId = loadedId;
                }
            }
        }

        if (chosen is null && !string.IsNullOrEmpty(prevCatalogKey))
        {
            var cat = StrataService.AllStrataModelCatalog.FirstOrDefault(c =>
                c.CatalogKey.Equals(prevCatalogKey, StringComparison.OrdinalIgnoreCase));
            if (cat is not null)
            {
                _prefs.SavedCatalogPresets.TryGetValue(cat.CatalogKey, out var saved);
                chosen = _strataService.CreateVirtualCatalogModel(cat, saved);
            }
        }

        if (chosen is null && !string.IsNullOrEmpty(prevFilePath))
            chosen = _strataSnap.Models.FirstOrDefault(m => m.FilePath.Equals(prevFilePath, StringComparison.OrdinalIgnoreCase));

        if (chosen is null)
        {
            if (_strataSnap.Models.Count > 0)
            {
                chosen = _strataSnap.Models[0];
                if (chosen.IsCurrentlyLoaded)
                    _lastAutoFollowedLoadedId = _strataSnap.LoadedModel?.ModelId ?? chosen.ModelName;
            }
            else
            {
                var firstCat = StrataService.AllStrataModelCatalog[0];
                _prefs.SavedCatalogPresets.TryGetValue(firstCat.CatalogKey, out var saved);
                chosen = _strataService.CreateVirtualCatalogModel(firstCat, saved);
            }
        }

        _activeModel = chosen;
        _workingState = chosen.CurrentState.Clone();
    }

    private void SelectStrataModel(StrataModelConfig model)
    {
        if (!TrySetEditingTarget(model)) return;
        if (_strataSubTabIndex is 3 or 4)
        {
            _strataSubTabIndex = 0;
            _strataShowAdvancedTweaks = true;
        }
        RebuildActiveMainTab();
        UpdateBottomBar();
        ShowStrataDefaultBanner();
    }

    private bool TrySetEditingTarget(StrataModelConfig model)
    {
        if (_activeModel is { } current)
        {
            if (current.IsVirtualCatalogProfile == model.IsVirtualCatalogProfile &&
                string.Equals(model.IsVirtualCatalogProfile ? current.CatalogKey : current.FilePath,
                    model.IsVirtualCatalogProfile ? model.CatalogKey : model.FilePath, StringComparison.OrdinalIgnoreCase))
                return true;
            if (!ConfirmDiscardEngineDraft()) return false;
            if (HasPendingStrataChanges() && MessageBox.Show(this,
                $"Discard pending changes for {EditingLabel(current)} and edit {EditingLabel(model)}?",
                "Change model", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return false;
        }
        CloseEngineEditor();
        _activeModel = model;
        _workingState = model.CurrentState.Clone();
        _pendingStrataHwProfile = null;
        _pendingStrataPresetName = null;
        _strataNeedsRestart = false;
        UpdateBottomBar();
        return true;
    }

    private bool HasUnsavedStrataChanges()
    {
        var model = _activeModel;
        if (model is null) return false;
        return !_workingState.ValueEquals(model.CurrentState);
    }

    private void UpdateStrataBottomBar()
    {
        var model = _activeModel;
        bool unsaved = HasPendingStrataChanges();
        bool isVirtual = model is { IsVirtualCatalogProfile: true };

        _btnBottomLeft1.Visible = true;
        _btnBottomLeft1.Text = "Open Configs";
        _btnBottomLeft1.Variant = AppleButtonVariant.Secondary;
        _btnBottomLeft1.Enabled = !_isBusy && _strataSnap.InstallDirectories.Count > 0;

        _btnBottomLeft2.Visible = true;
        _btnBottomLeft2.Text = "Restore .bak";
        _btnBottomLeft2.Variant = AppleButtonVariant.Danger;
        _btnBottomLeft2.Enabled = !_isBusy && model is { HasBackup: true };

        _btnBottomPrimary.Variant = AppleButtonVariant.Primary;
        if (_isBusy)
        {
            _btnBottomPrimary.Enabled = false;
            return;
        }

        bool hasStrataRuntime = BundledRuntimeService.ResolveStrataRuntime().IsAvailable || !string.IsNullOrEmpty(_strataSnap.StrataDesktopExePath);
        bool strataRunning = _strataHost.IsOwnedByLimeHub || _liveTelemetry.StrataApiOnline || _strataSnap.IsDesktopRunning;

        if (isVirtual && _strataSubTabIndex != 4)
        {
            _btnBottomPrimary.Text = "Manage Models";
            _btnBottomPrimary.Enabled = true;
        }
        else if (unsaved)
        {
            _btnBottomPrimary.Text = _prefs.AutoRestart ? "Apply & Refresh" : "Apply Changes";
            _btnBottomPrimary.Enabled = model is not null;
        }
        else if (_strataNeedsRestart && strataRunning)
        {
            _btnBottomPrimary.Text = "Restart to Apply";
            _btnBottomPrimary.Enabled = hasStrataRuntime;
        }
        else
        {
            _btnBottomPrimary.Text = strataRunning ? "Restart Strata" : "Launch Strata";
            _btnBottomPrimary.Enabled = hasStrataRuntime;
        }
    }

    private void ShowStrataDefaultBanner()
    {
        if (_strataSubTabIndex == 4 && _expandedSettingsPath == null)
        {
            _statusBanner.ShowMessage(_prefs.AutoLoadLastStrataModel
                ? "Strata will restore your last model on startup."
                : "Auto-load is off. Choose a model to load.", AppleBadgeTone.Blue);
            return;
        }
        var model = _activeModel;
        if (model is null)
        {
            _statusBanner.ShowMessage("No Strata models found yet. Open Model Profiles to configure presets.", AppleBadgeTone.Orange);
            return;
        }

        if (model.IsVirtualCatalogProfile)
        {
            int presetCount = _strataService.CountActiveSupportedFeatures(model, _workingState);
            _statusBanner.ShowMessage($"Catalog Preset for {model.DisplayName} — {presetCount} option{(presetCount == 1 ? "" : "s")} saved for when installed.", AppleBadgeTone.Orange);
            return;
        }

        int activeCount = _strataService.CountActiveSupportedFeatures(model, _workingState);
        string liveSuffix = model.IsCurrentlyLoaded ? "  •  Live in Strata" : "";
        _statusBanner.ShowMessage(
            activeCount == 0
                ? $"Ready — stock settings in {model.FileName}{liveSuffix}."
                : $"Ready — {activeCount} tweak{(activeCount == 1 ? "" : "s")} active in {model.FileName}{liveSuffix}.",
            activeCount > 0 ? AppleBadgeTone.Green : AppleBadgeTone.Blue);
    }

    private async void OnStrataFeatureToggled(StrataFeatureDefinition feature, AppleCheckBox cb)
    {
        var model = _activeModel;
        if (_suppressEvents || _isBusy || model is null) return;

        bool isOn = cb.Checked;

        if (feature.Id == "reasoning_loop_recovery") _workingState.Flags["stop_on_loop"] = false;
        if (feature.Id == "esp" && isOn)
        {
            string? effectiveVec = _strataService.ResolveEffectiveVectorPath(model, _strataSnap, _workingState.CustomVectorPath);
            if (string.IsNullOrEmpty(effectiveVec))
            {
                string? picked = PromptForVectorFile(model);
                if (string.IsNullOrEmpty(picked))
                {
                    _suppressEvents = true;
                    cb.SetCheckedSilent(false);
                    cb.BadgeText = "OFF";
                    cb.BadgeTone = AppleBadgeTone.Neutral;
                    _suppressEvents = false;
                    _statusBanner.ShowMessage("Canceled — pick a .gguf control vector file to enable.", AppleBadgeTone.Blue);
                    return;
                }
                effectiveVec = picked;
            }
            if (!StageVector(model, effectiveVec))
            {
                cb.SetCheckedSilent(false);
                return;
            }
        }

        if (feature.Id == "speed_qwen4_on_main" && !isOn && model.CanRouteVectorToMain)
            _workingState.Flags["esp"] = false;
        if (feature.Id == "loop_enabled")
        {
            if (isOn)
            {
                var path = _strataService.ResolveEffectiveLoopAdapterPath(model, _strataSnap, _workingState.CustomLoopAdapterPath);
                cb.SetCheckedSilent(false);
                if (path != null) await StageLoopAsync(model, path);
                else RebuildStrataSubTabContent();
                return;
            }
            _workingState.Flags["loop_direct_t1"] = false;
            _workingState.Flags["loop_cd_thinking"] = false;
            _workingState.LoopCdOmega = "0.0";
        }

        _workingState.Flags[feature.Id] = isOn;
        if (feature.Id == "speed_qwen4_on_main" && model.IsVirtualCatalogProfile && model.Family == StrataModelFamily.Qwen4Strata)
            model.UsesMainEngineRoute = isOn;

        cb.BadgeText = isOn ? "ON" : "OFF";
        cb.BadgeTone = isOn ? AppleBadgeTone.Green : AppleBadgeTone.Neutral;

        await CommitStrataWorkingStateAsync($"{feature.Title}: {(isOn ? "ON" : "OFF")}");
    }

    private Task ApplySpeedPresetAsync(bool maxSpeed)
    {
        var model = _activeModel;
        if (_isBusy || model is null) return Task.CompletedTask;

        // Instant in-memory switch — never greys out controls or touches disk until Apply & Save!
        _showHighVram8GbNotice = false;
        _pendingStrataHwProfile = null;
        _pendingStrataPresetName = maxSpeed ? "Max Speed" : "Stock";
        _workingState = maxSpeed
            ? _strataService.BuildMaxSpeedState(model, _workingState)
            : _strataService.BuildStockState(model);

        if (model.IsVirtualCatalogProfile && model.Family == StrataModelFamily.Qwen4Strata)
            model.UsesMainEngineRoute = _workingState.GetFlag("speed_qwen4_on_main");

        return CommitStrataWorkingStateAsync(maxSpeed ? "Staged ⚡ Max Speed preset" : "Stock staged • Apply to reset all tuning for this model");
    }

    private Task ApplyHardwareBestToActiveModelAsync(bool use8GbTurbo = false)
    {
        var model = _activeModel;
        if (_isBusy || model is null) return Task.CompletedTask;

        // Instant in-memory switch — users can freely click Small Cards / Best for My PC / Max Speed / Stock without greying out!
        _showHighVram8GbNotice = use8GbTurbo && _hardware.PrimaryGpu.VramGb >= 15.0;
        var profile = use8GbTurbo ? HardwareAdvisorService.BuildLowVram8GbProfile(_hardware) : _hardware;
        _pendingStrataHwProfile = profile;
        _pendingStrataPresetName = use8GbTurbo ? "Small Cards" : "Best for My PC";
        _workingState = HardwareAdvisorService.BuildOptimalTweakState(_strataService, model, profile, _workingState);

        if (model.IsVirtualCatalogProfile && model.Family == StrataModelFamily.Qwen4Strata)
            model.UsesMainEngineRoute = _workingState.GetFlag("speed_qwen4_on_main");

        string label = use8GbTurbo
            ? "Staged Auto-Optimize for Small Cards (640 MiB reserve, int8 KV 8192, Route Prior, Tail Skip 5)"
            : $"Staged Best for My PC ({profile.PrimaryGpu.Name}, {profile.RecommendedVramReserveMib} MiB reserve)";
        return CommitStrataWorkingStateAsync(label);
    }

    private Task ApplyLosslessFastToActiveModelAsync()
    {
        var model = _activeModel;
        if (_isBusy || model is null) return Task.CompletedTask;

        _showHighVram8GbNotice = false;
        _pendingStrataHwProfile = _hardware;
        _pendingStrataPresetName = "Lossless Fast";
        _workingState = HardwareAdvisorService.BuildLosslessFastTweakState(_strataService, model, _hardware, _workingState);

        if (model.IsVirtualCatalogProfile && model.Family == StrataModelFamily.Qwen4Strata)
            model.UsesMainEngineRoute = _workingState.GetFlag("speed_qwen4_on_main");

        return CommitStrataWorkingStateAsync("Staged Lossless Fast (all lossless speedups ON, Tail Skip & Route Prior OFF — 100% exact quality)");
    }

    private async Task RunStrataSpeedTestAsync()
    {
        if (_isBusy) return;
        string presetLabel = !string.IsNullOrEmpty(_pendingStrataPresetName) ? _pendingStrataPresetName : "Current Saved";
        string gpuLabel = $"{_hardware.PrimaryGpu.Name} ({_hardware.PrimaryGpu.VramGb:0.#} GB)";

        SetBusy(true, $"Running 10s local Strata speed benchmark ({presetLabel})…", indeterminate: true);
        try
        {
            var (ok, rec, msg) = await _benchmarkService.RunSpeedTestAsync(
                presetLabel,
                gpuLabel,
                status => UpdateProgressSafe(50f, status));

            if (ok && rec is not null)
            {
                _benchmarkHistory = _benchmarkService.LoadHistory();
                AppendLog($"[Benchmark] {msg}");
            }
            RebuildActiveMainTab();
            _statusBanner.ShowMessage(msg, ok ? AppleBadgeTone.Green : AppleBadgeTone.Orange);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private Task CommitStrataWorkingStateAsync(string changeSummary)
    {
        var model = _activeModel;
        if (model is null) return Task.CompletedTask;

        // Preserve scroll position while updating checkboxes & preset buttons instantly with ZERO disk writes
        Point savedScroll = _strataTabScroll is { IsDisposed: false }
            ? new Point(-_strataTabScroll.AutoScrollPosition.X, -_strataTabScroll.AutoScrollPosition.Y)
            : Point.Empty;

        RebuildStrataSubTabContent();
        if (_strataTabScroll is { IsDisposed: false } && savedScroll != Point.Empty)
            _strataTabScroll.AutoScrollPosition = savedScroll;

        UpdateBottomBar();
        _statusBanner.ShowMessage(
            HasPendingStrataChanges()
                ? $"{changeSummary} · Apply & Save to confirm."
                : $"Matches saved config ({model.FileName}).",
            HasPendingStrataChanges() ? AppleBadgeTone.Orange : AppleBadgeTone.Green);
        return Task.CompletedTask;
    }

    private async Task ExecuteStrataSaveAsync(string? changeSummary)
    {
        var model = _activeModel;
        if (model is null || model.IsVirtualCatalogProfile) return;

        SetBusy(true, $"Saving validated {model.FileName}…", indeterminate: true);
        try
        {
            var result = _strataService.ApplyTweakState(model, _workingState, _strataSnap);
            AppendLog($"[Strata Tweaks] {result.Message}");
            if (!result.Success)
            {
                RefreshAllState(showToast: false, allowAutoSelect: false);
                _statusBanner.ShowMessage(result.Message, AppleBadgeTone.Red);
                return;
            }

            string summary = !string.IsNullOrWhiteSpace(changeSummary) ? $"{changeSummary} saved." : result.Message;
            if (_prefs.AutoRestart && _strataHost.IsOwnedByLimeHub)
            {
                var restart = await RestartOwnedStrataAsync();
                _strataNeedsRestart = false;
                RefreshAllState(showToast: false, allowAutoSelect: false);
                _statusBanner.ShowMessage(restart.Success ? $"{summary} {restart.Message}" : $"{summary} ({restart.Message})",
                    restart.Success ? AppleBadgeTone.Green : AppleBadgeTone.Orange);
            }
            else
            {
                _strataNeedsRestart = _strataHost.IsOwnedByLimeHub;
                RefreshAllState(showToast: false, allowAutoSelect: false);
                _statusBanner.ShowMessage(_strataHost.IsOwnedByLimeHub ? $"{summary} Click Restart to Apply." : summary, AppleBadgeTone.Green);
            }
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task HandleStrataPrimaryActionAsync()
    {
        if (_activeModel is { IsVirtualCatalogProfile: true })
        {
            _strataSubTabIndex = 4; // Downloads & Run (embedded Strata Models manager)
            RebuildActiveMainTab();
            _statusBanner.ShowMessage("Opened embedded Strata Models manager — download or load models directly inside LIME Harness.", AppleBadgeTone.Blue);
            return;
        }

        if (HasPendingStrataChanges())
            await ApplyAllPendingChangesAsync();
        else
            await ExecuteRestartOnlyAsync();
    }

    private async Task ExecuteRestartOnlyAsync()
    {
        if (_isBusy) return;
        SetBusy(true, (_strataHost.IsOwnedByLimeHub || _strataSnap.IsDesktopRunning) ? "Restarting headless Strata engine…" : "Starting headless Strata engine…", indeterminate: true);
        try
        {
            var res = await _strataHost.RestartAsync(AppendLog);
            if (res.Success)
            {
                _strataNeedsRestart = false;
                _restoredStrataSession = false;
                await RestoreStrataSessionAsync();
            }
            RefreshAllState(showToast: false, allowAutoSelect: true);
            UpdateChatActiveModelHeader();
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task RestoreStrataBackupAsync()
    {
        var model = _activeModel;
        if (_isBusy || model is null || model.IsVirtualCatalogProfile) return;

        var answer = MessageBox.Show(this, $"Restore {model.FileName} from {model.FileName}.bak?", "Restore Backup", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;

        SetBusy(true, "Restoring backup…", indeterminate: true);
        try
        {
            var res = _strataService.RestoreBackup(model);
            AppendLog($"[Strata Tweaks] {res.Message}");
            if (!res.Success) { _statusBanner.ShowMessage(res.Message, AppleBadgeTone.Red); return; }

            _strataNeedsRestart = _strataHost.IsOwnedByLimeHub;
            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage(_strataHost.IsOwnedByLimeHub ? $"{res.Message} Click Restart to Apply." : res.Message, AppleBadgeTone.Green);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void OpenActiveStrataConfigFolder()
    {
        var dir = _activeModel is { IsVirtualCatalogProfile: false } && !string.IsNullOrEmpty(_activeModel.FilePath)
            ? Path.GetDirectoryName(_activeModel.FilePath)
            : _strataSnap.InstallDirectories.FirstOrDefault();
        OpenFolderSafe(dir);
    }

    private void ShowStrataModelSwitcherMenu(Control anchor)
    {
        if (_isBusy) return;
        ApplePopupHelper.ToggleMenu(anchor, () =>
        {
            var menu = new ContextMenuStrip { Renderer = new AppleMenuRenderer(), ShowImageMargin = false, Font = AppleTheme.MakeFont(8.8f) };

            if (_strataSnap.Models.Count > 0)
            {
                foreach (var m in _strataSnap.Models)
                {
                    var captured = m;
                    bool selected = _activeModel is { IsVirtualCatalogProfile: false } && _activeModel.FilePath.Equals(m.FilePath, StringComparison.OrdinalIgnoreCase);
                    int active = _strataService.CountActiveSupportedFeatures(m, m.CurrentState);
                    var item = new ToolStripMenuItem($"{(selected ? "✓  " : "     ")}{m.DisplayName} ({m.QuantTag})  —  {active} on{(m.IsCurrentlyLoaded ? "  ● LOADED" : "")}");
                    item.Click += (_, _) => SelectStrataModel(captured);
                    menu.Items.Add(item);
                }
                menu.Items.Add(new ToolStripSeparator());
            }

            foreach (var entry in StrataService.AllStrataModelCatalog.Where(c => !_strataSnap.Models.Any(m => StrataService.CatalogKeyForFamily(m).Equals(c.CatalogKey, StringComparison.OrdinalIgnoreCase))))
            {
                var capturedEntry = entry;
                bool selected = _activeModel is { IsVirtualCatalogProfile: true } && _activeModel.CatalogKey.Equals(entry.CatalogKey, StringComparison.OrdinalIgnoreCase);
                var item = new ToolStripMenuItem($"{(selected ? "✓  " : "     ")}{entry.DisplayName}  (Catalog Preset)");
                item.Click += (_, _) =>
                {
                    _prefs.SavedCatalogPresets.TryGetValue(capturedEntry.CatalogKey, out var saved);
                    SelectStrataModel(_strataService.CreateVirtualCatalogModel(capturedEntry, saved));
                };
                menu.Items.Add(item);
            }

            return menu;
        });
    }

    private bool StageVector(StrataModelConfig model, string path)
    {
        var vector = StrataService.InspectControlVectorGguf(path);
        if (StrataService.VectorIssue(model, vector) is { } issue)
        {
            _statusBanner.ShowMessage(issue, AppleBadgeTone.Red);
            return false;
        }
        if (!model.CanApplyVector(_workingState))
        {
            if (!model.CanRouteVectorToMain || MessageBox.Show(this,
                $"Use the main Strata engine for {EditingLabel(model)}? This enables control vectors and may require additional RAM and a one-time conversion.",
                "Switch Strata engine", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return false;
            _workingState.Flags["speed_qwen4_on_main"] = true;
        }
        if (!string.Equals(path, _workingState.CustomVectorPath, StringComparison.OrdinalIgnoreCase))
        {
            if (path == StrataService.Qwen4VectorPath || path == _strataSnap.ShippedEspVectorPath)
                (_workingState.EspLayerStart, _workingState.EspLayerEnd) = model.DefaultControlVectorLayerRange;
            else
                (_workingState.EspLayerStart, _workingState.EspLayerEnd) = (vector.MinLayer.ToString(), vector.MaxLayer.ToString());
        }
        _workingState.CustomVectorPath = path;
        _workingState.Flags["esp"] = true;
        return true;
    }

    private async Task PickVectorForActiveModelAsync()
    {
        var model = _activeModel;
        if (_isBusy || model is null) return;
        string? picked = PromptForVectorFile(model);
        if (picked != null && StageVector(model, picked))
            await CommitStrataWorkingStateAsync($"Vector selected for {EditingLabel(model)}");
    }

    private async Task PickLoopAdapterForActiveModelAsync()
    {
        var model = _activeModel;
        if (_isBusy || model is null || !model.SupportsLoop) return;
        string? picked = PromptForLoopFile(model);
        if (string.IsNullOrEmpty(picked)) return;

        await StageLoopAsync(model, picked);
    }

    private async Task StageLoopAsync(StrataModelConfig model, string? path, AppleButton? install = null)
    {
        if (_isBusy) return;
        var draft = _workingState;
        using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        void Cancel(object? sender, EventArgs e) => cancel.Cancel();
        try
        {
            SetBusy(true, "Checking Loop adapter…", progressPct: 0);
            if (install != null)
            {
                install.Text = "Cancel";
                install.Click += Cancel;
            }
            if (model.IsQwen4 && (path == null || !await StrataLoopAdapter.VerifyAsync(path, cancel.Token)))
            {
                if (File.Exists(StrataLoopAdapter.BundledPath) &&
                    await StrataLoopAdapter.VerifyAsync(StrataLoopAdapter.BundledPath, cancel.Token))
                    path = StrataLoopAdapter.BundledPath;
                else if (install != null)
                    path = await StrataLoopAdapter.InstallAsync(UpdateProgressSafe, cancel.Token);
                else throw new InvalidDataException("Qwen4-35B Loop verification failed. Choose the official adapter or use Verify / repair.");
            }
            if (!StrataLoopAdapter.Matches(model, path))
                throw new InvalidDataException("This adapter does not match the selected model. Check the file and model family.");
            cancel.Token.ThrowIfCancellationRequested();
            if (model != _activeModel || draft != _workingState)
                throw new InvalidOperationException("Model selection changed. Reopen Loop for the intended model.");
            draft.CustomLoopAdapterPath = path;
            draft.Flags["loop_enabled"] = true;
            draft.Flags["loop_direct_t1"] = model.IsQwen4;
            draft.LoopPasses = "2";
            draft.LoopCoda = "auto";
            _statusBanner.ShowMessage($"Loop ready for {model.DisplayName}. Apply the change to enable it.", AppleBadgeTone.Green);
        }
        catch (OperationCanceledException) { _statusBanner.ShowMessage("Download canceled or timed out.", AppleBadgeTone.Orange); }
        catch (Exception ex)
        {
            AppendLog($"[Loop] {ex.Message}");
            MessageBox.Show(this, ex.Message, "Loop adapter", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            if (install is not null) install.Click -= Cancel;
            SetBusy(false);
            if (_mainTabs.SelectedIndex == 4) RebuildStrataSubTabContent(preserveScroll: true);
        }
    }

    private string? PromptForVectorFile(StrataModelConfig model)
    {
        using var dlg = new OpenFileDialog
        {
            Title = $"Select Control Vector (.gguf) for {model.DisplayName}",
            Filter = "GGUF Control Vectors (*.gguf)|*.gguf|All Files (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return null;

        return dlg.FileName;
    }

    private string? PromptForLoopFile(StrataModelConfig model)
    {
        using var dlg = new OpenFileDialog
        {
            Title = $"Select Recurrent Loop Adapter (.safetensors) for {model.DisplayName}",
            Filter = "Loop Adapter (*.safetensors)|*.safetensors",
            InitialDirectory = model.ModelDirectory,
            CheckFileExists = true,
        };
        return dlg.ShowDialog(this) == DialogResult.OK ? dlg.FileName : null;
    }

    private void PollLiveStrataState()
    {
        int currentConfigFiles = 0;
        foreach (var dir in _strataSnap.InstallDirectories)
        {
            try
            {
                currentConfigFiles += Directory.GetFiles(dir, "strata-*.json", SearchOption.TopDirectoryOnly)
                    .Count(f => !Path.GetFileName(f).EndsWith(".shared-settings.json", StringComparison.OrdinalIgnoreCase));
            }
            catch { /* Ignore */ }
        }

        if (currentConfigFiles != _strataSnap.Models.Count)
        {
            RefreshAllState(showToast: false, allowAutoSelect: true);
            return;
        }

        if (_activeModel is { IsVirtualCatalogProfile: false } activeReal && !HasPendingStrataChanges() && File.Exists(activeReal.FilePath))
        {
            if (File.GetLastWriteTimeUtc(activeReal.FilePath) > activeReal.LastWriteUtc.AddMilliseconds(250))
            {
                RefreshAllState(showToast: false, allowAutoSelect: false);
                return;
            }
        }

        bool nowRunning = _strataHost.IsOwnedByLimeHub || _liveTelemetry.StrataApiOnline;
        var nowLoadedInfo = _strataService.DetectLoadedModel();
        bool loadedChanged = !string.Equals(_strataSnap.LoadedModel?.ModelId, nowLoadedInfo?.ModelId, StringComparison.OrdinalIgnoreCase) ||
                             !string.Equals(_strataSnap.LoadedModel?.State, nowLoadedInfo?.State, StringComparison.OrdinalIgnoreCase);

        if (loadedChanged || nowRunning != _strataSnap.IsDesktopRunning)
        {
            _strataSnap.IsDesktopRunning = nowRunning;
            _appsSnap.StrataRunning = nowRunning;
            _strataSnap.LoadedModel = nowLoadedInfo;

            foreach (var m in _strataSnap.Models) { m.IsCurrentlyLoaded = false; m.LoadedState = null; }
            _strataSnap.LoadedModelConfigPath = null;

            SyncChatDefaultToRunningStrata();
            UpdateChatActiveModelHeader();

            var matched = nowLoadedInfo is not null ? StrataService.MatchLoadedModel(_strataSnap.Models, nowLoadedInfo) : null;
            if (matched is not null)
            {
                matched.IsCurrentlyLoaded = true;
                matched.LoadedState = nowLoadedInfo!.State;
                _strataSnap.LoadedModelConfigPath = matched.FilePath;

                if (_prefs.AutoFollowLoadedModel && !HasPendingStrataChanges() && _expandedSettingsPath is null &&
                    (_mainTabs.SelectedIndex != 4 || _strataSubTabIndex == 4) && !string.Equals(_lastAutoFollowedLoadedId, nowLoadedInfo.ModelId, StringComparison.OrdinalIgnoreCase))
                {
                    _lastAutoFollowedLoadedId = nowLoadedInfo.ModelId;
                    TrySetEditingTarget(matched);
                    if (_mainTabs.SelectedIndex == 4) RebuildActiveMainTab();
                    if (_mainTabs.SelectedIndex == 4)
                        _statusBanner.ShowMessage($"Auto-selected loaded model: {matched.DisplayName} ({matched.QuantTag}).", AppleBadgeTone.Green);
                    return;
                }
            }
            else if (nowLoadedInfo is null)
            {
                _lastAutoFollowedLoadedId = null;
            }

            if (_mainTabs.SelectedIndex is 0 or 4)
                RebuildActiveMainTab();
            UpdateBottomBar();
        }
    }
}
