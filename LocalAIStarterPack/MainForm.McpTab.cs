using System.Drawing.Text;
using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    // ==================== TAB 3: MCP SERVERS & DISCOVER HUB FOR DEEPSEEK HARNESS ====================
    private void BuildMcpTab()
    {
        int y = 0;

        var btnAddCustom = new AppleButton
        {
            Text = "+ Custom MCP",
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 8.5f,
            FontSizePt = 8.2f,
            Size = new Size(116, 32),
            Location = new Point(CardWidth - 116, 11),
            Enabled = !_isBusy,
        };
        btnAddCustom.Click += (_, _) => OpenMcpEditorDialog(existing: null);

        var btnImport = new AppleButton
        {
            Text = "↓ Import from PC",
            Variant = AppleButtonVariant.Success,
            CornerRadius = 8.5f,
            FontSizePt = 8.0f,
            Size = new Size(134, 32),
            Location = new Point(btnAddCustom.Left - 142, 11),
            Enabled = !_isBusy,
        };
        btnImport.Click += (_, _) => ImportMcpsFromOtherClients();

        int pendingMcp = _pendingMcpUpserts.Count + _pendingMcpRemovals.Count;
        string subText = pendingMcp > 0
            ? $"{_mcpSnap.ActiveCount} active  •  {pendingMcp} staged change{(pendingMcp == 1 ? "" : "s")} — press Apply & Save"
            : $"{_mcpSnap.ActiveCount} active  •  Auto-installs Node/npx & uv/uvx on Apply & Save";

        var pageHeader = new StudioPageHeaderControl
        {
            Location = new Point(0, y),
            Size = new Size(Math.Max(140, btnImport.Left - 12), 56),
            Title = LocalizationService.T("header.mcp", "MCP Servers"),
            Subtitle = subText,
        };
        _contentHost.Controls.Add(pageHeader);
        _contentHost.Controls.Add(btnImport);
        _contentHost.Controls.Add(btnAddCustom);
        y += 60;

        var safetyLabel = CreateSafetyLabel();
        safetyLabel.Location = new Point(2, y);
        safetyLabel.Size = new Size(CardWidth - 4, 17);
        _contentHost.Controls.Add(safetyLabel);
        y += 19;

        // 2. Sub-tab switcher: Installed & Studio MCPs vs Discover (MCP Hub) — mirrors Skills Hub
        var subTabs = new AppleSegmentedControl
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, 30),
            Items = [$"My servers ({_mcpSnap.ActiveCount} active)", "Browse MCP Hub"],
            SelectedIndex = _mcpSubTabIndex,
        };
        subTabs.SelectedIndexChanged += async (_, _) =>
        {
            _mcpSubTabIndex = subTabs.SelectedIndex;
            RebuildActiveMainTab();
            if (_mcpSubTabIndex == 1 && !_mcpHubLoaded && !_mcpHubLoading)
                await EnsureMcpHubLoadedAsync(forceRefresh: false);
        };
        _contentHost.Controls.Add(subTabs);
        y = subTabs.Bottom + 10;

        if (_mcpSubTabIndex == 0)
            BuildInstalledMcpView(y);
        else
            BuildDiscoverMcpView(y);
    }

    private void BuildInstalledMcpView(int startY)
    {
        var scroll = new ScrollableContentPanel
        {
            Location = new Point(0, startY),
            Size = new Size(CardWidth, _contentHost.Height - startY),
            AutoScroll = true,
            BackColor = AppleTheme.Current.WindowBackground,
        };

        var builtIns = _mcpSnap.Servers.Where(s => s.IsBuiltInPreset).ToList();
        var customs = _mcpSnap.Servers.Where(s => !s.IsBuiltInPreset).ToList();

        // Also surface any newly created / hub-staged MCPs not yet written to disk
        var existingNames = new HashSet<string>(_mcpSnap.Servers.Select(s => s.Config.ServerName), StringComparer.OrdinalIgnoreCase);
        foreach (var kv in _pendingMcpUpserts)
        {
            if (existingNames.Contains(kv.Key)) continue;
            customs.Add(new McpServerRowState
            {
                Config = kv.Value.Clone(),
                IsInDsh = false,
                IsBuiltInPreset = false,
                LocalDetectNote = "Staged from MCP Hub / Custom",
            });
        }

        const int rowH = 60;
        int estH = 24 + builtIns.Count * rowH + 14 + (customs.Count > 0 ? 28 + customs.Count * rowH + 14 : 0);
        int w = InnerWidthFor(scroll, estH);
        int cy = 0;

        var lblBuiltIn = CreateSectionLabel("STUDIO, GAME ENGINE & AI QUALITY SERVERS", w - 200);
        lblBuiltIn.Location = new Point(6, cy + 5);
        scroll.Controls.Add(lblBuiltIn);

        var btnEnableAllMcp = new AppleButton
        {
            Text = "✦ Enable All",
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 6.5f,
            FontSizePt = 7.8f,
            Size = new Size(92, 24),
            Location = new Point(w - 92, cy),
            Enabled = !_isBusy && (builtIns.Count + customs.Count) > 0,
        };
        btnEnableAllMcp.Click += (_, _) => StageAllMcpServers(enable: true);
        scroll.Controls.Add(btnEnableAllMcp);

        var btnDisableAllMcp = new AppleButton
        {
            Text = "Disable All",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 6.5f,
            FontSizePt = 7.8f,
            Size = new Size(80, 24),
            Location = new Point(btnEnableAllMcp.Left - 86, cy),
            Enabled = !_isBusy && (builtIns.Count + customs.Count) > 0,
        };
        btnDisableAllMcp.Click += (_, _) => StageAllMcpServers(enable: false);
        scroll.Controls.Add(btnDisableAllMcp);
        cy += 28;

        var builtInCard = new AppleCardPanel
        {
            Location = new Point(0, cy),
            Size = new Size(w, Math.Max(68, builtIns.Count * rowH + 8)),
            DrawRowDividers = true,
            DividerLeftInset = 56,
        };

        int ry = 4;
        foreach (var item in builtIns)
        {
            var row = CreateMcpRowControl(item, w, ry);
            row.Name = "item-" + item.Config.ServerName;
            builtInCard.Controls.Add(row);
            ry += rowH;
        }
        scroll.Controls.Add(builtInCard);
        cy = builtInCard.Bottom + 14;

        if (customs.Count > 0)
        {
            var lblCustom = CreateSectionLabel($"CUSTOM, HUB & IMPORTED MCP SERVERS ({customs.Count})", 440);
            lblCustom.Location = new Point(6, cy);
            scroll.Controls.Add(lblCustom);
            cy += 20;

            var customCard = new AppleCardPanel
            {
                Location = new Point(0, cy),
                Size = new Size(w, customs.Count * rowH + 8),
                DrawRowDividers = true,
                DividerLeftInset = 56,
            };

            int kry = 4;
            foreach (var item in customs)
            {
                var row = CreateMcpRowControl(item, w, kry);
                row.Name = "item-" + item.Config.ServerName;
                customCard.Controls.Add(row);
                kry += rowH;
            }
            scroll.Controls.Add(customCard);
        }

        _contentHost.Controls.Add(scroll);
    }

    private void StageAllMcpServers(bool enable)
    {
        if (_isBusy) return;
        int changed = 0;

        foreach (var item in _mcpSnap.Servers)
        {
            if (item.IsManagedByFastshBlock) continue;
            string key = item.Config.ServerName;
            var effectiveCfg = _pendingMcpUpserts.TryGetValue(key, out var staged) ? staged : item.Config;

            if (enable)
            {
                _pendingMcpRemovals.Remove(key);
                if (!item.IsInDsh)
                {
                    _pendingMcpUpserts[key] = effectiveCfg.Clone();
                    changed++;
                }
                else
                {
                    _pendingMcpUpserts.Remove(key);
                }
            }
            else
            {
                if (_pendingMcpUpserts.Remove(key)) changed++;
                if (item.IsInDsh)
                {
                    _pendingMcpRemovals[key] = (effectiveCfg.Clone(), true);
                    changed++;
                }
                else
                {
                    _pendingMcpRemovals.Remove(key);
                }
            }
        }

        if (!enable)
        {
            // Also clear any newly staged Hub/Custom MCPs that weren't yet on disk
            var diskKeys = new HashSet<string>(_mcpSnap.Servers.Select(s => s.Config.ServerName), StringComparer.OrdinalIgnoreCase);
            foreach (var extraKey in _pendingMcpUpserts.Keys.Where(k => !diskKeys.Contains(k)).ToList())
            {
                _pendingMcpUpserts.Remove(extraKey);
                changed++;
            }
        }

        RebuildActiveMainTab();
        UpdateBottomBar();
        _statusBanner.ShowMessage(
            changed > 0
                ? $"Staged {(enable ? "Enable All" : "Disable All")} for MCP servers — press Apply & Save to commit."
                : $"All toggleable MCP servers are already {(enable ? "enabled" : "disabled")}.",
            AppleBadgeTone.Blue);
    }

    private void BuildDiscoverMcpView(int startY)
    {
        var p = AppleTheme.Current;
        int y = startY;

        // Search bar card (identical UX to Skills Hub Discover)
        var searchCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, 46),
            DrawRowDividers = false,
        };

        var inputHost = new AppleRoundedInputPanel
        {
            Location = new Point(12, 8),
            Size = new Size(CardWidth - 224, 30),
            CornerRadius = 9f,
        };

        _mcpSearchBox = new TextBox
        {
            Location = new Point(11, 6),
            Size = new Size(inputHost.Width - 22, 20),
            Font = AppleTheme.MakeFont(8.8f),
            Text = _mcpSearchQuery,
            PlaceholderText = "Search MCP Hub (e.g. filesystem, github, git, sqlite, memory, browser, fetch)…",
        };
        _mcpSearchBox.KeyDown += (_, ke) =>
        {
            if (ke.KeyCode == Keys.Enter)
            {
                ke.SuppressKeyPress = true;
                _mcpSearchQuery = _mcpSearchBox.Text.Trim();
                RebuildActiveMainTab();
            }
        };
        inputHost.AttachTextBox(_mcpSearchBox);
        searchCard.Controls.Add(inputHost);

        var btnSearch = new AppleButton
        {
            Text = "Search",
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 7f,
            FontSizePt = 8.1f,
            Size = new Size(84, 28),
            Location = new Point(inputHost.Right + 8, 9),
            Enabled = !_isBusy && !_mcpHubLoading,
        };
        btnSearch.Click += (_, _) =>
        {
            _mcpSearchQuery = _mcpSearchBox?.Text.Trim() ?? "";
            RebuildActiveMainTab();
        };
        searchCard.Controls.Add(btnSearch);

        var btnRefreshHub = new AppleButton
        {
            Text = _mcpHubLoading ? "Loading…" : "↻ Refresh",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 7f,
            FontSizePt = 8.0f,
            Size = new Size(100, 28),
            Location = new Point(btnSearch.Right + 8, 9),
            Enabled = !_isBusy && !_mcpHubLoading,
        };
        btnRefreshHub.Click += async (_, _) => await EnsureMcpHubLoadedAsync(forceRefresh: true);
        searchCard.Controls.Add(btnRefreshHub);

        _contentHost.Controls.Add(searchCard);
        y = searchCard.Bottom + 8;

        // Quick topic chips row (mirrors Skills Hub)
        string[] quickTopics = ["Featured", "filesystem", "github", "git", "memory", "sqlite", "browser", "fetch", "time", "docs"];
        int qx = 0;
        foreach (var topic in quickTopics)
        {
            string capturedTopic = topic;
            bool active = (topic == "Featured" && string.IsNullOrWhiteSpace(_mcpSearchQuery)) ||
                          _mcpSearchQuery.Equals(topic, StringComparison.OrdinalIgnoreCase);
            int chipW = Math.Max(56, topic.Length * 7 + 22);
            if (qx + chipW > CardWidth) break;
            var chip = new AppleButton
            {
                Text = topic,
                Variant = active ? AppleButtonVariant.Success : AppleButtonVariant.Secondary,
                CornerRadius = 11f,
                FontSizePt = 7.7f,
                Size = new Size(chipW, 23),
                Location = new Point(qx, y),
                Enabled = !_isBusy && !_mcpHubLoading,
            };
            chip.Click += (_, _) =>
            {
                _mcpSearchQuery = capturedTopic == "Featured" ? "" : capturedTopic;
                RebuildActiveMainTab();
            };
            _contentHost.Controls.Add(chip);
            qx = chip.Right + 6;
        }
        y += 30;

        // Filter catalog
        var filtered = FilterMcpCatalog(_mcpHubEntries, _mcpSearchQuery);

        var scroll = new ScrollableContentPanel
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, _contentHost.Height - y),
            AutoScroll = true,
            BackColor = p.WindowBackground,
        };

        const int rowH = 58;
        int estH = Math.Max(1, filtered.Count) * rowH + 12;
        int w = InnerWidthFor(scroll, estH);

        var listCard = new AppleCardPanel
        {
            Location = new Point(0, 0),
            Size = new Size(w, filtered.Count > 0 ? filtered.Count * rowH + 8 : 68),
            DrawRowDividers = true,
            DividerLeftInset = 14,
        };

        if (filtered.Count == 0)
        {
            listCard.Controls.Add(new Label
            {
                Text = _mcpHubLoading
                    ? "Loading official Model Context Protocol server registry…"
                    : $"No MCP servers matched \"{_mcpSearchQuery}\". Try another keyword or click '+ Custom MCP'!",
                Location = new Point(16, 20),
                Size = new Size(w - 32, 28),
                Font = AppleTheme.MakeFont(8.5f),
                ForeColor = p.TextSecondary,
                BackColor = Color.Transparent,
            });
        }
        else
        {
            var activeNames = new HashSet<string>(
                _mcpSnap.Servers.Where(s => s.IsInDsh).Select(s => s.Config.ServerName),
                StringComparer.OrdinalIgnoreCase);

            int ry = 4;
            foreach (var entry in filtered)
            {
                var captured = entry;
                var previewCfg = McpHubService.ToServerConfig(entry);
                bool isStaged = _pendingMcpUpserts.ContainsKey(previewCfg.ServerName);
                bool isActive = activeNames.Contains(previewCfg.ServerName) && !_pendingMcpRemovals.ContainsKey(previewCfg.ServerName);

                string badgeText = isStaged
                    ? "Staged"
                    : (isActive ? "Active" : (entry.Source.Equals("Curated", StringComparison.OrdinalIgnoreCase) ? "Curated" : entry.RegistryType));
                AppleBadgeTone badgeTone = isStaged
                    ? AppleBadgeTone.Orange
                    : (isActive ? AppleBadgeTone.Green : AppleBadgeTone.Blue);

                var row = new AppleHubItemRow
                {
                    Location = new Point(0, ry),
                    Size = new Size(w, rowH),
                    Title = string.IsNullOrWhiteSpace(entry.Title) ? entry.Name : entry.Title,
                    MetaTag = entry.MetaLine,
                    Subtitle = string.IsNullOrWhiteSpace(entry.Description) ? entry.InstallSpec : entry.Description,
                    BadgeText = badgeText,
                    BadgeTone = badgeTone,
                    ShowBadgeDot = isStaged || isActive,
                };
                row.ConfigureActions(
                    primaryText: isStaged ? "Staged ✓" : (isActive ? "Update" : "+ Add"),
                    primaryVariant: isStaged ? AppleButtonVariant.Secondary : (isActive ? AppleButtonVariant.Secondary : AppleButtonVariant.Success),
                    primaryEnabled: !_isBusy && !isStaged);
                row.PrimaryClicked += (_, _) => StageMcpFromHub(McpHubService.ToServerConfig(captured), switchToInstalled: false);
                row.RowClicked += (_, _) => ShowHubMcpDetails(captured, isActive, isStaged, row);

                listCard.Controls.Add(row);
                ry += rowH;
            }
        }

        scroll.Controls.Add(listCard);
        _contentHost.Controls.Add(scroll);
    }

    private static List<McpCatalogEntry> FilterMcpCatalog(List<McpCatalogEntry> entries, string query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return entries.Take(80).ToList();

        string q = query.Trim();
        return entries.Where(e =>
                e.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                e.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                e.Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                e.Author.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                e.Identifier.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Take(80)
            .ToList();
    }

    private async Task EnsureMcpHubLoadedAsync(bool forceRefresh)
    {
        if (_mcpHubLoading) return;
        if (forceRefresh && !RequireOnline("MCP Hub refresh")) return;

        _mcpHubLoading = true;
        if (_mainTabs.SelectedIndex == 3 && _mcpSubTabIndex == 1)
            RebuildActiveMainTab();
        _statusBanner.ShowMessage("Loading official MCP Server Registry (registry.modelcontextprotocol.io)…", AppleBadgeTone.Blue);

        try
        {
            var (_, entries, note) = await _mcpHubService.FetchCatalogAsync(forceRefresh, AppendLog);
            _mcpHubEntries = entries;
            _mcpHubLoaded = true;
            _statusBanner.ShowMessage(
                note ?? $"Loaded {entries.Count} MCP servers — click any row for details or '+ Add' to stage.",
                note is null ? AppleBadgeTone.Green : AppleBadgeTone.Orange);
        }
        finally
        {
            _mcpHubLoading = false;
            if (_mainTabs.SelectedIndex == 3 && _mcpSubTabIndex == 1)
                RebuildActiveMainTab();
        }
    }

    private AppleMcpRow CreateMcpRowControl(McpServerRowState item, int width, int top)
    {
        var captured = item;
        string key = item.Config.ServerName;

        // Compute effective staged state without mutating disk!
        bool hasPendingUpsert = _pendingMcpUpserts.TryGetValue(key, out var stagedCfg);
        bool hasPendingRemoval = _pendingMcpRemovals.ContainsKey(key);
        var effectiveCfg = hasPendingUpsert ? stagedCfg! : item.Config;
        bool effectiveOn = hasPendingUpsert ? true : (hasPendingRemoval ? false : item.IsInDsh);

        var (glyph, color) = GetMcpVisualBadge(effectiveCfg);

        string sub = effectiveCfg.Description;
        if (_mcpTestResults.TryGetValue(key, out var testRes))
        {
            sub = $"{(testRes.Ok ? "✓ " : "✕ ")}{testRes.Message}";
        }
        else if (!string.IsNullOrWhiteSpace(item.LocalDetectNote))
            sub = $"{item.LocalDetectNote}  •  {sub}";
        else
            sub = $"{effectiveCfg.SummaryLine()}  •  {sub}";

        string badge;
        AppleBadgeTone tone;
        bool dot = false;

        if (hasPendingUpsert)
        {
            badge = item.IsInDsh ? "Pending Update" : "Pending On";
            tone = AppleBadgeTone.Orange;
            dot = true;
        }
        else if (hasPendingRemoval)
        {
            badge = "Pending Off";
            tone = AppleBadgeTone.Orange;
            dot = true;
        }
        else if (item.IsInDsh)
        {
            badge = item.IsManagedByFastshBlock ? "Active (fastsh)" : "Active in DSH";
            tone = AppleBadgeTone.Green;
            dot = true;
        }
        else if (item.IsSavedDisabled)
        {
            badge = "Saved (Off)";
            tone = AppleBadgeTone.Neutral;
        }
        else
        {
            badge = effectiveCfg.Category;
            tone = AppleBadgeTone.Neutral;
        }

        var row = new AppleMcpRow
        {
            Location = new Point(0, top),
            Size = new Size(width, 60),
            Glyph = glyph,
            GlyphColor = color,
            Title = effectiveCfg.DisplayName,
            Subtitle = sub,
            BadgeText = badge,
            BadgeTone = tone,
            ShowBadgeDot = dot,
        };

        bool canToggle = !item.IsManagedByFastshBlock;
        row.ConfigureRow(
            isEnabledInDsh: effectiveOn,
            showRemove: !item.IsBuiltInPreset && !item.IsManagedByFastshBlock,
            canToggle: canToggle,
            editLabel: item.IsManagedByFastshBlock ? "View" : "Configure",
            busy: _isBusy);

        row.EnabledToggled += (_, isOn) =>
        {
            if (_suppressEvents || _isBusy) return;
            if (isOn)
            {
                _pendingMcpRemovals.Remove(key);
                if (!captured.IsInDsh)
                    _pendingMcpUpserts[key] = effectiveCfg.Clone();
                else
                    _pendingMcpUpserts.Remove(key);
            }
            else
            {
                _pendingMcpUpserts.Remove(key);
                if (captured.IsInDsh)
                    _pendingMcpRemovals[key] = (effectiveCfg.Clone(), true);
                else
                    _pendingMcpRemovals.Remove(key);
            }

            RebuildActiveMainTab();
            UpdateBottomBar();
            ShowDefaultBannerForActiveTab();
        };

        row.TestClicked += async (_, _) => await TestMcpServerWithUiAsync(effectiveCfg);
        row.EditClicked += (_, _) => OpenMcpEditorDialog(effectiveCfg);
        row.RowClicked += (_, _) => ShowMcpDetails(effectiveCfg, item, effectiveOn, row);

        row.RemoveClicked += (_, _) =>
        {
            _pendingMcpUpserts.Remove(key);
            if (captured.IsInDsh || captured.IsSavedDisabled)
                _pendingMcpRemovals[key] = (effectiveCfg.Clone(), false);
            RebuildActiveMainTab();
            UpdateBottomBar();
            ShowDefaultBannerForActiveTab();
        };

        return row;
    }

    private static (string Glyph, Color Color) GetMcpVisualBadge(McpServerConfig cfg)
    {
        var p = AppleTheme.Current;
        return cfg.ServerName.ToLowerInvariant() switch
        {
            "godot" => ("GD", Color.FromArgb(71, 140, 224)),
            "unitymcp" or "unity" => ("UN", Color.FromArgb(156, 163, 175)),
            "blender" => ("BL", Color.FromArgb(245, 130, 32)),
            "figma" => ("FG", Color.FromArgb(162, 89, 255)),
            "rea" => ("RE", Color.FromArgb(239, 68, 68)),
            "roblox_studio" or "roblox" => ("RB", Color.FromArgb(0, 162, 255)),
            "unreal" or "unrealengine" => ("UE", Color.FromArgb(56, 189, 248)),
            "fastsh" => ("⚡", p.Green),
            "context7" => ("C7", Color.FromArgb(20, 184, 166)),
            "serena" => ("AS", Color.FromArgb(139, 92, 246)),
            "playwright" => ("PW", Color.FromArgb(34, 197, 94)),
            _ => ("⬡", p.Green),
        };
    }

    private void OpenMcpEditorDialog(McpServerConfig? existing)
    {
        using var dlg = new McpServerEditorDialog(existing);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        // Stage change — nothing writes to cordis.patch.yml until Apply & Save is clicked!
        var cfg = dlg.ResultConfig;
        _pendingMcpRemovals.Remove(cfg.ServerName);
        _pendingMcpUpserts[cfg.ServerName] = cfg;

        RebuildActiveMainTab();
        UpdateBottomBar();
        _statusBanner.ShowMessage(
            $"Staged MCP '{cfg.DisplayName}' — click '✓ Apply & Save' to install prerequisites, write config & restart DSH.",
            AppleBadgeTone.Orange);
    }

    private void StageMcpFromHub(McpServerConfig cfg, bool switchToInstalled = false)
    {
        _pendingMcpRemovals.Remove(cfg.ServerName);
        _pendingMcpUpserts[cfg.ServerName] = cfg;
        if (switchToInstalled) _mcpSubTabIndex = 0;

        RebuildActiveMainTab();
        UpdateBottomBar();
        _statusBanner.ShowMessage(
            $"Staged MCP '{cfg.DisplayName}' ({cfg.SummaryLine()}) — click '✓ Apply & Save' to install prerequisites, write config & restart DSH.",
            AppleBadgeTone.Orange);
    }

    private void ShowHubMcpDetails(McpCatalogEntry entry, bool isActive, bool isStaged, Control anchor)
    {
        var cfg = McpHubService.ToServerConfig(entry);
        var facts = new List<(string, string)>
        {
            ("Package / URL", entry.InstallSpec),
            ("Transport", entry.Transport),
            ("Source", entry.Source),
            ("Internet", entry.RequiresInternet ? "Needs internet access" : "Works locally / offline"),
        };
        if (entry.RequiredEnv.Count > 0)
            facts.Add(("Required Env", string.Join(", ", entry.RequiredEnv)));
        if (!string.IsNullOrWhiteSpace(entry.RepositoryUrl))
            facts.Add(("Repository", entry.RepositoryUrl));

        ToggleInlineDetail($"mcphub:{entry.Name}", anchor, width =>
        {
            var panel = new InlineStoreDetail(
                width,
                string.IsNullOrWhiteSpace(entry.Title) ? entry.Name : entry.Title,
                entry.MetaLine,
                string.IsNullOrWhiteSpace(entry.Description) ? "No description provided by registry." : entry.Description,
                facts,
                [entry.RegistryType, entry.Transport, entry.RequiresInternet ? "online" : "local"],
                isStaged ? "Staged ✓" : (isActive ? "Update in DSH" : "+ Add to DeepSeek Harness"),
                primaryEnabled: !_isBusy && !isStaged,
                primaryNote: "Stages into DeepSeek Harness. Node.js/npx or uv/uvx install on Apply & Save.");
            panel.PrimaryClicked += (_, _) =>
            {
                CollapseInlineDetail();
                StageMcpFromHub(cfg, switchToInstalled: false);
            };
            panel.Dismissed += (_, _) => CollapseInlineDetail();
            return panel;
        });
    }

    private void ShowMcpDetails(McpServerConfig cfg, McpServerRowState rowState, bool effectiveOn, Control anchor)
    {
        var facts = new List<(string, string)>
        {
            ("Transport", cfg.Transport),
            ("Endpoint", cfg.SummaryLine()),
            ("Category", cfg.Category),
            ("Status", effectiveOn ? "Enabled in DeepSeek Harness" : (rowState.IsSavedDisabled ? "Saved but disabled" : "Not enabled yet")),
        };
        if (cfg.Env.Count > 0) facts.Add(("Environment", string.Join(", ", cfg.Env.Keys)));
        if (cfg.Headers.Count > 0) facts.Add(("Headers", string.Join(", ", cfg.Headers.Keys)));
        if (!string.IsNullOrWhiteSpace(rowState.LocalDetectNote)) facts.Add(("Local check", rowState.LocalDetectNote));

        ToggleInlineDetail($"mcp:{cfg.ServerName}", anchor, width =>
        {
            var panel = new InlineStoreDetail(
                width,
                cfg.DisplayName,
                $"MCP server  •  {cfg.Category}",
                string.IsNullOrWhiteSpace(cfg.Description) ? "No description for this MCP server." : cfg.Description,
                facts,
                [cfg.Transport, rowState.IsBuiltInPreset ? "built-in" : "custom"],
                rowState.IsManagedByFastshBlock ? "View settings" : "Configure server",
                primaryEnabled: !_isBusy,
                primaryNote: "Prerequisites (Node.js/npx or uv/uvx) install on Apply & Save.");
            panel.PrimaryClicked += (_, _) =>
            {
                CollapseInlineDetail();
                OpenMcpEditorDialog(cfg);
            };
            panel.Dismissed += (_, _) => CollapseInlineDetail();
            return panel;
        });
    }

    private void ImportMcpsFromOtherClients()
    {
        var found = _mcpService.ScanOtherAiClientMcps();
        if (found.Count == 0)
        {
            _statusBanner.ShowMessage("No MCP servers found in other local AI client configs on this PC.", AppleBadgeTone.Orange);
            return;
        }

        var importable = found.Where(f => !f.Config.ServerName.Equals("fastsh", StringComparison.OrdinalIgnoreCase)).ToList();
        if (importable.Count == 0)
        {
            _statusBanner.ShowMessage("Only fastsh was found (already wired into DeepSeek Harness!).", AppleBadgeTone.Blue);
            return;
        }

        foreach (var (_, cfg) in importable)
        {
            _pendingMcpRemovals.Remove(cfg.ServerName);
            _pendingMcpUpserts[cfg.ServerName] = cfg;
        }

        _mcpSubTabIndex = 0;
        RebuildActiveMainTab();
        UpdateBottomBar();
        _statusBanner.ShowMessage(
            $"Staged {importable.Count} imported MCP server(s) from your PC — review above & click '✓ Apply & Save' to apply.",
            AppleBadgeTone.Orange);
    }

    private async Task TestMcpServerWithUiAsync(McpServerConfig cfg)
    {
        if (_isBusy) return;
        _statusBanner.ShowMessage($"Testing MCP server '{cfg.DisplayName}'…", AppleBadgeTone.Blue);
        var (ok, msg) = await DshMcpService.TestMcpServerAsync(cfg);
        _mcpTestResults[cfg.ServerName] = (ok, msg);
        if (_mainTabs.SelectedIndex == 3 && _mcpSubTabIndex == 0)
            RebuildActiveMainTab();
        _statusBanner.ShowMessage($"{cfg.DisplayName}: {msg}", ok ? AppleBadgeTone.Green : AppleBadgeTone.Orange);
    }
}
