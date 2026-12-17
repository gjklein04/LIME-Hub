using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack.Controls;

public sealed record HeroMetricCell(string Label, string Value, string Unit = "", bool AccentValue = false);

/// <summary>
/// Always-on left studio sidebar modeled after modern desktop launcher shells,
/// styled in LIME Harness's signature obsidian charcoal + vibrant Lime Green palette.
/// </summary>
public sealed class StudioSidebarControl : Control
{
    private readonly (int TabIndex, string Key, string Fallback, VectorIconKind Icon)[] _primaryItems =
    [
        (8, "nav.chat",     "Chat",     VectorIconKind.MessageSquare),
        (4, "nav.strata",   "Models",   VectorIconKind.Zap),
        (6, "nav.create",   "Create",   VectorIconKind.Sparkles),
        (7, "nav.settings", "Settings", VectorIconKind.Sliders),
    ];

    private readonly (int TabIndex, string Key, string Fallback, VectorIconKind Icon)[] _advancedItems =
    [
        (1, "nav.extensions", "Extensions   ›", VectorIconKind.Blocks),
        (5, "nav.hardware", "Hardware",      VectorIconKind.Cpu),
    ];

    private int _selectedIndex;
    private bool _advancedExpanded;
    // 0..3 primary nav, 50 = Advanced Tools toggle, 10..13 advanced nav, 100 = cmd card, 101 = github card, 102 = version card
    private int _hoverZone = -1;

    private RectangleF _brandDragRect;
    private readonly RectangleF[] _primaryRects = new RectangleF[4];
    private RectangleF _advToggleRect;
    private readonly RectangleF[] _advRects = new RectangleF[2];
    private RectangleF _cmdCardRect;
    private RectangleF _githubCardRect;
    private RectangleF _versionCardRect;
    private bool _showUtilityCards;
    private bool _showVersionCard;

