using System.Text;
using System.Text.RegularExpressions;

namespace LocalAIStarterPack.Services;

public sealed record LimeAccentPreset(string Name, string PrimaryHex, string MidHex, string LightHex, string DarkHex);

/// <summary>
/// Customizes the standalone dsh-lime-style plugin live inside a DeepSeek Harness profile:
/// accent color palette, custom wordmark text, and optional custom PNG/SVG logo —
/// without touching upstream dsh-claude-style!
/// </summary>
public static class LimeThemeCustomizerService
{
    public static IReadOnlyList<LimeAccentPreset> AccentPresets { get; } =
    [
        new("Electric Lime", "#22C55E", "#4ADE80", "#84CC16", "#15803D"),
        new("Emerald",       "#10B981", "#34D399", "#6EE7B7", "#047857"),
        new("Cyber Mint",    "#14B8A6", "#2DD4BF", "#99F6E4", "#0F766E"),
        new("Citrus Gold",   "#EAB308", "#FACC15", "#FEF08A", "#A16207"),
        new("Cyber Cyan",    "#06B6D4", "#22D3EE", "#A5F3FC", "#0E7490"),
        new("Royal Purple",  "#8B5CF6", "#A78BFA", "#DDD6FE", "#6D28D9"),
    ];

    public static OperationResult ApplyCustomization(
        string profileDir,
        LimeAccentPreset accent,
        string? customWordmarkText = null,
        string? customLogoFilePath = null)
    {
        try
        {
            var pluginDir = Path.Combine(profileDir, "node_modules", "dsh-lime-style");
            if (!Directory.Exists(pluginDir))
                return new OperationResult(false, "Standalone 'dsh-lime-style' is not installed in this profile yet — install it first.");

            // 1. Update skin.json accent color & title
            var skinPath = Path.Combine(pluginDir, "skin.json");
            if (File.Exists(skinPath))
            {
                var skin = File.ReadAllText(skinPath, Encoding.UTF8);
                skin = Regex.Replace(skin, "\"accent\"\\s*:\\s*\"#[0-9a-fA-F]{6}\"", $"\"accent\": \"{accent.PrimaryHex.ToLowerInvariant()}\"");
                File.WriteAllText(skinPath, skin, Encoding.UTF8);
            }

            // 2. Patch lib/client.js accent hexes, optional custom wordmark SVG, and optional custom logo data URI
            var clientPath = Path.Combine(pluginDir, "lib", "client.js");
            if (File.Exists(clientPath))
            {
                var js = File.ReadAllText(clientPath, Encoding.UTF8);

                // Replace primary lime accent hex in CSS rules
                foreach (var oldHex in AccentPresets.Select(a => a.PrimaryHex))
                {
                    js = js.Replace(oldHex.ToLowerInvariant(), accent.PrimaryHex.ToLowerInvariant(), StringComparison.OrdinalIgnoreCase);
                }

                // Optional custom wordmark text -> crisp SVG text data URI (properly URL-encoded!)
                if (!string.IsNullOrWhiteSpace(customWordmarkText))
                {
                    string cleanWord = customWordmarkText.Trim().ToUpperInvariant();
                    if (cleanWord.Length > 18) cleanWord = cleanWord[..18];
                    int svgW = Math.Max(220, cleanWord.Length * 74 + 40);
                    string wordSvg =
                        $"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 {svgW} 116'>" +
                        $"<text x='12' y='92' fill='#000' font-family='Segoe UI, Arial Black, sans-serif' font-weight='900' font-size='88' letter-spacing='6'>{System.Security.SecurityElement.Escape(cleanWord)}</text>" +
                        "</svg>";
                    string encoded = "data:image/svg+xml," + Uri.EscapeDataString(wordSvg);
                    js = Regex.Replace(
                        js,
                        @"--dsh-lime-image-claude-word:\s*url\(""data:image/svg\+xml,[^""]+""\)",
                        $"--dsh-lime-image-claude-word: url(\"{encoded}\")");
                }

                // Optional custom PNG/SVG logo file
                if (!string.IsNullOrWhiteSpace(customLogoFilePath) && File.Exists(customLogoFilePath))
                {
                    string ext = Path.GetExtension(customLogoFilePath).ToLowerInvariant();
                    string dataUri;
                    if (ext == ".svg")
                    {
                        var svgText = File.ReadAllText(customLogoFilePath, Encoding.UTF8);
                        dataUri = "data:image/svg+xml," + Uri.EscapeDataString(svgText);
                        File.WriteAllText(Path.Combine(pluginDir, "lib", "lime-mark.svg"), svgText, Encoding.UTF8);
                    }
                    else
                    {
                        string mime = ext == ".webp" ? "image/webp" : (ext is ".jpg" or ".jpeg" ? "image/jpeg" : "image/png");
                        string b64 = Convert.ToBase64String(File.ReadAllBytes(customLogoFilePath));
                        dataUri = $"data:{mime};base64,{b64}";
                    }

                    js = Regex.Replace(
                        js,
                        @"--dsh-lime-image-claude-mark-clay:\s*url\(""data:[^""]+""\)",
                        $"--dsh-lime-image-claude-mark-clay: url(\"{dataUri}\")");
                }

                File.WriteAllText(clientPath, js, Encoding.UTF8);
            }

            return new OperationResult(true, $"Applied '{accent.Name}' theme customization to dsh-lime-style — restart DeepSeek Harness to see it live!");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Theme customization failed: {ex.Message}");
        }
    }
}
