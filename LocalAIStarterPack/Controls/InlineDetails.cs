using System.Drawing.Drawing2D;
using System.Drawing.Text;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack.Controls;

/// <summary>
/// Shared safety text shown anywhere the user can install unverified community content.
/// The warning is always visible inline, so no extra popup window is needed.
/// </summary>
public static class InstallSafety
{
    public const string ShortWarning = "LIME Harness does not own, make, or verify third-party plugins, skills, or MCP servers — install at your own risk (unverified content can contain malware).";

    public const string FullWarning =
        "Third-party disclosure: LIME Harness does not own, create, verify, audit, or sandbox third-party plugins, skills, MCP servers, or their install scripts. " +
        "All third-party extensions belong to their respective original authors and can contain malware. " +
        "Only install content from authors you trust, review the source, and keep backups.";

    /// <summary>
    /// The risk is shown on every store card, safety label and install confirmation.
    /// Nothing to accept in a separate window, so this always continues.
    /// </summary>
    public static bool EnsureAccepted(IWin32Window? owner) => true;
}

/// <summary>
/// Store-style detail card that expands directly under a plugin, skill or MCP row.
/// It never opens a window: it grows inside the current tab and collapses again.
/// </summary>
public sealed class InlineStoreDetail : Panel
{
    public event EventHandler? PrimaryClicked;
    public event EventHandler? Dismissed;

    private readonly string _title;
    private readonly string _meta;
    private readonly string _description;
    private readonly string? _extraBody;
    private readonly string? _primaryNote;
    private readonly List<(string Label, string Value)> _facts;
    private readonly List<string> _tags;
    private readonly int[] _factHeights;
    private readonly int _descTop;
    private readonly int _descH;
    private readonly int _extraTop;
    private readonly int _extraH;
    private readonly int _factsTop;
    private readonly int _factsH;
    private readonly int _tagsTop;
    private readonly int _warnTop;
    private readonly int _buttonsTop;
    private readonly int _noteLeft;
    private const int PadX = 26;

