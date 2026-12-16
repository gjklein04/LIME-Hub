using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack.Controls;

public enum AppleButtonVariant
{
    Primary,
    Secondary,
    Subtle,
    Danger,
    Success,
}

public enum AppleBadgeTone
{
    Neutral,
    Green,
    Blue,
    Orange,
    Red,
    Purple,
}

/// <summary>
/// Smooth animated pill toggle switch (60 fps cubic ease-out).
/// </summary>
public sealed class AppleToggleSwitch : Control
{
    private bool _checked;
    private float _progress;
    private bool _pressed;
    private bool _hovered;
    private readonly System.Windows.Forms.Timer _animTimer;

    public event EventHandler? CheckedChanged;

    public AppleToggleSwitch()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor |
            ControlStyles.Selectable,
            true);

        Size = new Size(44, 25);
        Cursor = Cursors.Hand;
        BackColor = Color.Transparent;

        _animTimer = new System.Windows.Forms.Timer { Interval = 15 };
        _animTimer.Tick += (_, _) => StepAnimation();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            StartAnimation();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SetCheckedImmediate(bool value)
    {
        _checked = value;
        _progress = value ? 1f : 0f;
        _animTimer.Stop();
        Invalidate();
    }

    private void StartAnimation()
    {
        if (!_animTimer.Enabled)
            _animTimer.Start();
    }

    private void StepAnimation()
    {
        float target = _checked ? 1f : 0f;
        float diff = target - _progress;
        if (Math.Abs(diff) < 0.02f)
        {
            _progress = target;
            _animTimer.Stop();
        }
        else
        {
            _progress += diff * 0.30f;
        }
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Enabled)
        {
            _pressed = true;
            Focus();
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_pressed && e.Button == MouseButtons.Left)
        {
            _pressed = false;
            if (ClientRectangle.Contains(e.Location) && Enabled)
                Checked = !Checked;
            else
                Invalidate();
        }
        base.OnMouseUp(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
        {
            Checked = !Checked;
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var p = AppleTheme.Current;
        var trackRect = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
        float radius = trackRect.Height / 2f;

        Color trackColor = AppleTheme.Lerp(p.ToggleOff, p.ToggleOn, _progress);
        if (!Enabled)
            trackColor = AppleTheme.WithAlpha(trackColor, 110);
        else if (_hovered && !_pressed)
            trackColor = AppleTheme.Lerp(trackColor, Color.White, p.IsDark ? 0.06f : 0.04f);

        using (var trackPath = AppleTheme.RoundedRect(trackRect, radius))
        using (var trackBrush = new SolidBrush(trackColor))
        {
            g.FillPath(trackBrush, trackPath);
            using var innerPen = new Pen(Color.FromArgb(p.IsDark ? 28 : 22, Color.Black), 1f);
            g.DrawPath(innerPen, trackPath);
        }

        float pad = 2.5f;
        float knobSize = trackRect.Height - pad * 2f;
        float stretch = _pressed ? 3.5f : 0f;
        float knobW = knobSize + stretch;
        float travel = trackRect.Width - pad * 2f - knobW;
        float knobX = trackRect.X + pad + travel * _progress;
        float knobY = trackRect.Y + pad;

        var shadowRect = new RectangleF(knobX, knobY + 1.0f, knobW, knobSize);
        using (var shadowPath = AppleTheme.RoundedRect(shadowRect, knobSize / 2f))
        using (var shadowBrush = new SolidBrush(Color.FromArgb(55, 0, 0, 0)))
            g.FillPath(shadowBrush, shadowPath);

        var knobRect = new RectangleF(knobX, knobY, knobW, knobSize);
        using (var knobPath = AppleTheme.RoundedRect(knobRect, knobSize / 2f))
        using (var knobBrush = new SolidBrush(Enabled ? p.ToggleThumb : AppleTheme.WithAlpha(p.ToggleThumb, 190)))
            g.FillPath(knobBrush, knobPath);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _animTimer.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>
/// Modern toggle-slider row with optional subtitle, optional info badge, and clickable circled '?' info button.
/// Uses a smooth animated pill slider on the right (no checkboxes anywhere).
/// </summary>
public sealed class AppleCheckBox : Control
{
    private bool _checked;
    private float _progress;
    private bool _hovered;
    private bool _pressed;
    private bool _infoHovered;
    private bool _infoPressed;
    private Rectangle _infoHitRect = Rectangle.Empty;
    private string _title = "";
    private string _subtitle = "";
    private string _badgeText = "";
    private AppleBadgeTone _badgeTone = AppleBadgeTone.Neutral;
    private readonly System.Windows.Forms.Timer _animTimer;

    public event EventHandler? CheckedChanged;
    public event EventHandler? InfoClicked;

    public AppleCheckBox()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor |
            ControlStyles.Selectable,
            true);

        Cursor = Cursors.Hand;
        BackColor = Color.Transparent;
        Height = 46;

        _animTimer = new System.Windows.Forms.Timer { Interval = 15 };
        _animTimer.Tick += (_, _) => StepAnimation();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            if (!_animTimer.Enabled) _animTimer.Start();
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SetCheckedSilent(bool value)
    {
        _checked = value;
        _progress = value ? 1f : 0f;
        _animTimer.Stop();
        Invalidate();
    }

    private void StepAnimation()
    {
        float target = _checked ? 1f : 0f;
        float diff = target - _progress;
        if (Math.Abs(diff) < 0.02f)
        {
            _progress = target;
            _animTimer.Stop();
        }
        else
        {
            _progress += diff * 0.32f;
        }
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _animTimer.Dispose();
        base.Dispose(disposing);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Title
    {
        get => _title;
        set { _title = value ?? ""; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Subtitle
    {
        get => _subtitle;
        set { _subtitle = value ?? ""; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string BadgeText
    {
        get => _badgeText;
        set { _badgeText = value ?? ""; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AppleBadgeTone BadgeTone
    {
        get => _badgeTone;
        set { _badgeTone = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsModifiedFromSaved { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int RightExtraPadding { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowInfoButton { get; set; }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        _pressed = false;
        _infoHovered = false;
        _infoPressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (ShowInfoButton && !_infoHitRect.IsEmpty)
        {
            bool overInfo = _infoHitRect.Contains(e.Location);
            if (overInfo != _infoHovered)
            {
                _infoHovered = overInfo;
                Invalidate();
            }
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Enabled)
        {
            if (ShowInfoButton && !_infoHitRect.IsEmpty && _infoHitRect.Contains(e.Location))
            {
                _infoPressed = true;
                Focus();
                Invalidate();
                base.OnMouseDown(e);
                return;
            }
            _pressed = true;
            Focus();
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_infoPressed && e.Button == MouseButtons.Left)
        {
            _infoPressed = false;
            Invalidate();
            if (ShowInfoButton && !_infoHitRect.IsEmpty && _infoHitRect.Contains(e.Location) && Enabled)
                InfoClicked?.Invoke(this, EventArgs.Empty);
            base.OnMouseUp(e);
            return;
        }

        if (_pressed && e.Button == MouseButtons.Left)
        {
            _pressed = false;
            if (ClientRectangle.Contains(e.Location) && Enabled)
                Checked = !Checked;
            else
                Invalidate();
        }
        base.OnMouseUp(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
        {
            Checked = !Checked;
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        var p = AppleTheme.Current;

        if (IsModifiedFromSaved)
        {
            var modRect = new RectangleF(4, 2, Width - 8, Height - 4);
            using var modPath = AppleTheme.RoundedRect(modRect, 8f);
            using var modFill = new SolidBrush(AppleTheme.WithAlpha(p.Orange, p.IsDark ? 20 : 12));
            g.FillPath(modFill, modPath);
            using var modBar = new SolidBrush(p.Orange);
            g.FillRectangle(modBar, 5, 8, 3, Height - 16);
        }

        if (_hovered && Enabled)
        {
            var hoverRect = new RectangleF(4, 2, Width - 8, Height - 4);
            using var hoverPath = AppleTheme.RoundedRect(hoverRect, 8f);
            using var hoverBrush = new SolidBrush(p.RowHover);
            g.FillPath(hoverBrush, hoverPath);
        }

        // Right-aligned animated pill toggle slider (no checkboxes anywhere in app)
        const float sliderW = 40f;
        const float sliderH = 22f;
        float sliderX = Width - 14f - sliderW;
        float sliderY = (Height - sliderH) / 2f;
        DrawSliderGlyph(g, new RectangleF(sliderX, sliderY, sliderW, sliderH), _progress, _hovered, _pressed, Enabled);

        int rightReserve = (int)sliderW + 24;
        bool isRedundantOnOff = string.Equals(_badgeText, "ON", StringComparison.OrdinalIgnoreCase)
            || string.Equals(_badgeText, "OFF", StringComparison.OrdinalIgnoreCase)
            || string.Equals(_badgeText, "ON *", StringComparison.OrdinalIgnoreCase)
            || string.Equals(_badgeText, "OFF *", StringComparison.OrdinalIgnoreCase);

        if (!string.IsNullOrEmpty(_badgeText) && !isRedundantOnOff)
        {
            using var badgeFont = AppleTheme.MakeFont(7.6f, FontStyle.Bold);
            var textSize = TextRenderer.MeasureText(g, _badgeText, badgeFont, Size.Empty, TextFormatFlags.NoPadding);
            int pillW = textSize.Width + 14;
            int pillH = 20;
            var pillRect = new RectangleF(sliderX - 8 - pillW, (Height - pillH) / 2f, pillW, pillH);
            AppleBadge.DrawPill(g, pillRect, _badgeText, _badgeTone, badgeFont, showDot: false);
            rightReserve += pillW + 8;
        }

        int textLeft = 14;
        int textWidth = Math.Max(40, Width - textLeft - rightReserve - RightExtraPadding);
        int titleMaxW = ShowInfoButton ? Math.Max(40, textWidth - 24) : textWidth;

        using var titleFont = AppleTheme.MakeFont(9.5f, FontStyle.Regular);
        Color titleColor = Enabled ? p.TextPrimary : p.TextTertiary;
        Rectangle titleRect;

        if (string.IsNullOrEmpty(_subtitle))
        {
            titleRect = new Rectangle(textLeft, 0, titleMaxW, Height);
            TextRenderer.DrawText(g, _title, titleFont, titleRect, titleColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        else
        {
            using var subFont = AppleTheme.MakeFont(8.1f, FontStyle.Regular);
            int mid = Height / 2;
            titleRect = new Rectangle(textLeft, mid - 18, titleMaxW, 19);
            var subRect = new Rectangle(textLeft, mid + 1, textWidth, 16);
            TextRenderer.DrawText(g, _title, titleFont, titleRect, titleColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, _subtitle, subFont, subRect, Enabled ? p.TextSecondary : p.TextTertiary,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        if (ShowInfoButton)
        {
            var measured = TextRenderer.MeasureText(g, _title, titleFont, Size.Empty, TextFormatFlags.NoPadding);
            int drawnW = Math.Min(measured.Width, titleMaxW);
            const int d = 15;
            int ix = textLeft + drawnW + 6;
            int iy = titleRect.Top + (titleRect.Height - d) / 2;
            var circleRect = new RectangleF(ix, iy, d, d);
            _infoHitRect = Rectangle.Inflate(new Rectangle(ix, iy, d, d), 4, 4);

            Color fillCol = _infoPressed
                ? AppleTheme.WithAlpha(p.AccentBlue, 75)
                : (_infoHovered ? AppleTheme.WithAlpha(p.AccentBlue, 42) : AppleTheme.WithAlpha(p.TextSecondary, p.IsDark ? 22 : 16));
            Color ringCol = _infoHovered || _infoPressed ? p.AccentBlue : AppleTheme.WithAlpha(p.TextSecondary, p.IsDark ? 125 : 110);
            Color qCol = _infoHovered || _infoPressed ? p.AccentBlue : p.TextSecondary;

            using (var fb = new SolidBrush(fillCol))
                g.FillEllipse(fb, circleRect);
            using (var rp = new Pen(ringCol, 1.1f))
                g.DrawEllipse(rp, circleRect);
            using (var qf = AppleTheme.MakeFont(7.2f, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, "?", qf, new Rectangle(ix, iy, d + 1, d + 1), qCol,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }
        else
        {
            _infoHitRect = Rectangle.Empty;
        }
    }

    public static void DrawSliderGlyph(Graphics g, RectangleF trackRect, float progress, bool isHovered, bool isPressed, bool enabled)
    {
        var p = AppleTheme.Current;
        float radius = trackRect.Height / 2f;

        Color trackColor = AppleTheme.Lerp(p.ToggleOff, p.ToggleOn, progress);
        if (!enabled)
            trackColor = AppleTheme.WithAlpha(trackColor, 110);
        else if (isHovered && !isPressed)
            trackColor = AppleTheme.Lerp(trackColor, Color.White, p.IsDark ? 0.06f : 0.04f);

        using (var trackPath = AppleTheme.RoundedRect(trackRect, radius))
        using (var trackBrush = new SolidBrush(trackColor))
        {
            g.FillPath(trackBrush, trackPath);
            using var innerPen = new Pen(Color.FromArgb(p.IsDark ? 28 : 22, Color.Black), 1f);
            g.DrawPath(innerPen, trackPath);
        }

        float pad = 2.5f;
        float knobSize = trackRect.Height - pad * 2f;
        float stretch = isPressed ? 3.0f : 0f;
        float knobW = knobSize + stretch;
        float travel = trackRect.Width - pad * 2f - knobW;
        float knobX = trackRect.X + pad + travel * progress;
        float knobY = trackRect.Y + pad;

        var shadowRect = new RectangleF(knobX, knobY + 1.0f, knobW, knobSize);
        using (var shadowPath = AppleTheme.RoundedRect(shadowRect, knobSize / 2f))
        using (var shadowBrush = new SolidBrush(Color.FromArgb(55, 0, 0, 0)))
            g.FillPath(shadowBrush, shadowPath);

        var knobRect = new RectangleF(knobX, knobY, knobW, knobSize);
        using (var knobPath = AppleTheme.RoundedRect(knobRect, knobSize / 2f))
        using (var knobBrush = new SolidBrush(enabled ? p.ToggleThumb : AppleTheme.WithAlpha(p.ToggleThumb, 190)))
            g.FillPath(knobBrush, knobPath);
    }
}

/// <summary>
/// Inset grouped card container with 12px rounded border and automatic row dividers.
/// </summary>
public sealed class AppleCardPanel : Panel
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool DrawRowDividers { get; set; } = true;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int DividerLeftInset { get; set; } = 14;

    public AppleCardPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var p = AppleTheme.Current;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = AppleTheme.RoundedRect(rect, 12f))
        {
            using var fill = new SolidBrush(p.CardBackground);
            g.FillPath(fill, path);

            using var border = new Pen(p.CardBorder, 1f);
            g.DrawPath(border, path);
        }

        if (DrawRowDividers)
        {
            var visibleChildren = Controls.Cast<Control>()
                .Where(c => c.Visible && c.Width >= Width - 20)
                .OrderBy(c => c.Top)
                .ToList();

            using var divPen = new Pen(p.CardDivider, 1f);
            for (int i = 0; i < visibleChildren.Count - 1; i++)
            {
                int y = visibleChildren[i].Bottom;
                if (y > 4 && y < Height - 4)
                    g.DrawLine(divPen, DividerLeftInset, y, Width - 14, y);
            }
        }

        base.OnPaint(e);
    }
}

/// <summary>
/// Crisp rounded button with Primary, Secondary, Subtle, Danger, and Success variants.
/// </summary>
public sealed class AppleButton : Control
{
    private bool _hovered;
    private bool _pressed;
    private AppleButtonVariant _variant = AppleButtonVariant.Secondary;

    public AppleButton()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor |
            ControlStyles.Selectable,
            true);

        Cursor = Cursors.Hand;
        BackColor = Color.Transparent;
        Height = 32;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AppleButtonVariant Variant
    {
        get => _variant;
        set { _variant = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float CornerRadius { get; set; } = 8f;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float FontSizePt { get; set; } = 9.0f;

    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Enabled) { _pressed = true; Invalidate(); }
        base.OnMouseDown(e);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_pressed) { _pressed = false; Invalidate(); }
        base.OnMouseUp(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
        {
            OnClick(EventArgs.Empty);
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        var p = AppleTheme.Current;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);

        Color bg, fg, border;
        bool drawBorder = true;

        switch (_variant)
        {
            case AppleButtonVariant.Primary:
                bg = _pressed ? p.AccentBluePressed : (_hovered ? p.AccentBlueHover : p.AccentBlue);
                fg = Color.White;
                border = Color.FromArgb(40, Color.White);
                break;

            case AppleButtonVariant.Subtle:
                bg = _pressed ? p.ButtonSecondaryPressed : (_hovered ? p.ButtonSecondaryHover : Color.Transparent);
                fg = p.TextSecondary;
                border = _hovered ? p.ButtonSecondaryBorder : Color.Transparent;
                drawBorder = _hovered;
                break;

            case AppleButtonVariant.Danger:
                bg = _pressed
                    ? AppleTheme.WithAlpha(p.Red, 48)
                    : (_hovered ? AppleTheme.WithAlpha(p.Red, 30) : p.ButtonSecondaryBg);
                fg = _hovered ? p.Red : p.TextSecondary;
                border = _hovered ? AppleTheme.WithAlpha(p.Red, 90) : p.ButtonSecondaryBorder;
                break;

            case AppleButtonVariant.Success:
                bg = _pressed
                    ? AppleTheme.WithAlpha(p.Green, 52)
                    : (_hovered ? AppleTheme.WithAlpha(p.Green, 40) : AppleTheme.WithAlpha(p.Green, p.IsDark ? 28 : 22));
                fg = p.Green;
                border = AppleTheme.WithAlpha(p.Green, _hovered ? 120 : 80);
                break;

            default:
                bg = _pressed ? p.ButtonSecondaryPressed : (_hovered ? p.ButtonSecondaryHover : p.ButtonSecondaryBg);
                fg = p.TextPrimary;
                border = p.ButtonSecondaryBorder;
                break;
        }

        if (!Enabled)
        {
            bg = AppleTheme.WithAlpha(bg, 110);
            fg = p.TextTertiary;
            border = AppleTheme.WithAlpha(border, 80);
        }

        using var path = AppleTheme.RoundedRect(rect, CornerRadius);
        if (bg.A > 0)
        {
            using var brush = new SolidBrush(bg);
            g.FillPath(brush, path);
        }

        if (drawBorder && border.A > 0)
        {
            using var pen = new Pen(border, 1f);
            g.DrawPath(pen, path);
        }

        using var font = AppleTheme.MakeFont(FontSizePt, _variant is AppleButtonVariant.Primary or AppleButtonVariant.Success ? FontStyle.Bold : FontStyle.Regular);
        var (icon, cleanText) = VectorIcons.ResolveIconAndText(Text);

        if (icon != VectorIconKind.None)
        {
            float iconSz = Math.Clamp(Height * 0.48f, 11f, 15f);
            if (string.IsNullOrWhiteSpace(cleanText))
            {
                var ir = new RectangleF((Width - iconSz) / 2f, (Height - iconSz) / 2f, iconSz, iconSz);
                VectorIcons.Draw(g, icon, ir, fg, 1.55f);
            }
            else
            {
                var textSz = TextRenderer.MeasureText(g, cleanText, font, Size.Empty, TextFormatFlags.NoPadding);
                const float gap = 5.5f;
                float totalW = iconSz + gap + textSz.Width;
                float startX = Math.Max(6f, (Width - totalW) / 2f);
                var ir = new RectangleF(startX, (Height - iconSz) / 2f, iconSz, iconSz);
                VectorIcons.Draw(g, icon, ir, fg, 1.5f);
                var tr = new Rectangle((int)(startX + iconSz + gap), 0, Math.Max(10, Width - (int)(startX + iconSz + gap) - 4), Height);
                TextRenderer.DrawText(g, cleanText, font, tr, fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
        else
        {
            TextRenderer.DrawText(g, Text, font, ClientRectangle, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
        base.OnPaint(e);
    }
}

/// <summary>
/// Pill status indicator badge with optional live dot.
/// </summary>
public sealed class AppleBadge : Control
{
    private AppleBadgeTone _tone = AppleBadgeTone.Neutral;
    private bool _showDot = true;

    public AppleBadge()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Height = 22;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AppleBadgeTone Tone
    {
        get => _tone;
        set { _tone = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowDot
    {
        get => _showDot;
        set { _showDot = value; ResizeToText(); Invalidate(); }
    }

    protected override void OnTextChanged(EventArgs e)
    {
        ResizeToText();
        Invalidate();
        base.OnTextChanged(e);
    }

    private void ResizeToText()
    {
        using var font = AppleTheme.MakeFont(8.0f, FontStyle.Bold);
        var sz = TextRenderer.MeasureText(Text, font, Size.Empty, TextFormatFlags.NoPadding);
        Width = sz.Width + (_showDot ? 28 : 18);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        using var font = AppleTheme.MakeFont(8.0f, FontStyle.Bold);
        DrawPill(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Text, _tone, font, _showDot);
    }

    public static void DrawPill(Graphics g, RectangleF rect, string text, AppleBadgeTone tone, Font font, bool showDot)
    {
        var p = AppleTheme.Current;
        Color accent = tone switch
        {
            AppleBadgeTone.Green => p.Green,
            AppleBadgeTone.Blue => p.InfoBlue,
            AppleBadgeTone.Orange => p.Orange,
            AppleBadgeTone.Red => p.Red,
            AppleBadgeTone.Purple => p.Purple,
            _ => p.TextSecondary,
        };

        Color bg = AppleTheme.WithAlpha(accent, p.IsDark ? 36 : 26);
        Color border = AppleTheme.WithAlpha(accent, p.IsDark ? 72 : 55);

        using (var path = AppleTheme.RoundedRect(rect, rect.Height / 2f))
        {
            using var fill = new SolidBrush(bg);
            g.FillPath(fill, path);
            using var pen = new Pen(border, 1f);
            g.DrawPath(pen, path);
        }

        if (showDot)
        {
            float dotSize = 6.5f;
            float dotX = rect.X + 8.5f;
            float dotY = rect.Y + (rect.Height - dotSize) / 2f;
            using var dotBrush = new SolidBrush(accent);
            g.FillEllipse(dotBrush, dotX, dotY, dotSize, dotSize);

            var textRect = new Rectangle((int)(dotX + dotSize + 4f), (int)rect.Y, Math.Max(10, (int)(rect.Width - (dotSize + 13f))), (int)Math.Ceiling(rect.Height));
            TextRenderer.DrawText(g, text, font, textRect, accent,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
        else
        {
            TextRenderer.DrawText(g, text, font, Rectangle.Round(rect), accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
    }
}

/// <summary>
/// Smooth animated pill progress bar (determinate 0..100 or indeterminate pulse).
/// </summary>
public sealed class AppleProgressBar : Control
{
    private float _value;
    private bool _indeterminate;
    private float _pulsePos;
    private readonly System.Windows.Forms.Timer _timer;

    public AppleProgressBar()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Height = 8;

        _timer = new System.Windows.Forms.Timer { Interval = 24 };
        _timer.Tick += (_, _) =>
        {
            _pulsePos += 0.03f;
            if (_pulsePos > 1.35f) _pulsePos = -0.35f;
            Invalidate();
        };
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float Value
    {
        get => _value;
        set
        {
            _value = Math.Clamp(value, 0f, 100f);
            if (_indeterminate)
            {
                _indeterminate = false;
                _timer.Stop();
            }
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Indeterminate
    {
        get => _indeterminate;
        set
        {
            if (_indeterminate == value) return;
            _indeterminate = value;
            if (value) _timer.Start();
            else _timer.Stop();
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var p = AppleTheme.Current;

        var track = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        float rad = track.Height / 2f;

        using var trackPath = AppleTheme.RoundedRect(track, rad);
        using (var bg = new SolidBrush(p.IsDark ? Color.FromArgb(52, 52, 58) : Color.FromArgb(222, 222, 228)))
            g.FillPath(bg, trackPath);

        var state = g.Save();
        g.SetClip(trackPath);

        if (_indeterminate)
        {
            float segW = Math.Max(48f, track.Width * 0.28f);
            float sx = track.X + _pulsePos * track.Width;
            var fillRect = new RectangleF(sx, track.Y, segW, track.Height);
            using var fp = AppleTheme.RoundedRect(fillRect, rad);
            using var fb = new LinearGradientBrush(fillRect, p.AccentBlue, AppleTheme.Lerp(p.AccentBlue, Color.White, 0.22f), LinearGradientMode.Horizontal);
            g.FillPath(fb, fp);
        }
        else if (_value > 0.2f)
        {
            float fw = Math.Max(track.Height, track.Width * (_value / 100f));
            var fillRect = new RectangleF(track.X, track.Y, fw, track.Height);
            using var fp = AppleTheme.RoundedRect(fillRect, rad);
            using var fb = new LinearGradientBrush(fillRect, p.AccentBlue, p.Green, LinearGradientMode.Horizontal);
            g.FillPath(fb, fp);
        }

        g.Restore(state);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>
/// Authentic Windows 11 top-right title bar Minimize and Close caption buttons.
/// </summary>
public sealed class WindowsCaptionButtonsControl : Control
{
    private const int BtnWidth = 46;
    private int _hoverIndex = -1;
    private int _pressedIndex = -1;
    private bool _isMaximized;

    public event EventHandler? MinimizeClicked;
    public event EventHandler? MaximizeClicked;
    public event EventHandler? CloseClicked;

    public WindowsCaptionButtonsControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        Size = new Size(BtnWidth * 3, 42);
        BackColor = Color.Transparent;
        Cursor = Cursors.Default;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsMaximized
    {
        get => _isMaximized;
        set { if (_isMaximized == value) return; _isMaximized = value; Invalidate(); }
    }

    private const int WM_NCHITTEST = 0x0084;
    private const int HTTRANSPARENT = -1;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCHITTEST && FindForm() is Form f && f.WindowState == FormWindowState.Normal)
        {
            long lp = m.LParam.ToInt64();
            var pt = f.PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
            if (pt.Y <= 4 || pt.X >= f.ClientSize.Width - 4)
            {
                m.Result = (IntPtr)HTTRANSPARENT;
                return;
            }
        }
        base.WndProc(ref m);
    }

    private int HitTest(Point pt)
    {
        if (pt.Y < 0 || pt.Y >= Height || pt.X < 0 || pt.X >= Width) return -1;
        if (pt.X < BtnWidth) return 0;
        return pt.X < BtnWidth * 2 ? 1 : 2;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int hit = HitTest(e.Location);
        if (hit != _hoverIndex) { _hoverIndex = hit; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hoverIndex = -1;
        _pressedIndex = -1;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) { _pressedIndex = HitTest(e.Location); Invalidate(); }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        int hit = HitTest(e.Location);
        int pressed = _pressedIndex;
        _pressedIndex = -1;
        Invalidate();

        if (e.Button == MouseButtons.Left && hit == pressed)
        {
            if (hit == 0) MinimizeClicked?.Invoke(this, EventArgs.Empty);
            else if (hit == 1) MaximizeClicked?.Invoke(this, EventArgs.Empty);
            else if (hit == 2) CloseClicked?.Invoke(this, EventArgs.Empty);
        }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var p = AppleTheme.Current;
        Color iconColor = p.IsDark ? Color.FromArgb(236, 236, 240) : Color.FromArgb(28, 28, 30);

        for (int i = 0; i < 3; i++)
        {
            var rect = new Rectangle(BtnWidth * i, 0, BtnWidth, Height);
            if (_hoverIndex == i)
            {
                Color bg = i == 2
                    ? (_pressedIndex == 2 ? Color.FromArgb(178, 43, 30) : Color.FromArgb(196, 43, 28))
                    : (_pressedIndex == i
                        ? (p.IsDark ? Color.FromArgb(42, 255, 255, 255) : Color.FromArgb(26, 0, 0, 0))
                        : (p.IsDark ? Color.FromArgb(24, 255, 255, 255) : Color.FromArgb(14, 0, 0, 0)));
                using var b = new SolidBrush(bg);
                g.FillRectangle(b, rect);
            }
        }

        Color minMaxIcon = _hoverIndex == 0 || _hoverIndex == 1 ? (p.IsDark ? Color.White : iconColor) : iconColor;

        g.SmoothingMode = SmoothingMode.None;
        var minRect = new Rectangle(0, 0, BtnWidth, Height);
        int mx = minRect.X + (minRect.Width - 10) / 2;
        int my = minRect.Height / 2;
        using (var minPen = new Pen(minMaxIcon, 1f))
            g.DrawLine(minPen, mx, my, mx + 10, my);

        var maxRect = new Rectangle(BtnWidth, 0, BtnWidth, Height);
        int mxx = maxRect.X + (maxRect.Width - 10) / 2;
        int myy = maxRect.Height / 2 - 5;
        if (_isMaximized)
        {
            using var maxPen = new Pen(minMaxIcon, 1f);
            g.DrawRectangle(maxPen, mxx + 1, myy, 9, 9);
            g.SmoothingMode = SmoothingMode.None;
            g.DrawRectangle(maxPen, mxx, myy + 2, 8, 8);
        }
        else
        {
            using var maxPen = new Pen(minMaxIcon, 1f);
            g.DrawRectangle(maxPen, mxx, myy, 10, 10);
        }

        var closeRect = new Rectangle(BtnWidth * 2, 0, Width - BtnWidth * 2, Height);
        bool closeHover = _hoverIndex == 2;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color closeIconColor = closeHover ? Color.White : iconColor;
        float cx = closeRect.X + (closeRect.Width - 10f) / 2f;
        float cy = closeRect.Y + (closeRect.Height - 10f) / 2f;
        using (var closePen = new Pen(closeIconColor, 1.15f))
        {
            g.DrawLine(closePen, cx, cy, cx + 10f, cy + 10f);
            g.DrawLine(closePen, cx + 10f, cy, cx, cy + 10f);
        }
    }
}

/// <summary>
/// Modern segmented pill tab bar.
/// </summary>
public sealed class AppleSegmentedControl : Control
{
    private string[] _items = [];
    private int _selectedIndex;
    private int _hoverIndex = -1;

    public event EventHandler? SelectedIndexChanged;

    public AppleSegmentedControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor |
            ControlStyles.Selectable,
            true);
        BackColor = Color.Transparent;
        Height = 32;
        Cursor = Cursors.Hand;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string[] Items
    {
        get => _items;
        set
        {
            _items = value ?? [];
            _selectedIndex = Math.Clamp(_selectedIndex, 0, Math.Max(0, _items.Length - 1));
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int clamped = Math.Clamp(value, 0, Math.Max(0, _items.Length - 1));
            if (_selectedIndex == clamped) return;
            _selectedIndex = clamped;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private int HitTestIndex(Point pt)
    {
        if (_items.Length == 0 || !ClientRectangle.Contains(pt)) return -1;
        float segW = (Width - 6f) / _items.Length;
        int idx = (int)((pt.X - 3f) / segW);
        return Math.Clamp(idx, 0, _items.Length - 1);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int hit = HitTestIndex(e.Location);
        if (hit != _hoverIndex) { _hoverIndex = hit; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hoverIndex = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            int hit = HitTestIndex(e.Location);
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
        var trackRect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);

        Color trackBg = p.IsDark ? Color.FromArgb(30, 30, 33) : Color.FromArgb(228, 228, 232);
        Color trackBorder = p.IsDark ? Color.FromArgb(50, 50, 55) : Color.FromArgb(210, 210, 216);

        using (var path = AppleTheme.RoundedRect(trackRect, 9f))
        {
            using var tb = new SolidBrush(trackBg);
            g.FillPath(tb, path);
            using var tp = new Pen(trackBorder, 1f);
            g.DrawPath(tp, path);
        }

        if (_items.Length == 0) return;

        float pad = 3f;
        float segW = (Width - pad * 2f) / _items.Length;
        float segH = Height - pad * 2f;

        using var divPen = new Pen(p.IsDark ? Color.FromArgb(52, 52, 58) : Color.FromArgb(204, 204, 210), 1f);
        for (int i = 1; i < _items.Length; i++)
        {
            if (i == _selectedIndex || i - 1 == _selectedIndex) continue;
            float dx = pad + segW * i;
            g.DrawLine(divPen, dx, 8, dx, Height - 8);
        }

        if (_hoverIndex >= 0 && _hoverIndex != _selectedIndex && _hoverIndex < _items.Length)
        {
            var hRect = new RectangleF(pad + _hoverIndex * segW + 1f, pad + 0.5f, segW - 2f, segH - 1f);
            using var hp = AppleTheme.RoundedRect(hRect, 6.5f);
            using var hb = new SolidBrush(p.IsDark ? Color.FromArgb(22, 255, 255, 255) : Color.FromArgb(14, 0, 0, 0));
            g.FillPath(hb, hp);
        }

        if (_selectedIndex >= 0 && _selectedIndex < _items.Length)
        {
            var selRect = new RectangleF(pad + _selectedIndex * segW, pad, segW, segH);
            using var sp = AppleTheme.RoundedRect(selRect, 6.8f);
            Color thumbBg = p.IsDark ? Color.FromArgb(46, 48, 56) : Color.White;
            Color thumbBorder = AppleTheme.WithAlpha(p.AccentBlue, p.IsDark ? 120 : 95);
            using var sb = new SolidBrush(thumbBg);
            g.FillPath(sb, sp);
            using var spen = new Pen(thumbBorder, 1f);
            g.DrawPath(spen, sp);
        }

        using var fontNormal = AppleTheme.MakeFont(8.6f, FontStyle.Regular);
        using var fontBold = AppleTheme.MakeFont(8.6f, FontStyle.Bold);

        for (int i = 0; i < _items.Length; i++)
        {
            var r = new Rectangle((int)(pad + i * segW), 0, (int)segW, Height);
            bool active = i == _selectedIndex;
            var fgColor = active ? p.TextPrimary : p.TextSecondary;
            var segFont = active ? fontBold : fontNormal;
            var (icon, cleanText) = VectorIcons.ResolveIconAndText(_items[i]);

            if (icon != VectorIconKind.None)
            {
                const float iconSz = 13f;
                const float gap = 5.5f;
                var textSz = TextRenderer.MeasureText(g, cleanText, segFont, Size.Empty, TextFormatFlags.NoPadding);
                float totalW = iconSz + gap + textSz.Width;
                float startX = r.X + Math.Max(6f, (r.Width - totalW) / 2f);
                Color iconColor = active ? p.AccentBlue : p.TextSecondary;
                VectorIcons.Draw(g, icon, new RectangleF(startX, (Height - iconSz) / 2f, iconSz, iconSz), iconColor, 1.5f);
                var tr = new Rectangle((int)(startX + iconSz + gap), 0, Math.Max(10, r.Right - (int)(startX + iconSz + gap) - 4), Height);
                TextRenderer.DrawText(g, cleanText, segFont, tr, fgColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            else
            {
                TextRenderer.DrawText(g, _items[i], segFont, r, fgColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }
    }
}

/// <summary>
/// Shared helper for toggle-to-close rounded dropdown menus.
/// Clicking an open dropdown's trigger button closes it instead of immediately reopening it.
/// </summary>
public static class ApplePopupHelper
{
    private static ContextMenuStrip? _activeMenu;
    private static Control? _activeAnchor;
    private static Control? _lastClosedAnchor;
    private static DateTime _lastClosedUtc = DateTime.MinValue;

    public static bool IsOpenFor(Control anchor) =>
        _activeMenu is { IsDisposed: false, Visible: true } && ReferenceEquals(_activeAnchor, anchor);

    public static void ToggleMenu(Control anchor, Func<ContextMenuStrip> createMenu, Point? offset = null)
    {
        if (IsOpenFor(anchor))
        {
            _activeMenu?.Close(ToolStripDropDownCloseReason.AppClicked);
            return;
        }

        // WinForms auto-closes the ContextMenuStrip on MouseDown right before MouseUp/Click fires on the anchor.
        // Swallow that immediate reopen so clicking the same dropdown trigger twice cleanly toggles it closed.
        if (ReferenceEquals(_lastClosedAnchor, anchor) &&
            (DateTime.UtcNow - _lastClosedUtc).TotalMilliseconds < 320)
        {
            _lastClosedAnchor = null;
            return;
        }

        var menu = createMenu();
        menu.Padding = new Padding(4, 5, 4, 5);
        menu.Opening += (_, _) =>
        {
            var p = AppleTheme.Current;
            DwmHelper.ApplyRoundedPopup(menu.Handle, p.IsDark, p.CardBorder);
        };
        menu.Opened += (_, _) =>
        {
            var p = AppleTheme.Current;
            DwmHelper.ApplyRoundedPopup(menu.Handle, p.IsDark, p.CardBorder);
            anchor.Invalidate();
        };
        menu.Closed += (_, _) =>
        {
            _lastClosedAnchor = anchor;
            _lastClosedUtc = DateTime.UtcNow;
            if (ReferenceEquals(_activeMenu, menu))
            {
                _activeMenu = null;
                _activeAnchor = null;
            }
            if (!anchor.IsDisposed) anchor.Invalidate();
        };

        _activeMenu = menu;
        _activeAnchor = anchor;
        menu.Show(anchor, offset ?? new Point(0, anchor.Height + 4));
    }
}

/// <summary>
/// Smooth antialiased rounded input container with automatic Lime focus highlight for WinForms TextBoxes.
/// </summary>
public sealed class AppleRoundedInputPanel : Panel
{
    private bool _focused;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float CornerRadius { get; set; } = 9f;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FillColor { get; set; } = Color.Empty;

    public AppleRoundedInputPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
    }

    public Color EffectiveFillColor
    {
        get
        {
            if (FillColor != Color.Empty) return FillColor;
            var p = AppleTheme.Current;
            return p.IsDark ? Color.FromArgb(24, 25, 30) : Color.FromArgb(244, 245, 249);
        }
    }

    public void AttachTextBox(TextBox tb)
    {
        tb.BorderStyle = BorderStyle.None;
        tb.BackColor = EffectiveFillColor;
        tb.ForeColor = AppleTheme.Current.TextPrimary;
        tb.GotFocus += (_, _) => { _focused = true; Invalidate(); };
        tb.LostFocus += (_, _) => { _focused = false; Invalidate(); };
        Controls.Add(tb);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var p = AppleTheme.Current;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = AppleTheme.RoundedRect(rect, CornerRadius);
        using (var bg = new SolidBrush(EffectiveFillColor))
            g.FillPath(bg, path);

        Color border = _focused ? p.AccentBlue : p.CardBorder;
        using (var pen = new Pen(border, _focused ? 1.35f : 1f))
            g.DrawPath(pen, path);
    }
}

/// <summary>
/// Sleek rounded inline dropdown selector pill with toggle-to-close popup menu.
/// </summary>
public sealed class AppleOptionPill : Control
{
    private bool _hovered;
    private bool _pressed;
    private string _labelPrefix = "";
    private string _selectedValue = "";
    private (string Value, string Display)[] _options = [];

    public event EventHandler<string>? ValueSelected;

    public AppleOptionPill()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor |
            ControlStyles.Selectable,
            true);
        BackColor = Color.Transparent;
        Height = 26;
        Cursor = Cursors.Hand;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string LabelPrefix
    {
        get => _labelPrefix;
        set { _labelPrefix = value ?? ""; AutoResizeWidth(); Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string SelectedValue
    {
        get => _selectedValue;
        set { _selectedValue = value ?? ""; AutoResizeWidth(); Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public (string Value, string Display)[] Options
    {
        get => _options;
        set { _options = value ?? []; AutoResizeWidth(); Invalidate(); }
    }

    private string CurrentDisplayText()
    {
        var match = _options.FirstOrDefault(o => o.Value.Equals(_selectedValue, StringComparison.OrdinalIgnoreCase));
        string valText = string.IsNullOrEmpty(match.Display) ? _selectedValue : match.Display;
        return string.IsNullOrEmpty(_labelPrefix) ? valText : $"{_labelPrefix}: {valText}";
    }

    private void AutoResizeWidth()
    {
        using var font = AppleTheme.MakeFont(8.2f, FontStyle.Bold);
        var sz = TextRenderer.MeasureText(CurrentDisplayText(), font, Size.Empty, TextFormatFlags.NoPadding);
        Width = Math.Max(74, sz.Width + 28);
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Enabled) { _pressed = true; Invalidate(); }
        base.OnMouseDown(e);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_pressed)
        {
            _pressed = false;
            Invalidate();
            if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location) && Enabled && _options.Length > 0)
                ShowPopupMenu();
        }
        base.OnMouseUp(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Enabled && _options.Length > 0 && e.KeyCode is Keys.Enter or Keys.Space or Keys.Down)
        {
            e.SuppressKeyPress = true;
            ShowPopupMenu();
            return;
        }
        base.OnKeyDown(e);
    }

    private void ShowPopupMenu()
    {
        ApplePopupHelper.ToggleMenu(this, () =>
        {
            var menu = new ContextMenuStrip
            {
                Renderer = new AppleMenuRenderer(),
                ShowImageMargin = false,
                Font = AppleTheme.MakeFont(8.6f),
            };

            foreach (var opt in _options)
            {
                string val = opt.Value;
                bool isSel = val.Equals(_selectedValue, StringComparison.OrdinalIgnoreCase);
                var item = new ToolStripMenuItem($"{(isSel ? "✓  " : "     ")}{opt.Display}");
                item.Click += (_, _) =>
                {
                    if (!val.Equals(_selectedValue, StringComparison.OrdinalIgnoreCase))
                    {
                        SelectedValue = val;
                        ValueSelected?.Invoke(this, val);
                    }
                };
                menu.Items.Add(item);
            }

            return menu;
        });
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = AppleTheme.Current;

        bool isOpen = ApplePopupHelper.IsOpenFor(this);
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Color bg = _pressed || isOpen ? p.ButtonSecondaryPressed : (_hovered ? p.ButtonSecondaryHover : p.ButtonSecondaryBg);
        Color border = (_hovered || isOpen || Focused) && Enabled ? p.AccentBlue : p.ButtonSecondaryBorder;
        Color fg = Enabled ? p.TextPrimary : p.TextTertiary;

        if (!Enabled)
        {
            bg = AppleTheme.WithAlpha(bg, 100);
            border = AppleTheme.WithAlpha(border, 80);
        }

        using (var path = AppleTheme.RoundedRect(rect, 9f))
        {
            using var b = new SolidBrush(bg);
            g.FillPath(b, path);
            using var pen = new Pen(border, isOpen ? 1.3f : 1f);
            g.DrawPath(pen, path);
        }

        using var font = AppleTheme.MakeFont(8.1f, FontStyle.Regular);
        using var arrow = new Pen(fg, 1.4f);
        int y = Height / 2;
        g.DrawLines(arrow, new Point[] { new(Width - 16, y - 2), new(Width - 12, y + 2), new(Width - 8, y - 2) });
        TextRenderer.DrawText(g, CurrentDisplayText(), font, new Rectangle(2, 0, Width - 20, Height), fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }
}

/// <summary>
/// Selectable settings row for the All Strata Models directory.
/// </summary>
public sealed class AppleCatalogRow : Control
{
    private bool _hovered;
    private bool _pressed;

    public AppleCatalogRow()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor |
            ControlStyles.Selectable,
            true);
        BackColor = Color.Transparent;
        Height = 52;
        Cursor = Cursors.Hand;
    }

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

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsSelectedRow { get; set; }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { if (_pressed) { _pressed = false; Invalidate(); } base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = AppleTheme.Current;

        if (IsSelectedRow || _hovered)
        {
            var r = new RectangleF(4, 2, Width - 8, Height - 4);
            using var path = AppleTheme.RoundedRect(r, 8f);
            Color fill = IsSelectedRow
                ? AppleTheme.WithAlpha(p.AccentBlue, p.IsDark ? 34 : 22)
                : (_pressed ? p.ButtonSecondaryPressed : p.RowHover);
            using var br = new SolidBrush(fill);
            g.FillPath(br, path);

            if (IsSelectedRow)
            {
                using var border = new Pen(AppleTheme.WithAlpha(p.AccentBlue, 90), 1f);
                g.DrawPath(border, path);
            }
        }

        int textLeft = 14;
        if (IsSelectedRow)
        {
            using var accentBrush = new SolidBrush(p.AccentBlue);
            using var barPath = AppleTheme.RoundedRect(new RectangleF(8, 12, 3.2f, Height - 24), 1.6f);
            g.FillPath(accentBrush, barPath);
            textLeft = 18;
        }

        int rightX = Width - 14;
        using (var chevFont = AppleTheme.MakeFont(10.5f, FontStyle.Regular))
        {
            TextRenderer.DrawText(g, "›", chevFont, new Rectangle(rightX - 12, 0, 14, Height), p.TextTertiary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
        rightX -= 18;

        if (!string.IsNullOrEmpty(BadgeText))
        {
            using var badgeFont = AppleTheme.MakeFont(7.6f, FontStyle.Bold);
            var sz = TextRenderer.MeasureText(g, BadgeText, badgeFont, Size.Empty, TextFormatFlags.NoPadding);
            int pillW = sz.Width + (ShowBadgeDot ? 24 : 16);
            int pillH = 20;
            var pillRect = new RectangleF(rightX - pillW, (Height - pillH) / 2f, pillW, pillH);
            AppleBadge.DrawPill(g, pillRect, BadgeText, BadgeTone, badgeFont, ShowBadgeDot);
            rightX -= pillW + 10;
        }

        int textW = Math.Max(60, rightX - textLeft);
        using var tFont = AppleTheme.MakeFont(9.2f, FontStyle.Bold);
        using var sFont = AppleTheme.MakeFont(7.9f, FontStyle.Regular);

        TextRenderer.DrawText(g, Title, tFont, new Rectangle(textLeft, 7, textW, 19), p.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, Subtitle, sFont, new Rectangle(textLeft, 27, textW, 17), p.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>
/// Rich DeepSeek Harness plugin row with title/description, status badge,
/// live Enable/Disable toggle slider, and optional action button.
/// </summary>
public sealed class ApplePluginRow : Control
{
    private bool _hovered;
    private bool _rowPressed;

    public event EventHandler<bool>? EnabledToggled;
    public event EventHandler? ActionClicked;
    public event EventHandler? RowClicked;

    private readonly AppleToggleSwitch _toggle;
    private readonly AppleButton _btnAction;

    public ApplePluginRow()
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

        _btnAction = new AppleButton
        {
            Size = new Size(68, 24),
            CornerRadius = 6.5f,
            FontSizePt = 7.9f,
            Variant = AppleButtonVariant.Secondary,
        };
        _btnAction.Click += (_, _) => ActionClicked?.Invoke(this, EventArgs.Empty);
        Controls.Add(_btnAction);

        Height = 56;
    }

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

    public void ConfigureControls(bool showToggle, bool toggleOn, string actionText, AppleButtonVariant actionVariant, bool busy)
    {
        _toggle.Visible = showToggle;
        _toggle.SetCheckedImmediate(toggleOn);
        _toggle.Enabled = !busy;

        bool hasAction = !string.IsNullOrEmpty(actionText);
        _btnAction.Visible = hasAction;
        _btnAction.Text = actionText ?? "";
        _btnAction.Variant = actionVariant;
        _btnAction.Enabled = !busy && hasAction;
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
        if (_btnAction is null || _toggle is null) return;
        int right = Width - 12;
        if (_btnAction.Visible)
        {
            _btnAction.Location = new Point(right - _btnAction.Width, (Height - _btnAction.Height) / 2);
            right = _btnAction.Left - 8;
        }
        if (_toggle.Visible)
        {
            _toggle.Location = new Point(right - _toggle.Width, (Height - _toggle.Height) / 2);
        }
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Enabled)
        {
            int controlsLeft = _toggle.Visible
                ? _toggle.Left - 4
                : (_btnAction.Visible ? _btnAction.Left - 4 : Width - 12);
            if (e.X < controlsLeft)
            {
                _rowPressed = true;
            }
        }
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

        if (_hovered && Enabled)
        {
            var r = new RectangleF(4, 2, Width - 8, Height - 4);
            using var path = AppleTheme.RoundedRect(r, 8f);
            using var br = new SolidBrush(p.RowHover);
            g.FillPath(br, path);
        }

        int textLeft = 16;

        int rightLimit = _toggle.Visible
            ? _toggle.Left - 8
            : (_btnAction.Visible ? _btnAction.Left - 8 : Width - 14);

        // Status badge immediately to the left of toggle/action button
        if (!string.IsNullOrEmpty(BadgeText))
        {
            using var badgeFont = AppleTheme.MakeFont(7.5f, FontStyle.Bold);
            var sz = TextRenderer.MeasureText(g, BadgeText, badgeFont, Size.Empty, TextFormatFlags.NoPadding);
            int pillW = sz.Width + (ShowBadgeDot ? 28 : 18);
            int pillH = 21;
            var pillRect = new RectangleF(rightLimit - pillW, (Height - pillH) / 2f, pillW, pillH);
            AppleBadge.DrawPill(g, pillRect, BadgeText, BadgeTone, badgeFont, ShowBadgeDot);
            rightLimit = (int)pillRect.Left - 8;
        }

        int textW = Math.Max(80, rightLimit - textLeft);

        using var tFont = AppleTheme.MakeFont(9.2f, FontStyle.Bold);
        using var sFont = AppleTheme.MakeFont(7.9f, FontStyle.Regular);
        TextRenderer.DrawText(g, Title, tFont, new Rectangle(textLeft, 8, textW, 20), p.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, Subtitle, sFont, new Rectangle(textLeft, 29, textW, 18), p.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>
/// Clean row for Core Local AI Apps &amp; Services in the Setup tab.
/// </summary>
public sealed class AppleSetupRow : Control
{
    private readonly AppleButton _btnSecondary;
    private readonly AppleButton _btnPrimary;

    public event EventHandler? PrimaryClicked;
    public event EventHandler? SecondaryClicked;

    public AppleSetupRow()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;

        _btnSecondary = new AppleButton
        {
            Size = new Size(76, 26),
            CornerRadius = 7f,
            FontSizePt = 8.0f,
            Variant = AppleButtonVariant.Secondary,
            Visible = false,
        };
        _btnSecondary.Click += (_, _) => SecondaryClicked?.Invoke(this, EventArgs.Empty);
        Controls.Add(_btnSecondary);

        _btnPrimary = new AppleButton
        {
            Size = new Size(92, 26),
            CornerRadius = 7f,
            FontSizePt = 8.0f,
            Variant = AppleButtonVariant.Primary,
        };
        _btnPrimary.Click += (_, _) => PrimaryClicked?.Invoke(this, EventArgs.Empty);
        Controls.Add(_btnPrimary);

        Height = 58;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Glyph { get; set; } = "✦";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color GlyphColor { get; set; } = Color.FromArgb(10, 132, 255);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Title { get; set; } = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Subtitle { get; set; } = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string BadgeText { get; set; } = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AppleBadgeTone BadgeTone { get; set; } = AppleBadgeTone.Neutral;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowBadgeDot { get; set; } = true;

    public void ConfigureButtons(
        string primaryText,
        AppleButtonVariant primaryVariant,
        bool primaryEnabled,
        string? secondaryText = null,
        bool secondaryEnabled = true)
    {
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
        if (_btnPrimary is null || _btnSecondary is null) return;
        int right = Width - 14;
        _btnPrimary.Location = new Point(right - _btnPrimary.Width, (Height - _btnPrimary.Height) / 2);
        if (_btnSecondary.Visible)
            _btnSecondary.Location = new Point(_btnPrimary.Left - _btnSecondary.Width - 6, (Height - _btnSecondary.Height) / 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = AppleTheme.Current;

        // Left rounded icon squircle
        var iconRect = new RectangleF(14, (Height - 34) / 2f, 34, 34);
        using (var ip = AppleTheme.RoundedRect(iconRect, 9f))
        {
            using var ib = new SolidBrush(AppleTheme.WithAlpha(GlyphColor, p.IsDark ? 42 : 28));
            g.FillPath(ib, ip);
            using var ipen = new Pen(AppleTheme.WithAlpha(GlyphColor, p.IsDark ? 88 : 64), 1f);
            g.DrawPath(ipen, ip);
        }

        var (glyphIcon, _) = VectorIcons.ResolveIconAndText(Glyph);
        if (glyphIcon != VectorIconKind.None)
        {
            var innerIcon = new RectangleF(iconRect.X + 8.5f, iconRect.Y + 8.5f, iconRect.Width - 17f, iconRect.Height - 17f);
            VectorIcons.Draw(g, glyphIcon, innerIcon, GlyphColor, 1.75f);
        }
        else
        {
            using var gf = AppleTheme.MakeFont(12f, FontStyle.Bold);
            TextRenderer.DrawText(g, Glyph, gf, Rectangle.Round(iconRect), GlyphColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        int rightLimit = _btnSecondary.Visible ? _btnSecondary.Left - 8 : _btnPrimary.Left - 8;

        if (!string.IsNullOrEmpty(BadgeText))
        {
            using var bf = AppleTheme.MakeFont(7.6f, FontStyle.Bold);
            var sz = TextRenderer.MeasureText(g, BadgeText, bf, Size.Empty, TextFormatFlags.NoPadding);
            int pillW = sz.Width + (ShowBadgeDot ? 24 : 16);
            int pillH = 21;
            var pillRect = new RectangleF(rightLimit - pillW, (Height - pillH) / 2f, pillW, pillH);
            AppleBadge.DrawPill(g, pillRect, BadgeText, BadgeTone, bf, ShowBadgeDot);
            rightLimit = (int)pillRect.Left - 10;
        }

        int textLeft = 58;
        int textW = Math.Max(80, rightLimit - textLeft);

        using var tFont = AppleTheme.MakeFont(9.5f, FontStyle.Bold);
        using var sFont = AppleTheme.MakeFont(8.0f, FontStyle.Regular);
        TextRenderer.DrawText(g, Title, tFont, new Rectangle(textLeft, 9, textW, 20), p.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, Subtitle, sFont, new Rectangle(textLeft, 30, textW, 18), p.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>
/// Subtle clickable developer watermark label for the footer strip.
/// </summary>
public sealed class DevWatermarkControl : Control
{
    private bool _hovered;

    public DevWatermarkControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Height = 20;
        Cursor = Cursors.Hand;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string RepoDisplayText { get; set; } = "github.com/synklein/LIME-Hub";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string AppVersionText { get; set; } = "v1.0";

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = AppleTheme.Current;

        string label = $"LIME Harness {AppVersionText}  •  {RepoDisplayText} ↗";

        using var font = AppleTheme.MakeFont(7.8f, _hovered ? FontStyle.Underline : FontStyle.Regular);
        TextRenderer.DrawText(
            g,
            label,
            font,
            ClientRectangle,
            _hovered ? p.AccentBlue : p.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>
/// Modal dialog for editing custom labels.
/// </summary>
public sealed class DevNameDialog : Form
{
    private readonly TextBox _txtName;

    public string EnteredName => _txtName.Text.Trim();

    public DevNameDialog(string currentName)
    {
        var p = AppleTheme.Current;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        Size = new Size(370, 186);
        BackColor = p.WindowBackground;
        DoubleBuffered = true;

        var titleBar = new Panel
        {
            Location = new Point(0, 0),
            Size = new Size(Width, 38),
            BackColor = p.TitleBarBackground,
        };
        titleBar.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DwmHelper.BeginWindowDrag(Handle); };
        titleBar.Paint += (_, e) =>
        {
            using var f = AppleTheme.MakeFont(9.0f, FontStyle.Bold);
            TextRenderer.DrawText(e.Graphics, "Developer Watermark", f, new Rectangle(14, 0, Width - 70, 38),
                p.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            using var sep = new Pen(p.TitleBarSeparator, 1f);
            e.Graphics.DrawLine(sep, 0, 37, Width, 37);
        };

        var closeBtn = new AppleButton
        {
            Text = "✕",
            Variant = AppleButtonVariant.Subtle,
            CornerRadius = 0f,
            FontSizePt = 9.0f,
            Size = new Size(42, 37),
            Location = new Point(Width - 42, 0),
        };
        closeBtn.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        titleBar.Controls.Add(closeBtn);
        Controls.Add(titleBar);

        var lbl = new Label
        {
            Text = "Enter your Dev / GitHub handle to display in the app watermark:",
            Location = new Point(18, 52),
            Size = new Size(Width - 36, 20),
            Font = AppleTheme.MakeFont(8.4f),
            ForeColor = p.TextSecondary,
            BackColor = Color.Transparent,
        };
        Controls.Add(lbl);

        var inputWrap = new AppleCardPanel
        {
            Location = new Point(18, 78),
            Size = new Size(Width - 36, 36),
            DrawRowDividers = false,
        };

        _txtName = new TextBox
        {
            BorderStyle = BorderStyle.None,
            Location = new Point(12, 9),
            Size = new Size(Width - 60, 20),
            Font = AppleTheme.MakeFont(9.6f),
            BackColor = p.CardBackground,
            ForeColor = p.TextPrimary,
            MaxLength = 40,
            Text = currentName,
            PlaceholderText = "e.g. VexelLabs, KairoDev, Stratos...",
        };
        inputWrap.Controls.Add(_txtName);
        Controls.Add(inputWrap);

        var btnCancel = new AppleButton
        {
            Text = "Cancel",
            Variant = AppleButtonVariant.Secondary,
            Size = new Size(84, 32),
            Location = new Point(Width - 18 - 84 - 8 - 88, 134),
        };
        btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(btnCancel);

        var btnSave = new AppleButton
        {
            Text = "Save Name",
            Variant = AppleButtonVariant.Primary,
            Size = new Size(88, 32),
            Location = new Point(Width - 18 - 88, 134),
        };
        btnSave.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        Controls.Add(btnSave);

        AcceptButton = new HiddenDialogButton(() => { DialogResult = DialogResult.OK; Close(); });
        CancelButton = new HiddenDialogButton(() => { DialogResult = DialogResult.Cancel; Close(); });
        Controls.Add((Control)AcceptButton);
        Controls.Add((Control)CancelButton);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmHelper.ApplyModernBorderWindow(Handle, AppleTheme.Current.IsDark, AppleTheme.Current.WindowBorder);
    }

    private sealed class HiddenDialogButton : Button
    {
        private readonly Action _action;
        public HiddenDialogButton(Action action)
        {
            _action = action;
            Size = new Size(0, 0);
            Location = new Point(-100, -100);
            TabStop = false;
        }
        protected override void OnClick(EventArgs e) => _action();
    }
}

/// <summary>
/// Squircle app icon box drawn with GDI+.
/// </summary>
public sealed class AppGlyphBox : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool PurpleTint { get; set; }

    public AppGlyphBox()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.SupportsTransparentBackColor,
            true);
        Size = new Size(44, 44);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        IconGenerator.DrawAppBadge(e.Graphics, new RectangleF(1, 1, Width - 2, Height - 2), PurpleTint);
    }
}

/// <summary>
/// Inline rounded status notification banner.
/// </summary>
public sealed class AppleStatusBanner : Control
{
    private AppleBadgeTone _tone = AppleBadgeTone.Blue;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool CompactConsoleMode { get; set; }

    public AppleStatusBanner()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Height = 36;
    }

    public void ShowMessage(string message, AppleBadgeTone tone)
    {
        Text = message;
        _tone = tone;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        var p = AppleTheme.Current;
        Color accent = _tone switch
        {
            AppleBadgeTone.Green => p.Green,
            AppleBadgeTone.Red => p.Red,
            AppleBadgeTone.Orange => p.Orange,
            AppleBadgeTone.Purple => p.Purple,
            AppleBadgeTone.Neutral => p.TextSecondary,
            _ => p.InfoBlue,
        };

        if (CompactConsoleMode)
        {
            // VODKA-style sleek bottom-bar live status indicator: crisp colored dot + clean tabular text
            float dotSz = 7f;
            float dotY = (Height - dotSz) / 2f;
            using (var glow = new SolidBrush(AppleTheme.WithAlpha(accent, 55)))
                g.FillEllipse(glow, 2f, dotY - 2.5f, dotSz + 5f, dotSz + 5f);
            using (var dot = new SolidBrush(accent))
                g.FillEllipse(dot, 4.5f, dotY, dotSz, dotSz);

            using var fontCompact = AppleTheme.MakeFont(8.5f, FontStyle.Bold);
            var textRectCompact = new Rectangle(20, 0, Math.Max(40, Width - 24), Height);
            TextRenderer.DrawText(g, Text, fontCompact, textRectCompact,
                _tone == AppleBadgeTone.Red ? p.Red : (_tone == AppleBadgeTone.Orange ? p.Orange : p.TextPrimary),
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            return;
        }

        Color bg = _tone switch
        {
            AppleBadgeTone.Green => p.ToastSuccessBg,
            AppleBadgeTone.Red => p.ToastErrorBg,
            AppleBadgeTone.Orange => AppleTheme.WithAlpha(p.Orange, p.IsDark ? 34 : 28),
            AppleBadgeTone.Purple => AppleTheme.WithAlpha(p.Purple, p.IsDark ? 34 : 24),
            _ => p.ToastInfoBg,
        };

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = AppleTheme.RoundedRect(rect, 10f))
        {
            using var fill = new SolidBrush(bg);
            g.FillPath(fill, path);
            using var border = new Pen(AppleTheme.WithAlpha(accent, p.IsDark ? 75 : 65), 1f);
            g.DrawPath(border, path);
        }

        var circle = new RectangleF(12, (Height - 16) / 2f, 16, 16);
        using (var cb = new SolidBrush(accent))
            g.FillEllipse(cb, circle);

        using (var iconPen = new Pen(Color.White, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            if (_tone == AppleBadgeTone.Green)
            {
                g.DrawLines(iconPen, [
                    new PointF(circle.X + 4.0f, circle.Y + 8.3f),
                    new PointF(circle.X + 6.9f, circle.Y + 11.2f),
                    new PointF(circle.X + 12.2f, circle.Y + 5.3f),
                ]);
            }
            else if (_tone == AppleBadgeTone.Red)
            {
                g.DrawLine(iconPen, circle.X + 5.2f, circle.Y + 5.2f, circle.Right - 5.2f, circle.Bottom - 5.2f);
                g.DrawLine(iconPen, circle.Right - 5.2f, circle.Y + 5.2f, circle.X + 5.2f, circle.Bottom - 5.2f);
            }
            else
            {
                g.DrawLine(iconPen, circle.X + 8f, circle.Y + 7.2f, circle.X + 8f, circle.Y + 11.8f);
                using var dot = new SolidBrush(Color.White);
                g.FillEllipse(dot, circle.X + 7.0f, circle.Y + 3.8f, 2.0f, 2.0f);
            }
        }

        using var font = AppleTheme.MakeFont(8.7f, FontStyle.Regular);
        var textRect = new Rectangle(36, 0, Width - 46, Height);
        TextRenderer.DrawText(g, Text, font, textRect, p.TextPrimary,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>
/// Dark/Light styled menu renderer for popup pickers.
/// </summary>
public sealed class AppleMenuRenderer : ToolStripProfessionalRenderer
{
    public AppleMenuRenderer() : base(new AppleMenuColorTable())
    {
        RoundedEdges = true;
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        var p = AppleTheme.Current;
        using var b = new SolidBrush(p.CardBackground);
        e.Graphics.FillRectangle(b, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var p = AppleTheme.Current;
        using var path = AppleTheme.RoundedRect(new RectangleF(0.5f, 0.5f, e.AffectedBounds.Width - 1.5f, e.AffectedBounds.Height - 1.5f), 8f);
        using var pen = new Pen(p.CardBorder, 1f);
        g.DrawPath(pen, path);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(4, 1, e.Item.Width - 8, e.Item.Height - 2);
        using var path = AppleTheme.RoundedRect(rect, 7f);
        using var b = new SolidBrush(AppleTheme.Current.AccentBlue);
        g.FillPath(b, path);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        var p = AppleTheme.Current;
        e.TextColor = !e.Item.Enabled
            ? p.TextTertiary
            : (e.Item.Selected ? Color.White : p.TextPrimary);
        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        using var pen = new Pen(AppleTheme.Current.CardDivider, 1f);
        int y = e.Item.Height / 2;
        e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
    }

    private sealed class AppleMenuColorTable : ProfessionalColorTable
    {
        public override Color MenuBorder => AppleTheme.Current.CardBorder;
        public override Color MenuItemBorder => Color.Transparent;
        public override Color MenuItemSelected => AppleTheme.Current.AccentBlue;
        public override Color ToolStripDropDownBackground => AppleTheme.Current.CardBackground;
        public override Color ImageMarginGradientBegin => AppleTheme.Current.CardBackground;
        public override Color ImageMarginGradientMiddle => AppleTheme.Current.CardBackground;
        public override Color ImageMarginGradientEnd => AppleTheme.Current.CardBackground;
    }
}
