using System.Drawing.Text;
using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    private AppleCardPanel? _hwLiveTelemetryCard;

    // ==================== TAB 5: HARDWARE PROFILE, LIVE TELEMETRY & ACTIVITY LOGS ====================
    private void BuildHardwareAndLogsTab()
    {
        var scroll = CreateScrollHost(_contentHost.Height);
        int rationaleH = Math.Max(90, _hardware.Rationale.Count * 22 + 18);
        int lowVramH = Math.Max(148, _hardware.LowVramTips.Count * 32 + 24);
        int estH = 60 + 94 + 20 + 116 + 12 + 20 + 134 + 12 + 20 + rationaleH + 12 + 24 + lowVramH + 12 + 24 + 190 + 12;
        int w = InnerWidthFor(scroll, estH);
        int y = 0;

        // 0a. Studio Page Header
        var pageHeader = new StudioPageHeaderControl
        {
            Location = new Point(0, y),
            Size = new Size(w, 56),
            Title = LocalizationService.T("header.hardware", "Hardware & Console"),
            Subtitle = $"{_hardware.TierLabel}  •  Live GPU telemetry, VRAM budget & installer activity log",
        };
        scroll.Controls.Add(pageHeader);
        y += 60;

        // 0b. Hero 3-Column Live Hardware Metric Strip
        _hwHeroMetrics = new HeroMetricStripControl
        {
            Location = new Point(0, y),
            Size = new Size(w, 82),
            Cells = BuildHardwareHeroCells(),
        };
        scroll.Controls.Add(_hwHeroMetrics);
        y = _hwHeroMetrics.Bottom + 14;

        // 0c. Live Telemetry & VRAM Fit Card (updates every 2.2s without rebuilding the tab)
        var lblLive = CreateSectionLabel("LIVE GPU TELEMETRY, SYSTEM RAM & STRATA API MONITOR", 540);
        lblLive.Location = new Point(6, y);
        scroll.Controls.Add(lblLive);
        y += 20;

        _hwLiveTelemetryCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, 122),
            DrawRowDividers = false,
        };
        _hwLiveTelemetryCard.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var pal = AppleTheme.Current;
            var t = _liveTelemetry;

            using var kf = AppleTheme.MakeFont(7.8f, FontStyle.Bold);
            using var vf = AppleTheme.MakeFont(8.2f, FontStyle.Regular);

            // Top live metrics strip (VRAM | Temp/Load | System RAM | Strata API)
            string tempTxt = t.GpuTempC > 0 ? $"   •   Temp: {t.GpuTempC}°C" : "";
            string gpuTxt = t.HasGpuMetrics
                ? $"VRAM: {t.VramUsedGb:0.0} / {t.VramTotalGb:0.#} GB{tempTxt}   •   Load: {t.GpuUtilPct}%"
                : $"GPU: {_hardware.PrimaryGpu.Name} ({_hardware.PrimaryGpu.VramGb:0.#} GB VRAM)";
            string ramTxt = t.RamTotalGb > 0
                ? $"RAM: {t.RamUsedGb:0.0} / {t.RamTotalGb:0.#} GB"
                : $"RAM: {_hardware.TotalRamGb:0.#} GB";
            string apiTxt = t.StrataApiOnline
                ? $"Strata API: Live ({t.StrataApiLatencyMs} ms){(string.IsNullOrEmpty(t.StrataApiModelId) ? "" : $" • {t.StrataApiModelId}")}"
                : "Strata API: Offline (127.0.0.1:47831)";

            TextRenderer.DrawText(g, gpuTxt, kf, new Rectangle(14, 10, w / 2 + 40, 18),
                t.HasGpuMetrics ? pal.Green : pal.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, ramTxt, vf, new Rectangle(w / 2 + 20, 10, w / 2 - 34, 18),
                pal.TextSecondary, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, apiTxt, vf, new Rectangle(14, 30, w - 28, 18),
                t.StrataApiOnline ? pal.InfoBlue : pal.TextTertiary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };

        var hwVramBar = new VramBudgetBarControl
        {
            Location = new Point(14, 54),
            Size = new Size(w - 28, 58),
            Estimate = LiveTelemetryService.EstimateVramFit(_activeModel, _hardware, _workingState),
        };
        _hwLiveTelemetryCard.Controls.Add(hwVramBar);
        scroll.Controls.Add(_hwLiveTelemetryCard);
        y = _hwLiveTelemetryCard.Bottom + 12;

        // 1. Hardware Specs Card
        var lblSpecs = CreateSectionLabel($"DETECTED SYSTEM HARDWARE — {_hardware.TierLabel.ToUpperInvariant()}", 620);
        lblSpecs.Location = new Point(6, y);
        scroll.Controls.Add(lblSpecs);
        y += 20;

        var specsCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, 134),
            DrawRowDividers = false,
        };
        specsCard.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;

            using var kf = AppleTheme.MakeFont(8.2f, FontStyle.Bold);
            using var vf = AppleTheme.MakeFont(8.4f, FontStyle.Regular);

            var rows = new (string Label, string Value)[]
            {
                ("Primary GPU", $"{_hardware.PrimaryGpu.Name}  •  {_hardware.PrimaryGpu.VramGb:0.#} GB VRAM  ({(_hardware.PrimaryGpu.Vendor == GpuVendor.Unknown ? "Generic" : _hardware.PrimaryGpu.Vendor.ToString())}{(string.IsNullOrEmpty(_hardware.PrimaryGpu.DriverVersion) ? "" : $" Driver {_hardware.PrimaryGpu.DriverVersion}")})"),
                ("Processor", $"{_hardware.CpuName}  •  {_hardware.EstimatedPhysicalCores} Physical Cores / {_hardware.LogicalThreads} Logical Threads"),
                ("System RAM", $"{_hardware.TotalRamGb:0.#} GB Total  •  {_hardware.AvailableRamGb:0.#} GB Available Now"),
                ("Storage", $"Drive {_hardware.DataDrive}  •  {_hardware.FreeDiskGb:0.#} GB Free Space"),
                ("Strata Targets", $"Reserve {_hardware.RecommendedVramReserveMib} MiB  •  Workers {_hardware.RecommendedPoolWorkers}  •  KV Resident {_hardware.RecommendedKvResident:N0} (int8)  •  Max Context {_hardware.RecommendedMaxContext:N0}"),
            };

            int ry = 10;
            foreach (var (k, v) in rows)
            {
                TextRenderer.DrawText(g, k, kf, new Rectangle(14, ry, 106, 22), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, v, vf, new Rectangle(124, ry, w - 138, 22), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                ry += 23;
            }
        };
        scroll.Controls.Add(specsCard);
        y = specsCard.Bottom + 12;

        // 2. Why These Strata Settings Were Chosen
        var lblWhy = CreateSectionLabel("AUTO-OPTIMIZER RATIONALE FOR THIS PC", 480);
        lblWhy.Location = new Point(6, y);
        scroll.Controls.Add(lblWhy);
        y += 20;

        var whyCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, rationaleH),
            DrawRowDividers = false,
        };
        whyCard.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;
            using var bf = AppleTheme.MakeFont(8.1f, FontStyle.Regular);

            int ry = 9;
            foreach (var line in _hardware.Rationale)
            {
                TextRenderer.DrawText(g, "• " + line, bf, new Rectangle(14, ry, w - 28, 20), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                ry += 22;
            }
        };
        scroll.Controls.Add(whyCard);
        y = whyCard.Bottom + 12;

        // 3. Dedicated Small VRAM Card Speed-Up Guide!
        var lbl8Gb = CreateSectionLabel("SMALL VRAM GPU SPEED-UP GUIDE (6–8 GB CARDS)", 440);
        lbl8Gb.Location = new Point(6, y + 3);
        scroll.Controls.Add(lbl8Gb);

        var btnApply8Gb = new AppleButton
        {
            Text = "🚀 Auto-Optimize for Small Cards",
            Variant = AppleButtonVariant.Success,
            CornerRadius = 6.5f,
            FontSizePt = 7.9f,
            Size = new Size(214, 24),
            Location = new Point(w - 214, y),
            Enabled = !_isBusy,
        };
        btnApply8Gb.Click += async (_, _) => await RunHardwareAutoOptimizeStrataAsync(use8GbTurbo: true);
        scroll.Controls.Add(btnApply8Gb);
        y += 26;

        var card8Gb = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, lowVramH),
            DrawRowDividers = false,
        };
        card8Gb.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;
            using var bf = AppleTheme.MakeFont(8.0f, FontStyle.Regular);

            int ry = 10;
            foreach (var tip in _hardware.LowVramTips)
            {
                TextRenderer.DrawText(g, tip, bf, new Rectangle(14, ry, w - 28, 30), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                ry += 32;
            }
        };
        scroll.Controls.Add(card8Gb);
        y = card8Gb.Bottom + 12;

        // 4. Live Activity & Installer Log Console
        var lblLog = CreateSectionLabel("LIVE INSTALLER & ACTIVITY LOG", 340);
        lblLog.Location = new Point(6, y + 3);
        scroll.Controls.Add(lblLog);

        var btnCopy = new AppleButton
        {
            Text = "Copy Log",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 6f,
            FontSizePt = 7.8f,
            Size = new Size(72, 22),
            Location = new Point(w - 130, y),
        };
        btnCopy.Click += (_, _) => CopyLogToClipboard();
        scroll.Controls.Add(btnCopy);

        var btnClear = new AppleButton
        {
            Text = "Clear",
            Variant = AppleButtonVariant.Subtle,
            CornerRadius = 6f,
            FontSizePt = 7.8f,
            Size = new Size(52, 22),
            Location = new Point(w - 52, y),
        };
        btnClear.Click += (_, _) =>
        {
            lock (_activityLog) _activityLog.Clear();
            if (_activeLogTextBox is { IsDisposed: false }) _activeLogTextBox.Clear();
        };
        scroll.Controls.Add(btnClear);
        y += 24;

        var logCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, 186),
            DrawRowDividers = false,
        };

        var p = AppleTheme.Current;
        string existingLog;
        lock (_activityLog) existingLog = _activityLog.ToString();

        _activeLogTextBox = new TextBox
        {
            Location = new Point(10, 10),
            Size = new Size(w - 20, 166),
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.None,
            BackColor = p.CardBackground,
            ForeColor = p.TextSecondary,
            Font = AppleTheme.MakeMonoFont(8.1f),
            Text = existingLog,
            WordWrap = true,
        };
        _activeLogTextBox.HandleCreated += (_, _) =>
            DwmHelper.ApplyDarkScrollBar(_activeLogTextBox.Handle, AppleTheme.Current.IsDark);
        _activeLogTextBox.SelectionStart = _activeLogTextBox.TextLength;
        logCard.Controls.Add(_activeLogTextBox);
        scroll.Controls.Add(logCard);

        _contentHost.Controls.Add(scroll);
    }

    private void UpdateHardwareLiveTelemetryControls()
    {
        if (_hwLiveTelemetryCard is { IsDisposed: false })
            _hwLiveTelemetryCard.Invalidate();
    }

    private void CopyLogToClipboard()
    {
        try
        {
            string txt;
            lock (_activityLog) txt = _activityLog.ToString();
            if (!string.IsNullOrEmpty(txt))
            {
                Clipboard.SetText(txt);
                _statusBanner.ShowMessage("Copied full activity log to clipboard.", AppleBadgeTone.Green);
            }
            else
            {
                _statusBanner.ShowMessage("Activity log is currently empty.", AppleBadgeTone.Blue);
            }
        }
        catch (Exception ex)
        {
            _statusBanner.ShowMessage($"Could not copy log: {ex.Message}", AppleBadgeTone.Red);
        }
    }
}