    public InlineStoreDetail(
        int width,
        string title,
        string meta,
        string description,
        IReadOnlyList<(string Label, string Value)> facts,
        IReadOnlyList<string> tags,
        string primaryText,
        bool primaryEnabled,
        string? primaryNote = null,
        string? extraBody = null)
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);

        _title = string.IsNullOrWhiteSpace(title) ? "Details" : title;
        _meta = meta;
        _description = string.IsNullOrWhiteSpace(description) ? "No description was provided." : description;
        _extraBody = extraBody;
        _primaryNote = primaryNote;
        _facts = facts.ToList();
        _tags = tags.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim()).Take(6).ToList();

        int span = Math.Max(440, width);
        Width = span;
        BackColor = Color.Transparent;

        int textW = span - PadX * 2 - 20;
        int y = 12 + 44;
        _descTop = y;
        _descH = Math.Max(34, Measure(_description, 8.7f, textW) + 6);
        y += _descH + 12;

        if (!string.IsNullOrWhiteSpace(_extraBody))
        {
            _extraTop = y;
            _extraH = 18 + Math.Clamp(Measure(_extraBody, 8.1f, textW) + 6, 30, 320);
            y += _extraH + 12;
        }

        _factsTop = y;
        _factHeights = new int[_facts.Count];
        int factsH = 0;
        for (int i = 0; i < _facts.Count; i++)
        {
            int h = Math.Max(24, Measure(_facts[i].Value, 8.1f, textW - 118) + 8);
            _factHeights[i] = h;
            factsH += h;
        }
        _factsH = factsH;
        if (_facts.Count > 0) y += factsH + 10;

        _tagsTop = y;
        if (_tags.Count > 0) y += 28;

        _warnTop = y;
        y += 44 + 10;

        _buttonsTop = y;
        Height = y + 30 + 12;

        using var primaryFont = AppleTheme.MakeFont(8.2f, FontStyle.Bold);
        var btnPrimary = new AppleButton
        {
            Text = primaryText,
            Variant = AppleButtonVariant.Primary,
            CornerRadius = 7f,
            FontSizePt = 8.2f,
            Size = new Size(Math.Max(118, TextRenderer.MeasureText(primaryText, primaryFont).Width + 30), 30),
            Location = new Point(PadX, _buttonsTop),
            Enabled = primaryEnabled,
        };
        btnPrimary.Click += (_, _) => PrimaryClicked?.Invoke(this, EventArgs.Empty);
        Controls.Add(btnPrimary);

        var btnDismiss = new AppleButton
        {
            Text = "Collapse",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 7f,
            FontSizePt = 8.0f,
            Size = new Size(84, 30),
            Location = new Point(btnPrimary.Right + 8, _buttonsTop),
        };
        btnDismiss.Click += (_, _) => Dismissed?.Invoke(this, EventArgs.Empty);
        Controls.Add(btnDismiss);
        _noteLeft = btnDismiss.Right + 10;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = AppleTheme.Current;

        var frame = new RectangleF(8, 2, Width - 18, Height - 6);
        using (var path = AppleTheme.RoundedRect(frame, 10f))
        {
            using var fill = new SolidBrush(AppleTheme.WithAlpha(p.InfoBlue, p.IsDark ? 24 : 12));
            using var border = new Pen(AppleTheme.WithAlpha(p.InfoBlue, p.IsDark ? 90 : 70), 1f);
            g.FillPath(fill, path);
            g.DrawPath(border, path);
        }
        using (var accent = new SolidBrush(AppleTheme.WithAlpha(p.InfoBlue, 190)))
            g.FillRectangle(accent, 8, 12, 3, Height - 32);

        int textW = Width - PadX * 2 - 20;

        using var tf = AppleTheme.MakeFont(10.2f, FontStyle.Bold);
        using var mf = AppleTheme.MakeFont(8.1f, FontStyle.Regular);
        using var bf = AppleTheme.MakeFont(8.7f, FontStyle.Regular);
        using var ef = AppleTheme.MakeFont(8.1f, FontStyle.Regular);
        using var lf = AppleTheme.MakeFont(7.5f, FontStyle.Bold);
        using var vf = AppleTheme.MakeFont(8.1f, FontStyle.Regular);

        TextRenderer.DrawText(g, _title, tf, new Rectangle(PadX, 10, textW, 22), p.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, _meta, mf, new Rectangle(PadX, 31, textW, 16), p.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        TextRenderer.DrawText(g, _description, bf, new Rectangle(PadX, _descTop, textW, _descH), p.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

        if (!string.IsNullOrWhiteSpace(_extraBody))
        {
            TextRenderer.DrawText(g, "MORE DETAILS", lf, new Rectangle(PadX, _extraTop, textW, 15), p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, _extraBody, ef, new Rectangle(PadX, _extraTop + 17, textW, _extraH - 17), p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        if (_facts.Count > 0)
        {
            int fy = _factsTop + 2;
            for (int i = 0; i < _facts.Count; i++)
            {
                var (label, value) = _facts[i];
                TextRenderer.DrawText(g, label, lf, new Rectangle(PadX, fy, 108, _factHeights[i]), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, value, vf, new Rectangle(PadX + 118, fy, textW - 118, _factHeights[i]), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                fy += _factHeights[i];
            }
        }

        if (_tags.Count > 0)
        {
            using var tagFont = AppleTheme.MakeFont(7.4f, FontStyle.Bold);
            int tx = PadX;
            foreach (var tag in _tags)
            {
                int tw = Math.Min(textW, TextRenderer.MeasureText(g, tag, tagFont, Size.Empty, TextFormatFlags.NoPadding).Width + 18);
                var pill = new RectangleF(tx, _tagsTop + 4, tw, 20);
                using var path = AppleTheme.RoundedRect(pill, 10f);
                using var fill = new SolidBrush(AppleTheme.WithAlpha(p.InfoBlue, p.IsDark ? 45 : 28));
                g.FillPath(fill, path);
                TextRenderer.DrawText(g, tag, tagFont, Rectangle.Round(pill), p.InfoBlue,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                tx += tw + 6;
                if (tx > Width - 40) break;
            }
        }

        var warn = new RectangleF(PadX, _warnTop, textW + 8, 42);
        using (var path = AppleTheme.RoundedRect(warn, 8f))
        {
            using var fill = new SolidBrush(AppleTheme.WithAlpha(p.Orange, p.IsDark ? 26 : 16));
            using var pen = new Pen(AppleTheme.WithAlpha(p.Orange, 110), 1f);
            g.FillPath(fill, path);
            g.DrawPath(pen, path);
        }
        VectorIcons.Draw(g, VectorIconKind.AlertTriangle, new RectangleF(PadX + 10, _warnTop + 14, 14, 14), p.Orange, 1.55f);
        using (var wf = AppleTheme.MakeFont(7.7f))
            TextRenderer.DrawText(g, InstallSafety.ShortWarning, wf, new Rectangle(PadX + 30, _warnTop + 3, textW - 24, 36), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

        if (!string.IsNullOrWhiteSpace(_primaryNote))
        {
            int noteLeft = _noteLeft;
            int noteW = Width - noteLeft - 20;
            if (noteW > 80)
            {
                using var nf = AppleTheme.MakeFont(7.6f);
                TextRenderer.DrawText(g, _primaryNote, nf, new Rectangle(noteLeft, _buttonsTop + 2, noteW, 26), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }

    private static int Measure(string text, float pt, int width)
    {
        if (string.IsNullOrWhiteSpace(text)) return 18;
        using var font = AppleTheme.MakeFont(pt);
        return TextRenderer.MeasureText(text, font, new Size(Math.Max(60, width), int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
    }
}

/// <summary>
/// Full Strata feature explanation shown inline under the feature row (expands on the '?' click).
/// </summary>
public sealed class InlineStrataInfo : Panel
{
    public event EventHandler? Dismissed;

    private readonly StrataFeatureDefinition _feature;
    private readonly string _body;
    private readonly (string Key, string Val)[] _stats;
    private readonly int[] _statHeights;
    private readonly int _bodyTop;
    private readonly int _bodyH;
    private readonly int _statsTop;
    private readonly int _statsH;
    private readonly int _buttonsTop;
    private const int PadX = 26;

    public InlineStrataInfo(int width, StrataFeatureDefinition feature)
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);

        _feature = feature;
        _body = !string.IsNullOrWhiteSpace(feature.DetailedInfo) ? feature.DetailedInfo : feature.Subtitle;

        int span = Math.Max(440, width);
        Width = span;
        BackColor = Color.Transparent;

        int textW = span - PadX * 2 - 20;
        _bodyTop = 12 + 48 + 18;
        _bodyH = Math.Max(34, Measure(_body, 8.4f, textW) + 8);

        _stats =
        [
            ("Speed", feature.SpeedImpact),
            ("VRAM / RAM", feature.VramImpact),
            ("Quality", string.IsNullOrWhiteSpace(feature.QualityImpact) ? "No negative impact on response quality" : feature.QualityImpact),
            ("Best For", feature.BestFor),
        ];
        _statHeights = new int[_stats.Length];
        int statsH = 0;
        for (int i = 0; i < _stats.Length; i++)
        {
            int h = Math.Max(24, Measure(_stats[i].Val, 8.1f, textW - 110) + 6);
            _statHeights[i] = h;
            statsH += h;
        }
        _statsH = statsH + 10;

        _statsTop = _bodyTop + _bodyH + 14;
        _buttonsTop = _statsTop + _statsH + 8;
        Height = _buttonsTop + 30 + 14;

        var btnClose = new AppleButton
        {
            Text = "Got It",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 7f,
            FontSizePt = 8.0f,
            Size = new Size(86, 28),
            Location = new Point(PadX, _buttonsTop),
        };
        btnClose.Click += (_, _) => Dismissed?.Invoke(this, EventArgs.Empty);
        Controls.Add(btnClose);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = AppleTheme.Current;

        var frame = new RectangleF(8, 2, Width - 18, Height - 6);
        using (var path = AppleTheme.RoundedRect(frame, 10f))
        {
            using var fill = new SolidBrush(AppleTheme.WithAlpha(p.Purple, p.IsDark ? 24 : 12));
            using var border = new Pen(AppleTheme.WithAlpha(p.Purple, p.IsDark ? 90 : 70), 1f);
            g.FillPath(fill, path);
            g.DrawPath(border, path);
        }
        using (var accent = new SolidBrush(AppleTheme.WithAlpha(p.Purple, 190)))
            g.FillRectangle(accent, 8, 12, 3, Height - 32);

        int textW = Width - PadX * 2 - 20;
        using var tf = AppleTheme.MakeFont(10.2f, FontStyle.Bold);
        using var bf = AppleTheme.MakeFont(8.4f, FontStyle.Regular);
        using var lf = AppleTheme.MakeFont(7.5f, FontStyle.Bold);
        using var vf = AppleTheme.MakeFont(8.1f, FontStyle.Regular);

        TextRenderer.DrawText(g, _feature.Title, tf, new Rectangle(PadX, 10, textW, 22), p.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        var (verdict, verdictIcon, tone) = _feature.SpeedVerdict switch
        {
            FeatureSpeedVerdict.Faster => ("Makes the model faster", VectorIconKind.Zap, p.Green),
            FeatureSpeedVerdict.SlowerHigherQuality => ("Slower per token — higher quality", VectorIconKind.Gauge, p.Orange),
            FeatureSpeedVerdict.DependsOnVram => ("Faster only on 12 GB+ GPUs", VectorIconKind.Cpu, p.Orange),
            _ => ("Stability / reliability", VectorIconKind.Shield, p.InfoBlue),
        };

        using (var pillFont = AppleTheme.MakeFont(7.5f, FontStyle.Bold))
        {
            int pillW = Math.Min(textW, TextRenderer.MeasureText(g, verdict, pillFont, Size.Empty, TextFormatFlags.NoPadding).Width + 36);
            var pill = new RectangleF(PadX, 34, pillW, 20);
            using var path = AppleTheme.RoundedRect(pill, 10f);
            using var fill = new SolidBrush(AppleTheme.WithAlpha(tone, p.IsDark ? 45 : 28));
            g.FillPath(fill, path);
            VectorIcons.Draw(g, verdictIcon, new RectangleF(pill.X + 8, pill.Y + 4, 12, 12), tone, 1.55f);
            TextRenderer.DrawText(g, verdict, pillFont, new Rectangle((int)pill.X + 22, (int)pill.Y, (int)pill.Width - 26, (int)pill.Height), tone,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        TextRenderer.DrawText(g, "WHAT IT DOES", lf, new Rectangle(PadX, _bodyTop - 16, textW, 14), p.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, _body, bf, new Rectangle(PadX, _bodyTop, textW, _bodyH), p.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

        int sy = _statsTop;
        for (int i = 0; i < _stats.Length; i++)
        {
            var color = i == 0
                ? (_feature.SpeedVerdict == FeatureSpeedVerdict.Faster ? p.Green : (_feature.SpeedVerdict == FeatureSpeedVerdict.ReliabilityNeutral ? p.TextPrimary : p.Orange))
                : p.TextPrimary;
            TextRenderer.DrawText(g, _stats[i].Key, lf, new Rectangle(PadX, sy, 100, _statHeights[i]), p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, _stats[i].Val, vf, new Rectangle(PadX + 110, sy, textW - 110, _statHeights[i]), color,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            sy += _statHeights[i];
        }
    }

    private static int Measure(string text, float pt, int width)
    {
        if (string.IsNullOrWhiteSpace(text)) return 18;
        using var font = AppleTheme.MakeFont(pt);
        return TextRenderer.MeasureText(text, font, new Size(Math.Max(60, width), int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
    }
}

/// <summary>
/// MCP Hub catalog browser that expands inside the MCP tab. No window is created:
/// the catalog, the details and the search all live in the current page.
/// </summary>
public sealed class InlineMcpHub : Panel
{
    public event Action<McpServerConfig>? AddRequested;
    public event EventHandler? CloseRequested;

    private readonly McpHubService _service = new();
    private readonly AppleCardPanel _header;
    private readonly AppleCardPanel _searchCard;
    private readonly TextBox _search;
    private readonly AppleButton _btnRefresh;
    private readonly Label _status;
    private readonly Panel _scroll;
    private List<McpCatalogEntry> _entries = [];
    private McpCatalogEntry? _detail;
    private bool _loaded;
    private bool _loading;
    private string _query = "";

    public InlineMcpHub(int width, int height)
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw,
            true);

        var p = AppleTheme.Current;
        Size = new Size(Math.Max(480, width), Math.Max(200, height));
        BackColor = p.WindowBackground;

        _header = new AppleCardPanel { Location = new Point(0, 0), Size = new Size(Width, 56), DrawRowDividers = false };
        _header.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using var tf = AppleTheme.MakeFont(10.2f, FontStyle.Bold);
            using var sf = AppleTheme.MakeFont(8.1f);
            TextRenderer.DrawText(g, "⬡ MCP Hub — download & auto-add servers", tf, new Rectangle(16, 8, _header.Width - 160, 22), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "Click any server to expand its full details here. Nothing opens in a new window.", sf,
                new Rectangle(16, 30, _header.Width - 160, 18), p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        var btnClose = new AppleButton
        {
            Text = "✕ Close Hub",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 7f,
            FontSizePt = 7.9f,
            Size = new Size(100, 28),
            Location = new Point(Width - 116, 14),
        };
        btnClose.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        _header.Controls.Add(btnClose);
        Controls.Add(_header);

        _searchCard = new AppleCardPanel { Location = new Point(0, 64), Size = new Size(Width, 46), DrawRowDividers = false };
        var searchWrap = new AppleRoundedInputPanel { Location = new Point(10, 8), Size = new Size(Width - 146, 30), CornerRadius = 9f };
        _search = new TextBox
        {
            Location = new Point(11, 6),
            Size = new Size(searchWrap.Width - 22, 20),
            Font = AppleTheme.MakeFont(8.8f),
            PlaceholderText = "Search MCP servers (github, filesystem, browser, sqlite, memory…)",
        };
        _search.TextChanged += (_, _) =>
        {
            _query = _search.Text.Trim();
            if (_detail is null) RenderCatalog();
        };
        searchWrap.AttachTextBox(_search);
        _searchCard.Controls.Add(searchWrap);

        _btnRefresh = new AppleButton
        {
            Text = "↻ Live Registry",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 7f,
            FontSizePt = 7.7f,
            Size = new Size(112, 26),
            Location = new Point(Width - 126, 9),
            Enabled = !NetworkGuard.OfflineMode,
        };
        _btnRefresh.Click += async (_, _) => await LoadCatalogAsync(forceRefresh: true);
        _searchCard.Controls.Add(_btnRefresh);
        Controls.Add(_searchCard);

        _status = new Label
        {
            Location = new Point(2, 114),
            Size = new Size(Width - 4, 32),
            Font = AppleTheme.MakeFont(7.8f),
            ForeColor = p.Orange,
            BackColor = Color.Transparent,
            UseMnemonic = false,
            Text = InstallSafety.ShortWarning,
        };
        Controls.Add(_status);

        _scroll = new ScrollablePanel
        {
            Location = new Point(0, 150),
            Size = new Size(Width, Height - 150),
            AutoScroll = true,
            BackColor = p.WindowBackground,
        };
        Controls.Add(_scroll);

        _ = LoadCatalogAsync(forceRefresh: false);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_header is null || _searchCard is null || _scroll is null) return;
        _header.Width = Width;
        _searchCard.Width = Width;
        _search.Width = Math.Max(120, Width - 160);
        _btnRefresh.Location = new Point(Width - 126, 9);
        _status.Width = Width - 4;
        _scroll.Width = Width;
        _scroll.Height = Math.Max(100, Height - _scroll.Top);
    }

    private async Task LoadCatalogAsync(bool forceRefresh)
    {
        if (_loading) return;
        _loading = true;
        _search.Enabled = false;
        _btnRefresh.Enabled = false;
        _status.Text = "Loading MCP servers from registry.modelcontextprotocol.io…";
        _status.ForeColor = AppleTheme.Current.TextSecondary;

        var (ok, entries, err) = await _service.FetchCatalogAsync(forceRefresh);
        if (IsDisposed || _status.IsDisposed || _search.IsDisposed || _btnRefresh.IsDisposed) return;
        _entries = entries;
        _loaded = ok;
        _loading = false;
        _search.Enabled = true;
        _btnRefresh.Enabled = !NetworkGuard.OfflineMode;
        _status.Text = string.IsNullOrWhiteSpace(err)
            ? $"{entries.Count} MCP servers ready. {InstallSafety.ShortWarning}"
            : $"{err}  {InstallSafety.ShortWarning}";
        _status.ForeColor = AppleTheme.Current.Orange;
        RenderCatalog();
    }

    private void RenderCatalog()
    {
        if (_scroll.IsDisposed) return;
        _detail = null;
        _searchCard.Visible = true;
        _status.Visible = true;
        _scroll.Top = 150;
        _scroll.Height = Math.Max(100, Height - 150);

        _scroll.SuspendLayout();
        foreach (Control c in _scroll.Controls) c.Dispose();
        _scroll.Controls.Clear();

        if (!_loaded)
        {
            _scroll.Controls.Add(new Label
            {
                Text = "No MCP catalog loaded yet.",
                Location = new Point(10, 14),
                Size = new Size(Math.Max(200, _scroll.Width - 30), 24),
                Font = AppleTheme.MakeFont(8.8f),
                ForeColor = AppleTheme.Current.TextSecondary,
                BackColor = Color.Transparent,
            });
            _scroll.ResumeLayout(true);
            return;
        }

        var filtered = _entries
            .Where(e => string.IsNullOrWhiteSpace(_query) ||
                        e.Title.Contains(_query, StringComparison.OrdinalIgnoreCase) ||
                        e.Name.Contains(_query, StringComparison.OrdinalIgnoreCase) ||
                        e.Description.Contains(_query, StringComparison.OrdinalIgnoreCase) ||
                        e.Identifier.Contains(_query, StringComparison.OrdinalIgnoreCase))
            .Take(200)
            .ToList();

        const int rowH = 60;
        int w = Math.Max(360, _scroll.Width - SystemInformation.VerticalScrollBarWidth - 4);
        var card = new AppleCardPanel
        {
            Location = new Point(0, 0),
            Size = new Size(w, filtered.Count > 0 ? filtered.Count * rowH + 8 : 70),
            DrawRowDividers = true,
            DividerLeftInset = 14,
        };

        if (filtered.Count == 0)
        {
            card.Controls.Add(new Label
            {
                Text = $"No MCP servers matched \"{_query}\". Try another keyword.",
                Location = new Point(16, 22),
                Size = new Size(w - 32, 26),
                Font = AppleTheme.MakeFont(8.6f),
                ForeColor = AppleTheme.Current.TextSecondary,
                BackColor = Color.Transparent,
            });
        }
        else
        {
            int ry = 4;
            foreach (var entry in filtered)
            {
                var captured = entry;
                var row = new AppleHubItemRow
                {
                    Location = new Point(0, ry),
                    Size = new Size(w, rowH),
                    Title = entry.Title,
                    MetaTag = entry.MetaLine,
                    Subtitle = entry.Description,
                    BadgeText = entry.RequiresInternet ? "Needs Internet" : entry.RegistryType,
                    BadgeTone = entry.RequiresInternet ? AppleBadgeTone.Orange : AppleBadgeTone.Blue,
                    ShowBadgeDot = false,
                };
                row.ConfigureActions(
                    primaryText: "Details",
                    primaryVariant: AppleButtonVariant.Secondary,
                    primaryEnabled: true);
                row.PrimaryClicked += (_, _) => ShowDetail(captured);
                row.RowClicked += (_, _) => ShowDetail(captured);
                card.Controls.Add(row);
                ry += rowH;
            }
        }

        _scroll.Controls.Add(card);
        _scroll.ResumeLayout(true);
    }

    private void ShowDetail(McpCatalogEntry entry)
    {
        if (_scroll.IsDisposed) return;
        _detail = entry;
        _searchCard.Visible = false;
        _status.Visible = false;
        _scroll.Top = 72;
        _scroll.Height = Math.Max(140, Height - 72);

        _scroll.SuspendLayout();
        foreach (Control c in _scroll.Controls) c.Dispose();
        _scroll.Controls.Clear();

        var btnBack = new AppleButton
        {
            Text = "← Back to catalog",
            Variant = AppleButtonVariant.Secondary,
            CornerRadius = 7f,
            FontSizePt = 7.9f,
            Size = new Size(118, 27),
            Location = new Point(0, 0),
        };
        btnBack.Click += (_, _) => RenderCatalog();
        _scroll.Controls.Add(btnBack);

        var facts = new List<(string, string)>
        {
            ("Registry", entry.Source),
            ("Type", entry.RegistryType),
            ("Install", entry.InstallSpec),
        };
        if (!string.IsNullOrWhiteSpace(entry.Version)) facts.Add(("Version", entry.Version));
        if (!string.IsNullOrWhiteSpace(entry.Author)) facts.Add(("Author", entry.Author));
        if (!string.IsNullOrWhiteSpace(entry.RepositoryUrl)) facts.Add(("Repository", entry.RepositoryUrl));
        if (entry.RequiredEnv.Count > 0)
            facts.Add(("Needs keys", string.Join(", ", entry.RequiredEnv) + " (set these on the MCP tab after adding)"));

        bool offlineBlocked = entry.RequiresInternet && NetworkGuard.OfflineMode;
        int w = Math.Max(360, _scroll.Width - SystemInformation.VerticalScrollBarWidth - 4);
        var detail = new InlineStoreDetail(
            w,
            entry.Title,
            entry.MetaLine,
            entry.Description,
            facts,
            entry.RequiresInternet ? ["needs internet"] : ["works locally"],
            "Add to DeepSeek Harness",
            primaryEnabled: !offlineBlocked,
            primaryNote: offlineBlocked
                ? "Offline Mode is ON — turn it off on Setup to add this server."
                : "Adds a staged server. Apply & Save installs prerequisites and restarts DSH.");
        detail.Location = new Point(0, btnBack.Bottom + 8);
        detail.PrimaryClicked += (_, _) =>
        {
            if (offlineBlocked)
            {
                _status.Visible = true;
                _status.Text = "This server needs the internet. Turn Offline Mode off on the Setup tab first.";
                return;
            }
            AddRequested?.Invoke(McpHubService.ToServerConfig(entry));
        };
        detail.Dismissed += (_, _) => RenderCatalog();
        _scroll.Controls.Add(detail);
        _scroll.ResumeLayout(true);
        _scroll.ScrollControlIntoView(detail);
    }

    private sealed class ScrollablePanel : Panel
    {
        public ScrollablePanel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DwmHelper.ApplyDarkScrollBar(Handle, AppleTheme.Current.IsDark);
        }
    }
}
