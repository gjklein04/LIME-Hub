using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace LocalAIStarterPack.Theme;

public sealed class ApplePalette
{
    public bool IsDark { get; init; }

    public Color WindowBackground { get; init; }
    public Color ShellBackground { get; init; }
    public Color CanvasBackground { get; init; }
    public Color CanvasBorder { get; init; }
    public Color WindowBorder { get; init; }
    public Color TitleBarBackground { get; init; }
    public Color TitleBarSeparator { get; init; }

    public Color CardBackground { get; init; }
    public Color CardBorder { get; init; }
    public Color CardDivider { get; init; }
    public Color RowHover { get; init; }

    public Color TextPrimary { get; init; }
    public Color TextSecondary { get; init; }
    public Color TextTertiary { get; init; }

    public Color AccentBlue { get; init; }
    public Color AccentBlueHover { get; init; }
    public Color AccentBluePressed { get; init; }
    public Color InfoBlue { get; init; }
    public Color Purple { get; init; }

    public Color ToggleOn { get; init; }
    public Color ToggleOff { get; init; }
    public Color ToggleThumb { get; init; }

    public Color CheckboxBorder { get; init; }
    public Color CheckboxFillUnchecked { get; init; }

    public Color ButtonSecondaryBg { get; init; }
    public Color ButtonSecondaryHover { get; init; }
    public Color ButtonSecondaryPressed { get; init; }
    public Color ButtonSecondaryBorder { get; init; }

    public Color Green { get; init; }
    public Color Orange { get; init; }
    public Color Red { get; init; }

    public Color ToastSuccessBg { get; init; }
    public Color ToastErrorBg { get; init; }
    public Color ToastInfoBg { get; init; }

    public static ApplePalette Dark { get; } = new()
    {
        IsDark = true,
        WindowBackground = Color.FromArgb(24, 24, 29),
        ShellBackground = Color.FromArgb(16, 16, 19),
        CanvasBackground = Color.FromArgb(24, 24, 29),
        CanvasBorder = Color.FromArgb(40, 41, 48),
        WindowBorder = Color.FromArgb(52, 53, 60),
        TitleBarBackground = Color.FromArgb(16, 16, 19),
        TitleBarSeparator = Color.FromArgb(36, 37, 43),

        CardBackground = Color.FromArgb(32, 33, 39),
        CardBorder = Color.FromArgb(46, 47, 54),
        CardDivider = Color.FromArgb(44, 45, 52),
        RowHover = Color.FromArgb(40, 41, 48),

        TextPrimary = Color.FromArgb(245, 245, 247),
        TextSecondary = Color.FromArgb(156, 156, 164),
        TextTertiary = Color.FromArgb(110, 110, 118),

        // LIME Harness signature vibrant lime-emerald primary accent
        AccentBlue = Color.FromArgb(34, 197, 94),
        AccentBlueHover = Color.FromArgb(62, 214, 114),
        AccentBluePressed = Color.FromArgb(22, 163, 74),
        InfoBlue = Color.FromArgb(10, 132, 255),
        Purple = Color.FromArgb(191, 90, 242),

        ToggleOn = Color.FromArgb(34, 197, 94),
        ToggleOff = Color.FromArgb(72, 72, 76),
        ToggleThumb = Color.FromArgb(255, 255, 255),

        CheckboxBorder = Color.FromArgb(98, 98, 104),
        CheckboxFillUnchecked = Color.FromArgb(50, 50, 54),

        ButtonSecondaryBg = Color.FromArgb(54, 54, 58),
        ButtonSecondaryHover = Color.FromArgb(66, 66, 72),
        ButtonSecondaryPressed = Color.FromArgb(46, 46, 50),
        ButtonSecondaryBorder = Color.FromArgb(74, 74, 80),

        Green = Color.FromArgb(74, 222, 128),
        Orange = Color.FromArgb(255, 159, 10),
        Red = Color.FromArgb(255, 69, 58),

        ToastSuccessBg = Color.FromArgb(24, 54, 34),
        ToastErrorBg = Color.FromArgb(60, 30, 30),
        ToastInfoBg = Color.FromArgb(26, 44, 62),
    };

