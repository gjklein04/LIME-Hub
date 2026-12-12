using System.Drawing.Text;
using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    // ==================== TAB 3: MCP SERVERS FOR DEEPSEEK HARNESS ====================
    private void BuildMcpTab()
    {
        int y = 0;

        // 1. Header Card
        var headerCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, 70),
            DrawRowDividers = false,
        };
        headerCard.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = AppleTheme.Current;

            int tx = 68;
            int maxW = CardWidth - tx - 374;
            using var hf = AppleTheme.MakeFont(10.4f, FontStyle.Bold);
            TextRenderer.DrawText(g, "DeepSeek Harness MCP Servers", hf, new Rectangle(tx, 13, maxW, 22), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            int pendingMcp = _pendingMcpUpserts.Count + _pendingMcpRemovals.Count;
            string sub = pendingMcp > 0
                ? $"{_mcpSnap.ActiveCount} active  •  {pendingMcp} staged change{(pendingMcp == 1 ? "" : "s")} — press Apply & Save to install prerequisites & save"
                : $"{_mcpSnap.ActiveCount} active in '{_mcpSnap.Profile}'  •  Auto-installs Node/npx, uv/uvx & packages on Apply & Save";
            using var sf = AppleTheme.MakeFont(8.1f, FontStyle.Regular);
            TextRenderer.DrawText(g, sub, sf, new Rectangle(tx, 37, maxW, 18), pendingMcp > 0 ? p.Orange : p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };

        headerCard.Controls.Add(new AppGlyphBox { Location = new Point(14, 13), Size = new Size(44, 44) });

        var btnAddCustom = new AppleButton
        {
            Text = "+ Custom MCP",
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 8f,
            FontSizePt = 8.2f,
            Size = new Size(112, 30),
            Location = new Point(CardWidth - 126, 20),
            Enabled = !_isBusy,
        };
        btnAddCustom.Click += (_, _) => OpenMcpEditorDialog(existing: null);
        headerCard.Controls.Add(btnAddCustom);

        var btnImport = new AppleButton
        {
            Text = "↓ Import from PC",
            Variant = AppleButtonVariant.Success,
            CornerRadius = 8f,
            FontSizePt = 8.0f,
            Size = new Size(118, 30),
            Location = new Point(btnAddCustom.Left - 126, 20),
            Enabled = !_isBusy,
        };
        btnImport.Click += (_, _) => ImportMcpsFromOtherClients();
        _toolTip.SetToolTip(btnImport, "Stage MCP servers from Antigravity, Claude Code, or Cursor (saves when you click Apply & Save)");
        headerCard.Controls.Add(btnImport);

        var pillProfile = new AppleOptionPill
        {
            LabelPrefix = "Profile",
            SelectedValue = _dshSnap.ActiveProfile,
            Options = _dshSnap.AvailableProfiles.Select(pr => (pr, pr)).ToArray(),
            Enabled = !_isBusy,
        };
        pillProfile.Location = new Point(btnImport.Left - pillProfile.Width - 8, (70 - pillProfile.Height) / 2);
        pillProfile.ValueSelected += (_, val) =>
        {
            _prefs.PreferredDshProfile = val;
            UserPrefsService.Save(_prefs);
            _pendingMcpUpserts.Clear();
            _pendingMcpRemovals.Clear();
            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage($"Switched MCP target profile to '{val}'.", AppleBadgeTone.Blue);
        };
        headerCard.Controls.Add(pillProfile);

        _contentHost.Controls.Add(headerCard);
        y = headerCard.Bottom + 10;

        // 2. Scrollable MCP Directory (including any newly staged custom MCPs!)
        var scroll = new ScrollableContentPanel
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, _contentHost.Height - y),
            AutoScroll = true,
            BackColor = AppleTheme.Current.WindowBackground,
        };

        var builtIns = _mcpSnap.Servers.Where(s => s.IsBuiltInPreset).ToList();
        var customs = _mcpSnap.Servers.Where(s => !s.IsBuiltInPreset).ToList();

        // Also surface any newly created staged custom MCPs not yet written to disk
        var existingNames = new HashSet<string>(_mcpSnap.Servers.Select(s => s.Config.ServerName), StringComparer.OrdinalIgnoreCase);
        foreach (var kv in _pendingMcpUpserts)
        {
            if (existingNames.Contains(kv.Key)) continue;
            customs.Add(new McpServerRowState
            {
                Config = kv.Value.Clone(),
                IsInDsh = false,
                IsBuiltInPreset = false,
                LocalDetectNote = "New custom MCP (staged)",
            });
        }

        const int rowH = 60;
        int estH = 24 + builtIns.Count * rowH + 14 + (customs.Count > 0 ? 28 + customs.Count * rowH + 14 : 0);
        int w = InnerWidthFor(scroll, estH);
        int cy = 0;

        var lblBuiltIn = CreateSectionLabel("ONE-CLICK STUDIO & GAME ENGINE MCP SERVERS (STAGES CHANGES — PRESS APPLY & SAVE)", 680);
        lblBuiltIn.Location = new Point(6, cy);
        scroll.Controls.Add(lblBuiltIn);
        cy += 20;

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
            builtInCard.Controls.Add(row);
            ry += rowH;
        }
        scroll.Controls.Add(builtInCard);
        cy = builtInCard.Bottom + 14;

        if (customs.Count > 0)
        {
            var lblCustom = CreateSectionLabel($"CUSTOM & IMPORTED MCP SERVERS ({customs.Count})", 440);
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
                customCard.Controls.Add(row);
                kry += rowH;
            }
            scroll.Controls.Add(customCard);
        }

        _contentHost.Controls.Add(scroll);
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
        if (!string.IsNullOrWhiteSpace(item.LocalDetectNote))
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

        row.EditClicked += (_, _) => OpenMcpEditorDialog(effectiveCfg);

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

    private void ImportMcpsFromOtherClients()
    {
        var found = _mcpService.ScanOtherAiClientMcps();
        if (found.Count == 0)
        {
            _statusBanner.ShowMessage("No MCP servers found in Antigravity, Claude Code, or Cursor configs on this PC.", AppleBadgeTone.Orange);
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

        RebuildActiveMainTab();
        UpdateBottomBar();
        _statusBanner.ShowMessage(
            $"Staged {importable.Count} imported MCP server(s) from your PC — review above & click '✓ Apply & Save' to apply.",
            AppleBadgeTone.Orange);
    }
}
