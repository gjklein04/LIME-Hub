using System.Drawing.Text;
using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    private TextBox? _skillsSearchBox;

    // ==================== TAB 2: SKILLS HUB (INSTALL FROM SKILLS.SH & CREATE CUSTOM SKILLS) ====================
    private void BuildSkillsTab()
    {
        int y = 0;

        var btnCreate = new AppleButton
        {
            Text = "+ Create New Skill",
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 8.5f,
            FontSizePt = 8.4f,
            Size = new Size(140, 32),
            Location = new Point(CardWidth - 140, 11),
            Enabled = !_isBusy,
        };
        btnCreate.Click += (_, _) => OpenSkillEditorDialog(existing: null);

        var btnFolder = new AppleButton
        {
            Text = "Open Folder",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 8.5f,
            FontSizePt = 8.1f,
            Size = new Size(96, 32),
            Location = new Point(btnCreate.Left - 104, 11),
            Enabled = !_isBusy,
        };
        btnFolder.Click += (_, _) => OpenFolderSafe(SkillsHubService.GlobalAgentsSkillsDir);

        var pageHeader = new StudioPageHeaderControl
        {
            Location = new Point(0, y),
            Size = new Size(Math.Max(160, btnFolder.Left - 12), 56),
            Title = LocalizationService.T("header.skills", "Skills Hub"),
            Subtitle = $"{_installedSkills.Count} local skill{(_installedSkills.Count == 1 ? "" : "s")} installed in ~/.agents/skills  •  Instantly available in DeepSeek Harness",
        };
        _contentHost.Controls.Add(pageHeader);
        _contentHost.Controls.Add(btnFolder);
        _contentHost.Controls.Add(btnCreate);
        y += 60;

        var safetyLabel = CreateSafetyLabel();
        safetyLabel.Location = new Point(2, y);
        safetyLabel.Size = new Size(CardWidth - 4, 17);
        _contentHost.Controls.Add(safetyLabel);
        y += 19;

        // 2. Sub-tab switcher: Installed Skills vs Discover (skills.sh)
        var subTabs = new AppleSegmentedControl
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, 30),
            Items = [$"◈ Installed Skills ({_installedSkills.Count})", "🌐 Discover & Install (skills.sh)"],
            SelectedIndex = _skillsSubTabIndex,
        };
        subTabs.SelectedIndexChanged += (_, _) =>
        {
            _skillsSubTabIndex = subTabs.SelectedIndex;
            RebuildActiveMainTab();
        };
        _contentHost.Controls.Add(subTabs);
        y = subTabs.Bottom + 10;

        if (_skillsSubTabIndex == 0)
            BuildInstalledSkillsView(y);
        else
            BuildDiscoverSkillsView(y);
    }

    private void BuildInstalledSkillsView(int startY)
    {
        var scroll = new ScrollableContentPanel
        {
            Location = new Point(0, startY),
            Size = new Size(CardWidth, _contentHost.Height - startY),
            AutoScroll = true,
            BackColor = AppleTheme.Current.WindowBackground,
        };

        const int rowH = 58;
        int estH = 26 + Math.Max(1, _installedSkills.Count) * rowH + 16;
        int w = InnerWidthFor(scroll, estH);

        int enabledCount = _installedSkills.Count(s => s.IsEnabled);
        var lbl = CreateSectionLabel($"LOCAL SKILLS ({enabledCount} OF {_installedSkills.Count} ENABLED — TOGGLE SLIDERS OR CLICK EDIT)", 500);
        lbl.Location = new Point(6, 5);
        scroll.Controls.Add(lbl);

        var btnEnableAllSkills = new AppleButton
        {
            Text = "✦ Enable All",
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 6.5f,
            FontSizePt = 7.8f,
            Size = new Size(92, 24),
            Location = new Point(w - 92, 0),
            Enabled = !_isBusy && _installedSkills.Count > 0,
        };
        btnEnableAllSkills.Click += (_, _) => SetAllSkillsEnabledWithUi(true);
        scroll.Controls.Add(btnEnableAllSkills);

        var btnDisableAllSkills = new AppleButton
        {
            Text = "Disable All",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 6.5f,
            FontSizePt = 7.8f,
            Size = new Size(80, 24),
            Location = new Point(btnEnableAllSkills.Left - 86, 0),
            Enabled = !_isBusy && _installedSkills.Count > 0,
        };
        btnDisableAllSkills.Click += (_, _) => SetAllSkillsEnabledWithUi(false);
        scroll.Controls.Add(btnDisableAllSkills);

        var card = new AppleCardPanel
        {
            Location = new Point(0, 28),
            Size = new Size(w, _installedSkills.Count > 0 ? _installedSkills.Count * rowH + 8 : 78),
            DrawRowDividers = true,
            DividerLeftInset = 14,
        };

        if (_installedSkills.Count == 0)
        {
            card.Controls.Add(new Label
            {
                Text = "No local skills installed yet. Click '+ Create New Skill' to build one, or switch to 'Discover (skills.sh)' to 1-click install community skills!",
                Location = new Point(16, 18),
                Size = new Size(w - 32, 42),
                Font = AppleTheme.MakeFont(8.5f),
                ForeColor = AppleTheme.Current.TextSecondary,
                BackColor = Color.Transparent,
            });
        }
        else
        {
            int ry = 4;
            foreach (var sk in _installedSkills)
            {
                var captured = sk;
                var row = new AppleHubItemRow
                {
                    Location = new Point(0, ry),
                    Size = new Size(w, rowH),
                    Title = $"/{sk.Slug}",
                    MetaTag = sk.ScopeLabel,
                    Subtitle = sk.Description,
                    BadgeText = sk.IsEnabled ? "Active" : "Disabled",
                    BadgeTone = sk.IsEnabled ? AppleBadgeTone.Green : AppleBadgeTone.Neutral,
                    ShowBadgeDot = sk.IsEnabled,
                };
                row.ConfigureActions(
                    primaryText: "Edit",
                    primaryVariant: AppleButtonVariant.Secondary,
                    primaryEnabled: !_isBusy,
                    secondaryText: "Folder",
                    secondaryEnabled: !_isBusy,
                    showDelete: true,
                    deleteEnabled: !_isBusy,
                    showToggle: true,
                    toggleChecked: sk.IsEnabled,
                    toggleEnabled: !_isBusy);

                row.EnabledToggled += (_, isOn) => ToggleSkillEnabledWithUi(captured, isOn);
                row.PrimaryClicked += (_, _) => OpenSkillEditorDialog(captured);
                row.SecondaryClicked += (_, _) => OpenFolderSafe(captured.DirectoryPath);
                row.DangerClicked += (_, _) => DeleteSkillWithConfirm(captured);
                row.RowClicked += (_, _) => ShowInstalledSkillDetails(captured, row);

                card.Controls.Add(row);
                ry += rowH;
            }
        }

        scroll.Controls.Add(card);
        _contentHost.Controls.Add(scroll);
    }

    private void ToggleSkillEnabledWithUi(InstalledSkillInfo skill, bool enabled)
    {
        if (_isBusy) return;
        var res = _skillsService.SetSkillEnabled(skill, enabled, AppendLog);
        if (res.Success) QueueChatRefresh();
        _installedSkills = _skillsService.ScanInstalledSkills();
        RebuildActiveMainTab();
        UpdateBottomBar();
        _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
    }

    private void SetAllSkillsEnabledWithUi(bool enabled)
    {
        if (_isBusy || _installedSkills.Count == 0) return;
        int changed = _skillsService.SetAllSkillsEnabled(_installedSkills, enabled, AppendLog);
        if (changed > 0) QueueChatRefresh();
        _installedSkills = _skillsService.ScanInstalledSkills();
        RebuildActiveMainTab();
        UpdateBottomBar();
        _statusBanner.ShowMessage(
            changed > 0
                ? $"{(enabled ? "Enabled" : "Disabled")} {changed} skill{(changed == 1 ? "" : "s")}."
                : $"All {_installedSkills.Count} skills are already {(enabled ? "enabled" : "disabled")}.",
            AppleBadgeTone.Green);
    }

    private void BuildDiscoverSkillsView(int startY)
    {
        var p = AppleTheme.Current;
        int y = startY;

        // Search bar card
        var searchCard = new AppleCardPanel
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, 46),
            DrawRowDividers = false,
        };

        var inputHost = new AppleRoundedInputPanel
        {
            Location = new Point(12, 8),
            Size = new Size(CardWidth - 134, 30),
            CornerRadius = 9f,
        };

        _skillsSearchBox = new TextBox
        {
            Location = new Point(11, 6),
            Size = new Size(inputHost.Width - 22, 20),
            Font = AppleTheme.MakeFont(8.8f),
            Text = _skillsSearchQuery,
            PlaceholderText = "Search skills.sh (e.g. unity, godot, blender, react, debugging, mcp, python)…",
        };
        _skillsSearchBox.KeyDown += async (_, ke) =>
        {
            if (ke.KeyCode == Keys.Enter)
            {
                ke.SuppressKeyPress = true;
                await SearchSkillsShWithUiAsync(_skillsSearchBox.Text);
            }
        };
        inputHost.AttachTextBox(_skillsSearchBox);
        searchCard.Controls.Add(inputHost);

        var btnSearch = new AppleButton
        {
            Text = _skillsSearching ? "Searching…" : "Search",
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 7f,
            FontSizePt = 8.2f,
            Size = new Size(98, 28),
            Location = new Point(inputHost.Right + 10, 9),
            Enabled = !_isBusy && !_skillsSearching,
        };
        btnSearch.Click += async (_, _) => await SearchSkillsShWithUiAsync(_skillsSearchBox?.Text ?? "");
        searchCard.Controls.Add(btnSearch);
        _contentHost.Controls.Add(searchCard);
        y = searchCard.Bottom + 8;

        // Quick topic chips row
        string[] quickTopics = ["Featured", "godot", "unity", "blender", "unreal", "react", "python", "debugging", "mcp"];
        int qx = 0;
        foreach (var topic in quickTopics)
        {
            string capturedTopic = topic;
            bool active = (topic == "Featured" && string.IsNullOrWhiteSpace(_skillsSearchQuery)) ||
                          _skillsSearchQuery.Equals(topic, StringComparison.OrdinalIgnoreCase);
            var chip = new AppleButton
            {
                Text = topic,
                Variant = active ? AppleButtonVariant.Success : AppleButtonVariant.Secondary,
                CornerRadius = 11f,
                FontSizePt = 7.7f,
                Size = new Size(Math.Max(58, topic.Length * 7 + 22), 23),
                Location = new Point(qx, y),
                Enabled = !_isBusy && !_skillsSearching,
            };
            chip.Click += async (_, _) => await SearchSkillsShWithUiAsync(capturedTopic == "Featured" ? "" : capturedTopic);
            _contentHost.Controls.Add(chip);
            qx = chip.Right + 6;
        }
        y += 30;

        // Results scrollable card
        var scroll = new ScrollableContentPanel
        {
            Location = new Point(0, y),
            Size = new Size(CardWidth, _contentHost.Height - y),
            AutoScroll = true,
            BackColor = p.WindowBackground,
        };

        const int rowH = 58;
        int estH = Math.Max(1, _remoteSkills.Count) * rowH + 12;
        int w = InnerWidthFor(scroll, estH);

        var listCard = new AppleCardPanel
        {
            Location = new Point(0, 0),
            Size = new Size(w, _remoteSkills.Count > 0 ? _remoteSkills.Count * rowH + 8 : 68),
            DrawRowDividers = true,
            DividerLeftInset = 14,
        };

        if (_remoteSkills.Count == 0)
        {
            listCard.Controls.Add(new Label
            {
                Text = $"No skills found on skills.sh for \"{_skillsSearchQuery}\". Try another keyword or click '+ Create New Skill'!",
                Location = new Point(16, 20),
                Size = new Size(w - 32, 28),
                Font = AppleTheme.MakeFont(8.5f),
                ForeColor = p.TextSecondary,
                BackColor = Color.Transparent,
            });
        }
        else
        {
            var installedSlugs = new HashSet<string>(_installedSkills.Select(s => s.Slug), StringComparer.OrdinalIgnoreCase);
            int ry = 4;
            foreach (var item in _remoteSkills)
            {
                var captured = item;
                string slug = SkillsHubService.SanitizeSlug(item.SkillId);
                bool alreadyInstalled = installedSlugs.Contains(slug);

                var row = new AppleHubItemRow
                {
                    Location = new Point(0, ry),
                    Size = new Size(w, rowH),
                    Title = item.Name,
                    MetaTag = item.Source,
                    Subtitle = string.IsNullOrWhiteSpace(item.Description)
                        ? $"Install /{slug} from {item.Source}"
                        : item.Description,
                    BadgeText = alreadyInstalled
                        ? "Installed"
                        : (item.Installs >= 1000 ? $"↓ {item.Installs / 1000.0:0.#}k" : $"↓ {item.Installs}"),
                    BadgeTone = alreadyInstalled ? AppleBadgeTone.Green : AppleBadgeTone.Blue,
                    ShowBadgeDot = alreadyInstalled,
                };
                row.ConfigureActions(
                    primaryText: alreadyInstalled ? "Reinstall" : "Install",
                    primaryVariant: alreadyInstalled ? AppleButtonVariant.Secondary : AppleButtonVariant.Success,
                    primaryEnabled: !_isBusy);
                row.PrimaryClicked += async (_, _) => await InstallRemoteSkillWithUiAsync(captured);
                row.RowClicked += (_, _) => ShowRemoteSkillDetails(captured, alreadyInstalled, row);
                listCard.Controls.Add(row);
                ry += rowH;
            }
        }

        scroll.Controls.Add(listCard);
        _contentHost.Controls.Add(scroll);
    }

    private async Task SearchSkillsShWithUiAsync(string query)
    {
        if (_skillsSearching) return;
        string requested = query.Trim();
        if (!string.IsNullOrWhiteSpace(requested) && !RequireOnline("skills.sh search")) return;
        _skillsSearchQuery = requested;
        _skillsSearching = true;
        _statusBanner.ShowMessage(
            string.IsNullOrWhiteSpace(_skillsSearchQuery)
                ? "Showing featured skills.sh catalog…"
                : $"Searching skills.sh for \"{_skillsSearchQuery}\"…",
            AppleBadgeTone.Blue);
        RebuildActiveMainTab();

        try
        {
            var (ok, items, err) = await _skillsService.SearchSkillsShAsync(_skillsSearchQuery);
            if (ok)
            {
                _remoteSkills = items;
                _statusBanner.ShowMessage(
                    string.IsNullOrWhiteSpace(_skillsSearchQuery)
                        ? $"Showing {items.Count} curated starter skills from skills.sh."
                        : $"Found {items.Count} skill{(items.Count == 1 ? "" : "s")} on skills.sh for \"{_skillsSearchQuery}\".",
                    AppleBadgeTone.Green);
            }
            else
            {
                _statusBanner.ShowMessage(err ?? "skills.sh search failed.", AppleBadgeTone.Red);
            }
        }
        finally
        {
            _skillsSearching = false;
            if (_mainTabs.SelectedIndex == 2) RebuildActiveMainTab();
        }
    }

    private async Task InstallRemoteSkillWithUiAsync(RemoteSkillCatalogItem item)
    {
        if (_isBusy) return;
        if (!RequireOnline("skills.sh download")) return;
        if (!InstallSafety.EnsureAccepted(this)) return;

        // The skill card shows the full risk warning inline, so install starts right away.
        SetBusy(true, $"Installing skill '{item.Name}' from skills.sh…", indeterminate: true);
        try
        {
            var res = await _skillsService.InstallFromSkillsShAsync(item, AppendLog);
            if (res.Success) QueueChatRefresh();
            _installedSkills = _skillsService.ScanInstalledSkills();
            RefreshAllState(showToast: false, allowAutoSelect: false);
            _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
        }
        finally
        {
            SetBusy(false);
        }
    }

    // ==================== INLINE SKILL DETAIL CARDS ====================
    private void ShowInstalledSkillDetails(InstalledSkillInfo skill, Control anchor)
    {
        string preview = string.IsNullOrWhiteSpace(skill.BodyMarkdown) ? "" : skill.BodyMarkdown.Trim();
        if (preview.Length > 3500) preview = preview[..3500] + "\n…";

        var facts = new List<(string, string)>
        {
            ("Scope", skill.ScopeLabel),
            ("Folder", skill.DirectoryPath),
            ("Files", $"{skill.FileCount}"),
            ("Updated", skill.LastWriteUtc.ToLocalTime().ToString("g")),
        };
        if (!string.IsNullOrWhiteSpace(skill.WhenToUse)) facts.Add(("Use when", skill.WhenToUse));

        ToggleInlineDetail($"skill:{skill.DirectoryPath}", anchor, width =>
        {
            var panel = new InlineStoreDetail(
                width,
                $"/{skill.Slug}",
                $"Local skill  •  {skill.ScopeLabel}",
                string.IsNullOrWhiteSpace(skill.Description) ? "Custom local AI skill." : skill.Description,
                facts,
                ["SKILL.md", "local"],
                "Edit skill",
                primaryEnabled: !_isBusy,
                primaryNote: "Opens the SKILL.md editor and saves immediately.",
                extraBody: string.IsNullOrWhiteSpace(preview) ? null : preview);
            panel.PrimaryClicked += (_, _) =>
            {
                CollapseInlineDetail();
                OpenSkillEditorDialog(skill);
            };
            panel.Dismissed += (_, _) => CollapseInlineDetail();
            return panel;
        });
    }

    private void ShowRemoteSkillDetails(RemoteSkillCatalogItem item, bool alreadyInstalled, Control anchor)
    {
        string slug = SkillsHubService.SanitizeSlug(item.SkillId);
        var facts = new List<(string, string)>
        {
            ("Source", item.Source),
            ("Skill ID", item.SkillId),
            ("Installs", $"{item.Installs:N0}"),
            ("Installs to", Path.Combine(SkillsHubService.GlobalAgentsSkillsDir, slug)),
        };

        ToggleInlineDetail($"remote:{item.SkillId}", anchor, width =>
        {
            var panel = new InlineStoreDetail(
                width,
                item.Name,
                $"skills.sh  •  {item.Source}",
                string.IsNullOrWhiteSpace(item.Description) ? $"Install /{slug} from {item.Source}." : item.Description,
                facts,
                ["skills.sh", alreadyInstalled ? "installed" : "not installed"],
                alreadyInstalled ? "Reinstall skill" : "Install skill",
                primaryEnabled: !_isBusy && NetworkGuard.IsOnline,
                primaryNote: NetworkGuard.IsOnline
                    ? "Downloads into ~/.agents/skills for DeepSeek Harness."
                    : "Offline Mode is ON — turn it off to download.");
            panel.PrimaryClicked += (_, _) =>
            {
                CollapseInlineDetail();
                _ = InstallRemoteSkillWithUiAsync(item);
            };
            panel.Dismissed += (_, _) => CollapseInlineDetail();
            return panel;
        });
    }

    private void OpenSkillEditorDialog(InstalledSkillInfo? existing)
    {
        using var dlg = new SkillEditorDialog(existing);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var res = _skillsService.SaveCustomSkill(
            dlg.SkillName,
            dlg.SkillDescription,
            dlg.SkillWhenToUse,
            dlg.SkillInstructions,
            dlg.SaveToDshDir,
            AppendLog);
        if (res.Success) QueueChatRefresh();

        RefreshAllState(showToast: false, allowAutoSelect: false);
        _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
    }

    private void DeleteSkillWithConfirm(InstalledSkillInfo skill)
    {
        var ans = MessageBox.Show(
            this,
            $"Delete local skill '/{skill.Slug}' from:\n{skill.DirectoryPath}?",
            "Delete Skill",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (ans != DialogResult.Yes) return;

        var res = _skillsService.DeleteInstalledSkill(skill, AppendLog);
        if (res.Success) QueueChatRefresh();
        RefreshAllState(showToast: false, allowAutoSelect: false);
        _statusBanner.ShowMessage(res.Message, res.Success ? AppleBadgeTone.Green : AppleBadgeTone.Red);
    }
}
