using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LocalAIStarterPack.Services;

public sealed class InstalledSkillInfo
{
    public string Slug { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string WhenToUse { get; set; } = "";
    public string BodyMarkdown { get; set; } = "";
    public string DirectoryPath { get; set; } = "";
    public string SkillFilePath { get; set; } = "";
    public string ScopeLabel { get; set; } = "Global (~/.agents/skills)";
    public bool IsEnabled { get; set; } = true;
    public int FileCount { get; set; }
    public DateTime LastWriteUtc { get; set; }
}

public sealed class RemoteSkillCatalogItem
{
    public string Id { get; set; } = "";
    public string Source { get; set; } = ""; // "owner/repo"
    public string SkillId { get; set; } = "";
    public string Name { get; set; } = "";
    public long Installs { get; set; }
    public string Description { get; set; } = "";
}

public sealed class SkillsHubService
{
    private const string SkillsShSearchUrl = "https://skills.sh/api/search?q=";
    private const string SkillsShDownloadBase = "https://skills.sh/api/download/";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("LIMEHub/1.0 (+Windows)");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return c;
    }

    public static string GlobalAgentsSkillsDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".agents", "skills");

    public static string GlobalDshSkillsDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh", "skills");

    /// <summary>
    /// Curated starter skills shown immediately before searching skills.sh.
    /// </summary>
    public static IReadOnlyList<RemoteSkillCatalogItem> FeaturedSkills { get; } =
    [
        new() { Id = "OthmanAdi/planning-with-files/planning-with-files", Source = "OthmanAdi/planning-with-files", SkillId = "planning-with-files", Name = "planning-with-files", Description = "Persistent task_plan.md, findings.md & progress.md workflow for complex multi-step work", Installs = 185000 },
        new() { Id = "vercel-labs/agent-skills/vercel-react-best-practices", Source = "vercel-labs/agent-skills", SkillId = "vercel-react-best-practices", Name = "vercel-react-best-practices", Description = "React & Next.js performance, rendering, bundle & async best practices", Installs = 984000 },
        new() { Id = "anthropics/skills/frontend-design", Source = "anthropics/skills", SkillId = "frontend-design", Name = "frontend-design", Description = "Create distinctive, production-grade web interfaces with bold visual craft", Installs = 410000 },
        new() { Id = "anthropics/skills/mcp-builder", Source = "anthropics/skills", SkillId = "mcp-builder", Name = "mcp-builder", Description = "Design and build clean Model Context Protocol (MCP) servers in TypeScript or Python", Installs = 195000 },
        new() { Id = "anthropics/skills/skill-creator", Source = "anthropics/skills", SkillId = "skill-creator", Name = "skill-creator", Description = "Guided workflow for authoring, testing, and refining reusable AI agent skills", Installs = 240000 },
        new() { Id = "obra/superpowers/systematic-debugging", Source = "obra/superpowers", SkillId = "systematic-debugging", Name = "systematic-debugging", Description = "Root-cause-first debugging protocol before attempting any code fix", Installs = 320000 },
        new() { Id = "obra/superpowers/test-driven-development", Source = "obra/superpowers", SkillId = "test-driven-development", Name = "test-driven-development", Description = "Red-green-refactor disciplined TDD workflow for reliable code changes", Installs = 290000 },
    ];

    public List<InstalledSkillInfo> ScanInstalledSkills()
    {
        var list = new List<InstalledSkillInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        ScanDirectory(GlobalAgentsSkillsDir, "Global (~/.agents/skills)", list, seen);
        ScanDirectory(GlobalDshSkillsDir, "DSH (~/.dsh/skills)", list, seen);

        list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return list;
    }

    private static void ScanDirectory(string rootDir, string scopeLabel, List<InstalledSkillInfo> list, HashSet<string> seen)
    {
        if (!Directory.Exists(rootDir)) return;
        try
        {
            foreach (var sub in Directory.GetDirectories(rootDir))
            {
                var skillFile = Path.Combine(sub, "SKILL.md");
                var disabledFile = Path.Combine(sub, "SKILL.md.disabled");
                bool isEnabled;
                string activeFile;
                if (File.Exists(skillFile))
                {
                    isEnabled = true;
                    activeFile = skillFile;
                }
                else if (File.Exists(disabledFile))
                {
                    isEnabled = false;
                    activeFile = disabledFile;
                }
                else
                {
                    continue;
                }

                var slug = Path.GetFileName(sub);
                var key = $"{scopeLabel}|{slug}";
                if (!seen.Add(key)) continue;

                var info = ParseSkillFile(slug, sub, activeFile, scopeLabel);
                info.IsEnabled = isEnabled;
                list.Add(info);
            }
        }
        catch { /* Best-effort */ }
    }

    public static InstalledSkillInfo ParseSkillFile(string slug, string dirPath, string skillFile, string scopeLabel)
    {
        var info = new InstalledSkillInfo
        {
            Slug = slug,
            Name = slug,
            DirectoryPath = dirPath,
            SkillFilePath = skillFile,
            ScopeLabel = scopeLabel,
            LastWriteUtc = File.GetLastWriteTimeUtc(skillFile),
        };

        try
        {
            info.FileCount = Directory.GetFiles(dirPath, "*", SearchOption.AllDirectories).Length;
            string raw = File.ReadAllText(skillFile, Encoding.UTF8);

            // Parse optional YAML frontmatter between --- ... ---
            var fmMatch = Regex.Match(raw, @"\A---\r?\n([\s\S]*?)\r?\n---\r?\n?([\s\S]*)\z");
            if (fmMatch.Success)
            {
                string fm = fmMatch.Groups[1].Value;
                info.BodyMarkdown = fmMatch.Groups[2].Value.Trim();

                var mName = Regex.Match(fm, @"^name:\s*(.+)$", RegexOptions.Multiline);
                if (mName.Success) info.Name = Unquote(mName.Groups[1].Value);

                var mDesc = Regex.Match(fm, @"^description:\s*(.+)$", RegexOptions.Multiline);
                if (mDesc.Success) info.Description = Unquote(mDesc.Groups[1].Value);

                var mWhen = Regex.Match(fm, @"^whenToUse:\s*(.+)$", RegexOptions.Multiline);
                if (mWhen.Success) info.WhenToUse = Unquote(mWhen.Groups[1].Value);
            }
            else
            {
                info.BodyMarkdown = raw.Trim();
            }

            if (string.IsNullOrWhiteSpace(info.Description))
            {
                var firstLine = info.BodyMarkdown.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                    .FirstOrDefault(l => !l.StartsWith('#'))?.Trim();
                info.Description = string.IsNullOrWhiteSpace(firstLine) ? "Custom local AI skill" : firstLine;
            }
        }
        catch { /* Ignore parse issues */ }

        return info;
    }

    public async Task<(bool Success, List<RemoteSkillCatalogItem> Items, string? Error)> SearchSkillsShAsync(string query, CancellationToken ct = default)
    {
        string q = query.Trim();
        if (string.IsNullOrWhiteSpace(q))
            return (true, FeaturedSkills.ToList(), null);

        if (NetworkGuard.OfflineMode)
            return (false, FeaturedSkills.ToList(), NetworkGuard.OfflineMessage);

        try
        {
            var json = await Http.GetStringAsync(SkillsShSearchUrl + Uri.EscapeDataString(q), ct);
            var root = JsonNode.Parse(json)?.AsObject();
            var arr = root?["skills"]?.AsArray();
            var list = new List<RemoteSkillCatalogItem>();
            if (arr is not null)
            {
                foreach (var n in arr)
                {
                    if (n is not JsonObject o) continue;
                    string src = o["source"]?.GetValue<string>() ?? "";
                    string sid = o["skillId"]?.GetValue<string>() ?? "";
                    string name = o["name"]?.GetValue<string>() ?? sid;
                    if (string.IsNullOrWhiteSpace(src) || string.IsNullOrWhiteSpace(sid)) continue;

                    long installs = 0;
                    if (o["installs"] is JsonValue iv)
                    {
                        if (!iv.TryGetValue<long>(out installs))
                            long.TryParse(iv.ToString(), out installs);
                    }

                    list.Add(new RemoteSkillCatalogItem
                    {
                        Id = o["id"]?.GetValue<string>() ?? $"{src}/{sid}",
                        Source = src,
                        SkillId = sid,
                        Name = name,
                        Installs = installs,
                        Description = $"From {src}  •  {installs:N0} installs on skills.sh",
                    });
                    if (list.Count >= 40) break;
                }
            }
            return (true, list, null);
        }
        catch (Exception ex)
        {
            return (false, [], $"skills.sh search failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Downloads and installs a skill directly from skills.sh into ~/.agents/skills/&lt;skillId&gt;/ (read natively by DeepSeek Harness).
    /// </summary>
    public async Task<OperationResult> InstallFromSkillsShAsync(RemoteSkillCatalogItem item, Action<string>? onLog = null, CancellationToken ct = default)
    {
        if (!NetworkGuard.AllowNetwork("skills.sh download", out string offlineReason))
            return new OperationResult(false, offlineReason);

        var parts = item.Source.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || string.IsNullOrWhiteSpace(item.SkillId))
            return new OperationResult(false, $"Invalid skill source '{item.Source}/{item.SkillId}'.");

        string owner = parts[0];
        string repo = parts[1];
        string url = $"{SkillsShDownloadBase}{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repo)}/{Uri.EscapeDataString(item.SkillId)}";

        try
        {
            onLog?.Invoke($"[Skills Hub] Downloading {owner}/{repo}/{item.SkillId} from skills.sh...");
            var json = await Http.GetStringAsync(url, ct);
            var root = JsonNode.Parse(json)?.AsObject();
            var files = root?["files"]?.AsArray();
            if (files is null || files.Count == 0)
                return new OperationResult(false, "skills.sh returned no files for this skill.");

            string safeSlug = SanitizeSlug(item.SkillId);
            string destRoot = Path.GetFullPath(Path.Combine(GlobalAgentsSkillsDir, safeSlug));
            Directory.CreateDirectory(destRoot);

            int written = 0;
            foreach (var f in files)
            {
                if (f is not JsonObject fo) continue;
                string rel = (fo["path"]?.GetValue<string>() ?? "").Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
                string? contents = fo["contents"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(rel) || contents is null) continue;

                string full = Path.GetFullPath(Path.Combine(destRoot, rel));
                // Path traversal safety check
                if (!full.StartsWith(destRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                    !full.Equals(destRoot, StringComparison.OrdinalIgnoreCase))
                    continue;

                var parent = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                File.WriteAllText(full, contents, new UTF8Encoding(false));
                written++;
            }

            onLog?.Invoke($"[Skills Hub] Installed '{safeSlug}' ({written} files) into {destRoot}");
            return new OperationResult(true, $"Installed skill '{safeSlug}' ({written} files) — ready in DeepSeek Harness!");
        }
        catch (Exception ex)
        {
            onLog?.Invoke($"[Skills Hub] Install error: {ex.Message}");
            return new OperationResult(false, $"Could not install skill '{item.SkillId}': {ex.Message}");
        }
    }

    /// <summary>
    /// Creates or updates a local custom skill at ~/.agents/skills/&lt;slug&gt;/SKILL.md (or ~/.dsh/skills/).
    /// </summary>
    public OperationResult SaveCustomSkill(
        string name,
        string description,
        string whenToUse,
        string instructionsMarkdown,
        bool saveToDshDir = false,
        Action<string>? onLog = null)
    {
        try
        {
            string cleanName = name.Trim();
            if (string.IsNullOrWhiteSpace(cleanName))
                return new OperationResult(false, "Enter a skill name first.");

            string slug = SanitizeSlug(cleanName);
            string baseDir = saveToDshDir ? GlobalDshSkillsDir : GlobalAgentsSkillsDir;
            string skillDir = Path.Combine(baseDir, slug);
            Directory.CreateDirectory(skillDir);

            var sb = new StringBuilder();
            sb.AppendLine("---");
            sb.AppendLine($"name: {YamlEscape(slug)}");
            sb.AppendLine($"description: {YamlEscape(string.IsNullOrWhiteSpace(description) ? $"Custom skill: {cleanName}" : description.Trim())}");
            if (!string.IsNullOrWhiteSpace(whenToUse))
                sb.AppendLine($"whenToUse: {YamlEscape(whenToUse.Trim())}");
            sb.AppendLine("user-invocable: true");
            sb.AppendLine("---");
            sb.AppendLine();
            sb.AppendLine(string.IsNullOrWhiteSpace(instructionsMarkdown)
                ? $"# {cleanName}\n\nDescribe the step-by-step instructions for this skill here."
                : instructionsMarkdown.Trim());
            sb.AppendLine();

            string skillPath = Path.Combine(skillDir, "SKILL.md");
            File.WriteAllText(skillPath, sb.ToString(), new UTF8Encoding(false));
            onLog?.Invoke($"[Skills Hub] Saved custom skill '{slug}' at {skillPath}");
            return new OperationResult(true, $"Saved skill '/{slug}' to {skillDir}!");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Failed to save skill: {ex.Message}");
        }
    }

    public OperationResult SetSkillEnabled(InstalledSkillInfo skill, bool enabled, Action<string>? onLog = null)
    {
        try
        {
            string activePath = Path.Combine(skill.DirectoryPath, "SKILL.md");
            string disabledPath = Path.Combine(skill.DirectoryPath, "SKILL.md.disabled");

            if (enabled)
            {
                if (!File.Exists(activePath) && File.Exists(disabledPath))
                    File.Move(disabledPath, activePath);
                skill.IsEnabled = true;
                skill.SkillFilePath = activePath;
                onLog?.Invoke($"[Skills Hub] Enabled skill '/{skill.Slug}'.");
                return new OperationResult(true, $"Enabled skill '/{skill.Slug}'.");
            }
            else
            {
                if (File.Exists(activePath))
                {
                    if (File.Exists(disabledPath)) File.Delete(disabledPath);
                    File.Move(activePath, disabledPath);
                }
                skill.IsEnabled = false;
                skill.SkillFilePath = disabledPath;
                onLog?.Invoke($"[Skills Hub] Disabled skill '/{skill.Slug}'.");
                return new OperationResult(true, $"Disabled skill '/{skill.Slug}'.");
            }
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Could not toggle skill '/{skill.Slug}': {ex.Message}");
        }
    }

    public int SetAllSkillsEnabled(IEnumerable<InstalledSkillInfo> skills, bool enabled, Action<string>? onLog = null)
    {
        int changed = 0;
        foreach (var sk in skills)
        {
            if (sk.IsEnabled == enabled) continue;
            if (SetSkillEnabled(sk, enabled, onLog).Success)
                changed++;
        }
        return changed;
    }

    public OperationResult DeleteInstalledSkill(InstalledSkillInfo skill, Action<string>? onLog = null)
    {
        try
        {
            if (Directory.Exists(skill.DirectoryPath))
                Directory.Delete(skill.DirectoryPath, recursive: true);
            onLog?.Invoke($"[Skills Hub] Removed skill '{skill.Slug}' from {skill.DirectoryPath}");
            return new OperationResult(true, $"Removed skill '{skill.Slug}'.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Could not delete skill: {ex.Message}");
        }
    }

    public static string SanitizeSlug(string input)
    {
        var s = Regex.Replace(input.Trim().ToLowerInvariant(), @"[^a-z0-9._-]+", "-").Trim('-');
        return string.IsNullOrEmpty(s) ? "custom-skill" : s;
    }

    private static string Unquote(string v)
    {
        var s = v.Trim();
        if (s.Length >= 2 && ((s[0] == '"' && s[^1] == '"') || (s[0] == '\'' && s[^1] == '\'')))
            return s[1..^1];
        return s;
    }

    private static string YamlEscape(string v)
    {
        if (Regex.IsMatch(v, @"^[A-Za-z0-9 _.\-/]+$") && !v.StartsWith('-') && !v.Contains(':'))
            return v;
        return "\"" + v.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }
}
