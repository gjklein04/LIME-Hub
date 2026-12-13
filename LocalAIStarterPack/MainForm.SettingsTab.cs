using System.Drawing.Text;
using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    // ==================== TAB 6: SETTINGS (LANGUAGE, APPEARANCE, PRIVACY, SHORTCUTS & UPDATES) ====================
    private void BuildSettingsTab()
    {
        var scroll = CreateScrollHost(_contentHost.Height);
        int estH = 60 + 20 + 72 + 16 + 20 + 186 + 16 + 20 + 62 + 16 + 20 + 190 + 16;
        int w = InnerWidthFor(scroll, estH);
        int y = 0;

        // 1. Studio Page Header
        var pageHeader = new StudioPageHeaderControl
        {
            Location = new Point(0, y),
            Size = new Size(w, 56),
            Title = LocalizationService.T("header.settings", "Settings"),
            Subtitle = LocalizationService.T("header.settings_sub", "Language, appearance, offline behavior, shortcuts & updates"),
        };
        scroll.Controls.Add(pageHeader);
        y += 62;

        // 2. LANGUAGE & REGION
        var lblLang = CreateSectionLabel(LocalizationService.T("settings.sec_lang", "LANGUAGE & REGION"), w - 12);
        lblLang.Location = new Point(4, y);
        scroll.Controls.Add(lblLang);
        y += 22;

        var langCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, 72),
            DrawRowDividers = false,
        };

        var pillLang = new AppleOptionPill
        {
            LabelPrefix = "",
            SelectedValue = _prefs.PreferredLanguage,
            Options = LocalizationService.BuildPickerOptions(),
            Enabled = !_isBusy,
        };
        pillLang.Location = new Point(w - pillLang.Width - 14, (72 - pillLang.Height) / 2);
        pillLang.ValueSelected += (_, val) =>
        {
            _prefs.PreferredLanguage = LocalizationService.NormalizeCode(val);
            UserPrefsService.Save(_prefs);
            LocalizationService.SetLanguage(_prefs.PreferredLanguage);
            _statusBanner.ShowMessage(
                $"Language set to {(val == LocalizationService.SystemCode ? $"System Default ({LocalizationService.SystemLanguageDisplayName()})" : val.ToUpperInvariant())}.",
                AppleBadgeTone.Green);
        };
        langCard.Controls.Add(pillLang);

        langCard.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;
            int maxW = Math.Max(140, pillLang.Left - 24);

            using var tf = AppleTheme.MakeFont(9.4f, FontStyle.Bold);
            using var sf = AppleTheme.MakeFont(8.0f, FontStyle.Regular);
            using var df = AppleTheme.MakeFont(7.6f, FontStyle.Regular);

            TextRenderer.DrawText(g, LocalizationService.T("settings.lang_title", "Display language"), tf,
                new Rectangle(16, 10, maxW, 20), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, LocalizationService.T("settings.lang_sub", "Uses your Windows system language by default. Changes apply immediately."), sf,
                new Rectangle(16, 30, maxW, 18), p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, $"{LocalizationService.T("settings.sys_detected", "Detected Windows language")}: {LocalizationService.SystemLanguageDisplayName()}", df,
                new Rectangle(16, 48, maxW, 16), p.TextTertiary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        scroll.Controls.Add(langCard);
        y = langCard.Bottom + 16;

        // 3. APPEARANCE & WINDOW
        var lblApp = CreateSectionLabel(LocalizationService.T("settings.sec_appearance", "APPEARANCE & WINDOW"), w - 12);
        lblApp.Location = new Point(4, y);
        scroll.Controls.Add(lblApp);
        y += 22;

        var appCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, 182),
            DrawRowDividers = true,
            DividerLeftInset = 16,
        };

        // Row 1: Color Theme (Dark | Light segmented pill)
        var themeRow = new Panel
        {
            Location = new Point(0, 4),
            Size = new Size(w, 58),
            BackColor = Color.Transparent,
        };
        var pillTheme = new LimePillGroupControl
        {
            Items =
            [
                LocalizationService.T("settings.theme_dark", "Dark"),
                LocalizationService.T("settings.theme_light", "Light"),
            ],
            SelectedIndex = AppleTheme.Current.IsDark ? 0 : 1,
            Size = new Size(164, 32),
            Location = new Point(w - 178, 13),
        };
        pillTheme.ItemClicked += (_, idx) =>
        {
            bool dark = idx == 0;
            AppleTheme.SetDarkMode(dark);
            _prefs.PreferDarkTheme = dark;
            UserPrefsService.Save(_prefs);
        };
        themeRow.Controls.Add(pillTheme);
        themeRow.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;
            int maxW = Math.Max(140, pillTheme.Left - 24);
            using var tf = AppleTheme.MakeFont(9.3f, FontStyle.Bold);
            using var sf = AppleTheme.MakeFont(8.0f, FontStyle.Regular);
            TextRenderer.DrawText(g, LocalizationService.T("settings.theme_title", "Color theme"), tf,
                new Rectangle(16, 9, maxW, 20), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, LocalizationService.T("settings.theme_sub", "Switch between Dark obsidian and Light mode while keeping LIME accents."), sf,
                new Rectangle(16, 30, maxW, 18), p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        appCard.Controls.Add(themeRow);

        // Row 2: Minimize to System Tray
        var cbTray = new AppleCheckBox
        {
            Location = new Point(4, 62),
            Size = new Size(w - 8, 56),
            Title = LocalizationService.T("settings.tray_title", "Minimize to system tray"),
            Subtitle = LocalizationService.T("settings.tray_sub", "Keep LIME Hub running quietly in the taskbar tray when minimized."),
            BadgeText = _prefs.MinimizeToTray ? "ON" : "OFF",
            BadgeTone = _prefs.MinimizeToTray ? AppleBadgeTone.Green : AppleBadgeTone.Neutral,
            Enabled = !_isBusy,
        };
        cbTray.SetCheckedSilent(_prefs.MinimizeToTray);
        cbTray.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            _prefs.MinimizeToTray = cbTray.Checked;
            UserPrefsService.Save(_prefs);
            _trayIcon.Visible = _prefs.MinimizeToTray;
            cbTray.BadgeText = _prefs.MinimizeToTray ? "ON" : "OFF";
            cbTray.BadgeTone = _prefs.MinimizeToTray ? AppleBadgeTone.Green : AppleBadgeTone.Neutral;
            _statusBanner.ShowMessage(_prefs.MinimizeToTray
                ? "System tray mode enabled — minimizing LIME Hub now hides to the taskbar tray."
                : "System tray mode disabled.", AppleBadgeTone.Green);
        };
        appCard.Controls.Add(cbTray);

        // Row 3: LIME Style Theme Customizer
        var customizerRow = new Panel
        {
            Location = new Point(0, 118),
            Size = new Size(w, 60),
            BackColor = Color.Transparent,
        };
        var btnCustomize = new AppleButton
        {
            Text = LocalizationService.T("settings.customize_btn", "Customize"),
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 8f,
            FontSizePt = 8.2f,
            Size = new Size(118, 30),
            Location = new Point(w - 132, 15),
            Enabled = !_isBusy && _dshSnap.IsDshInstalled,
        };
        btnCustomize.Click += (_, _) => OpenLimeThemeCustomizer();
        customizerRow.Controls.Add(btnCustomize);
        customizerRow.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;
            int maxW = Math.Max(140, btnCustomize.Left - 24);
            using var tf = AppleTheme.MakeFont(9.3f, FontStyle.Bold);
            using var sf = AppleTheme.MakeFont(8.0f, FontStyle.Regular);
            TextRenderer.DrawText(g, LocalizationService.T("settings.customizer_title", "LIME Style UI Theme Customizer"), tf,
                new Rectangle(16, 10, maxW, 20), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, LocalizationService.T("settings.customizer_sub", "Customize accent palette, wordmark, or logo on the LIME Style UI (dsh-claude-style) theme."), sf,
                new Rectangle(16, 31, maxW, 18), p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        appCard.Controls.Add(customizerRow);
        scroll.Controls.Add(appCard);
        y = appCard.Bottom + 16;

        // 4. NETWORK & PRIVACY
        var lblNet = CreateSectionLabel(LocalizationService.T("settings.sec_network", "NETWORK & PRIVACY"), w - 12);
        lblNet.Location = new Point(4, y);
        scroll.Controls.Add(lblNet);
        y += 22;

        var netCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, 60),
            DrawRowDividers = false,
        };
        var cbOffline = new AppleCheckBox
        {
            Location = new Point(4, 3),
            Size = new Size(w - 8, 54),
            Title = "Offline Mode — block all internet access",
            Subtitle = NetworkGuard.OfflineMode
                ? "ON — pauses LIME Hub release checks, online hubs, and internet-using DSH plugins."
                : "OFF — LIME Hub may check releases and load online hubs; Wi-Fi plugins can connect.",
            BadgeText = NetworkGuard.OfflineMode ? "ON" : "OFF",
            BadgeTone = NetworkGuard.OfflineMode ? AppleBadgeTone.Green : AppleBadgeTone.Neutral,
            Enabled = !_isBusy,
        };
        cbOffline.SetCheckedSilent(NetworkGuard.OfflineMode);
        cbOffline.CheckedChanged += async (_, _) =>
        {
            if (_suppressEvents || _isBusy) return;
            await SetOfflineModeAsync(cbOffline.Checked);
        };
        netCard.Controls.Add(cbOffline);
        scroll.Controls.Add(netCard);
        y = netCard.Bottom + 16;

        // 5. SHORTCUTS, BACKUP & UPDATES
        var lblTools = CreateSectionLabel(LocalizationService.T("settings.sec_tools", "SHORTCUTS, BACKUP & UPDATES"), w - 12);
        lblTools.Location = new Point(4, y);
        scroll.Controls.Add(lblTools);
        y += 22;

        var toolsCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(w, 186),
            DrawRowDividers = true,
            DividerLeftInset = 16,
        };

        // Row 1: Windows Shortcuts
        var rowShortcuts = new Panel { Location = new Point(0, 4), Size = new Size(w, 58), BackColor = Color.Transparent };
        var btnShortcuts = new AppleButton
        {
            Text = LocalizationService.T("settings.shortcuts_btn", "Create Shortcuts"),
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 8f,
            FontSizePt = 8.1f,
            Size = new Size(134, 30),
            Location = new Point(w - 148, 14),
            Enabled = !_isBusy,
        };
        btnShortcuts.Click += (_, _) =>
        {
            var res = ProfileBundleService.CreateWindowsShortcuts(desktop: true, startMenu: true);
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        };
        rowShortcuts.Controls.Add(btnShortcuts);
        rowShortcuts.Paint += (_, e) => PaintSettingsRow(e.Graphics,
            LocalizationService.T("settings.shortcuts_title", "Windows shortcuts"),
            LocalizationService.T("settings.shortcuts_sub", "Create Desktop & Start Menu shortcuts for LIME Hub."),
            btnShortcuts.Left - 24);
        toolsCard.Controls.Add(rowShortcuts);

        // Row 2: Setup Backup Bundle
        var rowBundle = new Panel { Location = new Point(0, 62), Size = new Size(w, 58), BackColor = Color.Transparent };
        var btnImportBundle = new AppleButton
        {
            Text = LocalizationService.T("settings.import_btn", "Import"),
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 8f,
            FontSizePt = 8.1f,
            Size = new Size(92, 30),
            Location = new Point(w - 106, 14),
            Enabled = !_isBusy,
        };
        btnImportBundle.Click += (_, _) => ImportProfileBundleWithUi();
        rowBundle.Controls.Add(btnImportBundle);

        var btnExportBundle = new AppleButton
        {
            Text = LocalizationService.T("settings.export_btn", "Export"),
            Variant = AppleButtonVariant.Success,
            CornerRadius = 8f,
            FontSizePt = 8.1f,
            Size = new Size(92, 30),
            Location = new Point(btnImportBundle.Left - 98, 14),
            Enabled = !_isBusy,
        };
        btnExportBundle.Click += (_, _) => ExportProfileBundleWithUi();
        rowBundle.Controls.Add(btnExportBundle);

        rowBundle.Paint += (_, e) => PaintSettingsRow(e.Graphics,
            LocalizationService.T("settings.bundle_title", "Setup backup bundle (.limeprofile.zip)"),
            LocalizationService.T("settings.bundle_sub", "Export or import your Strata presets, MCP servers (secrets scrubbed), and custom skills."),
            btnExportBundle.Left - 24);
        toolsCard.Controls.Add(rowBundle);

        // Row 3: Updates & GitHub Repository
        var rowUpdates = new Panel { Location = new Point(0, 120), Size = new Size(w, 60), BackColor = Color.Transparent };
        var btnOpenRepo = new AppleButton
        {
            Text = LocalizationService.T("settings.open_repo_btn", "Open GitHub"),
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 8f,
            FontSizePt = 8.1f,
            Size = new Size(106, 30),
            Location = new Point(w - 120, 15),
        };
        btnOpenRepo.Click += DevWatermark_Click;
        rowUpdates.Controls.Add(btnOpenRepo);

        var btnCheckUpd = new AppleButton
        {
            Text = _limeUpdate is not null ? $"⬆ v{_limeUpdate.Version}" : LocalizationService.T("settings.check_updates_btn", "Check Updates"),
            Variant = _limeUpdate is not null ? AppleButtonVariant.Primary : AppleButtonVariant.Success,
            CornerRadius = 8f,
            FontSizePt = 8.1f,
            Size = new Size(122, 30),
            Location = new Point(btnOpenRepo.Left - 128, 15),
            Enabled = !_isBusy && NetworkGuard.IsOnline,
        };
        btnCheckUpd.Click += async (_, _) =>
        {
            if (_limeUpdate is not null) await RunLimeUpdateAsync();
            else
            {
                await RefreshOnlineReleasesAsync(silent: true);
                await CheckForLimeUpdateAsync(silent: false, autoApplyIfFound: true);
            }
        };
        rowUpdates.Controls.Add(btnCheckUpd);

        rowUpdates.Paint += (_, e) => PaintSettingsRow(e.Graphics,
            $"{LocalizationService.T("settings.updates_title", "LIME Hub updates & repository")} (v{AppUpdateService.CurrentVersion})",
            LocalizationService.T("settings.updates_sub", "Check official GitHub releases or open synklein/LIME-Hub."),
            btnCheckUpd.Left - 24);
        toolsCard.Controls.Add(rowUpdates);

        scroll.Controls.Add(toolsCard);
        _contentHost.Controls.Add(scroll);
    }

    private static void PaintSettingsRow(Graphics g, string title, string subtitle, int maxWidth)
    {
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = AppleTheme.Current;
        int w = Math.Max(120, maxWidth);
        using var tf = AppleTheme.MakeFont(9.3f, FontStyle.Bold);
        using var sf = AppleTheme.MakeFont(8.0f, FontStyle.Regular);
        TextRenderer.DrawText(g, title, tf, new Rectangle(16, 9, w, 20), p.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, subtitle, sf, new Rectangle(16, 30, w, 18), p.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}
