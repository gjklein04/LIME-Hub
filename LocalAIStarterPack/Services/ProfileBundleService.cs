using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace LocalAIStarterPack.Services;

public sealed class LimeProfileBundleManifest
{
    public string FormatVersion { get; set; } = "1.0";
    public DateTime ExportedUtc { get; set; } = DateTime.UtcNow;
    public string SourceGpu { get; set; } = "";
    public string PreferredDshProfile { get; set; } = "desktop";
    public List<string> EnabledPluginPackages { get; set; } = [];
    public List<McpServerConfig> McpServers { get; set; } = [];
    public Dictionary<string, ModelTweakState> SavedCatalogPresets { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> IncludedSkillSlugs { get; set; } = [];
}

/// <summary>
/// Exports &amp; imports shareable .limeprofile.zip bundles (scrubbing env/header secrets automatically),
/// creates/clones DeepSeek Harness profiles, and creates Windows Desktop / Start Menu shortcuts.
/// </summary>
public static class ProfileBundleService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static OperationResult ExportProfileBundle(
        string outputZipPath,
        DshEnvironmentSnapshot dsh,
        DshMcpSnapshot mcp,
        UserPreferences prefs,
        List<InstalledSkillInfo> skills,
        HardwareProfile hw)
    {
        try
        {
            var manifest = new LimeProfileBundleManifest
            {
                ExportedUtc = DateTime.UtcNow,
                SourceGpu = $"{hw.PrimaryGpu.Name} ({hw.PrimaryGpu.VramGb:0.#} GB VRAM)",
                PreferredDshProfile = dsh.ActiveProfile,
                EnabledPluginPackages = dsh.Plugins
                    .Where(p => p.IsInstalled && p.IsEnabled)
                    .Select(p => p.PackageName)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                SavedCatalogPresets = prefs.SavedCatalogPresets,
            };

            // Scrub secrets from MCP env vars & headers before exporting!
            foreach (var row in mcp.Servers.Where(s => s.IsInDsh && !s.IsManagedByFastshBlock))
            {
                var scrubbed = row.Config.Clone();
                foreach (var k in scrubbed.Env.Keys.ToList())
                    scrubbed.Env[k] = "<SET_YOUR_VALUE>";
                foreach (var k in scrubbed.Headers.Keys.ToList())
                    scrubbed.Headers[k] = "<SET_YOUR_VALUE>";
                manifest.McpServers.Add(scrubbed);
            }

            if (File.Exists(outputZipPath)) File.Delete(outputZipPath);
            using var zip = ZipFile.Open(outputZipPath, ZipArchiveMode.Create);

            // Include local SKILL.md files from ~/.agents/skills
            foreach (var sk in skills)
            {
                var md = Path.Combine(sk.DirectoryPath, "SKILL.md");
                if (!File.Exists(md)) continue;
                manifest.IncludedSkillSlugs.Add(sk.Slug);
                zip.CreateEntryFromFile(md, $"skills/{sk.Slug}/SKILL.md", CompressionLevel.Optimal);
            }

            var manifestEntry = zip.CreateEntry("lime-profile.json", CompressionLevel.Optimal);
            using (var sw = new StreamWriter(manifestEntry.Open(), Encoding.UTF8))
                sw.Write(JsonSerializer.Serialize(manifest, JsonOpts));

            return new OperationResult(true,
                $"Exported {manifest.EnabledPluginPackages.Count} plugins, {manifest.McpServers.Count} MCPs (secrets scrubbed), & {manifest.IncludedSkillSlugs.Count} skills to {Path.GetFileName(outputZipPath)}.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Export failed: {ex.Message}");
        }
    }