    public static ApplePalette Light { get; } = new()
    {
        IsDark = false,
        WindowBackground = Color.FromArgb(245, 246, 249),
        ShellBackground = Color.FromArgb(234, 236, 241),
        CanvasBackground = Color.FromArgb(247, 248, 250),
        CanvasBorder = Color.FromArgb(218, 220, 228),
        WindowBorder = Color.FromArgb(204, 206, 214),
        TitleBarBackground = Color.FromArgb(234, 236, 241),
        TitleBarSeparator = Color.FromArgb(218, 220, 228),

        CardBackground = Color.FromArgb(255, 255, 255),
        CardBorder = Color.FromArgb(226, 228, 235),
        CardDivider = Color.FromArgb(234, 236, 242),
        RowHover = Color.FromArgb(246, 247, 251),

        TextPrimary = Color.FromArgb(29, 29, 31),
        TextSecondary = Color.FromArgb(110, 110, 115),
        TextTertiary = Color.FromArgb(142, 142, 147),

        // LIME Harness crisp forest-lime primary accent for Light mode legibility
        AccentBlue = Color.FromArgb(22, 163, 74),
        AccentBlueHover = Color.FromArgb(34, 186, 88),
        AccentBluePressed = Color.FromArgb(21, 128, 61),
        InfoBlue = Color.FromArgb(0, 122, 255),
        Purple = Color.FromArgb(175, 82, 222),

        ToggleOn = Color.FromArgb(34, 197, 94),
        ToggleOff = Color.FromArgb(209, 209, 214),
        ToggleThumb = Color.FromArgb(255, 255, 255),

        CheckboxBorder = Color.FromArgb(182, 182, 188),
        CheckboxFillUnchecked = Color.FromArgb(255, 255, 255),

        ButtonSecondaryBg = Color.FromArgb(242, 242, 247),
        ButtonSecondaryHover = Color.FromArgb(232, 232, 238),
        ButtonSecondaryPressed = Color.FromArgb(220, 220, 228),
        ButtonSecondaryBorder = Color.FromArgb(214, 214, 220),

        Green = Color.FromArgb(22, 163, 74),
        Orange = Color.FromArgb(230, 132, 0),
        Red = Color.FromArgb(255, 59, 48),

        ToastSuccessBg = Color.FromArgb(230, 249, 236),
        ToastErrorBg = Color.FromArgb(254, 236, 235),
        ToastInfoBg = Color.FromArgb(232, 243, 255),
    };
}

public static class AppleTheme
{
    private static string? _uiFontName;
    private static string? _monoFontName;

    public static ApplePalette Current { get; private set; } = DetectSystemDarkMode() ? ApplePalette.Dark : ApplePalette.Light;

    public static event EventHandler? ThemeChanged;

    public static bool DetectSystemDarkMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var val = key?.GetValue("AppsUseLightTheme");
            if (val is int i)
                return i == 0;
        }
        catch
        {
            // Default to Dark on error
        }
        return true;
    }

    public static void SetDarkMode(bool isDark)
    {
        var next = isDark ? ApplePalette.Dark : ApplePalette.Light;
        if (ReferenceEquals(Current, next)) return;
        Current = next;
        ThemeChanged?.Invoke(null, EventArgs.Empty);
    }

    public static void Toggle() => SetDarkMode(!Current.IsDark);

    public static string FontFamilyName
    {
        get
        {
            if (_uiFontName is not null) return _uiFontName;
            string[] preferred = ["Segoe UI Variable Text", "Segoe UI Variable Display", "SF Pro Text", "Segoe UI"];
            var installed = new HashSet<string>(FontFamily.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            _uiFontName = preferred.FirstOrDefault(installed.Contains) ?? "Segoe UI";
            return _uiFontName;
        }
    }

    public static string MonoFontFamilyName
    {
        get
        {
            if (_monoFontName is not null) return _monoFontName;
            string[] preferred = ["Cascadia Mono", "Cascadia Code", "Consolas", "Courier New"];
            var installed = new HashSet<string>(FontFamily.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            _monoFontName = preferred.FirstOrDefault(installed.Contains) ?? "Consolas";
            return _monoFontName;
        }
    }

    public static float TextScale { get; set; } = 1f;

    public static Font MakeFont(float sizePt, FontStyle style = FontStyle.Regular) =>
        new(FontFamilyName, sizePt * TextScale, style, GraphicsUnit.Point);

    public static Font MakeMonoFont(float sizePt, FontStyle style = FontStyle.Regular) =>
        new(MonoFontFamilyName, sizePt * TextScale, style, GraphicsUnit.Point);

    public static GraphicsPath RoundedRect(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
        if (d <= 0.1f)
        {
            path.AddRectangle(bounds);
            return path;
        }

        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Color Lerp(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t),
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    public static Color WithAlpha(Color color, int alpha) =>
        Color.FromArgb(Math.Clamp(alpha, 0, 255), color.R, color.G, color.B);
}
