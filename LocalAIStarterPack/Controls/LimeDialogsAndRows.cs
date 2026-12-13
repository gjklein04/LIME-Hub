using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Text;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack.Controls;

/// <summary>
/// Modern card row for an MCP Server (Godot, Unity, Blender, Figma, REA, Roblox Studio, Unreal, Fastsh, Custom)
/// with colored glyph squircle, status badge, live Enable/Disable toggle switch, Edit button, and optional Remove button.
/// </summary>
public sealed class AppleMcpRow : Control
{
    private bool _hovered;
    private bool _rowPressed;
    private readonly AppleToggleSwitch _toggle;
    private readonly AppleButton _btnTest;
    private readonly AppleButton _btnEdit;
    private readonly AppleButton _btnRemove;

    public event EventHandler<bool>? EnabledToggled;
    public event EventHandler? TestClicked;
    public event EventHandler? EditClicked;
    public event EventHandler? RemoveClicked;
    public event EventHandler? RowClicked;

    public AppleMcpRow()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;

        _toggle = new AppleToggleSwitch
        {
            Size = new Size(40, 22),
        };
        _toggle.CheckedChanged += (_, _) => EnabledToggled?.Invoke(this, _toggle.Checked);
        Controls.Add(_toggle);

        _btnTest = new AppleButton
        {
            Text = "Test",
            Size = new Size(46, 24),
            CornerRadius = 6.5f,
            FontSizePt = 7.6f,
            Variant = AppleButtonVariant.Secondary,
        };
        _btnTest.Click += (_, _) => TestClicked?.Invoke(this, EventArgs.Empty);
        Controls.Add(_btnTest);

        _btnEdit = new AppleButton
        {
            Text = "Configure",
            Size = new Size(74, 24),
            CornerRadius = 6.5f,
            FontSizePt = 7.8f,
            Variant = AppleButtonVariant.Secondary,
        };
        _btnEdit.Click += (_, _) => EditClicked?.Invoke(this, EventArgs.Empty);
        Controls.Add(_btnEdit);

        _btnRemove = new AppleButton
        {
            Text = "✕",
            Size = new Size(26, 24),
            CornerRadius = 6.5f,
            FontSizePt = 8.0f,
            Variant = AppleButtonVariant.Danger,
            Visible = false,
        };
        _btnRemove.Click += (_, _) => RemoveClicked?.Invoke(this, EventArgs.Empty);
        Controls.Add(_btnRemove);

        Height = 60;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Glyph { get; set; } = "⬡";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color GlyphColor { get; set; } = Color.FromArgb(34, 197, 94);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Title { get; set; } = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Subtitle { get; set; } = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string BadgeText { get; set; } = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AppleBadgeTone BadgeTone { get; set; } = AppleBadgeTone.Neutral;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowBadgeDot { get; set; }

    public void ConfigureRow(bool isEnabledInDsh, bool showRemove, bool canToggle, string editLabel = "Edit", bool busy = false)
    {
        _toggle.SetCheckedImmediate(isEnabledInDsh);
        _toggle.Enabled = canToggle && !busy;
        _btnTest.Enabled = !busy;
        _btnEdit.Text = editLabel;
        _btnEdit.Enabled = !busy;
        _btnRemove.Visible = showRemove;
        _btnRemove.Enabled = !busy;
        LayoutChildControls();
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutChildControls();
    }

