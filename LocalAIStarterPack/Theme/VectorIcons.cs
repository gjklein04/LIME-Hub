using System.Drawing.Drawing2D;

namespace LocalAIStarterPack.Theme;

public enum VectorIconKind
{
    None = 0,
    Sparkles,
    Blocks,
    Layers,
    Server,
    Zap,
    Cpu,
    Sun,
    Moon,
    Refresh,
    Rocket,
    Globe,
    AlertTriangle,
    Download,
    ArrowUpCircle,
    CheckCircle,
    Bridge,
    Sliders,
    Shield,
    Plus,
    History,
    Gauge,
    Info,
    MessageSquare,
}

/// <summary>
/// Crisp, high-DPI SVG-style vector icon renderer (Lucide/Feather geometry) drawn directly with GDI+ GraphicsPath.
/// Replaces all inconsistent Windows emoji/dingbat glyphs across tabs, buttons, cards, and status banners.
/// </summary>
public static class VectorIcons
{
    public static void Draw(Graphics g, VectorIconKind kind, RectangleF bounds, Color color, float strokeWidth = 1.55f)
    {
        if (kind == VectorIconKind.None || bounds.Width <= 1f || bounds.Height <= 1f) return;

        var prevSmooth = g.SmoothingMode;
        var prevPixel = g.PixelOffsetMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        float s = Math.Min(bounds.Width, bounds.Height);
        float ox = bounds.X + (bounds.Width - s) / 2f;
        float oy = bounds.Y + (bounds.Height - s) / 2f;
        // Map normalized 0..24 SVG viewBox coordinates into bounds
        float Px(float x) => ox + (x / 24f) * s;
        float Py(float y) => oy + (y / 24f) * s;
        PointF Pt(float x, float y) => new(Px(x), Py(y));

        using var pen = new Pen(color, Math.Max(1.1f, strokeWidth * (s / 16f)))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        using var brush = new SolidBrush(color);

        switch (kind)
        {
            case VectorIconKind.Sparkles:
                // Primary 4-point star
                using (var path = new GraphicsPath())
                {
                    path.AddPolygon(
                    [
                        Pt(10.5f, 2.5f), Pt(12.4f, 8.6f), Pt(18.5f, 10.5f), Pt(12.4f, 12.4f),
                        Pt(10.5f, 18.5f), Pt(8.6f, 12.4f), Pt(2.5f, 10.5f), Pt(8.6f, 8.6f),
                    ]);
                    g.DrawPath(pen, path);
                }
                // Accent sparkle
                g.DrawLine(pen, Pt(19f, 15.5f), Pt(19f, 21f));
                g.DrawLine(pen, Pt(16.25f, 18.25f), Pt(21.75f, 18.25f));
                break;

            case VectorIconKind.Blocks:
                DrawRoundedRect(g, pen, Px(3), Py(3), Px(10) - Px(3), Py(10) - Py(3), s * 0.08f);
                DrawRoundedRect(g, pen, Px(14), Py(3), Px(21) - Px(14), Py(10) - Py(3), s * 0.08f);
                DrawRoundedRect(g, pen, Px(3), Py(14), Px(10) - Px(3), Py(21) - Py(14), s * 0.08f);
                DrawRoundedRect(g, pen, Px(14), Py(14), Px(21) - Px(14), Py(21) - Py(14), s * 0.08f);
                break;

            case VectorIconKind.Layers:
                g.DrawPolygon(pen, [Pt(12, 3), Pt(21, 8), Pt(12, 13), Pt(3, 8)]);
                g.DrawLines(pen, [Pt(3, 12.5f), Pt(12, 17.5f), Pt(21, 12.5f)]);
                g.DrawLines(pen, [Pt(3, 16.5f), Pt(12, 21.5f), Pt(21, 16.5f)]);
                break;

            case VectorIconKind.Server:
                // Clean hexagon / node cube
                g.DrawPolygon(pen, [Pt(12, 2.5f), Pt(20.5f, 7.2f), Pt(20.5f, 16.8f), Pt(12, 21.5f), Pt(3.5f, 16.8f), Pt(3.5f, 7.2f)]);
                g.DrawLine(pen, Pt(12, 12), Pt(12, 21.5f));
                g.DrawLine(pen, Pt(12, 12), Pt(20.5f, 7.2f));
                g.DrawLine(pen, Pt(12, 12), Pt(3.5f, 7.2f));
                break;

            case VectorIconKind.Zap:
                g.DrawPolygon(pen, [Pt(13.2f, 2.5f), Pt(4.5f, 13.5f), Pt(11.5f, 13.5f), Pt(10.8f, 21.5f), Pt(19.5f, 10.5f), Pt(12.5f, 10.5f)]);
                break;

            case VectorIconKind.Cpu:
                DrawRoundedRect(g, pen, Px(6), Py(6), Px(18) - Px(6), Py(18) - Py(6), s * 0.09f);
                DrawRoundedRect(g, pen, Px(9.5f), Py(9.5f), Px(14.5f) - Px(9.5f), Py(14.5f) - Py(9.5f), s * 0.04f);
                // Pins
                g.DrawLine(pen, Pt(9, 2.5f), Pt(9, 6));
                g.DrawLine(pen, Pt(15, 2.5f), Pt(15, 6));
                g.DrawLine(pen, Pt(9, 18), Pt(9, 21.5f));
                g.DrawLine(pen, Pt(15, 18), Pt(15, 21.5f));
                g.DrawLine(pen, Pt(2.5f, 9), Pt(6, 9));
                g.DrawLine(pen, Pt(2.5f, 15), Pt(6, 15));
                g.DrawLine(pen, Pt(18, 9), Pt(21.5f, 9));
                g.DrawLine(pen, Pt(18, 15), Pt(21.5f, 15));
                break;

            case VectorIconKind.Sun:
                g.DrawEllipse(pen, Px(7.5f), Py(7.5f), Px(16.5f) - Px(7.5f), Py(16.5f) - Py(7.5f));
                g.DrawLine(pen, Pt(12, 2.5f), Pt(12, 4.8f));
                g.DrawLine(pen, Pt(12, 19.2f), Pt(12, 21.5f));
                g.DrawLine(pen, Pt(2.5f, 12), Pt(4.8f, 12));
                g.DrawLine(pen, Pt(19.2f, 12), Pt(21.5f, 12));
                g.DrawLine(pen, Pt(5.3f, 5.3f), Pt(6.9f, 6.9f));
                g.DrawLine(pen, Pt(17.1f, 17.1f), Pt(18.7f, 18.7f));
                g.DrawLine(pen, Pt(18.7f, 5.3f), Pt(17.1f, 6.9f));
                g.DrawLine(pen, Pt(6.9f, 17.1f), Pt(5.3f, 18.7f));
                break;

            case VectorIconKind.Moon:
                using (var path = new GraphicsPath())
                {
                    path.AddArc(Px(4), Py(4), Px(20) - Px(4), Py(20) - Py(4), 35, 255);
                    g.DrawPath(pen, path);
                    g.DrawArc(pen, Px(9.5f), Py(2.8f), Px(21) - Px(9.5f), Py(15.5f) - Py(2.8f), 115, 130);
                }
                break;

            case VectorIconKind.Refresh:
                g.DrawArc(pen, Px(4), Py(4), Px(20) - Px(4), Py(20) - Py(4), -55, 290);
                g.DrawLines(pen, [Pt(16.2f, 3.2f), Pt(19.5f, 5.8f), Pt(16.0f, 8.2f)]);
                break;

            case VectorIconKind.Rocket:
                // Sleek angled rocket
                g.DrawPolygon(pen, [Pt(20.5f, 3.5f), Pt(13.5f, 5.5f), Pt(7.5f, 11.5f), Pt(12.5f, 16.5f), Pt(18.5f, 10.5f)]);
                g.DrawLine(pen, Pt(7.5f, 11.5f), Pt(4f, 12.5f));
                g.DrawLine(pen, Pt(12.5f, 16.5f), Pt(11.5f, 20f));
                g.DrawLine(pen, Pt(6.5f, 17.5f), Pt(4f, 20f));
                g.FillEllipse(brush, Px(13.8f), Py(8.2f), s * 0.11f, s * 0.11f);
                break;

            case VectorIconKind.Globe:
                g.DrawEllipse(pen, Px(3), Py(3), Px(21) - Px(3), Py(21) - Py(3));
                g.DrawEllipse(pen, Px(8), Py(3), Px(16) - Px(8), Py(21) - Py(3));
                g.DrawLine(pen, Pt(3.5f, 12), Pt(20.5f, 12));
                break;

            case VectorIconKind.AlertTriangle:
                g.DrawPolygon(pen, [Pt(12, 3.2f), Pt(21.2f, 19.8f), Pt(2.8f, 19.8f)]);
                g.DrawLine(pen, Pt(12, 9.2f), Pt(12, 14.2f));
                g.FillEllipse(brush, Px(11.0f), Py(16.3f), s * 0.09f, s * 0.09f);
                break;

            case VectorIconKind.Download:
                g.DrawLine(pen, Pt(12, 3.5f), Pt(12, 15.5f));
                g.DrawLines(pen, [Pt(7.5f, 11.2f), Pt(12, 15.8f), Pt(16.5f, 11.2f)]);
                g.DrawLines(pen, [Pt(4, 16.5f), Pt(4, 20), Pt(20, 20), Pt(20, 16.5f)]);
                break;

            case VectorIconKind.ArrowUpCircle:
                g.DrawEllipse(pen, Px(3), Py(3), Px(21) - Px(3), Py(21) - Py(3));
                g.DrawLine(pen, Pt(12, 16.5f), Pt(12, 8f));
                g.DrawLines(pen, [Pt(8.2f, 11.5f), Pt(12, 7.6f), Pt(15.8f, 11.5f)]);
                break;

            case VectorIconKind.CheckCircle:
                g.DrawEllipse(pen, Px(3), Py(3), Px(21) - Px(3), Py(21) - Py(3));
                g.DrawLines(pen, [Pt(8, 12.3f), Pt(10.8f, 15.2f), Pt(16.5f, 9.2f)]);
                break;

            case VectorIconKind.Bridge:
                g.DrawLine(pen, Pt(4, 8.5f), Pt(20, 8.5f));
                g.DrawLines(pen, [Pt(16.2f, 5f), Pt(20, 8.5f), Pt(16.2f, 12f)]);
                g.DrawLine(pen, Pt(20, 15.5f), Pt(4, 15.5f));
                g.DrawLines(pen, [Pt(7.8f, 12f), Pt(4, 15.5f), Pt(7.8f, 19f)]);
                break;

            case VectorIconKind.Sliders:
                g.DrawLine(pen, Pt(4, 7), Pt(20, 7));
                g.DrawLine(pen, Pt(4, 12), Pt(20, 12));
                g.DrawLine(pen, Pt(4, 17), Pt(20, 17));
                g.FillEllipse(brush, Px(7.5f), Py(5.2f), s * 0.15f, s * 0.15f);
                g.FillEllipse(brush, Px(14.0f), Py(10.2f), s * 0.15f, s * 0.15f);
                g.FillEllipse(brush, Px(9.5f), Py(15.2f), s * 0.15f, s * 0.15f);
                break;

            case VectorIconKind.Shield:
                g.DrawPolygon(pen, [Pt(12, 2.8f), Pt(19.8f, 6.2f), Pt(18.8f, 14.5f), Pt(12, 21.2f), Pt(5.2f, 14.5f), Pt(4.2f, 6.2f)]);
                break;

            case VectorIconKind.Plus:
                g.DrawLine(pen, Pt(12, 5), Pt(12, 19));
                g.DrawLine(pen, Pt(5, 12), Pt(19, 12));
                break;

            case VectorIconKind.History:
                g.DrawArc(pen, Px(4), Py(4), Px(20) - Px(4), Py(20) - Py(4), -130, 300);
                g.DrawLines(pen, [Pt(4.5f, 4.5f), Pt(4.5f, 9f), Pt(9f, 9f)]);
                g.DrawLines(pen, [Pt(12, 8), Pt(12, 12.5f), Pt(15.2f, 14.2f)]);
                break;

            case VectorIconKind.Gauge:
                g.DrawArc(pen, Px(3), Py(5), Px(21) - Px(3), Py(23) - Py(5), 180, 180);
                g.DrawLine(pen, Pt(12, 16), Pt(16.8f, 10.5f));
                g.FillEllipse(brush, Px(10.5f), Py(14.5f), s * 0.13f, s * 0.13f);
                break;

            case VectorIconKind.Info:
                g.DrawEllipse(pen, Px(3), Py(3), Px(21) - Px(3), Py(21) - Py(3));
                g.DrawLine(pen, Pt(12, 11), Pt(12, 16.5f));
                g.FillEllipse(brush, Px(11.1f), Py(7.1f), s * 0.085f, s * 0.085f);
                break;

            case VectorIconKind.MessageSquare:
                g.DrawLines(pen,
                [
                    Pt(4, 5), Pt(20, 5), Pt(20, 16.5f), Pt(9, 16.5f), Pt(4, 20.5f), Pt(4, 5),
                ]);
                g.DrawLine(pen, Pt(8, 9.5f), Pt(16, 9.5f));
                g.DrawLine(pen, Pt(8, 12.8f), Pt(13.5f, 12.8f));
                break;
        }

        g.SmoothingMode = prevSmooth;
        g.PixelOffsetMode = prevPixel;
    }

