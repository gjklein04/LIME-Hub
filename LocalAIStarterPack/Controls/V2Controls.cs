using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack.Controls;

/// <summary>
/// Responsive left sidebar navigation shown automatically when LIME Harness is widened (&gt;= 1060px) or maximized.
/// Displays crisp SVG vector icons, active LIME highlight pill, live Strata/DSH health dots, and pending-changes badge.
/// </summary>
public sealed class WideSidebarNavControl : Control
{
    private readonly (string Label, VectorIconKind Icon)[] _items =
    [
        ("Setup",         VectorIconKind.Sparkles),
        ("Plugins & Hub", VectorIconKind.Blocks),
        ("Skills Hub",    VectorIconKind.Layers),
        ("MCP Servers",   VectorIconKind.Server),
        ("Strata Tweaks", VectorIconKind.Zap),
        ("Hardware",      VectorIconKind.Cpu),
    ];

    private int _selectedIndex;
    private int _hoverIndex = -1;

    public event EventHandler? SelectedIndexChanged;

    public WideSidebarNavControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw,
            true);
        Width = 190;
        Cursor = Cursors.Hand;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int next = Math.Clamp(value, 0, _items.Length - 1);
            if (_selectedIndex == next) return;
            _selectedIndex = next;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SetSelectedSilent(int idx)
    {
        _selectedIndex = Math.Clamp(idx, 0, _items.Length - 1);
        Invalidate();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool StrataOnline { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool DshRunning { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int PendingChangesCount { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string LiveTelemetryLine { get; set; } = "";

    private const int TopPad = 14;
    private const int RowH = 38;

    private int HitIndex(Point pt)
    {
        int idx = (pt.Y - TopPad) / RowH;
        return idx >= 0 && idx < _items.Length && pt.X >= 8 && pt.X <= Width - 8 ? idx : -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitIndex(e.Location);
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
        if (e.Button == MouseButtons.Left)
        {
            int hit = HitIndex(e.Location);
            if (hit >= 0) SelectedIndex = hit;
        }
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = AppleTheme.Current;

        using (var bg = new SolidBrush(p.IsDark ? Color.FromArgb(24, 24, 28) : Color.FromArgb(244, 245, 248)))
            g.FillRectangle(bg, ClientRectangle);
        using (var sep = new Pen(p.TitleBarSeparator, 1f))
            g.DrawLine(sep, Width - 1, 0, Width - 1, Height);

        using var fNorm = AppleTheme.MakeFont(8.8f, FontStyle.Regular);
        using var fBold = AppleTheme.MakeFont(8.8f, FontStyle.Bold);
        using var fTiny = AppleTheme.MakeFont(7.2f, FontStyle.Bold);

        for (int i = 0; i < _items.Length; i++)
        {
            var r = new RectangleF(10, TopPad + i * RowH + 2, Width - 20, RowH - 4);
            bool active = i == _selectedIndex;
            bool hover = i == _hoverIndex;

            if (active)
            {
                using var path = AppleTheme.RoundedRect(r, 8f);
                using var fill = new SolidBrush(AppleTheme.WithAlpha(p.AccentBlue, p.IsDark ? 34 : 22));
                using var pen = new Pen(AppleTheme.WithAlpha(p.AccentBlue, p.IsDark ? 95 : 70), 1f);
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
                using var bar = new SolidBrush(p.AccentBlue);
                g.FillRectangle(bar, r.X + 2, r.Y + 8, 3, r.Height - 16);
            }
            else if (hover)
            {
                using var path = AppleTheme.RoundedRect(r, 8f);
                using var fill = new SolidBrush(p.RowHover);
                g.FillPath(fill, path);
            }

            Color iconCol = active ? p.AccentBlue : p.TextSecondary;
            VectorIcons.Draw(g, _items[i].Icon, new RectangleF(r.X + 12, r.Y + (r.Height - 15) / 2f, 15, 15), iconCol, 1.6f);

            var textR = new Rectangle((int)r.X + 34, (int)r.Y, (int)r.Width - 44, (int)r.Height);
            TextRenderer.DrawText(g, _items[i].Label, active ? fBold : fNorm, textR, active ? p.TextPrimary : p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            // Show pending changes pill on Setup/Strata/Plugins if staged
            if (PendingChangesCount > 0 && i == 4)
            {
                var badgeR = new RectangleF(r.Right - 24, r.Y + (r.Height - 16) / 2f, 18, 16);
                using var bp = AppleTheme.RoundedRect(badgeR, 8f);
                using var bb = new SolidBrush(p.Orange);
                g.FillPath(bb, bp);
                TextRenderer.DrawText(g, PendingChangesCount.ToString(), fTiny, Rectangle.Round(badgeR), Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        // Bottom live status card inside sidebar
        int cardH = 82;
        var statusCard = new RectangleF(10, Height - cardH - 14, Width - 20, cardH);
        using (var sp = AppleTheme.RoundedRect(statusCard, 9f))
        {
            using var sb = new SolidBrush(p.CardBackground);
            using var pen = new Pen(p.CardBorder, 1f);
            g.FillPath(sb, sp);
            g.DrawPath(pen, sp);
        }

        using var sf = AppleTheme.MakeFont(7.6f, FontStyle.Bold);
        using var mf = AppleTheme.MakeFont(7.3f, FontStyle.Regular);

        // Strata dot
        DrawStatusDot(g, statusCard.X + 10, statusCard.Y + 14, StrataOnline ? p.Green : p.TextTertiary);
        TextRenderer.DrawText(g, StrataOnline ? "Strata API: Live" : "Strata API: Off", sf,
            new Rectangle((int)statusCard.X + 22, (int)statusCard.Y + 8, (int)statusCard.Width - 28, 18),
            StrataOnline ? p.Green : p.TextSecondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        // DSH dot
        DrawStatusDot(g, statusCard.X + 10, statusCard.Y + 36, DshRunning ? p.Green : p.TextTertiary);
        TextRenderer.DrawText(g, DshRunning ? "DSH: Running" : "DSH: Closed", sf,
            new Rectangle((int)statusCard.X + 22, (int)statusCard.Y + 30, (int)statusCard.Width - 28, 18),
            DshRunning ? p.TextPrimary : p.TextSecondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        string tip = string.IsNullOrWhiteSpace(LiveTelemetryLine) ? "Press Ctrl+K to jump" : LiveTelemetryLine;
        TextRenderer.DrawText(g, tip, mf,
            new Rectangle((int)statusCard.X + 10, (int)statusCard.Y + 54, (int)statusCard.Width - 20, 18),
            p.TextTertiary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private static void DrawStatusDot(Graphics g, float x, float y, Color color)
    {
        using var br = new SolidBrush(color);
        g.FillEllipse(br, x, y, 7, 7);
    }
}

/// <summary>
/// Stacked visual VRAM Budget &amp; Quant Fit meter showing Model Weights + KV Cache + Reserve against GPU VRAM.
/// </summary>
public sealed class VramBudgetBarControl : Control
{
    private VramFitEstimate _estimate = new();

    public VramBudgetBarControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Height = 58;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public VramFitEstimate Estimate
    {
        get => _estimate;
        set { _estimate = value; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = AppleTheme.Current;
        var est = _estimate;

        using var hf = AppleTheme.MakeFont(8.1f, FontStyle.Bold);
        using var sf = AppleTheme.MakeFont(7.5f, FontStyle.Regular);

        string leftTitle = $"VRAM Fit Estimate: {est.TotalNeededGb:0.0} GB / {est.GpuVramGb:0.0} GB GPU";
        string rightLegend = $"Weights {est.ModelWeightsGb:0.#}G  •  KV {est.KvCacheGb:0.#}G  •  Reserve {est.ReserveGb:0.#}G";
        TextRenderer.DrawText(g, leftTitle, hf, new Rectangle(0, 0, Width / 2 + 20, 18),
            est.FitsFullyInVram ? p.Green : p.Orange, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, rightLegend, sf, new Rectangle(Width / 2 - 40, 0, Width / 2 + 40, 18),
            p.TextSecondary, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // Bar track
        var track = new RectangleF(0, 22, Width - 1, 12);
        using (var tp = AppleTheme.RoundedRect(track, 6f))
        {
            using var tb = new SolidBrush(p.IsDark ? Color.FromArgb(40, 40, 46) : Color.FromArgb(228, 230, 236));
            g.FillPath(tb, tp);
        }

        double scaleMax = Math.Max(est.GpuVramGb, est.TotalNeededGb);
        if (scaleMax > 0.1)
        {
            float wWeights = (float)(track.Width * (est.ModelWeightsGb / scaleMax));
            float wKv = (float)(track.Width * (est.KvCacheGb / scaleMax));
            float wRes = (float)(track.Width * (est.ReserveGb / scaleMax));

            using (var clip = AppleTheme.RoundedRect(track, 6f))
            {
                g.SetClip(clip);
                using (var b1 = new SolidBrush(est.FitsFullyInVram ? p.Green : p.Orange))
                    g.FillRectangle(b1, track.X, track.Y, wWeights, track.Height);
                using (var b2 = new SolidBrush(p.InfoBlue))
                    g.FillRectangle(b2, track.X + wWeights, track.Y, wKv, track.Height);
                using (var b3 = new SolidBrush(p.Purple))
                    g.FillRectangle(b3, track.X + wWeights + wKv, track.Y, wRes, track.Height);
                g.ResetClip();
            }

            // Vertical GPU limit marker if spilling
            if (!est.FitsFullyInVram)
            {
                float limitX = (float)(track.Width * (est.GpuVramGb / scaleMax));
                using var lp = new Pen(Color.White, 2f);
                g.DrawLine(lp, limitX, track.Y - 2, limitX, track.Bottom + 2);
            }
        }

        TextRenderer.DrawText(g, est.VerdictText, sf, new Rectangle(0, 38, Width, 18),
            est.FitsFullyInVram ? p.TextSecondary : p.Orange,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

public sealed record CommandPaletteEntry(string Title, string Subtitle, string Category, VectorIconKind Icon, Action Execute);

/// <summary>
/// Global Ctrl+K quick command palette for fuzzy-jumping to any tab, Strata preset, plugin, MCP server, skill, or action.
/// </summary>
public sealed class CommandPaletteDialog : Form
{
    public CommandPaletteEntry? Selection { get; private set; }
    private readonly List<CommandPaletteEntry> _all;
    private List<CommandPaletteEntry> _filtered;
    private readonly TextBox _input;
    private readonly ListBox _list;

    public CommandPaletteDialog(List<CommandPaletteEntry> entries)
    {
        _all = entries;
        _filtered = entries.ToList();

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        Size = new Size(560, 420);
        KeyPreview = true;

        var p = AppleTheme.Current;
        BackColor = p.WindowBackground;

        var header = new AppleRoundedInputPanel { Location = new Point(12, 12), Size = new Size(Width - 24, 38), CornerRadius = 10f, FillColor = p.CardBackground };
        header.Paint += (_, e) =>
        {
            VectorIcons.Draw(e.Graphics, VectorIconKind.Sparkles, new RectangleF(11, 11, 16, 16), p.AccentBlue, 1.6f);
        };

        _input = new TextBox
        {
            Location = new Point(35, 9),
            Size = new Size(header.Width - 48, 22),
            Font = AppleTheme.MakeFont(10.0f),
            PlaceholderText = "Type a command, tab, preset, plugin, or MCP server… (Esc to close)",
        };
        _input.TextChanged += (_, _) => FilterList();
        _input.KeyDown += Input_KeyDown;
        header.AttachTextBox(_input);
        Controls.Add(header);

        _list = new ListBox
        {
            Location = new Point(12, 58),
            Size = new Size(Width - 24, Height - 72),
            BorderStyle = BorderStyle.None,
            BackColor = p.CardBackground,
            ForeColor = p.TextPrimary,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 42,
            IntegralHeight = false,
        };
        _list.DrawItem += List_DrawItem;
        _list.DoubleClick += (_, _) => ExecuteSelected();
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ExecuteSelected(); }
            else if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
        };
        Controls.Add(_list);

        FilterList();
        Shown += (_, _) => { Activate(); _input.Focus(); };
        Deactivate += (_, _) => { if (Visible && DialogResult == DialogResult.None) DialogResult = DialogResult.Cancel; };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmHelper.ApplyModernBorderWindow(Handle, AppleTheme.Current.IsDark, AppleTheme.Current.AccentBlue);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); e.Handled = true; }
        base.OnKeyDown(e);
    }

    private void Input_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Down && _list.Items.Count > 0)
        {
            e.SuppressKeyPress = true;
            _list.SelectedIndex = Math.Min(_list.Items.Count - 1, _list.SelectedIndex + 1);
        }
        else if (e.KeyCode == Keys.Up && _list.Items.Count > 0)
        {
            e.SuppressKeyPress = true;
            _list.SelectedIndex = Math.Max(0, _list.SelectedIndex - 1);
        }
        else if (e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            ExecuteSelected();
        }
        else if (e.KeyCode == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
    }

    private void FilterList()
    {
        string q = _input.Text.Trim();
        _filtered = string.IsNullOrWhiteSpace(q)
            ? _all.Take(30).ToList()
            : _all.Where(x =>
                x.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.Subtitle.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.Category.Contains(q, StringComparison.OrdinalIgnoreCase))
              .Take(30)
              .ToList();

        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var item in _filtered) _list.Items.Add(item);
        if (_list.Items.Count > 0) _list.SelectedIndex = 0;
        _list.EndUpdate();
    }

    private void ExecuteSelected()
    {
        if (_list.SelectedIndex < 0 || _list.SelectedIndex >= _filtered.Count) return;
        Selection = _filtered[_list.SelectedIndex];
        DialogResult = DialogResult.OK;
    }

    private void List_DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _filtered.Count) return;
        var item = _filtered[e.Index];
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = AppleTheme.Current;

        bool sel = (e.State & DrawItemState.Selected) != 0;
        using (var bg = new SolidBrush(sel ? AppleTheme.WithAlpha(p.AccentBlue, p.IsDark ? 42 : 24) : p.CardBackground))
            g.FillRectangle(bg, e.Bounds);

        VectorIcons.Draw(g, item.Icon, new RectangleF(e.Bounds.X + 10, e.Bounds.Y + 13, 15, 15), sel ? p.AccentBlue : p.TextSecondary, 1.55f);

        using var tf = AppleTheme.MakeFont(8.8f, FontStyle.Bold);
        using var sf = AppleTheme.MakeFont(7.6f, FontStyle.Regular);
        using var cf = AppleTheme.MakeFont(7.2f, FontStyle.Bold);

        int catW = 78;
        int textW = Math.Max(100, e.Bounds.Width - 40 - catW);
        TextRenderer.DrawText(g, item.Title, tf, new Rectangle(e.Bounds.X + 34, e.Bounds.Y + 4, textW, 18), p.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, item.Subtitle, sf, new Rectangle(e.Bounds.X + 34, e.Bounds.Y + 22, textW, 16), p.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, item.Category, cf, new Rectangle(e.Bounds.Right - catW - 8, e.Bounds.Y, catW, e.Bounds.Height),
            sel ? p.AccentBlue : p.TextTertiary, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

/// <summary>
/// Built-in LIME Style UI Theme Customizer for dsh-claude-style (accent color, custom wordmark, custom logo).
/// </summary>
public sealed class LimeThemeCustomizerDialog : Form
{
    public LimeAccentPreset SelectedAccent { get; private set; } = LimeThemeCustomizerService.AccentPresets[0];
    public string? CustomWordmark => string.IsNullOrWhiteSpace(_txtWordmark.Text) ? null : _txtWordmark.Text.Trim();
    public string? CustomLogoPath => string.IsNullOrWhiteSpace(_txtLogo.Text) ? null : _txtLogo.Text.Trim();

    private readonly TextBox _txtWordmark;
    private readonly TextBox _txtLogo;

    public LimeThemeCustomizerDialog()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        Size = new Size(490, 316);

        var p = AppleTheme.Current;
        BackColor = p.WindowBackground;

        var lblTitle = new Label
        {
            Text = "Customize LIME Style UI (dsh-claude-style)",
            Location = new Point(20, 16),
            Size = new Size(450, 24),
            Font = AppleTheme.MakeFont(11.0f, FontStyle.Bold),
            ForeColor = p.TextPrimary,
            BackColor = Color.Transparent,
        };
        Controls.Add(lblTitle);

        var lblSub = new Label
        {
            Text = "Customize the accent color, wordmark text, or logo on your LIME Style theme.",
            Location = new Point(20, 40),
            Size = new Size(450, 18),
            Font = AppleTheme.MakeFont(8.0f),
            ForeColor = p.TextSecondary,
            BackColor = Color.Transparent,
        };
        Controls.Add(lblSub);

        var lblAccent = new Label
        {
            Text = "ACCENT COLOR PALETTE",
            Location = new Point(20, 68),
            Size = new Size(260, 16),
            Font = AppleTheme.MakeFont(7.4f, FontStyle.Bold),
            ForeColor = p.TextSecondary,
            BackColor = Color.Transparent,
        };
        Controls.Add(lblAccent);

        var swatchButtons = new List<(AppleButton Btn, LimeAccentPreset Preset)>();
        int sx = 20;
        int sy = 88;
        foreach (var preset in LimeThemeCustomizerService.AccentPresets)
        {
            var cap = preset;
            var btn = new AppleButton
            {
                Text = preset.Name,
                Variant = preset == SelectedAccent ? AppleButtonVariant.Primary : AppleButtonVariant.Secondary,
                CornerRadius = 7f,
                FontSizePt = 7.7f,
                Size = new Size(144, 28),
                Location = new Point(sx, sy),
            };
            btn.Click += (_, _) =>
            {
                SelectedAccent = cap;
                foreach (var pair in swatchButtons)
                    pair.Btn.Variant = pair.Preset == SelectedAccent ? AppleButtonVariant.Primary : AppleButtonVariant.Secondary;
            };
            swatchButtons.Add((btn, cap));
            Controls.Add(btn);
            sx += 152;
            if (sx > 340) { sx = 20; sy += 34; }
        }

        var lblWord = new Label
        {
            Text = "CUSTOM WORDMARK TEXT (OPTIONAL — LEAVE BLANK TO KEEP 'LIME')",
            Location = new Point(20, 164),
            Size = new Size(450, 16),
            Font = AppleTheme.MakeFont(7.4f, FontStyle.Bold),
            ForeColor = p.TextSecondary,
            BackColor = Color.Transparent,
        };
        Controls.Add(lblWord);

        var wrapWord = new AppleRoundedInputPanel { Location = new Point(20, 182), Size = new Size(450, 30), CornerRadius = 9f, FillColor = p.CardBackground };
        _txtWordmark = new TextBox
        {
            Location = new Point(10, 6),
            Size = new Size(430, 20),
            Font = AppleTheme.MakeFont(8.8f),
            PlaceholderText = "e.g. LIME, LOCAL AI, STUDIO...",
        };
        wrapWord.AttachTextBox(_txtWordmark);
        Controls.Add(wrapWord);

        var lblLogo = new Label
        {
            Text = "CUSTOM LOGO IMAGE (.PNG / .SVG — OPTIONAL)",
            Location = new Point(20, 218),
            Size = new Size(450, 16),
            Font = AppleTheme.MakeFont(7.4f, FontStyle.Bold),
            ForeColor = p.TextSecondary,
            BackColor = Color.Transparent,
        };
        Controls.Add(lblLogo);

        var wrapLogo = new AppleRoundedInputPanel { Location = new Point(20, 236), Size = new Size(358, 30), CornerRadius = 9f, FillColor = p.CardBackground };
        _txtLogo = new TextBox
        {
            Location = new Point(10, 6),
            Size = new Size(338, 20),
            Font = AppleTheme.MakeFont(8.4f),
            PlaceholderText = "Optional path to a .png or .svg logo...",
        };
        wrapLogo.AttachTextBox(_txtLogo);
        Controls.Add(wrapLogo);

        var btnBrowse = new AppleButton
        {
            Text = "Browse…",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 7f,
            FontSizePt = 8.0f,
            Size = new Size(84, 26),
            Location = new Point(386, 237),
        };
        btnBrowse.Click += (_, _) =>
        {
            using var ofd = new OpenFileDialog { Filter = "Images (*.svg;*.png;*.webp)|*.svg;*.png;*.webp|All files (*.*)|*.*" };
            if (ofd.ShowDialog(this) == DialogResult.OK) _txtLogo.Text = ofd.FileName;
        };
        Controls.Add(btnBrowse);

        var btnCancel = new AppleButton
        {
            Text = "Cancel",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 7f,
            Size = new Size(92, 30),
            Location = new Point(272, 274),
        };
        btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(btnCancel);

        var btnApply = new AppleButton
        {
            Text = "Apply Theme",
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 7f,
            Size = new Size(100, 30),
            Location = new Point(370, 274),
        };
        btnApply.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        Controls.Add(btnApply);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmHelper.ApplyModernBorderWindow(Handle, AppleTheme.Current.IsDark, AppleTheme.Current.WindowBorder);
    }
}

/// <summary>
/// Clean dialog to create a brand-new minimal DSH profile or clone an existing one.
/// </summary>
public sealed class NewDshProfileDialog : Form
{
    public string ProfileName => _txtName.Text.Trim();
    public string? CloneFromProfile => _chkClone.Checked ? _sourceProfile : null;

    private readonly TextBox _txtName;
    private readonly AppleCheckBox _chkClone;
    private readonly string _sourceProfile;

    public NewDshProfileDialog(string currentProfile)
    {
        _sourceProfile = currentProfile;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        Size = new Size(420, 224);

        var p = AppleTheme.Current;
        BackColor = p.WindowBackground;

        Controls.Add(new Label
        {
            Text = "Create LIME Harness App Profile",
            Location = new Point(20, 16),
            Size = new Size(380, 24),
            Font = AppleTheme.MakeFont(10.8f, FontStyle.Bold),
            ForeColor = p.TextPrimary,
            BackColor = Color.Transparent,
        });

        Controls.Add(new Label
        {
            Text = "Each profile keeps its plugins, MCP servers, and Strata settings separate. Clone to start from your current setup.",
            Location = new Point(20, 42),
            Size = new Size(380, 32),
            Font = AppleTheme.MakeFont(7.9f),
            ForeColor = p.TextSecondary,
            BackColor = Color.Transparent,
        });

        var nameHost = new AppleRoundedInputPanel
        {
            Location = new Point(20, 82),
            Size = new Size(380, 32),
            CornerRadius = 9f,
        };
        _txtName = new TextBox
        {
            Location = new Point(11, 6),
            Size = new Size(358, 20),
            Font = AppleTheme.MakeFont(9.0f),
            PlaceholderText = "e.g. fast-minimal, gamedev, coding",
        };
        nameHost.AttachTextBox(_txtName);
        Controls.Add(nameHost);

        _chkClone = new AppleCheckBox
        {
            Title = $"Clone settings from '{currentProfile}'",
            Subtitle = "Copy current plugins, MCP servers & Strata tweaks",
            Location = new Point(12, 122),
            Size = new Size(396, 44),
        };
        _chkClone.SetCheckedSilent(true);
        Controls.Add(_chkClone);

        var btnCancel = new AppleButton { Text = "Cancel", Variant = AppleButtonVariant.Secondary, CornerRadius = 7f, Size = new Size(88, 30), Location = new Point(214, 178) };
        btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(btnCancel);

        var btnOk = new AppleButton { Text = "Create", Variant = AppleButtonVariant.Primary, CornerRadius = 7f, Size = new Size(92, 30), Location = new Point(308, 178) };
        btnOk.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        Controls.Add(btnOk);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmHelper.ApplyModernBorderWindow(Handle, AppleTheme.Current.IsDark, AppleTheme.Current.WindowBorder);
    }
}
