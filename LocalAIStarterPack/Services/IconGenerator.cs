using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack.Services;

public static class IconGenerator
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static Bitmap? _cachedLimeBitmap;
    private static bool _loadedAttempted;

    private static Bitmap? GetEmbeddedLimeBitmap()
    {
        if (_loadedAttempted) return _cachedLimeBitmap;
        _loadedAttempted = true;
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LimeHub.png");
            if (stream is not null)
            {
                using var loaded = new Bitmap(stream);
                _cachedLimeBitmap = new Bitmap(loaded);
            }
        }
        catch
        {
            _cachedLimeBitmap = null;
        }
        return _cachedLimeBitmap;
    }

    /// <summary>
    /// Draws the signature LIME Harness glossy citrus icon (pixel-identical to Assets\LimeHub.ico).
    /// </summary>
    public static void DrawAppBadge(Graphics g, RectangleF rect, bool purpleTint = false)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var limeBmp = GetEmbeddedLimeBitmap();
        if (limeBmp is not null)
        {
            g.DrawImage(limeBmp, rect);
            return;
        }

        // Vector GDI+ LIME citrus fallback if embedded PNG is ever unavailable
        float x = rect.X;
        float y = rect.Y;
        float w = rect.Width;
        float h = rect.Height;
        float rad = w * 0.24f;

        Color c0 = Color.FromArgb(255, 22, 86, 48);
        Color c1 = Color.FromArgb(255, 16, 128, 58);
        Color c2 = Color.FromArgb(255, 10, 48, 28);

        using (var bgPath = AppleTheme.RoundedRect(rect, rad))
        {
            using var bgBrush = new LinearGradientBrush(
                new RectangleF(x - 1, y - 1, w + 2, h + 2),
                c0, c2, LinearGradientMode.ForwardDiagonal)
            {
                InterpolationColors = new ColorBlend(3)
                {
                    Colors = [c0, c1, c2],
                    Positions = [0.0f, 0.5f, 1.0f],
                },
                WrapMode = WrapMode.TileFlipXY,
            };
            g.FillPath(bgBrush, bgPath);

            using var rimPen = new Pen(Color.FromArgb(115, 163, 245, 118), Math.Max(1f, w * 0.025f));
            var inset = RectangleF.Inflate(rect, -0.5f, -0.5f);
            using var insetPath = AppleTheme.RoundedRect(inset, rad);
            g.DrawPath(rimPen, insetPath);
        }

        // Sliced lime circle
        float cx = x + w * 0.50f;
        float cy = y + h * 0.55f;
        float r = w * 0.34f;
        using (var rind = new SolidBrush(Color.FromArgb(255, 86, 218, 56)))
            g.FillEllipse(rind, cx - r, cy - r, r * 2f, r * 2f);
        float pr = r * 0.86f;
        using (var pith = new SolidBrush(Color.FromArgb(255, 242, 253, 232)))
            g.FillEllipse(pith, cx - pr, cy - pr, pr * 2f, pr * 2f);
        float fr = r * 0.76f;
        using (var pulp = new SolidBrush(Color.FromArgb(255, 132, 236, 46)))
            g.FillEllipse(pulp, cx - fr, cy - fr, fr * 2f, fr * 2f);
        using (var spokePen = new Pen(Color.FromArgb(255, 242, 253, 232), Math.Max(1f, w * 0.045f)))
        {
            for (int i = 0; i < 4; i++)
            {
                double a = i * Math.PI / 4.0;
                g.DrawLine(spokePen,
                    cx - (float)Math.Cos(a) * fr, cy - (float)Math.Sin(a) * fr,
                    cx + (float)Math.Cos(a) * fr, cy + (float)Math.Sin(a) * fr);
            }
        }
    }

    public static Icon CreateAppIcon()
    {
        try
        {
            var exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (exeIcon is not null)
                return exeIcon;
        }
        catch
        {
            // Fallback to runtime rendering
        }

        using var bmp = new Bitmap(64, 64);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            DrawAppBadge(g, new RectangleF(1, 1, 62, 62));
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }
}