    private static void DrawRoundedRect(Graphics g, Pen pen, float x, float y, float w, float h, float r)
    {
        using var path = AppleTheme.RoundedRect(new RectangleF(x, y, w, h), r);
        g.DrawPath(pen, path);
    }

    /// <summary>
    /// Strips leading emoji / dingbat prefix characters from legacy labels so vector icons take over cleanly.
    /// </summary>
    public static string StripEmojiPrefix(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        string s = text.Trim();
        string[] prefixes =
        [
            "🚀 ", "⚡ ", "🌐 ", "⚠ ", "🐢 ", "🛡 ", "⬆ ", "✦ ", "❖ ", "◈ ", "⬡ ", "◉ ",
            "☀ ", "☾ ", "↻ ", "✓ ", "↓ ", "⚙ ", "⇄ ", "⬡", "↻", "✓", "⚠", "⚡", "🚀", "🌐",
        ];
        foreach (var pre in prefixes)
        {
            if (s.StartsWith(pre, StringComparison.Ordinal))
                return s[pre.Length..].Trim();
        }
        return s;
    }

    /// <summary>
    /// Automatically maps well-known button/tab prefixes to crisp SVG vector icons so every button across all 6 tabs
    /// upgrades seamlessly without duplicating icon wiring everywhere!
    /// </summary>
    public static (VectorIconKind Icon, string CleanText) ResolveIconAndText(string rawText, VectorIconKind explicitIcon = VectorIconKind.None)
    {
        if (explicitIcon != VectorIconKind.None)
            return (explicitIcon, StripEmojiPrefix(rawText));

        if (string.IsNullOrWhiteSpace(rawText)) return (VectorIconKind.None, rawText);
        string t = rawText.Trim();

        if (t.StartsWith("🚀")) return (VectorIconKind.Rocket, StripEmojiPrefix(t));
        if (t.StartsWith("⚡")) return (VectorIconKind.Zap, StripEmojiPrefix(t));
        if (t.StartsWith("🌐")) return (VectorIconKind.Globe, StripEmojiPrefix(t));
        if (t.StartsWith("⚠")) return (VectorIconKind.AlertTriangle, StripEmojiPrefix(t));
        if (t.StartsWith("⬆")) return (VectorIconKind.ArrowUpCircle, StripEmojiPrefix(t));
        if (t.StartsWith("✦")) return (VectorIconKind.Sparkles, StripEmojiPrefix(t));
        if (t.StartsWith("❖")) return (VectorIconKind.Blocks, StripEmojiPrefix(t));
        if (t.StartsWith("◈")) return (VectorIconKind.Layers, StripEmojiPrefix(t));
        if (t.StartsWith("⬡")) return (VectorIconKind.Server, StripEmojiPrefix(t));
        if (t.StartsWith("◉")) return (VectorIconKind.Cpu, StripEmojiPrefix(t));
        if (t.StartsWith("☀")) return (VectorIconKind.Sun, StripEmojiPrefix(t));
        if (t.StartsWith("☾")) return (VectorIconKind.Moon, StripEmojiPrefix(t));
        if (t.StartsWith("↻")) return (VectorIconKind.Refresh, StripEmojiPrefix(t));
        if (t.StartsWith("✓")) return (VectorIconKind.CheckCircle, StripEmojiPrefix(t));
        if (t.StartsWith("↓")) return (VectorIconKind.Download, StripEmojiPrefix(t));
        if (t.StartsWith("⚙")) return (VectorIconKind.Sliders, StripEmojiPrefix(t));
        if (t.StartsWith("⇄")) return (VectorIconKind.Bridge, StripEmojiPrefix(t));
        if (t.StartsWith("🛡")) return (VectorIconKind.Shield, StripEmojiPrefix(t));
        if (t.StartsWith("🐢")) return (VectorIconKind.Gauge, StripEmojiPrefix(t));

        return (VectorIconKind.None, t);
    }
}