    public event EventHandler? ExtensionsClicked;
    public event EventHandler? ExpansionChanged;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string ActiveModel { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Usage { get; set; } = "";
    public event EventHandler? SelectedIndexChanged;
    public event EventHandler? CommandPaletteClicked;
    public event EventHandler? GitHubClicked;
    public event EventHandler? CheckUpdatesClicked;
    public event MouseEventHandler? BrandAreaMouseDown;

    public StudioSidebarControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw,
            true);
        Width = 212;
        Cursor = Cursors.Default;
    }

    private static bool IsAdvancedTab(int tabIdx) => tabIdx is 1 or 2 or 3 or 5;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0084 && FindForm() is MainForm mf &&
            mf.WindowState == FormWindowState.Normal && !mf.IsFullscreenMode)
        {
            long lp = m.LParam.ToInt64();
            var pt = mf.PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
            if (pt.X <= 6 || pt.Y <= 6)
            {
                m.Result = (IntPtr)(-1);
                return;
            }
        }
        base.WndProc(ref m);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool AdvancedExpanded
    {
        get => _advancedExpanded;
        set
        {
            if (_advancedExpanded == value) return;
            _advancedExpanded = value;
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int next = Math.Clamp(value, 0, 8);
            if (IsAdvancedTab(next)) _advancedExpanded = true;
            if (_selectedIndex == next)
            {
                Invalidate();
                return;
            }
            _selectedIndex = next;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SetSelectedSilent(int idx)
    {
        int next = Math.Clamp(idx, 0, 8);
        bool changed = _selectedIndex != next;
        _selectedIndex = next;
        if (changed && IsAdvancedTab(next))
            _advancedExpanded = true;
        Invalidate();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool StrataOnline { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool DshRunning { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool HasGpuTelemetry { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int PendingChangesCount { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int OutdatedPluginsCount { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string AppVersionText { get; set; } = $"v{AppUpdateService.CurrentVersion}";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? AvailableUpdateVersion { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsOfflineMode { get; set; }

    private void ComputeLayout()
    {
        int w = Width;
        int h = Height;
        _brandDragRect = new RectangleF(0, 0, w, 86);

        int y = 88;
        const int navH = 34;
        for (int i = 0; i < _primaryItems.Length; i++)
        {
            _primaryRects[i] = new RectangleF(12, y, w - 24, navH);
            y += navH + 3;
        }

        // Collapsible "Advanced Tools" row immediately below the 4 essential nav items
        y += 3;
        _advToggleRect = new RectangleF(12, y, w - 24, 28);
        y += 28 + 3;

        const int advH = 29;
        for (int i = 0; i < _advancedItems.Length; i++)
        {
            _advRects[i] = new RectangleF(20, y, w - 32, advH);
            y += advH + 2;
        }

        float navBottom = _advancedExpanded ? _advRects[^1].Bottom : _advToggleRect.Bottom;

        // Bottom stack (version card, github card, command palette card)
        const int verH = 36;
        const int cardH = 48;
        int bottomY = h - 10;

        _versionCardRect = new RectangleF(12, bottomY - verH, w - 24, verH);
        _githubCardRect = new RectangleF(12, _versionCardRect.Y - 8 - cardH, w - 24, cardH);
        _cmdCardRect = new RectangleF(12, _githubCardRect.Y - 7 - cardH, w - 24, cardH);

        _showVersionCard = _versionCardRect.Y > navBottom + 4;
        _showUtilityCards = _cmdCardRect.Y > navBottom + 8;
    }

    private int HitZone(Point pt)
    {
        ComputeLayout();
        for (int i = 0; i < _primaryRects.Length; i++)
            if (_primaryRects[i].Contains(pt)) return i;
        if (_advToggleRect.Contains(pt)) return 50;
        if (_advancedExpanded)
        {
            for (int i = 0; i < _advRects.Length; i++)
                if (_advRects[i].Contains(pt)) return 10 + i;
        }
        if (_showUtilityCards)
        {
            if (_cmdCardRect.Contains(pt)) return 100;
            if (_githubCardRect.Contains(pt)) return 101;
        }
        if (_showVersionCard && _versionCardRect.Contains(pt)) return 102;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int z = HitZone(e.Location);
        if (z != _hoverZone)
        {
            _hoverZone = z;
            Cursor = z >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hoverZone != -1)
        {
            _hoverZone = -1;
            Cursor = Cursors.Default;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left) return;
        switch (HitZone(e.Location))
        {
            case 10: ExtensionsClicked?.Invoke(this, EventArgs.Empty); break;
            case 100: CommandPaletteClicked?.Invoke(this, EventArgs.Empty); break;
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            int z = HitZone(e.Location);
            if (z >= 0 && z < _primaryItems.Length)
            {
                SelectedIndex = _primaryItems[z].TabIndex;
            }
            else if (z == 50)
            {
                _advancedExpanded = !_advancedExpanded;
                ExpansionChanged?.Invoke(this, EventArgs.Empty);
                _hoverZone = HitZone(e.Location);
                Invalidate();
            }
            else if (z >= 10 && z < 10 + _advancedItems.Length)
            {
                if (z != 10) SelectedIndex = _advancedItems[z - 10].TabIndex;
            }
            else if (z == 101)
            {
                GitHubClicked?.Invoke(this, EventArgs.Empty);
            }
            else if (z == 102)
            {
                CheckUpdatesClicked?.Invoke(this, EventArgs.Empty);
            }
            else if (_brandDragRect.Contains(e.Location))
            {
                BrandAreaMouseDown?.Invoke(this, e);
            }
        }
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        ComputeLayout();
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = AppleTheme.Current;

        using (var bg = new SolidBrush(p.ShellBackground))
            g.FillRectangle(bg, ClientRectangle);

        // === TOP BRAND HEADER (VODKA-style bold wordmark + pill badge in LIME colors) ===
        IconGenerator.DrawAppBadge(g, new RectangleF(16, 18, 30, 30));

        using var brandFont = AppleTheme.MakeFont(15.5f, FontStyle.Bold | FontStyle.Italic);
        TextRenderer.DrawText(g, "LIME", brandFont, new Rectangle(52, 14, 86, 32), p.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        using var hubFont = AppleTheme.MakeFont(11f, FontStyle.Bold | FontStyle.Italic);
        TextRenderer.DrawText(g, "HARNESS", hubFont, new Rectangle(109, 14, 96, 32), p.AccentBlue,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        // Crisp subtitle pill badge ("LOCAL AI SUITE" / "OFFLINE MODE")
        string pillText = IsOfflineMode ? "OFFLINE MODE" : "LOCAL AI SUITE";
        var pillRect = new RectangleF(16, 54, 110, 20);
        using (var pp = AppleTheme.RoundedRect(pillRect, 4.5f))
        {
            Color pillBg = IsOfflineMode
                ? p.Orange
                : (p.IsDark ? Color.FromArgb(242, 245, 247) : Color.FromArgb(26, 28, 34));
            Color pillFg = IsOfflineMode
                ? Color.White
                : (p.IsDark ? Color.FromArgb(16, 18, 22) : Color.White);
            using var pb = new SolidBrush(pillBg);
            g.FillPath(pb, pp);
            using var pf = AppleTheme.MakeFont(6.8f, FontStyle.Bold);
            TextRenderer.DrawText(g, pillText, pf, Rectangle.Round(pillRect), pillFg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        // === PRIMARY NAVIGATION ITEMS (Chat, Setup, Models, Settings) ===
        using var fNorm = AppleTheme.MakeFont(9.2f, FontStyle.Regular);
        using var fBold = AppleTheme.MakeFont(9.2f, FontStyle.Bold);
        using var fAdvNorm = AppleTheme.MakeFont(8.5f, FontStyle.Regular);
        using var fAdvBold = AppleTheme.MakeFont(8.5f, FontStyle.Bold);
        using var fToggle = AppleTheme.MakeFont(7.8f, FontStyle.Bold);
        using var fTiny = AppleTheme.MakeFont(7.0f, FontStyle.Bold);

        for (int i = 0; i < _primaryItems.Length; i++)
        {
            DrawNavItem(g, p, _primaryRects[i], _primaryItems[i], i == _hoverZone, isIndented: false, fNorm, fBold, fTiny);
        }

        // === COLLAPSIBLE "ADVANCED TOOLS" TOGGLE ROW ===
        {
            bool hoverToggle = _hoverZone == 50;
            bool hasActiveAdvanced = IsAdvancedTab(_selectedIndex);
            if (hoverToggle)
            {
                using var path = AppleTheme.RoundedRect(_advToggleRect, 7f);
                Color hoverCol = p.IsDark ? Color.FromArgb(26, 27, 32) : Color.FromArgb(224, 227, 234);
                using var fill = new SolidBrush(hoverCol);
                g.FillPath(fill, path);
            }

            string toggleText = _advancedExpanded ? "−  Advanced tools" : "+  Advanced tools";
            Color toggleCol = hoverToggle || _advancedExpanded || hasActiveAdvanced ? p.TextSecondary : p.TextTertiary;
            var toggleTextR = new Rectangle((int)_advToggleRect.X + 10, (int)_advToggleRect.Y, (int)_advToggleRect.Width - 34, (int)_advToggleRect.Height);
            TextRenderer.DrawText(g, toggleText, fToggle, toggleTextR, toggleCol,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            if (!_advancedExpanded && OutdatedPluginsCount > 0)
            {
                DrawMiniBadge(g, _advToggleRect.Right - 24, _advToggleRect.Y + (_advToggleRect.Height - 16) / 2f,
                    OutdatedPluginsCount.ToString(), p.InfoBlue, fTiny);
            }
            else if (!_advancedExpanded && hasActiveAdvanced)
            {
                DrawDot(g, _advToggleRect.Right - 14, _advToggleRect.Y + _advToggleRect.Height / 2f, p.AccentBlue);
            }
        }

        // === EXPANDABLE ADVANCED TOOLS ITEMS (Plugins, Skills, MCP, Hardware) ===
        if (_advancedExpanded)
        {
            // Subtle vertical guide rail connecting indented advanced items
            using var railPen = new Pen(p.IsDark ? Color.FromArgb(46, 48, 56) : Color.FromArgb(212, 216, 224), 1f);
            g.DrawLine(railPen, 15.5f, _advRects[0].Top + 4, 15.5f, _advRects[^1].Bottom - 4);

            for (int i = 0; i < _advancedItems.Length; i++)
            {
                DrawNavItem(g, p, _advRects[i], _advancedItems[i], (10 + i) == _hoverZone, isIndented: true, fAdvNorm, fAdvBold, fTiny);
            }
        }

        float navEnd = _advancedExpanded ? _advRects[^1].Bottom : _advToggleRect.Bottom;
        if (_showUtilityCards && _cmdCardRect.Y - navEnd >= 68 && ActiveModel.Length != 0)
        {
            int y = (int)_cmdCardRect.Top - 57;
            DrawDot(g, 23, y + 10, p.Green);
            const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(g, ActiveModel, fAdvBold, new Rectangle(34, y, Width - 50, 20), p.TextPrimary, flags);
            TextRenderer.DrawText(g, Usage, fToggle, new Rectangle(34, y + 21, Width - 45, 18), p.TextSecondary, flags);
        }

        // === BOTTOM UTILITY CARDS (only render if enough height below nav items) ===
        if (_showUtilityCards)
        {
            // Card 1: Vibrant LIME Primary Utility Card (Command Palette Ctrl+K)
            bool hoverCmd = _hoverZone == 100;
            using (var cp = AppleTheme.RoundedRect(_cmdCardRect, 10f))
            {
                Color c1 = hoverCmd ? p.AccentBlueHover : p.AccentBlue;
                Color c2 = hoverCmd ? p.AccentBlue : p.AccentBluePressed;
                using var grad = new LinearGradientBrush(_cmdCardRect, c1, c2, LinearGradientMode.Horizontal);
                g.FillPath(grad, cp);
            }
            VectorIcons.Draw(g, VectorIconKind.Zap, new RectangleF(_cmdCardRect.X + 12, _cmdCardRect.Y + 15, 17, 17), Color.White, 1.85f);
            using var cardTitleF = AppleTheme.MakeFont(8.6f, FontStyle.Bold);
            using var cardSubF = AppleTheme.MakeFont(7.3f, FontStyle.Regular);
            TextRenderer.DrawText(g, LocalizationService.T("sidebar.quick_cmd", "Quick Command"), cardTitleF,
                new Rectangle((int)_cmdCardRect.X + 37, (int)_cmdCardRect.Y + 6, (int)_cmdCardRect.Width - 44, 18),
                Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, LocalizationService.T("sidebar.quick_cmd_sub", "Ctrl+K · Jump anywhere"), cardSubF,
                new Rectangle((int)_cmdCardRect.X + 37, (int)_cmdCardRect.Y + 24, (int)_cmdCardRect.Width - 44, 16),
                Color.FromArgb(228, 255, 236), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            // Card 2: Sleek Emerald-Tinted Secondary Card (GitHub Repo)
            bool hoverGh = _hoverZone == 101;
            using (var gp = AppleTheme.RoundedRect(_githubCardRect, 10f))
            {
                Color bgCol = p.IsDark
                    ? (hoverGh ? Color.FromArgb(26, 62, 42) : Color.FromArgb(20, 48, 33))
                    : (hoverGh ? Color.FromArgb(216, 245, 226) : Color.FromArgb(228, 249, 235));
                Color borderCol = AppleTheme.WithAlpha(p.AccentBlue, hoverGh ? 145 : 95);
                using var gb = new SolidBrush(bgCol);
                using var gpen = new Pen(borderCol, 1f);
                g.FillPath(gb, gp);
                g.DrawPath(gpen, gp);
            }
            VectorIcons.Draw(g, VectorIconKind.Globe, new RectangleF(_githubCardRect.X + 12, _githubCardRect.Y + 15, 17, 17), p.Green, 1.7f);
            TextRenderer.DrawText(g, LocalizationService.T("sidebar.github", "LIME Harness GitHub"), cardTitleF,
                new Rectangle((int)_githubCardRect.X + 37, (int)_githubCardRect.Y + 6, (int)_githubCardRect.Width - 44, 18),
                p.IsDark ? Color.FromArgb(236, 253, 242) : Color.FromArgb(18, 72, 38),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "synklein/LIME-Hub", cardSubF,
                new Rectangle((int)_githubCardRect.X + 37, (int)_githubCardRect.Y + 24, (int)_githubCardRect.Width - 44, 16),
                p.Green, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        // Card 3: Bottom Version + Check Updates Pill (identical to "v0.7.0 | Check updates")
        if (_showVersionCard)
        {
            bool hoverVer = _hoverZone == 102;
            bool hasUpd = !string.IsNullOrWhiteSpace(AvailableUpdateVersion);
            using (var vp = AppleTheme.RoundedRect(_versionCardRect, 9f))
            {
                Color vBg = p.IsDark
                    ? (hoverVer ? Color.FromArgb(36, 37, 44) : Color.FromArgb(26, 27, 32))
                    : (hoverVer ? Color.FromArgb(245, 247, 252) : Color.White);
                Color vBorder = hasUpd
                    ? AppleTheme.WithAlpha(p.AccentBlue, 150)
                    : (p.IsDark ? Color.FromArgb(46, 47, 55) : Color.FromArgb(216, 219, 228));
                using var vb = new SolidBrush(vBg);
                using var vpen = new Pen(vBorder, 1f);
                g.FillPath(vb, vp);
                g.DrawPath(vpen, vp);
            }

            using var verLeftF = AppleTheme.MakeFont(8.4f, FontStyle.Bold);
            using var verRightF = AppleTheme.MakeFont(8.0f, hasUpd ? FontStyle.Bold : FontStyle.Regular);
            TextRenderer.DrawText(g, AppVersionText, verLeftF,
                new Rectangle((int)_versionCardRect.X + 12, (int)_versionCardRect.Y, 64, (int)_versionCardRect.Height),
                p.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            string rightTxt = hasUpd ? $"Update v{AvailableUpdateVersion}" : LocalizationService.T("sidebar.check_updates", "Check updates");
            Color rightCol = hasUpd ? p.Green : (hoverVer ? p.TextPrimary : p.TextSecondary);
            TextRenderer.DrawText(g, rightTxt, verRightF,
                new Rectangle((int)_versionCardRect.X + 74, (int)_versionCardRect.Y, (int)_versionCardRect.Width - 84, (int)_versionCardRect.Height),
                rightCol, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    private void DrawNavItem(
        Graphics g,
        ApplePalette p,
        RectangleF r,
        (int TabIndex, string Key, string Fallback, VectorIconKind Icon) item,
        bool hover,
        bool isIndented,
        Font fNorm,
        Font fBold,
        Font fTiny)
    {
        int tabIdx = item.TabIndex;
        bool active = tabIdx == _selectedIndex || (tabIdx == 1 && _selectedIndex is 2 or 3);
        float radius = isIndented ? 8f : 9f;

        if (active)
        {
            using var path = AppleTheme.RoundedRect(r, radius);
            Color fillCol = p.IsDark ? Color.FromArgb(34, 35, 42) : Color.White;
            Color borderCol = p.IsDark ? Color.FromArgb(52, 54, 64) : Color.FromArgb(216, 219, 228);
            using var fill = new SolidBrush(fillCol);
            using var pen = new Pen(borderCol, 1f);
            g.FillPath(fill, path);
            g.DrawPath(pen, path);

            // Crisp LIME indicator strip on left edge of active item
            float barPad = isIndented ? 6f : 8f;
            using var barPath = AppleTheme.RoundedRect(new RectangleF(r.X + 3, r.Y + barPad, 3.0f, r.Height - barPad * 2f), 1.5f);
            using var bar = new SolidBrush(p.AccentBlue);
            g.FillPath(bar, barPath);
        }
        else if (hover)
        {
            using var path = AppleTheme.RoundedRect(r, radius);
            Color hoverCol = p.IsDark ? Color.FromArgb(26, 27, 32) : Color.FromArgb(224, 227, 234);
            using var fill = new SolidBrush(hoverCol);
            g.FillPath(fill, path);
        }

        float iconSize = isIndented ? 13.5f : 15f;
        float iconLeft = isIndented ? 11f : 14f;
        Color iconCol = active ? p.AccentBlue : p.TextSecondary;
        VectorIcons.Draw(g, item.Icon, new RectangleF(r.X + iconLeft, r.Y + (r.Height - iconSize) / 2f, iconSize, iconSize), iconCol, isIndented ? 1.55f : 1.65f);

        int textOffset = isIndented ? 32 : 38;
        int rightReserve = isIndented ? 44 : 52;
        var textR = new Rectangle((int)r.X + textOffset, (int)r.Y, (int)r.Width - rightReserve, (int)r.Height);
        string rawLabel = LocalizationService.T(item.Key, item.Fallback);
        string navLabel = tabIdx == 4 && string.Equals(rawLabel, "Strata & Models", StringComparison.OrdinalIgnoreCase)
            ? "Models"
            : rawLabel;
        TextRenderer.DrawText(g, navLabel, active ? fBold : fNorm, textR, active ? p.TextPrimary : p.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // Live status indicators mapped by real TabIndex
        if (tabIdx == 8 && (DshRunning || StrataOnline))
        {
            DrawDot(g, r.Right - 14, r.Y + r.Height / 2f, DshRunning ? p.AccentBlue : p.Orange);
        }
        else if (tabIdx == 0 && (StrataOnline || DshRunning))
        {
            DrawDot(g, r.Right - 14, r.Y + r.Height / 2f, StrataOnline ? p.AccentBlue : p.TextTertiary);
        }
        else if (tabIdx == 1 && OutdatedPluginsCount > 0)
        {
            DrawMiniBadge(g, r.Right - 24, r.Y + (r.Height - 16) / 2f, OutdatedPluginsCount.ToString(), p.InfoBlue, fTiny);
        }
        else if (tabIdx == 4 && PendingChangesCount > 0)
        {
            DrawMiniBadge(g, r.Right - 24, r.Y + (r.Height - 16) / 2f, PendingChangesCount.ToString(), p.Orange, fTiny);
        }
        else if (tabIdx == 5 && HasGpuTelemetry)
        {
            DrawDot(g, r.Right - 14, r.Y + r.Height / 2f, p.TextTertiary);
        }
    }

    private static void DrawDot(Graphics g, float cx, float cy, Color col)
    {
        using var br = new SolidBrush(col);
        g.FillEllipse(br, cx - 3f, cy - 3f, 6f, 6f);
    }

    private static void DrawMiniBadge(Graphics g, float x, float y, string text, Color bg, Font font)
    {
        var r = new RectangleF(x, y, 18, 16);
        using var bp = AppleTheme.RoundedRect(r, 8f);
        using var bb = new SolidBrush(bg);
        g.FillPath(bb, bp);
        TextRenderer.DrawText(g, text, font, Rectangle.Round(r), Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

/// <summary>
/// Spacious modern page header matching the VODKA-style bold title + muted subtitle layout.
/// </summary>
public sealed class StudioPageHeaderControl : Control
{
    public StudioPageHeaderControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Height = 56;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Title { get; set; } = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Subtitle { get; set; } = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int RightReserve { get; set; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = AppleTheme.Current;

        int maxW = Math.Max(140, Width - RightReserve);
        using var titleFont = AppleTheme.MakeFont(18.5f, FontStyle.Bold);
        using var subFont = AppleTheme.MakeFont(8.6f, FontStyle.Regular);

        TextRenderer.DrawText(g, Title, titleFont, new Rectangle(0, 0, maxW, 34), p.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, Subtitle, subFont, new Rectangle(0, 34, maxW, 20), p.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>
/// 3-column hero telemetry metric strip modeled after the VODKA FPS/Frame Time/Session banner,
/// using LIME Harness's vibrant Lime Green left accent bar and crisp charcoal surfaces.
/// </summary>
public sealed class HeroMetricStripControl : Control
{
    private HeroMetricCell[] _cells = [];
    private int _hoverCol = -1;

    public event EventHandler<int>? CellClicked;

    public HeroMetricStripControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Height = 82;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public HeroMetricCell[] Cells
    {
        get => _cells;
        set { _cells = value ?? []; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ClickableCells { get; set; }

    private int HitCell(Point pt)
    {
        if (!ClickableCells || _cells.Length == 0) return -1;
        int colW = Width / _cells.Length;
        return Math.Clamp(pt.X / Math.Max(1, colW), 0, _cells.Length - 1);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitCell(e.Location);
        if (h != _hoverCol)
        {
            _hoverCol = h;
            Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hoverCol != -1) { _hoverCol = -1; Cursor = Cursors.Default; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && ClickableCells)
        {
            int c = HitCell(e.Location);
            if (c >= 0) CellClicked?.Invoke(this, c);
        }
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = AppleTheme.Current;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var outerPath = AppleTheme.RoundedRect(rect, 11f);
        using (var bg = new SolidBrush(p.CardBackground))
            g.FillPath(bg, outerPath);

        if (_cells.Length > 0)
        {
            float colW = rect.Width / _cells.Length;

            // Subtle elevated tint on first primary metric cell (matching the highlighted first cell in reference UI)
            var state = g.Save();
            g.SetClip(outerPath);

            var firstRect = new RectangleF(rect.X, rect.Y, colW, rect.Height);
            using (var fb = new SolidBrush(p.IsDark ? Color.FromArgb(40, 42, 50) : Color.FromArgb(242, 249, 244)))
                g.FillRectangle(fb, firstRect);

            if (_hoverCol >= 0 && _hoverCol < _cells.Length)
            {
                var hr = new RectangleF(rect.X + _hoverCol * colW, rect.Y, colW, rect.Height);
                using var hb = new SolidBrush(AppleTheme.WithAlpha(p.AccentBlue, p.IsDark ? 18 : 14));
                g.FillRectangle(hb, hr);
            }

            // Crisp LIME vertical bar along the left edge of the hero strip
            using (var accentBar = new SolidBrush(p.AccentBlue))
                g.FillRectangle(accentBar, rect.X, rect.Y, 3.5f, rect.Height);

            // Hairline vertical dividers
            using var divPen = new Pen(p.CardDivider, 1f);
            for (int i = 1; i < _cells.Length; i++)
            {
                float dx = rect.X + i * colW;
                g.DrawLine(divPen, dx, rect.Y + 1, dx, rect.Bottom - 1);
            }

            g.Restore(state);

            using var labelFont = AppleTheme.MakeFont(7.3f, FontStyle.Bold);
            using var valueFont = AppleTheme.MakeFont(17.5f, FontStyle.Bold);
            using var unitFont = AppleTheme.MakeFont(8.8f, FontStyle.Regular);

            for (int i = 0; i < _cells.Length; i++)
            {
                var cell = _cells[i];
                int cx = (int)(rect.X + i * colW) + 18;
                int cw = Math.Max(60, (int)colW - 28);

                TextRenderer.DrawText(g, cell.Label.ToUpperInvariant(), labelFont,
                    new Rectangle(cx, 13, cw, 16), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                var valFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
                var valSz = TextRenderer.MeasureText(g, cell.Value, valueFont, new Size(int.MaxValue, 40), valFlags);
                Color valCol = cell.AccentValue ? p.Green : p.TextPrimary;
                int valW = Math.Min(cw, valSz.Width + 6);
                bool needsEllipsis = valSz.Width > cw;
                TextRenderer.DrawText(g, cell.Value, valueFont,
                    new Rectangle(cx, 32, valW, 36), valCol,
                    needsEllipsis ? (valFlags | TextFormatFlags.EndEllipsis) : valFlags);

                if (!string.IsNullOrEmpty(cell.Unit) && valW + 8 < cw)
                {
                    int ux = cx + valW + 4;
                    int uw = cw - valW - 4;
                    TextRenderer.DrawText(g, cell.Unit, unitFont,
                        new Rectangle(ux, 41, uw, 22), p.TextSecondary,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                }
            }
        }

        using var borderPen = new Pen(p.CardBorder, 1f);
        g.DrawPath(borderPen, outerPath);
    }
}

/// <summary>
/// Compact VODKA-style horizontal pill selector (e.g. "8GB Turbo | Best for My PC | Lossless Fast | Max Speed | Stock")
/// with LIME Green active pill highlight.
/// </summary>
public sealed class LimePillGroupControl : Control
{
    private string[] _items = [];
    private int _selectedIndex = -1;
    private int _hoverIndex = -1;
    private RectangleF[] _itemRects = [];

    public event EventHandler<int>? ItemClicked;

    public LimePillGroupControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Height = 32;
        Cursor = Cursors.Hand;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string[] Items
    {
        get => _items;
        set { _items = value ?? []; AutoSizeAndLayout(); Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set { _selectedIndex = value; Invalidate(); }
    }

    public int ComputePreferredWidth()
    {
        if (_items.Length == 0) return 60;
        using var f = AppleTheme.MakeFont(8.2f, FontStyle.Bold);
        float x = 4f;
        foreach (var item in _items)
        {
            var sz = TextRenderer.MeasureText(item, f, Size.Empty, TextFormatFlags.NoPadding);
            x += sz.Width + 22f;
        }
        return (int)Math.Ceiling(x + 4f);
    }

    private void AutoSizeAndLayout()
    {
        if (_items.Length == 0) { _itemRects = []; return; }
        _itemRects = new RectangleF[_items.Length];
        using var f = AppleTheme.MakeFont(8.2f, FontStyle.Bold);
        var widths = new float[_items.Length];
        float total = 0f;
        for (int i = 0; i < _items.Length; i++)
        {
            var sz = TextRenderer.MeasureText(_items[i], f, Size.Empty, TextFormatFlags.NoPadding);
            widths[i] = sz.Width + 22f;
            total += widths[i];
        }
        float scale = (Width - 8f) / Math.Max(1f, total);
        float x = 4f;
        for (int i = 0; i < _items.Length; i++)
        {
            float w = widths[i] * scale;
            _itemRects[i] = new RectangleF(x, 4f, w, Height - 8f);
            x += w;
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        AutoSizeAndLayout();
    }

    private int HitItem(Point pt)
    {
        for (int i = 0; i < _itemRects.Length; i++)
            if (_itemRects[i].Contains(pt)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitItem(e.Location);
        if (h != _hoverIndex) { _hoverIndex = h; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hoverIndex = -1;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Enabled)
        {
            int idx = HitItem(e.Location);
            if (idx >= 0)
            {
                _selectedIndex = idx;
                Invalidate();
                ItemClicked?.Invoke(this, idx);
            }
        }
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        AutoSizeAndLayout();
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = AppleTheme.Current;

        var track = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var tp = AppleTheme.RoundedRect(track, 8f))
        {
            Color tBg = p.IsDark ? Color.FromArgb(20, 21, 26) : Color.FromArgb(230, 232, 238);
            Color tBorder = p.IsDark ? Color.FromArgb(44, 45, 53) : Color.FromArgb(208, 211, 220);
            using var tb = new SolidBrush(tBg);
            using var tpen = new Pen(tBorder, 1f);
            g.FillPath(tb, tp);
            g.DrawPath(tpen, tp);
        }

        using var fNorm = AppleTheme.MakeFont(8.1f, FontStyle.Regular);
        using var fBold = AppleTheme.MakeFont(8.1f, FontStyle.Bold);

        for (int i = 0; i < _items.Length; i++)
        {
            var r = _itemRects[i];
            bool active = i == _selectedIndex;
            bool hover = i == _hoverIndex && Enabled;

            if (active)
            {
                using var sp = AppleTheme.RoundedRect(r, 6f);
                using var sb = new SolidBrush(Enabled ? p.AccentBlue : AppleTheme.WithAlpha(p.AccentBlue, 120));
                g.FillPath(sb, sp);
            }
            else if (hover)
            {
                using var hp = AppleTheme.RoundedRect(r, 6f);
                using var hb = new SolidBrush(p.IsDark ? Color.FromArgb(36, 37, 44) : Color.FromArgb(218, 221, 229));
                g.FillPath(hb, hp);
            }

            Color fg = active
                ? Color.White
                : (Enabled ? (hover ? p.TextPrimary : p.TextSecondary) : p.TextTertiary);

            TextRenderer.DrawText(g, _items[i], active ? fBold : fNorm, Rectangle.Round(r), fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}

/// <summary>
/// Inset rounded content viewport panel that frames the main tab surface inside the dark shell.
/// </summary>
public sealed class StudioCanvasHostPanel : Panel
{
    public StudioCanvasHostPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw,
            true);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0084 && FindForm() is MainForm mf &&
            mf.WindowState == FormWindowState.Normal && !mf.IsFullscreenMode)
        {
            long lp = m.LParam.ToInt64();
            var pt = mf.PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
            if (pt.X >= mf.ClientSize.Width - 6)
            {
                m.Result = (IntPtr)(-1);
                return;
            }
        }
        base.WndProc(ref m);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var p = AppleTheme.Current;

        using (var shell = new SolidBrush(p.ShellBackground))
            g.FillRectangle(shell, ClientRectangle);

        var rect = new RectangleF(0.5f, 0.5f, Width - 10f, Height - 1f);
        using var path = AppleTheme.RoundedRect(rect, 13f);
        using (var bg = new SolidBrush(p.CanvasBackground))
            g.FillPath(bg, path);
        using (var pen = new Pen(p.CanvasBorder, 1f))
            g.DrawPath(pen, path);
    }
}