    private void LayoutChildControls()
    {
        if (_toggle is null || _btnEdit is null || _btnRemove is null) return;
        int right = Width - 12;

        if (_btnRemove.Visible)
        {
            _btnRemove.Location = new Point(right - _btnRemove.Width, (Height - _btnRemove.Height) / 2);
            right = _btnRemove.Left - 6;
        }

        _btnEdit.Location = new Point(right - _btnEdit.Width, (Height - _btnEdit.Height) / 2);
        right = _btnEdit.Left - 6;

        _btnTest.Location = new Point(right - _btnTest.Width, (Height - _btnTest.Height) / 2);
        right = _btnTest.Left - 8;

        _toggle.Location = new Point(right - _toggle.Width, (Height - _toggle.Height) / 2);
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; _rowPressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Enabled) _rowPressed = true;
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_rowPressed && e.Button == MouseButtons.Left)
        {
            _rowPressed = false;
            if (ClientRectangle.Contains(e.Location) && Enabled)
                RowClicked?.Invoke(this, EventArgs.Empty);
        }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = AppleTheme.Current;

        if (_hovered)
        {
            var r = new RectangleF(4, 2, Width - 8, Height - 4);
            using var path = AppleTheme.RoundedRect(r, 8f);
            using var br = new SolidBrush(p.RowHover);
            g.FillPath(br, path);
        }

        // Left colored icon squircle
        var iconRect = new RectangleF(12, (Height - 34) / 2f, 34, 34);
        using (var ip = AppleTheme.RoundedRect(iconRect, 9f))
        {
            using var ib = new SolidBrush(AppleTheme.WithAlpha(GlyphColor, p.IsDark ? 42 : 28));
            g.FillPath(ib, ip);
            using var ipen = new Pen(AppleTheme.WithAlpha(GlyphColor, p.IsDark ? 92 : 68), 1f);
            g.DrawPath(ipen, ip);
        }
        var (mcpIcon, _) = VectorIcons.ResolveIconAndText(Glyph);
        if (mcpIcon != VectorIconKind.None)
        {
            var innerIcon = new RectangleF(iconRect.X + 8.5f, iconRect.Y + 8.5f, iconRect.Width - 17f, iconRect.Height - 17f);
            VectorIcons.Draw(g, mcpIcon, innerIcon, GlyphColor, 1.75f);
        }
        else
        {
            using var gf = AppleTheme.MakeFont(10.5f, FontStyle.Bold);
            TextRenderer.DrawText(g, Glyph, gf, Rectangle.Round(iconRect), GlyphColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        int rightLimit = _toggle.Left - 8;
        if (!string.IsNullOrEmpty(BadgeText))
        {
            using var bf = AppleTheme.MakeFont(7.4f, FontStyle.Bold);
            var sz = TextRenderer.MeasureText(g, BadgeText, bf, Size.Empty, TextFormatFlags.NoPadding);
            int pillW = sz.Width + (ShowBadgeDot ? 26 : 16);
            int pillH = 20;
            var pillRect = new RectangleF(rightLimit - pillW, (Height - pillH) / 2f, pillW, pillH);
            AppleBadge.DrawPill(g, pillRect, BadgeText, BadgeTone, bf, ShowBadgeDot);
            rightLimit = (int)pillRect.Left - 8;
        }

        int textLeft = 56;
        int textW = Math.Max(80, rightLimit - textLeft);

        using var tFont = AppleTheme.MakeFont(9.2f, FontStyle.Bold);
        using var sFont = AppleTheme.MakeFont(7.8f, FontStyle.Regular);
        TextRenderer.DrawText(g, Title, tFont, new Rectangle(textLeft, 9, textW, 20), p.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, Subtitle, sFont, new Rectangle(textLeft, 31, textW, 18), p.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>
/// Versatile catalog row for DSH Plugin Hub entries and Skills Hub items (installed &amp; remote).
/// </summary>
public sealed class AppleHubItemRow : Control
{
    private bool _hovered;
    private bool _rowPressed;
    private readonly AppleToggleSwitch _toggle;
    private readonly AppleButton _btnPrimary;
    private readonly AppleButton _btnSecondary;
    private readonly AppleButton _btnDanger;

    public event EventHandler<bool>? EnabledToggled;
    public event EventHandler? PrimaryClicked;
    public event EventHandler? SecondaryClicked;
    public event EventHandler? DangerClicked;
    public event EventHandler? RowClicked;

    public AppleHubItemRow()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;

        _toggle = new AppleToggleSwitch
        {
            Size = new Size(40, 22),
            Visible = false,
        };
        _toggle.CheckedChanged += (_, _) => EnabledToggled?.Invoke(this, _toggle.Checked);
        Controls.Add(_toggle);

        _btnPrimary = new AppleButton
        {
            Size = new Size(78, 24),
            CornerRadius = 6.5f,
            FontSizePt = 7.9f,
            Variant = AppleButtonVariant.Primary,
        };
        _btnPrimary.Click += (_, _) => PrimaryClicked?.Invoke(this, EventArgs.Empty);
        Controls.Add(_btnPrimary);

        _btnSecondary = new AppleButton
        {
            Size = new Size(64, 24),
            CornerRadius = 6.5f,
            FontSizePt = 7.8f,
            Variant = AppleButtonVariant.Secondary,
            Visible = false,
        };
        _btnSecondary.Click += (_, _) => SecondaryClicked?.Invoke(this, EventArgs.Empty);
        Controls.Add(_btnSecondary);

        _btnDanger = new AppleButton
        {
            Size = new Size(28, 24),
            CornerRadius = 6.5f,
            FontSizePt = 8.0f,
            Variant = AppleButtonVariant.Danger,
            Text = "✕",
            Visible = false,
        };
        _btnDanger.Click += (_, _) => DangerClicked?.Invoke(this, EventArgs.Empty);
        Controls.Add(_btnDanger);

        Height = 58;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Title { get; set; } = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string MetaTag { get; set; } = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Subtitle { get; set; } = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string BadgeText { get; set; } = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AppleBadgeTone BadgeTone { get; set; } = AppleBadgeTone.Neutral;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowBadgeDot { get; set; }

    public void ConfigureActions(
        string primaryText,
        AppleButtonVariant primaryVariant,
        bool primaryEnabled,
        string? secondaryText = null,
        bool secondaryEnabled = true,
        bool showDelete = false,
        bool deleteEnabled = true,
        bool showToggle = false,
        bool toggleChecked = false,
        bool toggleEnabled = true)
    {
        _toggle.Visible = showToggle;
        _toggle.SetCheckedImmediate(toggleChecked);
        _toggle.Enabled = toggleEnabled;

        _btnPrimary.Text = primaryText;
        _btnPrimary.Variant = primaryVariant;
        _btnPrimary.Enabled = primaryEnabled;

        if (!string.IsNullOrEmpty(secondaryText))
        {
            _btnSecondary.Visible = true;
            _btnSecondary.Text = secondaryText;
            _btnSecondary.Enabled = secondaryEnabled;
        }
        else
        {
            _btnSecondary.Visible = false;
        }

        _btnDanger.Visible = showDelete;
        _btnDanger.Enabled = deleteEnabled;

        LayoutButtons();
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutButtons();
    }

    private void LayoutButtons()
    {
        if (_btnPrimary is null || _btnSecondary is null || _btnDanger is null || _toggle is null) return;
        int right = Width - 12;

        if (_btnDanger.Visible)
        {
            _btnDanger.Location = new Point(right - _btnDanger.Width, (Height - _btnDanger.Height) / 2);
            right = _btnDanger.Left - 6;
        }

        _btnPrimary.Location = new Point(right - _btnPrimary.Width, (Height - _btnPrimary.Height) / 2);
        right = _btnPrimary.Left - 6;

        if (_btnSecondary.Visible)
        {
            _btnSecondary.Location = new Point(right - _btnSecondary.Width, (Height - _btnSecondary.Height) / 2);
            right = _btnSecondary.Left - 8;
        }

        if (_toggle.Visible)
        {
            _toggle.Location = new Point(right - _toggle.Width, (Height - _toggle.Height) / 2);
        }
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; _rowPressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Enabled) _rowPressed = true;
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_rowPressed && e.Button == MouseButtons.Left)
        {
            _rowPressed = false;
            if (ClientRectangle.Contains(e.Location) && Enabled)
                RowClicked?.Invoke(this, EventArgs.Empty);
        }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = AppleTheme.Current;

        if (_hovered)
        {
            var r = new RectangleF(4, 2, Width - 8, Height - 4);
            using var path = AppleTheme.RoundedRect(r, 8f);
            using var br = new SolidBrush(p.RowHover);
            g.FillPath(br, path);
        }

        int rightLimit = _toggle.Visible
            ? _toggle.Left - 8
            : (_btnSecondary.Visible ? _btnSecondary.Left - 8 : _btnPrimary.Left - 8);

        if (!string.IsNullOrEmpty(BadgeText))
        {
            using var bf = AppleTheme.MakeFont(7.4f, FontStyle.Bold);
            var sz = TextRenderer.MeasureText(g, BadgeText, bf, Size.Empty, TextFormatFlags.NoPadding);
            int pillW = sz.Width + (ShowBadgeDot ? 26 : 16);
            int pillH = 20;
            var pillRect = new RectangleF(rightLimit - pillW, (Height - pillH) / 2f, pillW, pillH);
            AppleBadge.DrawPill(g, pillRect, BadgeText, BadgeTone, bf, ShowBadgeDot);
            rightLimit = (int)pillRect.Left - 8;
        }

        int textLeft = 14;
        int textW = Math.Max(80, rightLimit - textLeft);

        using var tFont = AppleTheme.MakeFont(9.2f, FontStyle.Bold);
        using var mFont = AppleTheme.MakeFont(7.6f, FontStyle.Regular);
        using var sFont = AppleTheme.MakeFont(7.9f, FontStyle.Regular);

        string headerLine = string.IsNullOrWhiteSpace(MetaTag) ? Title : $"{Title}   •   {MetaTag}";
        TextRenderer.DrawText(g, headerLine, tFont, new Rectangle(textLeft, 8, textW, 20), p.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, Subtitle, sFont, new Rectangle(textLeft, 30, textW, 18), p.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>
/// Modern modal dialog to add or edit any DeepSeek Harness MCP Server (stdio or streamable-http).
/// </summary>
public sealed class McpServerEditorDialog : Form
{
    private readonly TextBox _txtDisplay;
    private readonly TextBox _txtServerName;
    private readonly AppleOptionPill _pillTransport;
    private readonly TextBox _txtCommand;
    private readonly TextBox _txtArgs;
    private readonly TextBox _txtUrl;
    private readonly TextBox _txtEnv;
    private readonly AppleCheckBox _cbFailOnError;
    private readonly Label _lblCmd;
    private readonly Panel _wrapCmd;
    private readonly Label _lblArgs;
    private readonly Panel _wrapArgs;
    private readonly Label _lblUrl;
    private readonly Panel _wrapUrl;
    private readonly McpServerConfig _baseConfig;

    public McpServerConfig ResultConfig { get; private set; }

    public McpServerEditorDialog(McpServerConfig? existing = null)
    {
        _baseConfig = existing?.Clone() ?? new McpServerConfig
        {
            Transport = "stdio",
            Category = "Custom",
            FailOnStartupError = false,
        };
        ResultConfig = _baseConfig.Clone();

        var p = AppleTheme.Current;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        Size = new Size(520, 504);
        BackColor = p.WindowBackground;
        DoubleBuffered = true;

        var titleBar = new Panel { Location = new Point(0, 0), Size = new Size(Width, 40), BackColor = p.TitleBarBackground };
        titleBar.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DwmHelper.BeginWindowDrag(Handle); };
        titleBar.Paint += (_, e) =>
        {
            using var f = AppleTheme.MakeFont(9.4f, FontStyle.Bold);
            string heading = existing is null ? "Add Custom MCP Server" : $"Configure MCP — {existing.DisplayName}";
            TextRenderer.DrawText(e.Graphics, heading, f, new Rectangle(16, 0, Width - 70, 40),
                p.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            using var sep = new Pen(p.TitleBarSeparator, 1f);
            e.Graphics.DrawLine(sep, 0, 39, Width, 39);
        };
        var btnX = new AppleButton { Text = "✕", Variant = AppleButtonVariant.Subtle, CornerRadius = 0f, FontSizePt = 9.0f, Size = new Size(42, 39), Location = new Point(Width - 42, 0) };
        btnX.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        titleBar.Controls.Add(btnX);
        Controls.Add(titleBar);

        int y = 52;
        int w = Width - 36;

        // Row 1: Display Name + Server Name side by side
        int halfW = (w - 10) / 2;
        Controls.Add(MakeFieldLabel("Display Name", 18, y, halfW));
        Controls.Add(MakeFieldLabel("DSH Server Name (ID key)", 18 + halfW + 10, y, halfW));
        y += 18;
        (_txtDisplay, var wrapDisp) = MakeTextBox(18, y, halfW, _baseConfig.DisplayName, "e.g. Godot Engine MCP");
        (_txtServerName, var wrapSrv) = MakeTextBox(18 + halfW + 10, y, halfW, _baseConfig.ServerName, "e.g. godot");
        Controls.Add(wrapDisp);
        Controls.Add(wrapSrv);
        y += 40;

        // Row 2: Transport selector
        Controls.Add(MakeFieldLabel("Transport Protocol (DeepSeek Harness supports stdio & streamable-http)", 18, y, w));
        y += 20;
        _pillTransport = new AppleOptionPill
        {
            LabelPrefix = "Transport",
            SelectedValue = _baseConfig.Transport,
            Options = [("stdio", "stdio (Local Command / npx / uvx)"), ("streamable-http", "streamable-http (Local / Remote URL)")],
            Location = new Point(18, y),
        };
        _pillTransport.ValueSelected += (_, _) => UpdateTransportVisibility();
        Controls.Add(_pillTransport);
        y += 34;

        // Row 3a: stdio Command & Args
        _lblCmd = MakeFieldLabel("Command Executable (e.g. npx, uvx, cmd.exe, or full .exe path)", 18, y, w);
        Controls.Add(_lblCmd);
        (_txtCommand, _wrapCmd) = MakeTextBox(18, y + 18, w, _baseConfig.Command, "npx");
        Controls.Add(_wrapCmd);

        // Row 3b: streamable-http URL (shares same vertical region!)
        _lblUrl = MakeFieldLabel("Streamable HTTP MCP Endpoint URL", 18, y, w);
        Controls.Add(_lblUrl);
        (_txtUrl, _wrapUrl) = MakeTextBox(18, y + 18, w, _baseConfig.Url, "http://127.0.0.1:8080/mcp");
        Controls.Add(_wrapUrl);

        y += 56;
        _lblArgs = MakeFieldLabel("Arguments (one per line — preserves paths with spaces cleanly)", 18, y, w);
        Controls.Add(_lblArgs);
        (_txtArgs, _wrapArgs) = MakeMultilineBox(18, y + 18, w, 64, string.Join(Environment.NewLine, _baseConfig.Args), "-y\n@coding-solo/godot-mcp");
        Controls.Add(_wrapArgs);
        y += 90;

        // Row 4: Env vars (KEY=VALUE)
        Controls.Add(MakeFieldLabel("Environment Variables / Headers (optional, one KEY=VALUE per line)", 18, y, w));
        y += 18;
        var envLines = _baseConfig.Transport.Equals("streamable-http", StringComparison.OrdinalIgnoreCase)
            ? _baseConfig.Headers.Select(kv => $"{kv.Key}={kv.Value}")
            : _baseConfig.Env.Select(kv => $"{kv.Key}={kv.Value}");
        (_txtEnv, var wrapEnv) = MakeMultilineBox(18, y, w, 66, string.Join(Environment.NewLine, envLines), "GODOT_PATH=C:\\Program Files\\Godot\\godot.exe");
        Controls.Add(wrapEnv);
        y += 74;

        // Row 5: Fail on startup error checkbox
        _cbFailOnError = new AppleCheckBox
        {
            Location = new Point(14, y),
            Size = new Size(w + 8, 34),
            Title = "Fail DSH startup if this MCP server is offline (recommended OFF)",
        };
        _cbFailOnError.SetCheckedSilent(_baseConfig.FailOnStartupError);
        Controls.Add(_cbFailOnError);
        y += 42;

        // Buttons
        var btnCancel = new AppleButton { Text = "Cancel", Variant = AppleButtonVariant.Secondary, Size = new Size(90, 32), Location = new Point(Width - 18 - 90 - 8 - 144, Height - 48) };
        btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(btnCancel);

        var btnSave = new AppleButton { Text = "Save & Enable in DSH", Variant = AppleButtonVariant.Primary, Size = new Size(144, 32), Location = new Point(Width - 18 - 144, Height - 48) };
        btnSave.Click += (_, _) => TrySaveAndClose();
        Controls.Add(btnSave);

        UpdateTransportVisibility();
    }

    private void UpdateTransportVisibility()
    {
        bool isHttp = _pillTransport.SelectedValue.Equals("streamable-http", StringComparison.OrdinalIgnoreCase);
        _lblCmd.Visible = !isHttp;
        _wrapCmd.Visible = !isHttp;
        _lblArgs.Visible = !isHttp;
        _wrapArgs.Visible = !isHttp;
        _lblUrl.Visible = isHttp;
        _wrapUrl.Visible = isHttp;
    }

    private void TrySaveAndClose()
    {
        string srv = _txtServerName.Text.Trim();
        string disp = _txtDisplay.Text.Trim();
        if (string.IsNullOrWhiteSpace(srv))
        {
            if (!string.IsNullOrWhiteSpace(disp))
                srv = DshMcpService.MakeMcpId(disp).Replace("mcp-", "");
            else
            {
                MessageBox.Show(this, "Enter a Server Name (e.g. godot, blender, unityMCP).", "Missing Server Name", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }
        if (string.IsNullOrWhiteSpace(disp)) disp = srv;

        string transport = _pillTransport.SelectedValue;
        bool isHttp = transport.Equals("streamable-http", StringComparison.OrdinalIgnoreCase);

        if (isHttp && !Uri.TryCreate(_txtUrl.Text.Trim(), UriKind.Absolute, out _))
        {
            MessageBox.Show(this, "Enter a valid HTTP/HTTPS endpoint URL (e.g. http://127.0.0.1:8080/mcp).", "Invalid URL", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!isHttp && string.IsNullOrWhiteSpace(_txtCommand.Text))
        {
            MessageBox.Show(this, "Enter a command executable (e.g. npx, uvx, node.exe, or full path).", "Missing Command", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var cfg = _baseConfig.Clone();
        cfg.DisplayName = disp;
        cfg.ServerName = srv;
        if (string.IsNullOrWhiteSpace(cfg.Id)) cfg.Id = DshMcpService.MakeMcpId(srv);
        cfg.Transport = transport;
        cfg.Command = _txtCommand.Text.Trim();
        cfg.Url = _txtUrl.Text.Trim();
        cfg.FailOnStartupError = _cbFailOnError.Checked;

        cfg.Args.Clear();
        foreach (var line in _txtArgs.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var t = line.Trim();
            if (!string.IsNullOrEmpty(t)) cfg.Args.Add(t);
        }

        cfg.Env.Clear();
        cfg.Headers.Clear();
        foreach (var line in _txtEnv.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string k = line[..eq].Trim();
            string v = line[(eq + 1)..].Trim();
            if (string.IsNullOrEmpty(k)) continue;
            if (isHttp) cfg.Headers[k] = v;
            else cfg.Env[k] = v;
        }

        ResultConfig = cfg;
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmHelper.ApplyModernBorderWindow(Handle, AppleTheme.Current.IsDark, AppleTheme.Current.WindowBorder);
    }

    internal static Label MakeFieldLabel(string text, int x, int y, int width) => new()
    {
        Text = text,
        Location = new Point(x, y),
        Size = new Size(width, 16),
        Font = AppleTheme.MakeFont(7.8f, FontStyle.Bold),
        ForeColor = AppleTheme.Current.TextSecondary,
        BackColor = Color.Transparent,
        UseMnemonic = false,
    };

    internal static (TextBox Box, AppleCardPanel Wrap) MakeTextBox(int x, int y, int width, string initial, string placeholder)
    {
        var p = AppleTheme.Current;
        var wrap = new AppleCardPanel { Location = new Point(x, y), Size = new Size(width, 32), DrawRowDividers = false };
        var tb = new TextBox
        {
            BorderStyle = BorderStyle.None,
            Location = new Point(10, 7),
            Size = new Size(width - 20, 19),
            Font = AppleTheme.MakeFont(8.8f),
            BackColor = p.CardBackground,
            ForeColor = p.TextPrimary,
            Text = initial,
            PlaceholderText = placeholder,
        };
        wrap.Controls.Add(tb);
        return (tb, wrap);
    }

    internal static (TextBox Box, AppleCardPanel Wrap) MakeMultilineBox(int x, int y, int width, int height, string initial, string placeholder)
    {
        var p = AppleTheme.Current;
        var wrap = new AppleCardPanel { Location = new Point(x, y), Size = new Size(width, height), DrawRowDividers = false };
        var tb = new TextBox
        {
            BorderStyle = BorderStyle.None,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            AcceptsReturn = true,
            Location = new Point(10, 7),
            Size = new Size(width - 20, height - 14),
            Font = AppleTheme.MakeMonoFont(8.3f),
            BackColor = p.CardBackground,
            ForeColor = p.TextPrimary,
            Text = initial,
            PlaceholderText = placeholder,
            WordWrap = true,
        };
        tb.HandleCreated += (_, _) => DwmHelper.ApplyDarkScrollBar(tb.Handle, p.IsDark);
        wrap.Controls.Add(tb);
        return (tb, wrap);
    }
}

/// <summary>
/// Modern Skill Creator / Editor modal for writing SKILL.md directly into ~/.agents/skills/ or ~/.dsh/skills/.
/// </summary>
public sealed class SkillEditorDialog : Form
{
    private readonly TextBox _txtName;
    private readonly TextBox _txtDesc;
    private readonly TextBox _txtWhen;
    private readonly TextBox _txtBody;
    private readonly AppleOptionPill _pillScope;

    public string SkillName => _txtName.Text.Trim();
    public string SkillDescription => _txtDesc.Text.Trim();
    public string SkillWhenToUse => _txtWhen.Text.Trim();
    public string SkillInstructions => _txtBody.Text;
    public bool SaveToDshDir => _pillScope.SelectedValue == "dsh";

    public SkillEditorDialog(InstalledSkillInfo? existing = null)
    {
        var p = AppleTheme.Current;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        Size = new Size(600, 600);
        BackColor = p.WindowBackground;
        DoubleBuffered = true;

        var titleBar = new Panel { Location = new Point(0, 0), Size = new Size(Width, 40), BackColor = p.TitleBarBackground };
        titleBar.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DwmHelper.BeginWindowDrag(Handle); };
        titleBar.Paint += (_, e) =>
        {
            using var f = AppleTheme.MakeFont(9.4f, FontStyle.Bold);
            string heading = existing is null ? "Create New AI Agent Skill (SKILL.md)" : $"Edit Skill — /{existing.Slug}";
            TextRenderer.DrawText(e.Graphics, heading, f, new Rectangle(16, 0, Width - 70, 40),
                p.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            using var sep = new Pen(p.TitleBarSeparator, 1f);
            e.Graphics.DrawLine(sep, 0, 39, Width, 39);
        };
        var btnX = new AppleButton { Text = "✕", Variant = AppleButtonVariant.Subtle, CornerRadius = 0f, FontSizePt = 9.0f, Size = new Size(42, 39), Location = new Point(Width - 42, 0) };
        btnX.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        titleBar.Controls.Add(btnX);
        Controls.Add(titleBar);

        int y = 48;
        int w = Width - 36;

        // 1-Click Skill Starter Templates bar (when creating a new skill)
        if (existing is null)
        {
            var templates = new (string Label, string Slug, string Desc, string When, string Body)[]
            {
                ("Game Dev (Godot/Unity)", "gamedev-helper",
                 "Architecture, physics, shader & scene workflow for Godot 4 and Unity C# games.",
                 "Use when creating or debugging Godot 4 GDScript/C# or Unity game scripts, scenes, and shaders.",
                 "# Game Dev Workflow\n1. Inspect scene hierarchy and node/component bindings before editing.\n2. Keep physics inside FixedUpdate / _physics_process and visuals in Update / _process.\n3. Verify vector handedness, yaw/pitch signs, and collision layers.\n4. Avoid per-frame heap allocations inside hot gameplay loops."),
                ("3D WebGL FPS Builder", "webgl-fps-builder",
                 "Self-contained Three.js / WebGL 3D FPS game standards with reliable controls & lighting.",
                 "Use when generating interactive 3D browser games or HTML5 WebGL FPS scenes.",
                 "# 3D WebGL FPS Standards\n1. Always initialize camera position & look direction BEFORE pointer lock so the initial frame is framed cleanly.\n2. Verify right-handed yaw/pitch signs match between mousemove, WASD forward/right vectors, and camera rotation.\n3. Add a graceful fallback (click-drag look) if Pointer Lock is blocked.\n4. Verify every helper function call matches its exact parameter signature before finishing."),
                ("Code Reviewer", "code-reviewer",
                 "Strict bug hunter and security/performance code review checklist.",
                 "Use when reviewing PRs, diffs, or debugging subtle crashes.",
                 "# Code Review Checklist\n1. Check nullability, disposed UI/async controls, and race conditions.\n2. Verify error paths, timeouts, and boundary checks.\n3. Flag O(n^2) loops, unclosed handles, and secret leaks.\n4. Report concrete file:line findings ordered by severity."),
                ("Reverse Eng", "reverse-engineering",
                 "Structured static + dynamic binary inspection workflow.",
                 "Use when analyzing native binaries, APKs, or packaged Electron apps.",
                 "# Reverse Engineering Workflow\n1. Start with binary overview, strings, and imports/exports.\n2. Trace call graphs from entrypoints and UI handlers.\n3. Document verified offsets and label unknowns explicitly."),
            };

            Controls.Add(McpServerEditorDialog.MakeFieldLabel("Quick Starter Templates (1-click fill)", 18, y, w));
            y += 18;
            int tx = 18;
            foreach (var tpl in templates)
            {
                var cap = tpl;
                int bw = Math.Max(110, tpl.Label.Length * 6 + 24);
                var btnTpl = new AppleButton
                {
                    Text = tpl.Label,
                    Variant = AppleButtonVariant.Secondary,
                    CornerRadius = 11f,
                    FontSizePt = 7.4f,
                    Size = new Size(bw, 22),
                    Location = new Point(tx, y),
                };
                btnTpl.Click += (_, _) =>
                {
                    if (_txtName is not null) _txtName.Text = cap.Slug;
                    if (_txtDesc is not null) _txtDesc.Text = cap.Desc;
                    if (_txtWhen is not null) _txtWhen.Text = cap.When;
                    if (_txtBody is not null) _txtBody.Text = cap.Body;
                };
                Controls.Add(btnTpl);
                tx = btnTpl.Right + 6;
            }
            y += 30;
        }

        // Name + Scope row
        int nameW = w - 210;
        Controls.Add(McpServerEditorDialog.MakeFieldLabel("Skill Name / Slash Slug (e.g. unity-shader-helper)", 18, y, nameW));
        Controls.Add(McpServerEditorDialog.MakeFieldLabel("Install Location", 18 + nameW + 10, y, 200));
        y += 18;
        (_txtName, var wrapName) = McpServerEditorDialog.MakeTextBox(18, y, nameW, existing?.Name ?? "", "my-awesome-skill");
        Controls.Add(wrapName);

        bool isDshScope = existing is not null && existing.ScopeLabel.StartsWith("DSH", StringComparison.OrdinalIgnoreCase);
        _pillScope = new AppleOptionPill
        {
            SelectedValue = isDshScope ? "dsh" : "agents",
            Options = [("agents", "Global (~/.agents/skills)"), ("dsh", "DSH (~/.dsh/skills)")],
            Location = new Point(18 + nameW + 10, y + 4),
        };
        Controls.Add(_pillScope);
        y += 40;

        // Description
        Controls.Add(McpServerEditorDialog.MakeFieldLabel("Short Description (shown in DeepSeek Harness & Skills Manager)", 18, y, w));
        y += 18;
        (_txtDesc, var wrapDesc) = McpServerEditorDialog.MakeTextBox(18, y, w, existing?.Description ?? "", "What this skill teaches your Local AI to do...");
        Controls.Add(wrapDesc);
        y += 40;

        // When to Use
        Controls.Add(McpServerEditorDialog.MakeFieldLabel("Trigger / When To Use (optional — helps AI auto-activate this skill)", 18, y, w));
        y += 18;
        (_txtWhen, var wrapWhen) = McpServerEditorDialog.MakeTextBox(18, y, w, existing?.WhenToUse ?? "", "Use when building Godot 4 shaders, debugging Unity C# scripts, etc.");
        Controls.Add(wrapWhen);
        y += 40;

        // Markdown Body
        Controls.Add(McpServerEditorDialog.MakeFieldLabel("Skill Instructions (Markdown — saved as SKILL.md)", 18, y, w));
        y += 18;

        string starterBody = existing?.BodyMarkdown ??
"""
# Purpose
Explain the exact goal and workflow this skill guides the AI through.

## Step-by-Step Rules
1. Inspect existing project files before making changes.
2. Follow clean, modular code conventions.
3. Verify your edits by running tests or checks before finishing.

## Pitfalls to Avoid
- Do not guess APIs without checking the codebase first.
""";

        (_txtBody, var wrapBody) = McpServerEditorDialog.MakeMultilineBox(18, y, w, 218, starterBody, "# Skill Instructions...");
        Controls.Add(wrapBody);

        // Bottom buttons
        var btnCancel = new AppleButton { Text = "Cancel", Variant = AppleButtonVariant.Secondary, Size = new Size(92, 32), Location = new Point(Width - 18 - 92 - 8 - 134, Height - 48) };
        btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(btnCancel);

        var btnSave = new AppleButton { Text = existing is null ? "✦ Create Skill" : "Save Skill", Variant = AppleButtonVariant.Primary, Size = new Size(134, 32), Location = new Point(Width - 18 - 134, Height - 48) };
        btnSave.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_txtName.Text))
            {
                MessageBox.Show(this, "Please enter a skill name first.", "Missing Name", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        };
        Controls.Add(btnSave);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmHelper.ApplyModernBorderWindow(Handle, AppleTheme.Current.IsDark, AppleTheme.Current.WindowBorder);
    }
}

/// <summary>
/// Confirmation dialog warning the user that applying staged plugins, MCP servers,
/// or Strata settings will save changes and restart Strata Desktop and/or DeepSeek Harness.
/// </summary>
public sealed class ApplyRestartWarningDialog : Form
{
    public ApplyRestartWarningDialog(
        string title,
        IReadOnlyList<string> changeItems,
        bool affectsStrata,
        bool affectsDsh,
        string confirmButtonText = "Apply & Restart")
    {
        var p = AppleTheme.Current;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        int listH = Math.Clamp(changeItems.Count * 22 + 24, 64, 180);
        Size = new Size(510, 232 + listH);
        BackColor = p.WindowBackground;
        DoubleBuffered = true;

        var titleBar = new Panel { Location = new Point(0, 0), Size = new Size(Width, 40), BackColor = p.TitleBarBackground };
        titleBar.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DwmHelper.BeginWindowDrag(Handle); };
        titleBar.Paint += (_, e) =>
        {
            using var f = AppleTheme.MakeFont(9.4f, FontStyle.Bold);
            TextRenderer.DrawText(e.Graphics, title, f, new Rectangle(16, 0, Width - 66, 40),
                p.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            using var sep = new Pen(p.TitleBarSeparator, 1f);
            e.Graphics.DrawLine(sep, 0, 39, Width, 39);
        };
        var btnX = new AppleButton { Text = "✕", Variant = AppleButtonVariant.Subtle, CornerRadius = 0f, FontSizePt = 9.0f, Size = new Size(42, 39), Location = new Point(Width - 42, 0) };
        btnX.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        titleBar.Controls.Add(btnX);
        Controls.Add(titleBar);

        int w = Width - 36;
        int y = 52;

        // Prominent amber restart warning banner
        string targets = (affectsStrata, affectsDsh) switch
        {
            (true, true) => "Strata Desktop and DeepSeek Harness",
            (true, false) => "Strata Desktop",
            (false, true) => "DeepSeek Harness",
            _ => "Strata Desktop / DeepSeek Harness",
        };

        var warnBanner = new Panel { Location = new Point(18, y), Size = new Size(w, 64), BackColor = Color.Transparent };
        warnBanner.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var r = new RectangleF(0.5f, 0.5f, warnBanner.Width - 1.5f, warnBanner.Height - 1.5f);
            using var path = AppleTheme.RoundedRect(r, 10f);
            using var bg = new SolidBrush(AppleTheme.WithAlpha(p.Orange, p.IsDark ? 34 : 26));
            using var pen = new Pen(AppleTheme.WithAlpha(p.Orange, 110), 1f);
            g.FillPath(bg, path);
            g.DrawPath(pen, path);

            using var hf = AppleTheme.MakeFont(8.8f, FontStyle.Bold);
            using var bf = AppleTheme.MakeFont(8.0f, FontStyle.Regular);
            TextRenderer.DrawText(g, "⚠  Restart Warning — Changes Take Effect on Apply", hf,
                new Rectangle(14, 8, warnBanner.Width - 28, 19), p.Orange,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, $"Clicking '{confirmButtonText}' will save your settings, install any required packages, and restart {targets} if currently running.", bf,
                new Rectangle(14, 28, warnBanner.Width - 28, 32), p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        };
        Controls.Add(warnBanner);
        y = warnBanner.Bottom + 12;

        Controls.Add(McpServerEditorDialog.MakeFieldLabel("CHANGES TO APPLY:", 20, y, w));
        y += 18;

        var listCard = new AppleCardPanel { Location = new Point(18, y), Size = new Size(w, listH), DrawRowDividers = false };
        var tbChanges = new TextBox
        {
            Location = new Point(12, 10),
            Size = new Size(w - 24, listH - 20),
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            ScrollBars = changeItems.Count > 6 ? ScrollBars.Vertical : ScrollBars.None,
            BackColor = p.CardBackground,
            ForeColor = p.TextPrimary,
            Font = AppleTheme.MakeFont(8.3f),
            Text = string.Join(Environment.NewLine, changeItems.Select(x => "• " + x)),
        };
        tbChanges.HandleCreated += (_, _) => DwmHelper.ApplyDarkScrollBar(tbChanges.Handle, p.IsDark);
        listCard.Controls.Add(tbChanges);
        Controls.Add(listCard);

        var btnCancel = new AppleButton
        {
            Text = "Cancel (Keep Editing)",
            Variant = AppleButtonVariant.Secondary,
            Size = new Size(148, 32),
            Location = new Point(Width - 18 - 148 - 8 - 144, Height - 48),
        };
        btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(btnCancel);

        var btnOk = new AppleButton
        {
            Text = confirmButtonText,
            Variant = AppleButtonVariant.Primary,
            Size = new Size(144, 32),
            Location = new Point(Width - 18 - 144, Height - 48),
        };
        btnOk.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        Controls.Add(btnOk);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmHelper.ApplyModernBorderWindow(Handle, AppleTheme.Current.IsDark, AppleTheme.Current.WindowBorder);
    }
}

