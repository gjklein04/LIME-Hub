using System.Drawing.Text;
using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    private TextBox? _hubSearchBox;

    // ==================== TAB 1: DSH PLUGINS, ADDON INJECTOR & LIVE DSH PLUGIN HUB ====================
    private void BuildPluginsTab()
    {
        int y = 0;

        // 1. DSH Header Card
        var headerCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, 70),
            DrawRowDividers = false,
        };

        var dshGlyph = new AppGlyphBox { Location = new Point(14, 13), Size = new Size(44, 44) };
        headerCard.Controls.Add(dshGlyph);

        var dshBadge = new AppleBadge
        {
            Text = !_dshSnap.IsDshInstalled ? "Not Installed" : (_dshSnap.IsDshRunning ? "DSH Open" : "DSH Closed"),
            Tone = !_dshSnap.IsDshInstalled ? AppleBadgeTone.Orange : (_dshSnap.IsDshRunning ? AppleBadgeTone.Green : AppleBadgeTone.Neutral),
            ShowDot = true,
        };
        dshBadge.Location = new Point(CardWidth - 14 - dshBadge.Width, (70 - dshBadge.Height) / 2);
        headerCard.Controls.Add(dshBadge);

        var pillProfile = new AppleOptionPill
        {
            LabelPrefix = "Profile",
            SelectedValue = _dshSnap.ActiveProfile,
            Options = _dshSnap.AvailableProfiles.Select(pr => (pr, pr)).ToArray(),
            Enabled = !_isBusy,
        };
        pillProfile.Location = new Point(dshBadge.Left - pillProfile.Width - 8, (70 - pillProfile.Height) / 2);
        pillProfile.ValueSelected += (_, val) =>
        {
            _prefs.PreferredDshProfile = val;
            UserPrefsService.Save(_prefs);
            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage($"Switched DeepSeek Harness target profile to '{val}'.", AppleBadgeTone.Blue);
        };
        headerCard.Controls.Add(pillProfile);

        var btnNewProfile = new AppleButton
        {
            Text = "+ Profile",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 7.5f,
            FontSizePt = 7.6f,
            Size = new Size(68, 26),
            Location = new Point(pillProfile.Left - 74, (70 - 26) / 2),
            Enabled = !_isBusy && _dshSnap.IsDshInstalled,
        };
        btnNewProfile.Click += (_, _) => OpenCreateDshProfileDialog();
        headerCard.Controls.Add(btnNewProfile);

        var pillSource = new AppleOptionPill
        {
            LabelPrefix = "Mode",
            SelectedValue = _prefs.PluginInstallSource,
            Options =
            [
                ("smart", "Smart Auto"),
                ("local", "Local Pack"),
                ("npm", "npm Registry"),
            ],
            Enabled = !_isBusy,
        };
        pillSource.Location = new Point(btnNewProfile.Left - pillSource.Width - 6, (70 - pillSource.Height) / 2);
        pillSource.ValueSelected += (_, val) =>
        {
            _prefs.PluginInstallSource = val;
            UserPrefsService.Save(_prefs);
            _statusBanner.ShowMessage($"Plugin install source set to: {val}.", AppleBadgeTone.Blue);
        };
        headerCard.Controls.Add(pillSource);

        var btnUpdateAll = new AppleButton
        {
            Text = "⬆ Update All",
            Variant = AppleButtonVariant.Success,
            CornerRadius = 7.5f,
            FontSizePt = 7.9f,
            Size = new Size(98, 26),
            Location = new Point(pillSource.Left - 106, (70 - 26) / 2),
            Enabled = !_isBusy && _dshSnap.IsDshInstalled && NetworkGuard.IsOnline,
        };
        btnUpdateAll.Click += async (_, _) => await UpdateAllInstalledPluginsAsync();
        headerCard.Controls.Add(btnUpdateAll);

        headerCard.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;

            int tx = 68;
            int maxW = Math.Max(110, btnUpdateAll.Left - tx - 10);
            using var hf = AppleTheme.MakeFont(10.3f, FontStyle.Bold);
            string title = _dshSnap.IsDshInstalled
                ? $"DeepSeek Harness Plugins  (v{_dshSnap.DshHostVersion ?? "?"})"
                : "DeepSeek Harness Not Installed";
            TextRenderer.DrawText(g, title, hf, new Rectangle(tx, 13, maxW, 22), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            string hubSummary = _pluginHubLoaded ? $"  •  {_pluginHubEntries.Count:N0} Hub plugins" : "  •  Live Plugin Hub ready";
            string sub = _dshSnap.IsDshInstalled
                ? $"Profile: {_dshSnap.ActiveProfile}  •  {_dshSnap.InstalledStarterCount}/{_dshSnap.TotalStarterCount} starter active{hubSummary}"
                : "Go to Setup tab to auto-install DeepSeek Harness Desktop first";
            using var sf = AppleTheme.MakeFont(8.1f, FontStyle.Regular);
            TextRenderer.DrawText(g, sub, sf, new Rectangle(tx, 37, maxW, 18), p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };

        _contentHost.Controls.Add(headerCard);
        y = headerCard.Bottom + 1;

        var safetyLabel = CreateSafetyLabel();
        safetyLabel.Location = new Point(2, y);
        safetyLabel.Size = new Size(CardWidth - 4, 17);
        _contentHost.Controls.Add(safetyLabel);
        y += 18;

        // 2. Sub-tab switcher: Starter Pack (14) & Injector vs Live DSH Plugin Hub
        string hubLabel = _pluginHubLoaded
            ? $"🌐 DSH Plugin Hub ({_pluginHubEntries.Count:N0})"
            : "🌐 DSH Plugin Hub (Live Catalog)";
        var subTabs = new AppleSegmentedControl
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, 30),
            Items = [$"❖ Starter Pack ({_dshSnap.InstalledStarterCount}/{_dshSnap.TotalStarterCount}) & Injector", hubLabel],
            SelectedIndex = _pluginsSubTabIndex,
        };
        subTabs.SelectedIndexChanged += async (_, _) =>
        {
            _pluginsSubTabIndex = subTabs.SelectedIndex;
            RebuildActiveMainTab();
            UpdateBottomBar();
            if (_pluginsSubTabIndex == 1 && !_pluginHubLoaded && !_pluginHubLoading)
                await EnsurePluginHubLoadedAsync(forceRefresh: false);
        };
        _contentHost.Controls.Add(subTabs);
        y = subTabs.Bottom + 8;

        if (_pluginsSubTabIndex == 0)
            BuildStarterPackPluginsView(y);
        else
            BuildDshPluginHubView(y);
    }

    private void BuildStarterPackPluginsView(int startY)
    {
        int y = startY;
        var p = AppleTheme.Current;

        // Custom Plugin Addon Injector Card (npm, GitHub, .zip, .tgz, or Drag & Drop!)
        var injectorCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, 44),
            DrawRowDividers = false,
        };

        var inputHost = new Panel
        {
            Location = new Point(12, 7),
            Size = new Size(CardWidth - 220, 30),
            BackColor = p.IsDark ? Color.FromArgb(30, 30, 34) : Color.FromArgb(242, 242, 247),
        };
        inputHost.Paint += (_, e) =>
        {
            using var pen = new Pen(p.CardBorder, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, inputHost.Width - 1, inputHost.Height - 1);
        };

        _customPluginInput = new TextBox
        {
            BorderStyle = BorderStyle.None,
            Location = new Point(9, 6),
            Size = new Size(inputHost.Width - 18, 20),
            Font = AppleTheme.MakeFont(8.7f),
            BackColor = inputHost.BackColor,
            ForeColor = p.TextPrimary,
            PlaceholderText = "Inject npm package (@org/pkg), github:user/repo, or drop .zip/.tgz here…",
            Enabled = !_isBusy && _dshSnap.IsDshInstalled,
        };
        _customPluginInput.KeyDown += async (_, ke) =>
        {
            if (ke.KeyCode == Keys.Enter && !_isBusy && !string.IsNullOrWhiteSpace(_customPluginInput.Text))
            {
                ke.SuppressKeyPress = true;
                await InjectCustomPluginWithUiAsync(_customPluginInput.Text);
            }
        };
        inputHost.Controls.Add(_customPluginInput);
        injectorCard.Controls.Add(inputHost);

        var btnBrowse = new AppleButton
        {
            Text = "Browse .zip/.tgz",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 7f,
            FontSizePt = 7.9f,
            Size = new Size(106, 28),
            Location = new Point(inputHost.Right + 8, 8),
            Enabled = !_isBusy && _dshSnap.IsDshInstalled,
        };
        btnBrowse.Click += async (_, _) => await BrowseAndInjectPluginArchiveAsync();
        injectorCard.Controls.Add(btnBrowse);

        var btnInject = new AppleButton
        {
            Text = "+ Inject",
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 7f,
            FontSizePt = 8.2f,
            Size = new Size(80, 28),
            Location = new Point(btnBrowse.Right + 6, 8),
            Enabled = !_isBusy && _dshSnap.IsDshInstalled,
        };
        btnInject.Click += async (_, _) =>
        {
            if (_customPluginInput is not null && !string.IsNullOrWhiteSpace(_customPluginInput.Text))
                await InjectCustomPluginWithUiAsync(_customPluginInput.Text);
            else
                await BrowseAndInjectPluginArchiveAsync();
        };
        injectorCard.Controls.Add(btnInject);

        _contentHost.Controls.Add(injectorCard);
        y = injectorCard.Bottom + 8;

        // DSH Version Compatibility Warning Card (shown whenever any installed plugin doesn't support current DSH version)
        var incompatPlugins = _dshSnap.Plugins.Where(pl => pl.IsInstalled && pl.IsHostIncompatible).ToList();
        if (incompatPlugins.Count > 0)
        {
            var compatCard = new AppleCardPanel
            {
                Location = new Point(0, y),
                Size = new Size(CardWidth, 56),
                DrawRowDividers = false,
            };

            var btnCompatUpdate = new AppleButton
            {
                Text = "⬆ Update Plugins",
                Variant = AppleButtonVariant.Success,
                CornerRadius = 7f,
                FontSizePt = 7.8f,
                Size = new Size(124, 28),
                Location = new Point(CardWidth - 136, 14),
                Enabled = !_isBusy && NetworkGuard.IsOnline,
            };
            btnCompatUpdate.Click += async (_, _) => await UpdateAllInstalledPluginsAsync();
            compatCard.Controls.Add(btnCompatUpdate);

            var btnDowngradeDsh = new AppleButton
            {
                Text = "Downgrade DSH ▾",
                Variant = AppleButtonVariant.Secondary,
                CornerRadius = 7f,
                FontSizePt = 7.8f,
                Size = new Size(118, 28),
                Location = new Point(btnCompatUpdate.Left - 126, 14),
                Enabled = !_isBusy,
            };
            btnDowngradeDsh.Click += async (_, _) => await ShowDshVersionMenuAsync(btnDowngradeDsh);
            compatCard.Controls.Add(btnDowngradeDsh);

            string affected = string.Join(", ", incompatPlugins.Take(4).Select(x => x.DisplayName));
            if (incompatPlugins.Count > 4) affected += $" +{incompatPlugins.Count - 4} more";

            compatCard.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                var pal = AppleTheme.Current;
                VectorIcons.Draw(g, VectorIconKind.AlertTriangle, new RectangleF(14, 18, 20, 20), pal.Orange, 1.75f);
                int maxW = Math.Max(120, btnDowngradeDsh.Left - 50);
                using var tf = AppleTheme.MakeFont(8.8f, FontStyle.Bold);
                using var sf = AppleTheme.MakeFont(7.7f, FontStyle.Regular);
                TextRenderer.DrawText(g,
                    $"{incompatPlugins.Count} plugin{(incompatPlugins.Count == 1 ? "" : "s")} may not work on DeepSeek Harness v{_dshSnap.DshHostVersion ?? "?"}",
                    tf, new Rectangle(42, 8, maxW, 20), pal.Orange,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g,
                    $"{affected} — update plugins or downgrade DeepSeek Harness to a compatible version.",
                    sf, new Rectangle(42, 29, maxW, 18), pal.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };

            _contentHost.Controls.Add(compatCard);
            y = compatCard.Bottom + 8;
        }

        // Batch Action Header Row
        int selectedCount = _dshSnap.Plugins.Count(pl => !pl.IsCustomThirdParty && _selectedPluginPackages.Contains(pl.PackageName));
        var lblList = CreateSectionLabel($"CURATED STARTER PACK ({_dshSnap.InstalledStarterCount} OF {_dshSnap.TotalStarterCount} • ENGLISH DEFAULT)", 330);
        lblList.Location = new Point(6, y + 3);
        _contentHost.Controls.Add(lblList);

        var btnInstallAll = new AppleButton
        {
            Text = "✦ Install All 14",
            Variant = AppleButtonVariant.Success,
            CornerRadius = 6.5f,
            FontSizePt = 7.9f,
            Size = new Size(112, 24),
            Location = new Point(CardWidth - 112, y),
            Enabled = !_isBusy && _dshSnap.IsDshInstalled,
        };
        btnInstallAll.Click += async (_, _) => await InstallAllStarterPluginsAsync();
        _contentHost.Controls.Add(btnInstallAll);

        var btnInstallSel = new AppleButton
        {
            Text = $"Install Selected ({selectedCount})",
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 6.5f,
            FontSizePt = 7.8f,
            Size = new Size(122, 24),
            Location = new Point(btnInstallAll.Left - 128, y),
            Enabled = !_isBusy && _dshSnap.IsDshInstalled && selectedCount > 0,
        };
        btnInstallSel.Click += async (_, _) => await InstallSelectedStarterPluginsAsync();
        _contentHost.Controls.Add(btnInstallSel);

        var btnSelMissing = new AppleButton
        {
            Text = "Missing",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 6.5f,
            FontSizePt = 7.8f,
            Size = new Size(56, 24),
            Location = new Point(btnInstallSel.Left - 62, y),
            Enabled = !_isBusy,
        };
        btnSelMissing.Click += (_, _) =>
        {
            _selectedPluginPackages.Clear();
            foreach (var pl in _dshSnap.Plugins.Where(x => !x.IsCustomThirdParty && !x.IsInstalled))
                _selectedPluginPackages.Add(pl.PackageName);
            RebuildActiveMainTab();
        };
        _contentHost.Controls.Add(btnSelMissing);

        var btnSelAll = new AppleButton
        {
            Text = "All",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 6.5f,
            FontSizePt = 7.8f,
            Size = new Size(40, 24),
            Location = new Point(btnSelMissing.Left - 46, y),
            Enabled = !_isBusy,
        };
        btnSelAll.Click += (_, _) =>
        {
            bool allSel = _dshSnap.Plugins.Where(x => !x.IsCustomThirdParty).All(x => _selectedPluginPackages.Contains(x.PackageName));
            _selectedPluginPackages.Clear();
            if (!allSel)
            {
                foreach (var pl in _dshSnap.Plugins.Where(x => !x.IsCustomThirdParty))
                    _selectedPluginPackages.Add(pl.PackageName);
            }
            RebuildActiveMainTab();
        };
        _contentHost.Controls.Add(btnSelAll);

        y += 28;

        // Scrollable Plugin List
        var listScroll = new ScrollableContentPanel
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, _contentHost.Height - y),
            AutoScroll = true,
            BackColor = p.WindowBackground,
        };

        const int rowH = 56;
        var starterItems = _dshSnap.Plugins.Where(x => !x.IsCustomThirdParty).ToList();
        var customItems = _dshSnap.Plugins.Where(x => x.IsCustomThirdParty).ToList();

        int estH = starterItems.Count * rowH + 12 + (customItems.Count > 0 ? 32 + customItems.Count * rowH + 12 : 0);
        int innerW = InnerWidthFor(listScroll, estH);

        var starterCard = new AppleCardPanel
        {
            Location = new Point(0, 0),
            Size = new Size(innerW, Math.Max(64, starterItems.Count * rowH + 8)),
            DrawRowDividers = true,
            DividerLeftInset = 44,
        };

        int py = 4;
        foreach (var item in starterItems)
        {
            var row = CreatePluginRowControl(item, innerW, py);
            starterCard.Controls.Add(row);
            py += rowH;
        }
        listScroll.Controls.Add(starterCard);

        if (customItems.Count > 0)
        {
            int cy = starterCard.Bottom + 12;
            var lblCustom = CreateSectionLabel($"CUSTOM & HUB INSTALLED PLUGINS ({customItems.Count})", 400);
            lblCustom.Location = new Point(6, cy);
            listScroll.Controls.Add(lblCustom);
            cy += 20;

            var customCard = new AppleCardPanel
            {
                Location = new Point(0, cy),
                Size = new Size(innerW, customItems.Count * rowH + 8),
                DrawRowDividers = true,
                DividerLeftInset = 44,
            };

            int k = 4;
            foreach (var item in customItems)
            {
                var row = CreatePluginRowControl(item, innerW, k);
                customCard.Controls.Add(row);
                k += rowH;
            }
            listScroll.Controls.Add(customCard);
        }

        _contentHost.Controls.Add(listScroll);
    }

    // ==================== LIVE DSH PLUGIN HUB VIEW (api.dsh-plugin.org) ====================
    private void BuildDshPluginHubView(int startY)
    {
        int y = startY;
        var p = AppleTheme.Current;

        // Search & Filter Card
        var filterCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, 46),
            DrawRowDividers = false,
        };

        var inputHost = new Panel
        {
            Location = new Point(12, 8),
            Size = new Size(CardWidth - 440, 30),
            BackColor = p.IsDark ? Color.FromArgb(30, 30, 34) : Color.FromArgb(242, 242, 247),
        };
        inputHost.Paint += (_, e) =>
        {
            using var pen = new Pen(p.CardBorder, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, inputHost.Width - 1, inputHost.Height - 1);
        };

        _hubSearchBox = new TextBox
        {
            BorderStyle = BorderStyle.None,
            Location = new Point(10, 6),
            Size = new Size(inputHost.Width - 20, 20),
            Font = AppleTheme.MakeFont(8.7f),
            BackColor = inputHost.BackColor,
            ForeColor = p.TextPrimary,
            Text = _pluginHubQuery,
            PlaceholderText = "Search 7,900+ DSH Plugin Hub addons (theme, memory, sidebar, mcp, git, voice…)",
        };
        _hubSearchBox.KeyDown += (_, ke) =>
        {
            if (ke.KeyCode == Keys.Enter)
            {
                ke.SuppressKeyPress = true;
                _pluginHubQuery = _hubSearchBox.Text.Trim();
                RebuildActiveMainTab();
            }
        };
        inputHost.Controls.Add(_hubSearchBox);
        filterCard.Controls.Add(inputHost);

        var pillCat = new AppleOptionPill
        {
            LabelPrefix = "Cat",
            SelectedValue = _pluginHubCategory,
            Options =
            [
                ("all", "All"),
                ("interface", "Interface"),
                ("tools", "Tools"),
                ("agent", "Agent"),
                ("workflow", "Workflow"),
                ("memory", "Memory"),
                ("model", "Model"),
                ("session", "Session"),
                ("dev", "Dev"),
                ("integration", "Integration"),
                ("knowledge", "Knowledge"),
                ("fun", "Fun"),
            ],
            Location = new Point(inputHost.Right + 8, 11),
            Enabled = !_isBusy,
        };
        pillCat.ValueSelected += (_, val) =>
        {
            _pluginHubQuery = _hubSearchBox?.Text.Trim() ?? _pluginHubQuery;
            _pluginHubCategory = val;
            RebuildActiveMainTab();
        };
        filterCard.Controls.Add(pillCat);

        var btnVerified = new AppleButton
        {
            Text = _pluginHubVerifiedOnly ? "✓ Verified" : "Verified",
            Variant = _pluginHubVerifiedOnly ? AppleButtonVariant.Success : AppleButtonVariant.Secondary,
            CornerRadius = 7f,
            FontSizePt = 7.8f,
            Size = new Size(74, 26),
            Location = new Point(pillCat.Right + 6, 10),
            Enabled = !_isBusy,
        };
        btnVerified.Click += (_, _) =>
        {
            _pluginHubQuery = _hubSearchBox?.Text.Trim() ?? _pluginHubQuery;
            _pluginHubVerifiedOnly = !_pluginHubVerifiedOnly;
            RebuildActiveMainTab();
        };
        filterCard.Controls.Add(btnVerified);

        var btnEnglish = new AppleButton
        {
            Text = _pluginHubEnglishOnly ? "✓ EN Only" : "All Lang",
            Variant = _pluginHubEnglishOnly ? AppleButtonVariant.Success : AppleButtonVariant.Secondary,
            CornerRadius = 7f,
            FontSizePt = 7.7f,
            Size = new Size(76, 26),
            Location = new Point(btnVerified.Right + 6, 10),
            Enabled = !_isBusy,
        };
        btnEnglish.Click += (_, _) =>
        {
            _pluginHubQuery = _hubSearchBox?.Text.Trim() ?? _pluginHubQuery;
            _pluginHubEnglishOnly = !_pluginHubEnglishOnly;
            RebuildActiveMainTab();
        };
        filterCard.Controls.Add(btnEnglish);

        var btnGo = new AppleButton
        {
            Text = "Search",
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 7f,
            FontSizePt = 8.0f,
            Size = new Size(64, 26),
            Location = new Point(CardWidth - 76, 10),
            Enabled = !_isBusy && !_pluginHubLoading,
        };
        btnGo.Click += (_, _) =>
        {
            _pluginHubQuery = _hubSearchBox?.Text.Trim() ?? "";
            RebuildActiveMainTab();
        };
        filterCard.Controls.Add(btnGo);

        _contentHost.Controls.Add(filterCard);
        y = filterCard.Bottom + 8;

        // Scrollable Hub Results
        var scroll = new ScrollableContentPanel
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, _contentHost.Height - y),
            AutoScroll = true,
            BackColor = p.WindowBackground,
        };

        if (_pluginHubLoading)
        {
            var loadingCard = new AppleCardPanel { Location = new Point(0, 0), Size = new Size(CardWidth, 84), DrawRowDividers = false };
            loadingCard.Controls.Add(new Label
            {
                Text = "Loading live DSH Plugin Hub catalog from api.dsh-plugin.org…",
                Location = new Point(18, 28),
                Size = new Size(CardWidth - 36, 28),
                Font = AppleTheme.MakeFont(9.0f, FontStyle.Bold),
                ForeColor = p.TextSecondary,
                BackColor = Color.Transparent,
            });
            scroll.Controls.Add(loadingCard);
            _contentHost.Controls.Add(scroll);
            return;
        }

        if (!_pluginHubLoaded || _pluginHubEntries.Count == 0)
        {
            var emptyCard = new AppleCardPanel { Location = new Point(0, 0), Size = new Size(CardWidth, 88), DrawRowDividers = false };
            emptyCard.Controls.Add(new Label
            {
                Text = "DSH Plugin Hub catalog not loaded yet. Click '↻ Refresh Hub' below to fetch the live community catalog.",
                Location = new Point(18, 26),
                Size = new Size(CardWidth - 150, 32),
                Font = AppleTheme.MakeFont(8.6f),
                ForeColor = p.TextSecondary,
                BackColor = Color.Transparent,
            });
            var btnRetry = new AppleButton
            {
                Text = "Load Hub Now",
                Variant = AppleButtonVariant.Primary,
                Size = new Size(112, 28),
                Location = new Point(CardWidth - 128, 30),
            };
            btnRetry.Click += async (_, _) => await EnsurePluginHubLoadedAsync(forceRefresh: true);
            emptyCard.Controls.Add(btnRetry);
            scroll.Controls.Add(emptyCard);
            _contentHost.Controls.Add(scroll);
            return;
        }

        var filtered = DshPluginService.FilterPluginHub(_pluginHubEntries, _pluginHubQuery, _pluginHubCategory, _pluginHubVerifiedOnly, _pluginHubEnglishOnly, maxResults: 50);
        const int rowH = 58;
        int estH = 24 + Math.Max(1, filtered.Count) * rowH + 16;
        int innerW = InnerWidthFor(scroll, estH);

        var lblCount = CreateSectionLabel(
            $"SHOWING TOP {filtered.Count} OF {_pluginHubEntries.Count:N0} DSH PLUGIN HUB ADDONS (SORTED BY VERIFIED + GITHUB STARS)",
            640);
        lblCount.Location = new Point(6, 0);
        scroll.Controls.Add(lblCount);

        var hubCard = new AppleCardPanel
        {
            Location = new Point(0, 20),
            Size = new Size(innerW, filtered.Count > 0 ? filtered.Count * rowH + 8 : 72),
            DrawRowDividers = true,
            DividerLeftInset = 14,
        };

        if (filtered.Count == 0)
        {
            hubCard.Controls.Add(new Label
            {
                Text = $"No DSH Hub plugins matched \"{_pluginHubQuery}\" in category '{_pluginHubCategory}'. Try clearing filters.",
                Location = new Point(16, 22),
                Size = new Size(innerW - 32, 28),
                Font = AppleTheme.MakeFont(8.5f),
                ForeColor = p.TextSecondary,
                BackColor = Color.Transparent,
            });
        }
        else
        {
            var installedPkgs = new HashSet<string>(
                _dshSnap.Plugins.Where(x => x.IsInstalled).Select(x => x.PackageName),
                StringComparer.OrdinalIgnoreCase);

            int ry = 4;
            foreach (var entry in filtered)
            {
                var captured = entry;
                bool isInstalled = installedPkgs.Contains(entry.EffectivePackageKey) || installedPkgs.Contains(entry.Slug);
                string starsStr = entry.Stars >= 1000 ? $"★ {entry.Stars / 1000.0:0.#}k" : $"★ {entry.Stars}";
                string meta = $"by {entry.Author}  •  {entry.Category}  •  {starsStr}{(string.IsNullOrWhiteSpace(entry.Version) ? "" : $"  •  {entry.Version}")}";

                var row = new AppleHubItemRow
                {
                    Location = new Point(0, ry),
                    Size = new Size(innerW, rowH),
                    Title = entry.Name,
                    MetaTag = meta,
                    Subtitle = string.IsNullOrWhiteSpace(entry.Description) ? entry.InstallSpec : entry.Description,
                    BadgeText = isInstalled ? "Installed" : (entry.Verified ? "Verified" : entry.Category),
                    BadgeTone = isInstalled ? AppleBadgeTone.Green : (entry.Verified ? AppleBadgeTone.Blue : AppleBadgeTone.Neutral),
                    ShowBadgeDot = isInstalled || entry.Verified,
                };
                row.ConfigureActions(
                    primaryText: isInstalled ? "Reinstall" : "Install",
                    primaryVariant: isInstalled ? AppleButtonVariant.Secondary : AppleButtonVariant.Success,
                    primaryEnabled: !_isBusy && _dshSnap.IsDshInstalled);
                row.PrimaryClicked += async (_, _) => await InstallHubPluginWithUiAsync(captured);
                row.RowClicked += (_, _) => ShowPluginHubDetails(captured, isInstalled, row);
                hubCard.Controls.Add(row);
                ry += rowH;
            }
        }

        scroll.Controls.Add(hubCard);
        _contentHost.Controls.Add(scroll);
    }

    private async Task EnsurePluginHubLoadedAsync(bool forceRefresh)
    {
        if (_pluginHubLoading) return;
        if (!RequireOnline("DSH Plugin Hub")) return;
        _pluginHubLoading = true;
        if (_mainTabs.SelectedIndex == 1 && _pluginsSubTabIndex == 1)
            RebuildActiveMainTab();
        _statusBanner.ShowMessage("Fetching live DSH Plugin Hub catalog (api.dsh-plugin.org)…", AppleBadgeTone.Blue);

        try
        {
            var (ok, entries, err) = await _dshService.FetchPluginHubCatalogAsync(forceRefresh, AppendLog);
            if (ok)
            {
                _pluginHubEntries = entries;
                _pluginHubLoaded = true;
                _statusBanner.ShowMessage(
                    string.IsNullOrEmpty(err)
                        ? $"DSH Plugin Hub ready — {entries.Count:N0} community plugins indexed!"
                        : $"DSH Plugin Hub loaded ({entries.Count:N0} cached) — {err}",
                    AppleBadgeTone.Green);
            }
            else
            {
                _statusBanner.ShowMessage(err ?? "Could not fetch DSH Plugin Hub catalog.", AppleBadgeTone.Red);
            }
        }
        finally
        {
            _pluginHubLoading = false;
            if (_mainTabs.SelectedIndex == 1) RebuildActiveMainTab();
        }
    }

    private async Task InstallHubPluginWithUiAsync(PluginHubCatalogEntry entry)
    {
        if (_isBusy) return;
        if (!RequireOnline("Plugin install")) return;
        if (!InstallSafety.EnsureAccepted(this)) return;
        if (!ConfirmApplyAndRestart(
            "Install Plugin from DSH Hub",
            [$"Install '{entry.Name}' ({entry.InstallSpec}) into profile '{_dshSnap.ActiveProfile}' (English default + non-English cleanup)"],
            affectsStrata: false,
            affectsDsh: true,
            confirmButtonText: "Install & Restart"))
            return;

        SetBusy(true, $"Installing '{entry.Name}' from DSH Plugin Hub into '{_dshSnap.ActiveProfile}'…", indeterminate: true);
        try
        {
            bool wasRunning = AppInstallerService.IsProcessRunning("DeepSeek Harness");
            var res = await _dshService.InstallHubPluginAsync(entry, _dshSnap, AppendLog);
            if (res.Success && wasRunning)
            {
                await _appInstaller.LaunchOrRestartDshAsync(_appsSnap);
                _dshNeedsRestart = false;
            }
            else if (res.Success) _dshNeedsRestart = true;
            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void RunEnglishCleanupNow()
    {
        var (files, bytes, patched) = DshPluginService.EnforceEnglishAndCleanNonEnglishFiles(_dshSnap.ProfileDir, AppendLog);
        double mb = bytes / (1024.0 * 1024.0);
        _statusBanner.ShowMessage(
            files > 0 || patched > 0
                ? $"English Cleanup complete — removed {files} non-English file(s) ({mb:0.2} MB freed), patched {patched} default(s) to English!"
                : "All installed DSH plugins are already English-only & clean!",
            AppleBadgeTone.Green);
    }

    private ApplePluginRow CreatePluginRowControl(DshPluginItemState item, int width, int top)
    {
        var captured = item;
        string sub = item.Description;
        if (!string.IsNullOrEmpty(item.CompatNote))
            sub = $"{item.CompatNote}  •  {sub}";
        else if (item.Kind == DshPluginKind.DshBundleWithSkill && item.IsInstalled)
            sub = $"{(item.SkillInstalled ? "Skill + Plugin Active" : "Plugin Active")}  •  {sub}";
        else if (!string.IsNullOrEmpty(item.LocalArchivePath))
            sub = $"Local Pack Ready  •  {sub}";

        string badge;
        AppleBadgeTone tone;
        bool dot = false;

        bool hasPendingToggle = _pendingPluginToggles.TryGetValue(item.PackageName, out bool pendingVal);
        bool effectiveEnabled = hasPendingToggle ? pendingVal : item.IsEnabled;

        if (item.IsHostIncompatible && !string.IsNullOrWhiteSpace(item.IncompatibleReason))
            sub = $"{item.IncompatibleReason}  •  {sub}";

        if (item.IsInstalled)
        {
            string verStr = !string.IsNullOrEmpty(item.InstalledVersion) ? $"v{item.InstalledVersion}" : "Installed";
            if (hasPendingToggle)
            {
                badge = pendingVal ? "Pending On" : "Pending Off";
                tone = AppleBadgeTone.Orange;
                dot = true;
            }
            else if (item.IsHostIncompatible)
            {
                badge = $"DSH Compat {verStr}";
                tone = AppleBadgeTone.Orange;
                dot = true;
            }
            else if (item.Kind == DshPluginKind.NativeFastsh)
            {
                badge = item.IsEnabled ? $"Active {verStr}" : verStr;
                tone = item.IsEnabled ? AppleBadgeTone.Green : AppleBadgeTone.Blue;
                dot = item.IsEnabled;
            }
            else if (_outdatedPluginUpdates.TryGetValue(item.PackageName, out var newerVer))
            {
                badge = $"{verStr} → v{newerVer}";
                tone = AppleBadgeTone.Blue;
                dot = true;
            }
            else if (item.IsEnabled)
            {
                badge = $"Active {verStr}";
                tone = AppleBadgeTone.Green;
                dot = true;
            }
            else
            {
                badge = $"Disabled {verStr}";
                tone = AppleBadgeTone.Orange;
            }
        }
        else
        {
            badge = item.Category;
            tone = AppleBadgeTone.Neutral;
        }

        var row = new ApplePluginRow
        {
            Location = new Point(0, top),
            Size = new Size(width, 56),
            Title = item.DisplayName,
            Subtitle = sub,
            BadgeText = badge,
            BadgeTone = tone,
            ShowBadgeDot = dot,
        };
        row.SetSelectedSilent(_selectedPluginPackages.Contains(item.PackageName));
        row.ConfigureControls(
            showToggle: item.IsInstalled && item.Kind != DshPluginKind.NativeFastsh,
            toggleOn: effectiveEnabled,
            actionText: item.IsInstalled ? "Remove" : "Install",
            actionVariant: item.IsInstalled ? AppleButtonVariant.Danger : AppleButtonVariant.Secondary,
            busy: _isBusy || !_dshSnap.IsDshInstalled);

        row.SelectedChanged += (_, _) =>
        {
            if (row.Selected) _selectedPluginPackages.Add(captured.PackageName);
            else _selectedPluginPackages.Remove(captured.PackageName);
            if (!_isBusy) RebuildActiveMainTab();
        };

        row.EnabledToggled += (_, isOn) =>
        {
            if (_suppressEvents || _isBusy) return;
            // Stage toggle in memory — never writes package.json or restarts DSH until Apply & Save!
            if (isOn == captured.IsEnabled)
                _pendingPluginToggles.Remove(captured.PackageName);
            else
                _pendingPluginToggles[captured.PackageName] = isOn;

            RebuildActiveMainTab();
            UpdateBottomBar();
            ShowDefaultBannerForActiveTab();
        };

        row.ActionClicked += async (_, _) =>
        {
            if (_isBusy) return;
            if (captured.IsInstalled)
                await RemoveSinglePluginAsync(captured);
            else
                await InstallSinglePluginAsync(captured);
        };

        row.RowClicked += (_, _) => ShowStarterPluginDetails(captured, row);

        return row;
    }

    // ==================== PLUGIN INSTALLER ACTIONS ====================
    private async Task InstallSinglePluginAsync(DshPluginItemState item)
    {
        if (_isBusy) return;
        if (!RequireOnline("Plugin install")) return;
        if (!InstallSafety.EnsureAccepted(this)) return;
        if (!ConfirmApplyAndRestart(
            "Install Plugin",
            [$"Install & enable {item.DisplayName} in profile '{_dshSnap.ActiveProfile}' (English default)"],
            affectsStrata: false,
            affectsDsh: true,
            confirmButtonText: "Install & Restart"))
            return;

        SetBusy(true, $"Installing {item.DisplayName} into '{_dshSnap.ActiveProfile}'…", indeterminate: true);
        try
        {
            bool wasRunning = AppInstallerService.IsProcessRunning("DeepSeek Harness");
            var res = await _dshService.InstallStarterPluginAsync(item, _dshSnap, _prefs.PluginInstallSource, AppendLog);
            if (res.Success && wasRunning)
            {
                await _appInstaller.LaunchOrRestartDshAsync(_appsSnap);
                _dshNeedsRestart = false;
            }
            else if (res.Success) _dshNeedsRestart = true;
            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task RemoveSinglePluginAsync(DshPluginItemState item)
    {
        if (_isBusy) return;
        if (!ConfirmApplyAndRestart(
            "Remove Plugin",
            [$"Uninstall {item.DisplayName} from profile '{_dshSnap.ActiveProfile}'"],
            affectsStrata: false,
            affectsDsh: true,
            confirmButtonText: "Remove & Restart"))
            return;

        SetBusy(true, $"Removing {item.DisplayName} from '{_dshSnap.ActiveProfile}'…", indeterminate: true);
        try
        {
            bool wasRunning = AppInstallerService.IsProcessRunning("DeepSeek Harness");
            var res = await _dshService.RemovePluginAsync(item, _dshSnap, AppendLog);
            if (res.Success && wasRunning)
            {
                await _appInstaller.LaunchOrRestartDshAsync(_appsSnap);
                _dshNeedsRestart = false;
            }
            else if (res.Success) _dshNeedsRestart = true;
            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task InstallAllStarterPluginsAsync()
    {
        var items = _dshSnap.Plugins.Where(p => !p.IsCustomThirdParty).ToList();
        await BatchInstallPluginsAsync(items, onlyMissing: false);
    }

    private async Task InstallSelectedStarterPluginsAsync()
    {
        var items = _dshSnap.Plugins.Where(p => !p.IsCustomThirdParty && _selectedPluginPackages.Contains(p.PackageName)).ToList();
        await BatchInstallPluginsAsync(items, onlyMissing: false);
    }

    private async Task BatchInstallPluginsAsync(List<DshPluginItemState> targets, bool onlyMissing)
    {
        if (_isBusy || targets.Count == 0) return;

        var queue = onlyMissing ? targets.Where(t => !t.IsInstalled).ToList() : targets;
        if (queue.Count == 0)
        {
            _statusBanner.ShowMessage("All selected Starter Pack plugins are already installed!", AppleBadgeTone.Green);
            return;
        }

        if (!RequireOnline("Plugin install")) return;
        if (!InstallSafety.EnsureAccepted(this)) return;

        if (!ConfirmApplyAndRestart(
            "Install Starter Pack Plugins",
            [$"Install {queue.Count} DeepSeek Harness plugin{(queue.Count == 1 ? "" : "s")} into '{_dshSnap.ActiveProfile}' (English default + remove non-English files)"],
            affectsStrata: false,
            affectsDsh: true,
            confirmButtonText: "Install & Restart"))
            return;

        bool wasRunning = AppInstallerService.IsProcessRunning("DeepSeek Harness");
        SetBusy(true, $"Installing {queue.Count} DeepSeek Harness plugin{(queue.Count == 1 ? "" : "s")}…", progressPct: 2f);
        int ok = 0;
        int failed = 0;
        string? firstErr = null;

        try
        {
            for (int i = 0; i < queue.Count; i++)
            {
                var item = queue[i];
                float pct = (i + 0.2f) / queue.Count * 100f;
                UpdateProgressSafe(pct, $"Installing ({i + 1}/{queue.Count}): {item.DisplayName}…");
                var res = await _dshService.InstallStarterPluginAsync(item, _dshSnap, _prefs.PluginInstallSource, AppendLog);
                if (res.Success) ok++;
                else { failed++; firstErr ??= $"{item.DisplayName}: {res.Message}"; }
            }

            if (ok > 0 && wasRunning)
            {
                await _appInstaller.LaunchOrRestartDshAsync(_appsSnap);
                _dshNeedsRestart = false;
            }
            else
            {
                _dshNeedsRestart = ok > 0;
            }
            UpdateProgressSafe(100f, "Batch plugin installation complete.");
            RefreshAllState(showToast: false, allowAutoSelect: false);

            if (failed == 0)
            {
                _statusBanner.ShowMessage(
                    $"Successfully installed & enabled {ok} DeepSeek Harness plugin{(ok == 1 ? "" : "s")}! Restart DeepSeek Harness to load.",
                    AppleBadgeTone.Green);
            }
            else
            {
                _statusBanner.ShowMessage(
                    $"Installed {ok}/{queue.Count} plugins ({failed} failed: {firstErr}).",
                    AppleBadgeTone.Orange);
            }
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task BrowseAndInjectPluginArchiveAsync()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Select DeepSeek Harness Plugin Archive (.zip or .tgz)",
            Filter = "Plugin Archives (*.zip;*.tgz)|*.zip;*.tgz|All Files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = true,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        foreach (var file in dlg.FileNames)
            await InjectCustomPluginWithUiAsync(file);
    }

    private async Task InjectCustomPluginWithUiAsync(string specOrPath)
    {
        if (_isBusy) return;
        bool isLocal = File.Exists(specOrPath) || Directory.Exists(specOrPath);
        if (!isLocal && !RequireOnline("npm/GitHub plugin download")) return;
        if (!InstallSafety.EnsureAccepted(this)) return;
        if (!ConfirmApplyAndRestart(
            "Inject Custom DSH Plugin",
            [$"Inject '{Path.GetFileName(specOrPath)}' into profile '{_dshSnap.ActiveProfile}' (English default)"],
            affectsStrata: false,
            affectsDsh: true,
            confirmButtonText: "Inject & Restart"))
            return;

        SetBusy(true, $"Injecting {Path.GetFileName(specOrPath)} into '{_dshSnap.ActiveProfile}'…", indeterminate: true);
        try
        {
            bool wasRunning = AppInstallerService.IsProcessRunning("DeepSeek Harness");
            var res = await _dshService.InjectCustomPluginAsync(specOrPath, _dshSnap, AppendLog);
            if (res.Success)
            {
                if (wasRunning)
                {
                    await _appInstaller.LaunchOrRestartDshAsync(_appsSnap);
                    _dshNeedsRestart = false;
                }
                else _dshNeedsRestart = true;
                if (_customPluginInput is { IsDisposed: false })
                    _customPluginInput.Text = "";
            }
            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }

    // ==================== INLINE STORE-STYLE DETAIL CARDS ====================
    private void ShowPluginHubDetails(PluginHubCatalogEntry entry, bool isInstalled, Control anchor)
    {
        var facts = new List<(string, string)>
        {
            ("Author", string.IsNullOrWhiteSpace(entry.Author) ? "unknown" : entry.Author),
            ("Category", entry.Category),
            ("Install", entry.InstallSpec),
        };
        if (!string.IsNullOrWhiteSpace(entry.Version)) facts.Add(("Version", entry.Version));
        if (entry.Stars > 0) facts.Add(("GitHub stars", $"{entry.Stars:N0}"));
        if (!string.IsNullOrWhiteSpace(entry.Repo)) facts.Add(("Repository", entry.Repo));

        var tags = entry.Tags.Concat(entry.Features)
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(6)
            .ToList();

        string description = string.IsNullOrWhiteSpace(entry.Description)
            ? "The author did not provide a description for this plugin."
            : entry.Description;

        ToggleInlineDetail($"hubplugin:{entry.Name}|{entry.InstallSpec}", anchor, width =>
        {
            var panel = new InlineStoreDetail(
                width,
                entry.Name,
                $"by {entry.Author}  •  {entry.Category}",
                description,
                facts,
                tags,
                isInstalled ? "Reinstall plugin" : "Install plugin",
                primaryEnabled: !_isBusy && _dshSnap.IsDshInstalled,
                primaryNote: "Installs into the active DeepSeek Harness profile, then restarts DSH. English default is enforced.");
            panel.PrimaryClicked += (_, _) =>
            {
                CollapseInlineDetail();
                _ = InstallHubPluginWithUiAsync(entry);
            };
            panel.Dismissed += (_, _) => CollapseInlineDetail();
            return panel;
        });
    }

    private void ShowStarterPluginDetails(DshPluginItemState item, Control anchor)
    {
        var facts = new List<(string, string)>
        {
            ("Category", item.Category),
            ("Package", item.PackageName),
            ("Type", item.Kind == DshPluginKind.NativeFastsh ? "Native accelerator + MCP" : "DeepSeek Harness bundle"),
        };
        if (item.IsInstalled) facts.Add(("Status", item.IsEnabled ? "Installed & enabled" : "Installed & disabled"));
        if (!string.IsNullOrWhiteSpace(item.InstalledVersion)) facts.Add(("Version", item.InstalledVersion));
        if (!string.IsNullOrWhiteSpace(item.RequiredDshRange))
            facts.Add(("DSH Support", item.IsHostIncompatible ? $"{item.IncompatibleReason}" : $"Compatible ({item.RequiredDshRange})"));
        if (!string.IsNullOrWhiteSpace(item.RecommendedSpec)) facts.Add(("Source", item.RecommendedSpec));

        bool isLimeTheme = item.PackageName.Equals("dsh-lime-style", StringComparison.OrdinalIgnoreCase);
        ToggleInlineDetail($"starter:{item.PackageName}", anchor, width =>
        {
            var panel = new InlineStoreDetail(
                width,
                item.DisplayName,
                $"Starter Pack  •  {item.Category}",
                string.IsNullOrWhiteSpace(item.Description) ? "No description provided." : item.Description,
                facts,
                item.IsInstalled ? ["installed"] : ["not installed"],
                item.IsInstalled
                    ? (isLimeTheme ? "Customize Theme" : "⬆ Update to Latest")
                    : "Install plugin",
                primaryEnabled: !_isBusy && _dshSnap.IsDshInstalled && (!item.IsInstalled || isLimeTheme || NetworkGuard.IsOnline),
                primaryNote: item.IsInstalled
                    ? (isLimeTheme
                        ? "Customize accent palette, wordmark text, or custom logo on standalone dsh-lime-style."
                        : "Updates this plugin to the latest release and keeps English-only files.")
                    : "Installs this Starter Pack plugin into your DeepSeek Harness profile.");
            panel.PrimaryClicked += (_, _) =>
            {
                CollapseInlineDetail();
                if (item.IsInstalled && isLimeTheme)
                    OpenLimeThemeCustomizer();
                else if (item.IsInstalled)
                    _ = UpdateSinglePluginAsync(item);
                else
                    _ = InstallSinglePluginAsync(item);
            };
            panel.Dismissed += (_, _) => CollapseInlineDetail();
            return panel;
        });
    }

    private void OpenLimeThemeCustomizer()
    {
        using var dlg = new LimeThemeCustomizerDialog();
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var res = LimeThemeCustomizerService.ApplyCustomization(_dshSnap.ProfileDir, dlg.SelectedAccent, dlg.CustomWordmark, dlg.CustomLogoPath);
        if (res.Success) _dshNeedsRestart = true;
        UpdateBottomBar();
        _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
    }

    private void OpenCreateDshProfileDialog()
    {
        using var dlg = new NewDshProfileDialog(_dshSnap.ActiveProfile);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var res = ProfileBundleService.CreateOrCloneDshProfile(dlg.ProfileName, dlg.CloneFromProfile);
        if (res.Success)
        {
            _prefs.PreferredDshProfile = dlg.ProfileName.Trim().ToLowerInvariant();
            UserPrefsService.Save(_prefs);
            RefreshAllState(showToast: false, allowAutoSelect: false);
        }
        _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
    }

    private async Task UpdateSinglePluginAsync(DshPluginItemState item)
    {
        if (_isBusy) return;
        if (!RequireOnline($"Update {item.DisplayName}")) return;

        bool confirmed = ConfirmApplyAndRestart(
            $"Update {item.DisplayName}?",
            [
                $"Updates {item.DisplayName} ({item.PackageName}) to its latest release.",
                "Non-English files are automatically cleaned after updating.",
                "DeepSeek Harness Desktop will close cleanly if running.",
            ],
            affectsStrata: false,
            affectsDsh: AppInstallerService.IsProcessRunning("DeepSeek Harness"),
            confirmButtonText: "Update Plugin");
        if (!confirmed) return;

        SetBusy(true, $"Updating {item.DisplayName}…", indeterminate: true);
        try
        {
            var res = await _dshService.UpdatePluginAsync(item, _dshSnap, AppendLog);
            if (res.Success) _dshNeedsRestart = true;
            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task UpdateAllInstalledPluginsAsync()
    {
        if (_isBusy) return;
        if (!RequireOnline("Update all plugins")) return;

        var targets = _dshSnap.Plugins.Where(p => p.IsInstalled).ToList();
        if (targets.Count == 0)
        {
            _statusBanner.ShowMessage("No installed plugins to update yet.", AppleBadgeTone.Blue);
            return;
        }

        bool confirmed = ConfirmApplyAndRestart(
            $"Update All {targets.Count} Installed Plugins?",
            [
                $"Updates {targets.Count} installed plugin(s) in profile '{_dshSnap.ActiveProfile}' to their latest releases.",
                "Preserves each plugin's enabled/disabled state and keeps English-only files.",
                "DeepSeek Harness Desktop will close cleanly if running.",
            ],
            affectsStrata: false,
            affectsDsh: AppInstallerService.IsProcessRunning("DeepSeek Harness"),
            confirmButtonText: $"Update All ({targets.Count})");
        if (!confirmed) return;

        SetBusy(true, $"Updating {targets.Count} installed plugins…", progressPct: 2f);
        try
        {
            int ok = 0, fail = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                var pl = targets[i];
                float pct = 5f + (90f * i / Math.Max(1, targets.Count));
                UpdateProgressSafe(pct, $"Updating {pl.DisplayName} ({i + 1}/{targets.Count})…");
                var res = await _dshService.UpdatePluginAsync(pl, _dshSnap, AppendLog);
                if (res.Success) ok++; else fail++;
            }

            if (ok > 0) _dshNeedsRestart = true;
            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage(
                fail == 0
                    ? $"Updated all {ok} installed plugin(s) to latest!"
                    : $"Updated {ok} plugin(s), {fail} failed — see Hardware & Logs for details.",
                fail == 0 ? AppleBadgeTone.Green : AppleBadgeTone.Orange);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task LaunchOrRestartDshDesktopAsync()
    {
        if (_isBusy) return;
        SetBusy(true, _appsSnap.DshRunning ? "Restarting DeepSeek Harness…" : "Launching DeepSeek Harness…", indeterminate: true);
        try
        {
            var res = await _appInstaller.LaunchOrRestartDshAsync(_appsSnap);
            if (res.Success) _dshNeedsRestart = false;
            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }
}