    public static (bool Success, LimeProfileBundleManifest? Manifest, int ImportedSkills, string Message) ImportProfileBundle(string zipPath)
    {
        try
        {
            if (!File.Exists(zipPath))
                return (false, null, 0, "Selected .limeprofile.zip file not found.");

            using var zip = ZipFile.OpenRead(zipPath);
            var entry = zip.GetEntry("lime-profile.json");
            if (entry is null)
                return (false, null, 0, "Invalid bundle: missing lime-profile.json.");

            LimeProfileBundleManifest? manifest;
            using (var sr = new StreamReader(entry.Open(), Encoding.UTF8))
                manifest = JsonSerializer.Deserialize<LimeProfileBundleManifest>(sr.ReadToEnd());

            if (manifest is null)
                return (false, null, 0, "Could not parse lime-profile.json.");

            // Extract bundled skills into ~/.agents/skills/<slug>/SKILL.md
            int skillsCount = 0;
            Directory.CreateDirectory(SkillsHubService.GlobalAgentsSkillsDir);
            foreach (var e in zip.Entries)
            {
                if (!e.FullName.StartsWith("skills/", StringComparison.OrdinalIgnoreCase) ||
                    !e.FullName.EndsWith("/SKILL.md", StringComparison.OrdinalIgnoreCase))
                    continue;
                var parts = e.FullName.Split('/');
                if (parts.Length < 3) continue;
                string slug = SkillsHubService.SanitizeSlug(parts[1]);
                if (string.IsNullOrWhiteSpace(slug)) continue;
                string destDir = Path.Combine(SkillsHubService.GlobalAgentsSkillsDir, slug);
                Directory.CreateDirectory(destDir);
                e.ExtractToFile(Path.Combine(destDir, "SKILL.md"), overwrite: true);
                skillsCount++;
            }

            return (true, manifest, skillsCount,
                $"Imported profile ({manifest.EnabledPluginPackages.Count} plugins, {manifest.McpServers.Count} MCPs, {skillsCount} skills) — review staged changes and press Apply & Save.");
        }
        catch (Exception ex)
        {
            return (false, null, 0, $"Import failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Creates a brand new (or cloned) DeepSeek Harness profile under ~/.dsh/profiles/&lt;newName&gt;.
    /// </summary>
    public static OperationResult CreateOrCloneDshProfile(string newName, string? cloneFromProfile = null)
    {
        string clean = new string(newName.Trim().ToLowerInvariant()
            .Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_').ToArray());
        if (string.IsNullOrWhiteSpace(clean))
            return new OperationResult(false, "Profile name must use letters, digits, '-' or '_'.");

        var profilesRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh", "profiles");
        var destDir = Path.Combine(profilesRoot, clean);
        if (Directory.Exists(destDir))
            return new OperationResult(false, $"Profile '{clean}' already exists.");

        try
        {
            Directory.CreateDirectory(destDir);
            if (!string.IsNullOrWhiteSpace(cloneFromProfile))
            {
                var srcDir = Path.Combine(profilesRoot, cloneFromProfile);
                if (Directory.Exists(srcDir))
                {
                    foreach (var file in new[] { "cordis.patch.yml", "package.json" })
                    {
                        var sf = Path.Combine(srcDir, file);
                        if (File.Exists(sf))
                            File.Copy(sf, Path.Combine(destDir, file), overwrite: true);
                    }
                    return new OperationResult(true, $"Cloned profile '{cloneFromProfile}' → '{clean}'.");
                }
            }

            File.WriteAllText(Path.Combine(destDir, "package.json"),
                "{\n  \"name\": \"dsh-profile-" + clean + "\",\n  \"private\": true,\n  \"dependencies\": {},\n  \"dsh\": { \"profile\": { \"bundles\": [] } }\n}\n",
                Encoding.UTF8);
            return new OperationResult(true, $"Created clean minimal DSH profile '{clean}'.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Failed to create profile: {ex.Message}");
        }
    }

    /// <summary>
    /// Creates Windows Desktop and Start Menu shortcuts pointing to the running LIME Harness.exe.
    /// </summary>
    public static OperationResult CreateWindowsShortcuts(bool desktop, bool startMenu)
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                return new OperationResult(false, "Could not determine LIME Harness.exe path.");

            string workDir = Path.GetDirectoryName(exePath) ?? Environment.CurrentDirectory;
            var targets = new List<string>();
            if (desktop)
                targets.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "LIME Harness.lnk"));
            if (startMenu)
                targets.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "LIME Harness.lnk"));

            if (targets.Count == 0)
                return new OperationResult(false, "No shortcut destination selected.");

            var sb = new StringBuilder();
            sb.AppendLine("$ws = New-Object -ComObject WScript.Shell");
            foreach (var lnk in targets)
            {
                string escLnk = lnk.Replace("'", "''");
                string escExe = exePath.Replace("'", "''");
                string escDir = workDir.Replace("'", "''");
                sb.AppendLine($"$s = $ws.CreateShortcut('{escLnk}')");
                sb.AppendLine($"$s.TargetPath = '{escExe}'");
                sb.AppendLine($"$s.WorkingDirectory = '{escDir}'");
                sb.AppendLine($"$s.IconLocation = '{escExe},0'");
                sb.AppendLine("$s.Description = 'LIME Harness — Local AI Model Environment'");
                sb.AppendLine("$s.Save()");
            }

            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"{sb.ToString().Replace("\"", "\\\"")}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            proc?.WaitForExit(5000);

            return new OperationResult(true, $"Created Windows shortcut{(targets.Count == 1 ? "" : "s")} ({string.Join(" & ", targets.Select(t => t.Contains("Desktop") ? "Desktop" : "Start Menu"))}).");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Shortcut creation failed: {ex.Message}");
        }
    }
}
