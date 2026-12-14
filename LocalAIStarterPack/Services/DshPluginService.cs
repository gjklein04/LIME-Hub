using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LocalAIStarterPack.Services;

public enum DshPluginKind
{
    DshBundle,
    DshBundleWithSkill,
    NativeFastsh,
}

public sealed record StarterPluginDefinition(
    string Id,
    string PackageName,
    string DisplayName,
    string Description,
    string Category,
    DshPluginKind Kind,
    string ArchivePrefix,
    string DefaultVersion022,
    string DefaultVersion030,
    bool LocalArchiveOnly = false,
    bool PreferLocalArchive = false,
    bool IsOptional = false);

public sealed class DshPluginItemState
{
    public StarterPluginDefinition? StarterDef { get; init; }
    public string PackageName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "Plugin";
    public DshPluginKind Kind { get; set; } = DshPluginKind.DshBundle;
    public bool IsInstalled { get; set; }
    public bool IsEnabled { get; set; }
    public bool SkillInstalled { get; set; }
    public string? InstalledVersion { get; set; }
    public string? RecommendedSpec { get; set; }
    public string? LocalArchivePath { get; set; }
    public string? CompatNote { get; set; }
    public string? RequiredDshRange { get; set; }
    public bool IsHostIncompatible { get; set; }
    public string? IncompatibleReason { get; set; }
    public bool IsCustomThirdParty { get; set; }
}

public sealed class DshEnvironmentSnapshot
{
    public bool IsDshInstalled { get; set; }
    public bool IsDshRunning { get; set; }
    public string? DshExePath { get; set; }
    public string? DshCliPath { get; set; }
    public string? DshHostVersion { get; set; }
    public bool IsHost030OrNewer { get; set; }
    public string ActiveProfile { get; set; } = "desktop";
    public List<string> AvailableProfiles { get; } = [];
    public string ProfileDir { get; set; } = "";
    public bool ProfileInitialized { get; set; }
    public List<DshPluginItemState> Plugins { get; } = [];
    public int InstalledStarterCount => Plugins.Count(p => !p.IsCustomThirdParty && p.IsInstalled);
    public int TotalStarterCount => Plugins.Count(p => !p.IsCustomThirdParty);
    public int IncompatibleInstalledCount => Plugins.Count(p => p.IsInstalled && p.IsHostIncompatible);
}

public sealed class PluginHubCatalogEntry
{
    public string Slug { get; set; } = "";
    public string Author { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string Category { get; set; } = "tools";
    public string Description { get; set; } = "";
    public string NpmPackage { get; set; } = "";
    public string Repo { get; set; } = "";
    public bool Verified { get; set; }
    public int Stars { get; set; }
    public string Updated { get; set; } = "";
    public List<string> Tags { get; } = [];
    public List<string> Features { get; } = [];

    public string EffectivePackageKey => !string.IsNullOrWhiteSpace(NpmPackage) ? NpmPackage : Slug;

    public string InstallSpec => !string.IsNullOrWhiteSpace(NpmPackage)
        ? NpmPackage
        : (!string.IsNullOrWhiteSpace(Repo) ? $"github:{Repo}" : Slug);
}

public sealed class DshPluginService
{
    public const string FastshReleaseUrlX64 = "https://github.com/QwinkleTee/fastsh/releases/download/v1.4.3/fastsh-windows-x86_64.exe";
    public const string NpmOfficialRegistry = "https://registry.npmjs.org/";
    public const string DshPluginHubCatalogUrl = "https://api.dsh-plugin.org/plugins.en.json";

    private static readonly HttpClient HubHttp = CreateHubHttpClient();
    private static List<PluginHubCatalogEntry>? _memoryHubCache;
    private static DateTime _memoryHubCacheUtc = DateTime.MinValue;

    private static HttpClient CreateHubHttpClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("LIMEHub/1.0 (+Windows)");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return c;
    }

    private static string HubDiskCachePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LimeHub",
        "plugin-hub-cache.json");

    private static readonly JsonSerializerOptions JsonWriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// All 14 curated Ultimate Local AI Starter Pack DeepSeek Harness plugins &amp; accelerators.
    /// </summary>
    public static IReadOnlyList<StarterPluginDefinition> StarterCatalog { get; } =
    [
        new("archive-manager", "@michengai/dsh-archive-manager", "DSH Archive Manager",
            "Safely browse, restore, and manage archived DeepSeek Harness sessions",
            "Sessions", DshPluginKind.DshBundle, "dsh-archive-manager-", "1.8.0", "1.8.0"),

        new("auto-continue", "dsh-client-auto-continue", "DSH Auto Continue",
            "Autonomous continuation loop, boot-scan resume, and composer toggle",
            "Automation", DshPluginKind.DshBundle, "dsh-auto-continue-", "0.23.0", "0.23.0"),

        new("better-sidebar", "dsh-better-sidebar", "DSH Better Sidebar",
            "Dual workbench: file tree, Git graph, editable CodeMirror, Mermaid & task topology",
            "Workbench", DshPluginKind.DshBundle, "DSH-better-sidebar-", "0.33.0", "0.34.0"),

        new("claude-style", "dsh-claude-style", "DSH LIME Style UI (Claude Theme)",
            "LIME desktop theme (custom lime logo, green mascot & wordmark) built cleanly as one single theme plugin",
            "Theme", DshPluginKind.DshBundle, "dsh-claude-style-", "0.23.0", "0.23.0", LocalArchiveOnly: true, PreferLocalArchive: true),

        new("free-search", "dsh-free-search", "DSH Free Web Search",
            "Built-in zero-API-key multi-engine web search + clean page fetcher",
            "Web Tools", DshPluginKind.DshBundle, "dsh-free-search-", "1.0.11", "1.1.0"),

        new("dsh-ops", "dsh-ops", "DSH Ops Toolkit",
            "Operations, runtime diagnostics, and command control panel inside DeepSeek Harness",
            "Ops", DshPluginKind.DshBundle, "dsh-ops-", "0.5.7", "0.5.7", PreferLocalArchive: true),

        new("plugin-hub", "dsh-plugin", "DSH Plugin Hub",
            "In-app plugin marketplace browser under Settings → Plugin Hub",
            "Marketplace", DshPluginKind.DshBundle, "dsh-plugin-hub-", "2.4.4", "2.4.4"),

        new("dsh-pocket", "dsh-pocket", "DSH Pocket (Phone Access)",
            "Control DeepSeek Harness from your phone over LAN Wi-Fi via QR code & PIN",
            "Remote", DshPluginKind.DshBundle, "dsh-pocket-", "2.13.3", "2.13.3"),

        new("prompt-rewriter", "dsh-prompt-rewriter", "DSH Prompt Rewriter",
            "One-click whale-tail prompt enhancer in the composer with undo support",
            "Composer", DshPluginKind.DshBundle, "dsh-prompt-rewriter-", "1.11.1", "1.11.1"),

        new("dsh-rewind", "dsh-rewind-plugin", "DSH Conversation Rewind",
            "In-window conversation checkpoints with full workspace file restore",
            "Safety", DshPluginKind.DshBundle, "dsh-rewind-", "0.26.0", "0.28.0"),

        new("skills-manager", "@michengai/dsh-skills-manager", "DSH Skills Manager",
            "Discover, install, organize, and inspect agent skills from repositories & catalogs",
            "Skills", DshPluginKind.DshBundle, "dsh-skills-manager-", "1.5.11", "1.5.11"),

        new("planning-with-files", "dsh-planning-with-files", "Planning with Files (Plugin + Skill)",
            "Persistent task_plan.md / findings.md / progress.md lifecycle hooks + /pwf skill",
            "Workflow", DshPluginKind.DshBundleWithSkill, "planning-with-files-", "1.0.4", "1.0.4"),

        new("save-token", "dsh-plugin-save-token", "DSH Save Token (Speed Compressor)",
            "Reversibly compresses verbose tool outputs on every request — cuts prompt tokens & speeds up TTFT",
            "Speed", DshPluginKind.DshBundle, "dsh-plugin-save-token-", "latest", "latest"),

        new("dsh-context", "dsh-context", "DSH Context Inspector (/context)",
            "Live context dashboard & pruning insights so long sessions stay fast without bloating KV cache",
            "Speed", DshPluginKind.DshBundle, "dsh-context-", "0.92.0", "0.92.0"),

        new("lime-strata-sync", "dsh-lime-strata-sync", "LIME Strata Auto-Model Sync",
            "Automatically keeps DeepSeek Harness pointed at whichever model is currently loaded in LIME Hub's embedded Strata engine (+ /strata command)",
            "Core Bridge", DshPluginKind.DshBundle, "dsh-lime-strata-sync-", "1.0.0", "1.0.0", LocalArchiveOnly: true, PreferLocalArchive: true),

        new("comfyui-bridge", "dsh-comfyui-bridge", "DSH ComfyUI Bridge (Local Image & 3D AI)",
            "Auto-launches ComfyUI, TRELLIS.2 (4B Full PBR) + Hunyuan3D 2.1 (512^3), auto 3D plugin priority, floor-shadow cleaner & Strata Native VRAM handoff",
            "Image & 3D", DshPluginKind.DshBundle, "dsh-comfyui-bridge-", "2.3.0", "2.3.0", LocalArchiveOnly: true, PreferLocalArchive: true, IsOptional: true),

        new("fastsh", "fastsh", "Fastsh Native Accelerator (DSH + Strata)",
            "0.03 ms native Windows command runner, web distiller & MCP server for DSH and Strata",
            "Native MCP", DshPluginKind.NativeFastsh, "fastsh-", "1.4.3", "1.4.3"),
    ];

    public DshEnvironmentSnapshot ScanEnvironment(string profile = "desktop")
    {
        var snap = new DshEnvironmentSnapshot { ActiveProfile = string.IsNullOrWhiteSpace(profile) ? "desktop" : profile.Trim() };
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var dshRt = BundledRuntimeService.ResolveDshRuntime();
        if (dshRt.IsAvailable)
        {
            snap.IsDshInstalled = true;
            snap.DshExePath = dshRt.DesktopExePath ?? dshRt.CliCmdPath;
            snap.DshCliPath = dshRt.CliCmdPath;
            snap.DshHostVersion = dshRt.Version;
        }
        snap.IsDshRunning = AppInstallerService.IsProcessRunning("DeepSeek Harness");
        snap.IsHost030OrNewer = IsVersion030OrNewer(snap.DshHostVersion);

        // Scan available profiles
        var profilesRoot = Path.Combine(userProfile, ".dsh", "profiles");
        var foundProfiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "desktop", "web" };
        if (Directory.Exists(profilesRoot))
        {
            try
            {
                foreach (var dir in Directory.GetDirectories(profilesRoot))
                {
                    var name = Path.GetFileName(dir);
                    if (name.Equals("node_modules", StringComparison.OrdinalIgnoreCase) ||
                        name.StartsWith('.') ||
                        DshHostService.IsInternalEmbeddedProfile(name))
                        continue;
                    if (File.Exists(Path.Combine(dir, "package.json")))
                        foundProfiles.Add(name);
                }
            }
            catch { /* Ignore */ }
        }
        snap.AvailableProfiles.AddRange(foundProfiles.OrderBy(p => p.Equals("desktop", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(p => p, StringComparer.OrdinalIgnoreCase));

        snap.ProfileDir = Path.Combine(profilesRoot, snap.ActiveProfile);
        var pkgJsonPath = Path.Combine(snap.ProfileDir, "package.json");
        snap.ProfileInitialized = File.Exists(pkgJsonPath);

        // Read installed dependencies & enabled bundles
        var installedDeps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var enabledBundles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (snap.ProfileInitialized)
        {
            try
            {
                var root = JsonNode.Parse(File.ReadAllText(pkgJsonPath, Encoding.UTF8))?.AsObject();
                if (root?["dependencies"] is JsonObject deps)
                {
                    foreach (var kv in deps)
                    {
                        string ver = ReadActualInstalledVersion(snap.ProfileDir, kv.Key) ?? kv.Value?.GetValue<string>() ?? "";
                        installedDeps[kv.Key] = ver;
                    }
                }
                if (root?["dsh"]?["profile"]?["bundles"] is JsonArray bundles)
                {
                    foreach (var b in bundles)
                    {
                        var bn = b?.GetValue<string>();
                        if (!string.IsNullOrWhiteSpace(bn))
                            enabledBundles.Add(bn);
                    }
                }
            }
            catch { /* Ignore malformed package.json */ }
        }

        // Scan bundled archives in Starter Pack locations
        var localArchives = DiscoverLocalArchives();

        // Check skill & fastsh state
        var skillPath = Path.Combine(userProfile, ".agents", "skills", "planning-with-files", "SKILL.md");
        bool pwfSkillInstalled = File.Exists(skillPath);

        var fastshExe = Path.Combine(localAppData, "fastsh", "fastsh.exe");
        bool fastshExeExists = File.Exists(fastshExe);
        bool fastshWired = fastshExeExists && File.Exists(Path.Combine(snap.ProfileDir, "fastsh-guard.mjs"));

        var seenPackages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Build Starter Pack entries
        foreach (var def in StarterCatalog)
        {
            seenPackages.Add(def.PackageName);
            string? archivePath = localArchives.FirstOrDefault(f =>
                Path.GetFileName(f).StartsWith(def.ArchivePrefix, StringComparison.OrdinalIgnoreCase));

            string targetVer = snap.IsHost030OrNewer ? def.DefaultVersion030 : def.DefaultVersion022;
            string? compatNote = null;
            if (!snap.IsHost030OrNewer && def.DefaultVersion022 != def.DefaultVersion030 && archivePath is not null)
                compatNote = $"Auto-matched v{targetVer} for DSH {snap.DshHostVersion ?? "0.2.x"}";

            if (def.Kind == DshPluginKind.NativeFastsh)
            {
                snap.Plugins.Add(new DshPluginItemState
                {
                    StarterDef = def,
                    PackageName = def.PackageName,
                    DisplayName = def.DisplayName,
                    Description = def.Description,
                    Category = def.Category,
                    Kind = def.Kind,
                    IsInstalled = fastshExeExists,
                    IsEnabled = fastshWired,
                    InstalledVersion = fastshExeExists ? "1.4.3" : null,
                    RecommendedSpec = "v1.4.3",
                    LocalArchivePath = archivePath,
                    CompatNote = fastshWired ? "Wired to DSH + Strata" : (fastshExeExists ? "Binary installed" : null),
                });
                continue;
            }

            bool isInst = installedDeps.TryGetValue(def.PackageName, out var instVer);
            bool isEn = isInst && enabledBundles.Contains(def.PackageName);
            string? reqRange = isInst ? ReadPluginDshRange(snap.ProfileDir, def.PackageName) : null;
            bool incompat = isInst && !string.IsNullOrWhiteSpace(reqRange) && !string.IsNullOrWhiteSpace(snap.DshHostVersion) &&
                            !SatisfiesSemverRange(snap.DshHostVersion, reqRange);

            snap.Plugins.Add(new DshPluginItemState
            {
                StarterDef = def,
                PackageName = def.PackageName,
                DisplayName = def.DisplayName,
                Description = def.Description,
                Category = def.Category,
                Kind = def.Kind,
                IsInstalled = isInst,
                IsEnabled = isEn,
                SkillInstalled = def.Kind == DshPluginKind.DshBundleWithSkill && pwfSkillInstalled,
                InstalledVersion = isInst ? instVer : null,
                RecommendedSpec = def.LocalArchiveOnly ? (archivePath ?? $"{def.PackageName}@{targetVer}") : $"{def.PackageName}@{targetVer}",
                LocalArchivePath = archivePath,
                CompatNote = compatNote,
                RequiredDshRange = reqRange,
                IsHostIncompatible = incompat,
                IncompatibleReason = incompat
                    ? $"Requires DSH {reqRange} (installed: v{snap.DshHostVersion}) — update plugin or downgrade DSH"
                    : null,
            });
        }

        // Also surface any extra third-party plugins installed in this profile
        foreach (var kv in installedDeps)
        {
            if (seenPackages.Contains(kv.Key)) continue;
            if (kv.Key.StartsWith("@deepseek-ai/", StringComparison.OrdinalIgnoreCase)) continue;

            string? reqRange = ReadPluginDshRange(snap.ProfileDir, kv.Key);
            bool incompat = !string.IsNullOrWhiteSpace(reqRange) && !string.IsNullOrWhiteSpace(snap.DshHostVersion) &&
                            !SatisfiesSemverRange(snap.DshHostVersion, reqRange);

            snap.Plugins.Add(new DshPluginItemState
            {
                PackageName = kv.Key,
                DisplayName = kv.Key,
                Description = "Custom installed DeepSeek Harness plugin",
                Category = "Custom",
                Kind = DshPluginKind.DshBundle,
                IsInstalled = true,
                IsEnabled = enabledBundles.Contains(kv.Key),
                InstalledVersion = kv.Value,
                RequiredDshRange = reqRange,
                IsHostIncompatible = incompat,
                IncompatibleReason = incompat
                    ? $"Requires DSH {reqRange} (installed: v{snap.DshHostVersion}) — update plugin or downgrade DSH"
                    : null,
                IsCustomThirdParty = true,
            });
        }

        return snap;
    }

    /// <summary>
    /// Checks all installed plugins in the snapshot against a target DeepSeek Harness host version
    /// (used both to flag current incompatibilities and to warn BEFORE upgrading/switching DSH!).
    /// </summary>
    public static List<(DshPluginItemState Plugin, string RequiredRange)> FindIncompatiblePluginsForDshVersion(
        DshEnvironmentSnapshot snap,
        string? targetDshVersion)
    {
        var list = new List<(DshPluginItemState, string)>();
        if (string.IsNullOrWhiteSpace(targetDshVersion)) return list;

        foreach (var pl in snap.Plugins)
        {
            if (!pl.IsInstalled || pl.Kind == DshPluginKind.NativeFastsh) continue;
            if (string.IsNullOrWhiteSpace(pl.RequiredDshRange)) continue;
            if (!SatisfiesSemverRange(targetDshVersion, pl.RequiredDshRange))
                list.Add((pl, pl.RequiredDshRange));
        }
        return list;
    }

    private static string? ReadPluginDshRange(string profileDir, string packageName)
    {
        try
        {
            var pkgJson = Path.Combine(profileDir, "node_modules", packageName.Replace('/', Path.DirectorySeparatorChar), "package.json");
            if (!File.Exists(pkgJson)) return null;
            var root = JsonNode.Parse(File.ReadAllText(pkgJson, Encoding.UTF8))?.AsObject();
            if (root is null) return null;

            string? engDsh = root["engines"]?["dsh"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(engDsh)) return engDsh.Trim();

            if (root["peerDependencies"] is JsonObject peers)
            {
                foreach (var kv in peers)
                {
                    if (kv.Key.StartsWith("@deepseek-ai/dsh-", StringComparison.OrdinalIgnoreCase))
                    {
                        var val = kv.Value?.GetValue<string>()?.Trim();
                        if (!string.IsNullOrWhiteSpace(val) && val != "*")
                            return val;
                    }
                }
            }
        }
        catch { }
        return null;
    }

    private readonly record struct SemVer(int Major, int Minor, int Patch, string Pre) : IComparable<SemVer>
    {
        public int CompareTo(SemVer other)
        {
            int c = Major.CompareTo(other.Major);
            if (c != 0) return c;
            c = Minor.CompareTo(other.Minor);
            if (c != 0) return c;
            c = Patch.CompareTo(other.Patch);
            if (c != 0) return c;

            bool aPre = !string.IsNullOrEmpty(Pre);
            bool bPre = !string.IsNullOrEmpty(other.Pre);
            if (!aPre && !bPre) return 0;
            if (!aPre) return 1;  // release > prerelease
            if (!bPre) return -1;

            var ap = Pre.Split('.');
            var bp = other.Pre.Split('.');
            int len = Math.Max(ap.Length, bp.Length);
            for (int i = 0; i < len; i++)
            {
                if (i >= ap.Length) return -1;
                if (i >= bp.Length) return 1;
                bool ai = int.TryParse(ap[i], out int an);
                bool bi = int.TryParse(bp[i], out int bn);
                if (ai && bi) { if (an != bn) return an.CompareTo(bn); }
                else
                {
                    int sc = string.Compare(ap[i], bp[i], StringComparison.OrdinalIgnoreCase);
                    if (sc != 0) return sc;
                }
            }
            return 0;
        }
    }

    private static bool TryParseSemVer(string? raw, out SemVer ver)
    {
        ver = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var m = Regex.Match(raw.Trim().TrimStart('v', 'V'), @"^(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:-([0-9A-Za-z.-]+))?");
        if (!m.Success) return false;
        int maj = int.Parse(m.Groups[1].Value);
        int min = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0;
        int pat = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
        string pre = m.Groups[4].Success ? m.Groups[4].Value : "";
        ver = new SemVer(maj, min, pat, pre);
        return true;
    }

    /// <summary>
    /// Evaluates npm-style semver ranges used in DSH plugin package.json (e.g. ">=0.2.2-rc.3 <0.3.0", "^0.2.0-rc.2 || ^0.1.5").
    /// </summary>
    public static bool SatisfiesSemverRange(string? hostVersion, string? rangeExpr)
    {
        if (string.IsNullOrWhiteSpace(rangeExpr) || rangeExpr.Trim() == "*") return true;
        if (!TryParseSemVer(hostVersion, out var host)) return true;

        var orClauses = rangeExpr.Split("||", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (orClauses.Length == 0) return true;

        foreach (var clause in orClauses)
        {
            var tokens = clause.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            bool allMatch = true;
            foreach (var rawTok in tokens)
            {
                string tok = rawTok.Trim();
                if (tok == "*" || tok.Equals("x", StringComparison.OrdinalIgnoreCase)) continue;

                if (tok.StartsWith(">="))
                {
                    if (TryParseSemVer(tok[2..], out var b) && host.CompareTo(b) < 0) { allMatch = false; break; }
                }
                else if (tok.StartsWith("<="))
                {
                    if (TryParseSemVer(tok[2..], out var b) && host.CompareTo(b) > 0) { allMatch = false; break; }
                }
                else if (tok.StartsWith(">"))
                {
                    if (TryParseSemVer(tok[1..], out var b) && host.CompareTo(b) <= 0) { allMatch = false; break; }
                }
                else if (tok.StartsWith("<"))
                {
                    if (TryParseSemVer(tok[1..], out var b))
                    {
                        // In npm semver, `<0.3.0` also excludes `0.3.0-rc.1` (treat release upper bound as `<0.3.0-0`)
                        var upper = string.IsNullOrEmpty(b.Pre) ? b with { Pre = "0" } : b;
                        if (host.CompareTo(upper) >= 0) { allMatch = false; break; }
                    }
                }
                else if (tok.StartsWith("^"))
                {
                    if (TryParseSemVer(tok[1..], out var b))
                    {
                        if (host.CompareTo(b) < 0) { allMatch = false; break; }
                        var upper = b.Major > 0
                            ? new SemVer(b.Major + 1, 0, 0, "0")
                            : (b.Minor > 0 ? new SemVer(0, b.Minor + 1, 0, "0") : new SemVer(0, 0, b.Patch + 1, "0"));
                        if (host.CompareTo(upper) >= 0) { allMatch = false; break; }
                    }
                }
                else if (tok.StartsWith("~"))
                {
                    if (TryParseSemVer(tok[1..], out var b))
                    {
                        if (host.CompareTo(b) < 0) { allMatch = false; break; }
                        var upper = new SemVer(b.Major, b.Minor + 1, 0, "0");
                        if (host.CompareTo(upper) >= 0) { allMatch = false; break; }
                    }
                }
                else
                {
                    string stripped = tok.TrimStart('=');
                    if (TryParseSemVer(stripped, out var b) && host.CompareTo(b) != 0) { allMatch = false; break; }
                }
            }

            if (allMatch) return true;
        }

        return false;
    }

    /// <summary>
    /// Installs a Starter Pack plugin (or updates it) cleanly using host-aware version matching or local archive packing.
    /// </summary>
    public async Task<OperationResult> InstallStarterPluginAsync(
        DshPluginItemState item,
        DshEnvironmentSnapshot snap,
        string installSourceMode = "smart",
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (item.Kind == DshPluginKind.NativeFastsh)
            return await InstallFastshAsync(onLog, ct);

        if (!snap.IsDshInstalled || string.IsNullOrEmpty(snap.DshCliPath))
            return new OperationResult(false, "DeepSeek Harness Desktop is not installed yet. Install it from the Setup tab first.");

        EnsureProfileInitialized(snap, onLog);

        // Close DeepSeek Harness cleanly if modifying desktop profile
        if (snap.ActiveProfile.Equals("desktop", StringComparison.OrdinalIgnoreCase) && AppInstallerService.IsProcessRunning("DeepSeek Harness"))
        {
            onLog?.Invoke("[DSH] Closing DeepSeek Harness Desktop cleanly before modifying desktop profile...");
            AppInstallerService.CloseProcessesQuietly("DeepSeek Harness");
            await Task.Delay(500, ct);
        }

        var def = item.StarterDef;
        string? installSpec = null;

        if (def is not null)
        {
            string targetVer = snap.IsHost030OrNewer ? def.DefaultVersion030 : def.DefaultVersion022;
            bool localCompatible = item.LocalArchivePath is not null &&
                                   (snap.IsHost030OrNewer || def.DefaultVersion022 == def.DefaultVersion030);

            bool useLocal = def.LocalArchiveOnly ||
                            (installSourceMode == "local" && localCompatible) ||
                            (installSourceMode == "smart" && def.PreferLocalArchive && localCompatible);

            if (useLocal && !string.IsNullOrEmpty(item.LocalArchivePath) && File.Exists(item.LocalArchivePath))
            {
                var prepared = PrepareLocalArchiveForPnpm(item.LocalArchivePath, def.PackageName, onLog);
                if (!prepared.Success) return prepared;
                installSpec = prepared.Message; // Permanent .tgz path in ~/.dsh/local-plugins/
            }
            else if (def.LocalArchiveOnly)
            {
                return new OperationResult(false, $"Embedded archive for {def.DisplayName} could not be found.");
            }
            else
            {
                installSpec = $"{def.PackageName}@{targetVer}";
            }

            // If planning-with-files, also install the global SKILL.md into ~/.agents/skills/planning-with-files
            if (def.Kind == DshPluginKind.DshBundleWithSkill)
            {
                ExtractPlanningWithFilesSkill(item.LocalArchivePath, onLog);
            }
        }
        else
        {
            installSpec = item.PackageName;
        }

        var res = await RunDshPluginCommandAsync(snap, ["add", installSpec!, $"--registry={NpmOfficialRegistry}"], onLog, ct);
        if (res.Success)
        {
            EnsureBundleEnabledInManifest(snap.ProfileDir, item.PackageName, enabled: true);
            EnforceEnglishAndCleanNonEnglishFiles(snap.ProfileDir, onLog);
            return new OperationResult(true, $"Installed & enabled {item.DisplayName}.");
        }

        return res;
    }

    /// <summary>
    /// Updates an already-installed DeepSeek Harness plugin to its latest version from the npm registry
    /// (or GitHub/local archive for archive-only plugins), preserving English-only cleanup.
    /// </summary>
    public async Task<OperationResult> UpdatePluginAsync(
        DshPluginItemState item,
        DshEnvironmentSnapshot snap,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (item.Kind == DshPluginKind.NativeFastsh)
            return await InstallFastshAsync(onLog, ct);

        if (!NetworkGuard.AllowNetwork($"Update {item.DisplayName}", out string offlineReason))
            return new OperationResult(false, offlineReason);

        if (!snap.IsDshInstalled || string.IsNullOrEmpty(snap.DshCliPath))
            return new OperationResult(false, "DeepSeek Harness Desktop is not installed yet.");

        EnsureProfileInitialized(snap, onLog);

        if (snap.ActiveProfile.Equals("desktop", StringComparison.OrdinalIgnoreCase) && AppInstallerService.IsProcessRunning("DeepSeek Harness"))
        {
            onLog?.Invoke("[DSH] Closing DeepSeek Harness Desktop cleanly before updating plugin...");
            AppInstallerService.CloseProcessesQuietly("DeepSeek Harness");
            await Task.Delay(500, ct);
        }

        string spec;
        if (item.PackageName.Equals("dsh-claude-style", StringComparison.OrdinalIgnoreCase)
            || item.PackageName.Equals("dsh-comfyui-bridge", StringComparison.OrdinalIgnoreCase)
            || item.PackageName.Equals("dsh-lime-strata-sync", StringComparison.OrdinalIgnoreCase))
        {
            string prefix = item.StarterDef?.ArchivePrefix ?? (item.PackageName + "-");
            var localZip = item.LocalArchivePath ?? DiscoverLocalArchives().FirstOrDefault(f =>
                Path.GetFileName(f).StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrEmpty(localZip) || !File.Exists(localZip))
                return new OperationResult(false, $"Embedded archive for {item.DisplayName} not found.");
            var prepared = PrepareLocalArchiveForPnpm(localZip, item.PackageName, onLog);
            if (!prepared.Success) return prepared;
            spec = prepared.Message;
        }
        else
        {
            spec = $"{item.PackageName}@latest";
        }

        onLog?.Invoke($"[DSH] Updating {item.DisplayName} ({spec})...");
        var res = await RunDshPluginCommandAsync(snap, ["add", spec, $"--registry={NpmOfficialRegistry}"], onLog, ct);
        if (res.Success)
        {
            EnsureBundleEnabledInManifest(snap.ProfileDir, item.PackageName, enabled: item.IsEnabled);
            EnforceEnglishAndCleanNonEnglishFiles(snap.ProfileDir, onLog);
            return new OperationResult(true, $"Updated {item.DisplayName} to latest.");
        }

        return res;
    }

    /// <summary>
    /// Injects ANY custom plugin into DeepSeek Harness: npm package name, scoped @org/pkg@ver,
    /// github:owner/repo, local .tgz archive, local .zip archive, or unpacked folder!
    /// </summary>
    public async Task<OperationResult> InjectCustomPluginAsync(
        string inputSpecOrPath,
        DshEnvironmentSnapshot snap,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        string raw = inputSpecOrPath.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(raw))
            return new OperationResult(false, "Enter an npm package name or select a .zip / .tgz plugin archive.");

        if (!snap.IsDshInstalled || string.IsNullOrEmpty(snap.DshCliPath))
            return new OperationResult(false, "DeepSeek Harness Desktop is not installed yet.");

        EnsureProfileInitialized(snap, onLog);

        if (snap.ActiveProfile.Equals("desktop", StringComparison.OrdinalIgnoreCase) && AppInstallerService.IsProcessRunning("DeepSeek Harness"))
        {
            onLog?.Invoke("[DSH] Closing DeepSeek Harness Desktop before injecting custom plugin...");
            AppInstallerService.CloseProcessesQuietly("DeepSeek Harness");
            await Task.Delay(500, ct);
        }

        string finalSpec = raw;
        string? detectedPkgName = null;

        // Handle local file (.zip / .tgz) or directory
        if (File.Exists(raw))
        {
            string ext = Path.GetExtension(raw).ToLowerInvariant();
            if (ext == ".zip" || ext == ".tgz" || raw.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase))
            {
                var (ok, tgzPath, pkgName, err) = PrepareAnyArchiveForPnpm(raw, onLog);
                if (!ok || string.IsNullOrEmpty(tgzPath))
                    return new OperationResult(false, err ?? "Could not prepare plugin archive.");
                finalSpec = tgzPath;
                detectedPkgName = pkgName;
            }
            else
            {
                return new OperationResult(false, $"Unsupported file type '{ext}'. Select a .zip or .tgz DSH plugin archive.");
            }
        }
        else if (Directory.Exists(raw))
        {
            var pkgFile = Path.Combine(raw, "package.json");
            if (!File.Exists(pkgFile))
                return new OperationResult(false, "Selected folder does not contain a package.json.");

            var (ok, tgzPath, pkgName, err) = PackDirectoryToPermanentTgz(raw, onLog);
            if (!ok || string.IsNullOrEmpty(tgzPath))
                return new OperationResult(false, err ?? "Could not pack plugin folder.");
            finalSpec = tgzPath;
            detectedPkgName = pkgName;
        }

        var res = await RunDshPluginCommandAsync(snap, ["add", finalSpec, $"--registry={NpmOfficialRegistry}"], onLog, ct);
        if (res.Success)
        {
            if (!string.IsNullOrWhiteSpace(detectedPkgName))
                EnsureBundleEnabledInManifest(snap.ProfileDir, detectedPkgName, enabled: true);
            EnforceEnglishAndCleanNonEnglishFiles(snap.ProfileDir, onLog);
            return new OperationResult(true, $"Injected {detectedPkgName ?? raw} into DeepSeek Harness.");
        }

        return res;
    }

    /// <summary>
    /// Fetches and parses the live community DSH Plugin Hub catalog (api.dsh-plugin.org, ~7,900+ plugins),
    /// using an in-memory + 15-minute disk cache so browsing &amp; searching stays instant.
    /// </summary>
    public async Task<(bool Success, List<PluginHubCatalogEntry> Entries, string? Error)> FetchPluginHubCatalogAsync(
        bool forceRefresh = false,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (!forceRefresh && _memoryHubCache is { Count: > 0 } && (DateTime.UtcNow - _memoryHubCacheUtc) < TimeSpan.FromMinutes(15))
            return (true, _memoryHubCache, null);

        try
        {
            string? json = null;
            var cachePath = HubDiskCachePath;

            if (!forceRefresh && File.Exists(cachePath))
            {
                var age = DateTime.UtcNow - File.GetLastWriteTimeUtc(cachePath);
                if (age < TimeSpan.FromMinutes(15))
                {
                    json = await File.ReadAllTextAsync(cachePath, Encoding.UTF8, ct);
                    onLog?.Invoke($"[Plugin Hub] Loaded cached catalog ({age.TotalMinutes:0.0} min old).");
                }
            }

            if (string.IsNullOrEmpty(json))
            {
                onLog?.Invoke($"[Plugin Hub] Fetching live DSH Plugin Hub catalog from {DshPluginHubCatalogUrl}...");
                json = await HubHttp.GetStringAsync(cachePath.Length > 0 ? DshPluginHubCatalogUrl : DshPluginHubCatalogUrl, ct);
                try
                {
                    var dir = Path.GetDirectoryName(cachePath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    await File.WriteAllTextAsync(cachePath, json, new UTF8Encoding(false), ct);
                }
                catch { /* Best-effort cache write */ }
            }

            var parsed = await Task.Run(() => ParseHubCatalogJson(json), ct);
            _memoryHubCache = parsed;
            _memoryHubCacheUtc = DateTime.UtcNow;
            onLog?.Invoke($"[Plugin Hub] Indexed {parsed.Count:N0} DeepSeek Harness plugins.");
            return (true, parsed, null);
        }
        catch (Exception ex)
        {
            // Fallback to stale disk cache if offline
            try
            {
                if (File.Exists(HubDiskCachePath))
                {
                    var staleJson = await File.ReadAllTextAsync(HubDiskCachePath, Encoding.UTF8, ct);
                    var staleParsed = ParseHubCatalogJson(staleJson);
                    if (staleParsed.Count > 0)
                    {
                        _memoryHubCache = staleParsed;
                        return (true, staleParsed, $"Offline mode (cached catalog): {ex.Message}");
                    }
                }
            }
            catch { /* Ignore */ }

            return (false, [], $"Could not reach DSH Plugin Hub: {ex.Message}");
        }
    }

    private static readonly Regex NonEnglishScriptRegex = new(
        @"[\u4e00-\u9fff\u3040-\u30ff\uac00-\ud7af\u0400-\u04ff]",
        RegexOptions.Compiled);

    public static List<PluginHubCatalogEntry> FilterPluginHub(
        List<PluginHubCatalogEntry> allEntries,
        string searchQuery,
        string category = "all",
        bool verifiedOnly = false,
        bool englishOnly = true,
        int maxResults = 60)
    {
        IEnumerable<PluginHubCatalogEntry> q = allEntries;

        if (englishOnly)
        {
            q = q.Where(e =>
                !NonEnglishScriptRegex.IsMatch(e.Name) &&
                !NonEnglishScriptRegex.IsMatch(e.Description) &&
                !e.Slug.Contains("chinese", StringComparison.OrdinalIgnoreCase) &&
                !e.Name.Contains("chinese", StringComparison.OrdinalIgnoreCase));
        }

        if (verifiedOnly)
            q = q.Where(e => e.Verified);

        if (!string.IsNullOrWhiteSpace(category) && !category.Equals("all", StringComparison.OrdinalIgnoreCase))
            q = q.Where(e => e.Category.Equals(category, StringComparison.OrdinalIgnoreCase));

        string needle = searchQuery.Trim();
        if (!string.IsNullOrWhiteSpace(needle))
        {
            var terms = needle.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            q = q.Where(e => terms.All(t =>
                e.Name.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                e.Slug.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                e.NpmPackage.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                e.Author.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                e.Description.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                e.Category.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                e.Tags.Any(tag => tag.Contains(t, StringComparison.OrdinalIgnoreCase))));
        }

        return q.Take(maxResults).ToList();
    }

    public async Task<OperationResult> InstallHubPluginAsync(
        PluginHubCatalogEntry entry,
        DshEnvironmentSnapshot snap,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (!snap.IsDshInstalled || string.IsNullOrEmpty(snap.DshCliPath))
            return new OperationResult(false, "DeepSeek Harness Desktop is not installed yet. Install it from the Setup tab first.");

        EnsureProfileInitialized(snap, onLog);

        if (snap.ActiveProfile.Equals("desktop", StringComparison.OrdinalIgnoreCase) && AppInstallerService.IsProcessRunning("DeepSeek Harness"))
        {
            onLog?.Invoke("[Plugin Hub] Closing DeepSeek Harness Desktop before installing Hub plugin...");
            AppInstallerService.CloseProcessesQuietly("DeepSeek Harness");
            await Task.Delay(500, ct);
        }

        string spec = entry.InstallSpec;
        onLog?.Invoke($"[Plugin Hub] Installing {entry.Name} ({spec}) into '{snap.ActiveProfile}'...");
        var res = await RunDshPluginCommandAsync(snap, ["add", spec, $"--registry={NpmOfficialRegistry}"], onLog, ct);

        // If npm install failed and we have a GitHub repo fallback, try github:owner/repo automatically
        if (!res.Success && !string.IsNullOrWhiteSpace(entry.Repo) && !spec.StartsWith("github:", StringComparison.OrdinalIgnoreCase))
        {
            string ghSpec = $"github:{entry.Repo}";
            onLog?.Invoke($"[Plugin Hub] npm fallback → trying {ghSpec}...");
            res = await RunDshPluginCommandAsync(snap, ["add", ghSpec, $"--registry={NpmOfficialRegistry}"], onLog, ct);
        }

        if (res.Success)
        {
            if (!string.IsNullOrWhiteSpace(entry.NpmPackage))
                EnsureBundleEnabledInManifest(snap.ProfileDir, entry.NpmPackage, enabled: true);
            EnforceEnglishAndCleanNonEnglishFiles(snap.ProfileDir, onLog);
            return new OperationResult(true, $"Installed '{entry.Name}' from DSH Plugin Hub!");
        }

        return res;
    }

    /// <summary>
    /// <summary>
    /// Converts installed third-party DSH plugins to English-only (on English PCs) or English + the machine/selected
    /// language (on non-English PCs), stripping unused locale packs/docs to save space and patching hardcoded Chinese
    /// defaults to match the user's machine language. Never modifies @deepseek-ai/* core host runtime packages.
    /// </summary>
    public static (int FilesRemoved, long BytesFreed, int DefaultsPatched) EnforceEnglishAndCleanNonEnglishFiles(
        string profileDir,
        Action<string>? onLog = null)
    {
        int removed = 0;
        long bytesFreed = 0;
        int patched = 0;

        string activeLang = LocalizationService.ActiveLanguageCode;
        if (string.IsNullOrWhiteSpace(activeLang)) activeLang = "en";
        activeLang = activeLang.Trim().ToLowerInvariant();
        bool keepExtraLang = !activeLang.Equals("en", StringComparison.OrdinalIgnoreCase);

        bool ShouldKeepLocaleToken(string fileNameOrPath)
        {
            var fn = Path.GetFileName(fileNameOrPath);
            if (fn.StartsWith("en", StringComparison.OrdinalIgnoreCase)) return true;
            if (keepExtraLang && fn.StartsWith(activeLang, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        var nodeModules = Path.Combine(profileDir, "node_modules");
        if (!Directory.Exists(nodeModules))
            return (0, 0, 0);

        var nonEnglishLangFilePattern = new Regex(
            @"(?:^|[._\-])(zh|zh[-_]cn|zh[-_]tw|zh[-_]hk|zh[-_]mo|zh[-_]hans|zh[-_]hant|ja|ja[-_]jp|ko|ko[-_]kr|ru|ru[-_]ru|fr|fr[-_]fr|de|de[-_]de|es|es[-_]es|pt|pt[-_]br|it|nl|pl|tr|vi|ar|hi|id|th|uk|cs|sv|fi|hu|ro|nb|nn|be|bg|ca|el|he|hr|sr|sk|sl)(?:[._\-]|\.(json|md|png|svg|webp|jpg|jpeg|ts|txt)$)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        var safeDocOrAssetExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".md", ".png", ".svg", ".webp", ".jpg", ".jpeg", ".ts", ".txt",
        };

        try
        {
            foreach (var file in Directory.EnumerateFiles(nodeModules, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(nodeModules, file).Replace('\\', '/');
                if (rel.StartsWith("@deepseek-ai/", StringComparison.OrdinalIgnoreCase))
                    continue;

                var fileName = Path.GetFileName(file);
                var ext = Path.GetExtension(file);
                var parentDirName = Path.GetFileName(Path.GetDirectoryName(file) ?? "");

                // Case 1: Locale JSON files inside locale/ or locales/ folders — keep English (+ active machine language) only
                if ((parentDirName.Equals("locale", StringComparison.OrdinalIgnoreCase) ||
                     parentDirName.Equals("locales", StringComparison.OrdinalIgnoreCase)) &&
                    ext.Equals(".json", StringComparison.OrdinalIgnoreCase))
                {
                    if (!ShouldKeepLocaleToken(fileName))
                    {
                        TryDeleteFile(file, ref removed, ref bytesFreed);
                    }
                    continue;
                }

                // Case 2: Non-matching READMEs, changelogs, screenshots, banners, SVGs, and TS locale sources
                if (safeDocOrAssetExts.Contains(ext) && nonEnglishLangFilePattern.IsMatch(fileName))
                {
                    var m = Regex.Match(
                        fileName,
                        @"(?:[._\-](zh|zh[-_]cn|zh[-_]tw|zh[-_]hk|zh[-_]mo|ja|ko|ru|fr|de|es|pt|cn)|locales[-_](?!en)([a-z]{2})(?:[-_][a-z]{2})?)\.(md|png|svg|webp|jpg|jpeg|ts|txt)$",
                        RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        string langTag = (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).ToLowerInvariant();
                        bool matchesActive = keepExtraLang && (langTag.StartsWith(activeLang, StringComparison.OrdinalIgnoreCase) || (activeLang == "zh" && langTag == "cn"));
                        if (!matchesActive)
                        {
                            TryDeleteFile(file, ref removed, ref bytesFreed);
                        }
                    }
                }
            }

            // Strip removed locale paths from any dsh-plugin.json manifests so DSH never logs missing-file warnings
            foreach (var manifest in Directory.EnumerateFiles(nodeModules, "dsh-plugin.json", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(nodeModules, manifest).Replace('\\', '/');
                if (rel.StartsWith("@deepseek-ai/", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var text = File.ReadAllText(manifest, Encoding.UTF8);
                    var root = JsonNode.Parse(text)?.AsObject();
                    if (root is null) continue;
                    bool changed = PruneNonEnglishLocalesInJson(root, activeLang);
                    if (changed)
                    {
                        File.WriteAllText(manifest, root.ToJsonString(JsonWriteOptions) + "\n", new UTF8Encoding(false));
                        patched++;
                    }
                }
                catch { /* Ignore unreadable manifest */ }
            }

            // Enforce machine-language defaults (English on EN machines) on plugins known to hardcode zh / zh-CN
            patched += PatchPluginEnglishDefaults(nodeModules, activeLang);

            if (removed > 0 || patched > 0)
            {
                double mb = bytesFreed / (1024.0 * 1024.0);
                string keptDesc = keepExtraLang ? $"English + {activeLang.ToUpperInvariant()}" : "English-only";
                onLog?.Invoke($"[Plugin Language] Kept {keptDesc}: removed {removed} unused locale file(s) ({mb:0.2} MB freed) and updated {patched} default(s).");
            }
        }
        catch (Exception ex)
        {
            onLog?.Invoke($"[Plugin Language] Warning: {ex.Message}");
        }

        return (removed, bytesFreed, patched);
    }

    private static bool PruneNonEnglishLocalesInJson(JsonNode node, string activeLang)
    {
        bool keepExtra = !string.IsNullOrWhiteSpace(activeLang) && !activeLang.Equals("en", StringComparison.OrdinalIgnoreCase);
        bool changed = false;
        if (node is JsonObject obj)
        {
            foreach (var kv in obj.ToList())
            {
                if (kv.Key.Equals("locales", StringComparison.OrdinalIgnoreCase) && kv.Value is JsonArray arr)
                {
                    for (int i = arr.Count - 1; i >= 0; i--)
                    {
                        string val = arr[i]?.GetValue<string>() ?? "";
                        string fn = Path.GetFileName(val);
                        bool keep = fn.StartsWith("en", StringComparison.OrdinalIgnoreCase)
                            || (keepExtra && fn.StartsWith(activeLang, StringComparison.OrdinalIgnoreCase));
                        if (!string.IsNullOrEmpty(val) && !keep)
                        {
                            arr.RemoveAt(i);
                            changed = true;
                        }
                    }
                }
                else if (kv.Value is not null)
                {
                    if (PruneNonEnglishLocalesInJson(kv.Value, activeLang)) changed = true;
                }
            }
        }
        else if (node is JsonArray list)
        {
            foreach (var item in list)
            {
                if (item is not null && PruneNonEnglishLocalesInJson(item, activeLang)) changed = true;
            }
        }
        return changed;
    }

    private static int PatchPluginEnglishDefaults(string nodeModules, string activeLang)
    {
        // On Chinese OS/language keep native zh-CN defaults; on English and all other locales match the machine language
        if (activeLang.Equals("zh", StringComparison.OrdinalIgnoreCase))
            return 0;

        string targetLang = string.IsNullOrWhiteSpace(activeLang) ? "en" : activeLang.ToLowerInvariant();
        string targetMarket = targetLang switch
        {
            "es" => "es-ES",
            "fr" => "fr-FR",
            "de" => "de-DE",
            "pt" => "pt-BR",
            "ja" => "ja-JP",
            "ko" => "ko-KR",
            "ru" => "ru-RU",
            _ => "en-US",
        };
        string acceptHeader = targetLang == "en"
            ? "en-US,en;q=0.9"
            : $"{targetMarket},{targetLang};q=0.9,en;q=0.8";

        int patched = 0;

        void PatchText(string relPath, params (string OldVal, string NewVal)[] replacements)
        {
            var full = Path.Combine(nodeModules, relPath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) return;
            try
            {
                string src = File.ReadAllText(full, Encoding.UTF8);
                string next = src;
                foreach (var (o, n) in replacements)
                    next = next.Replace(o, n, StringComparison.Ordinal);
                if (!string.Equals(src, next, StringComparison.Ordinal))
                {
                    File.WriteAllText(full, next, new UTF8Encoding(false));
                    patched++;
                }
            }
            catch { /* Ignore locked file */ }
        }

        PatchText("dsh-free-search/lib/index.js",
            ("lang: z.string().default(\"zh\").volatile()", $"lang: z.string().default(\"{targetLang}\").volatile()"),
            ("bingMarket: z.string().default(\"zh-CN\").volatile()", $"bingMarket: z.string().default(\"{targetMarket}\").volatile()"));
        PatchText("dsh-free-search/lib/client.js",
            ("useState(\"zh-CN\")", $"useState(\"{targetMarket}\")"),
            ("v.bingMarket === undefined ? \"zh-CN\"", $"v.bingMarket === undefined ? \"{targetMarket}\""));
        PatchText("dsh-free-search/lib/mcp_server.js",
            ("env(\"MCP_LANG\", \"zh\")", $"env(\"MCP_LANG\", \"{targetLang}\")"));
        PatchText("dsh-free-search/lib/engines/shared.js",
            ("export const ACCEPT_LANG = \"zh-CN,zh;q=0.9,en;q=0.8\";", $"export const ACCEPT_LANG = \"{acceptHeader}\";"));
        PatchText("dsh-plugin/lib/http/diagnostics.js",
            ("https://api.dsh-plugin.org/plugins.zh.json", "https://api.dsh-plugin.org/plugins.en.json"));
        PatchText("dsh-ops/lib/panel/panel.html",
            ("<html lang=\"zh-CN\">", $"<html lang=\"{targetLang}\">"));

        return patched;
    }

    private static void TryDeleteFile(string path, ref int count, ref long bytes)
    {
        try
        {
            long len = new FileInfo(path).Length;
            File.Delete(path);
            count++;
            bytes += len;
        }
        catch { /* Skip locked file */ }
    }

    private static List<PluginHubCatalogEntry> ParseHubCatalogJson(string json)
    {
        var list = new List<PluginHubCatalogEntry>(8192);
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var el in doc.RootElement.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            var entry = new PluginHubCatalogEntry
            {
                Slug = GetJsonString(el, "s"),
                Author = GetJsonString(el, "o"),
                Name = GetJsonString(el, "n"),
                Version = GetJsonString(el, "vr"),
                Category = GetJsonString(el, "c"),
                Description = GetJsonString(el, "d"),
                Verified = GetJsonString(el, "v").Equals("verified", StringComparison.OrdinalIgnoreCase),
                Updated = GetJsonString(el, "u"),
                Stars = el.TryGetProperty("sg", out var sg) && sg.ValueKind == JsonValueKind.Number && sg.TryGetInt32(out int stars) ? stars : 0,
            };

            if (string.IsNullOrWhiteSpace(entry.Name)) entry.Name = entry.Slug;
            if (string.IsNullOrWhiteSpace(entry.Category)) entry.Category = "tools";

            if (el.TryGetProperty("r", out var rObj) && rObj.ValueKind == JsonValueKind.Object)
            {
                entry.Repo = GetJsonString(rObj, "repo");
                entry.NpmPackage = GetJsonString(rObj, "npmPackage");
            }

            if (el.TryGetProperty("t", out var tArr) && tArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var t in tArr.EnumerateArray())
                {
                    if (t.ValueKind == JsonValueKind.String)
                    {
                        var ts = t.GetString();
                        if (!string.IsNullOrWhiteSpace(ts)) entry.Tags.Add(ts);
                    }
                }
            }

            if (el.TryGetProperty("f", out var fArr) && fArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var f in fArr.EnumerateArray())
                {
                    if (f.ValueKind == JsonValueKind.String)
                    {
                        var fs = f.GetString();
                        if (!string.IsNullOrWhiteSpace(fs)) entry.Features.Add(fs);
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(entry.Name) || !string.IsNullOrWhiteSpace(entry.NpmPackage))
                list.Add(entry);
        }

        list.Sort((a, b) =>
        {
            int v = b.Verified.CompareTo(a.Verified);
            if (v != 0) return v;
            int s = b.Stars.CompareTo(a.Stars);
            if (s != 0) return s;
            return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        });

        return list;
    }

    private static string GetJsonString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String ? (el.GetString() ?? "") : "";

    public async Task<OperationResult> RemovePluginAsync(
        DshPluginItemState item,
        DshEnvironmentSnapshot snap,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (item.Kind == DshPluginKind.NativeFastsh)
            return await UninstallFastshAsync(onLog, ct);

        if (!snap.IsDshInstalled || string.IsNullOrEmpty(snap.DshCliPath))
            return new OperationResult(false, "DeepSeek Harness Desktop CLI not found.");

        if (snap.ActiveProfile.Equals("desktop", StringComparison.OrdinalIgnoreCase) && AppInstallerService.IsProcessRunning("DeepSeek Harness"))
        {
            onLog?.Invoke("[DSH] Closing DeepSeek Harness Desktop before removing plugin...");
            AppInstallerService.CloseProcessesQuietly("DeepSeek Harness");
            await Task.Delay(500, ct);
        }

        var res = await RunDshPluginCommandAsync(snap, ["remove", item.PackageName], onLog, ct);
        if (res.Success)
        {
            EnsureBundleEnabledInManifest(snap.ProfileDir, item.PackageName, enabled: false);
            return new OperationResult(true, $"Removed {item.DisplayName} from '{snap.ActiveProfile}'.");
        }
        return res;
    }

    public OperationResult SetPluginEnabled(DshPluginItemState item, DshEnvironmentSnapshot snap, bool enabled)
    {
        if (item.Kind == DshPluginKind.NativeFastsh)
            return new OperationResult(false, "Fastsh is a native MCP accelerator — use Install or Remove to toggle it.");

        try
        {
            bool changed = EnsureBundleEnabledInManifest(snap.ProfileDir, item.PackageName, enabled);
            return new OperationResult(true, enabled
                ? $"Enabled {item.DisplayName} in '{snap.ActiveProfile}'."
                : $"Disabled {item.DisplayName} in '{snap.ActiveProfile}' (kept installed).");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Could not update bundle list: {ex.Message}");
        }
    }

    private async Task<OperationResult> InstallFastshAsync(Action<string>? onLog, CancellationToken ct)
    {
        try
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var fastshDir = Path.Combine(localAppData, "fastsh");
            Directory.CreateDirectory(fastshDir);
            var fastshExe = Path.Combine(fastshDir, "fastsh.exe");

            if (!File.Exists(fastshExe))
            {
                onLog?.Invoke("[fastsh] Downloading official fastsh v1.4.3 Windows x64 binary...");
                var dl = await AppInstallerService.DownloadFileAsync(FastshReleaseUrlX64, fastshExe, "fastsh v1.4.3", null, onLog, ct);
                if (!dl.Success) return dl;
            }
            else
            {
                onLog?.Invoke($"[fastsh] Binary already present at {fastshExe}");
            }

            // Add to User PATH if needed
            var userPath = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? "";
            if (!userPath.Split(';').Any(p => p.Trim().TrimEnd('\\').Equals(fastshDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)))
            {
                Environment.SetEnvironmentVariable("Path", string.IsNullOrWhiteSpace(userPath) ? fastshDir : $"{userPath};{fastshDir}", EnvironmentVariableTarget.User);
                onLog?.Invoke($"[fastsh] Added {fastshDir} to User PATH.");
            }

            onLog?.Invoke("[fastsh] Registering MCP server & guard rules into DeepSeek Harness & Strata...");
            var run = await RunProcessCaptureAsync(fastshExe, "install --with-rules", fastshDir, onLog, ct);
            return run.ExitCode == 0
                ? new OperationResult(true, "Installed fastsh v1.4.3 and wired into DeepSeek Harness + Strata.")
                : new OperationResult(false, $"fastsh install exited with code {run.ExitCode}.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"fastsh install failed: {ex.Message}");
        }
    }

    private async Task<OperationResult> UninstallFastshAsync(Action<string>? onLog, CancellationToken ct)
    {
        try
        {
            var fastshExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "fastsh", "fastsh.exe");
            if (!File.Exists(fastshExe))
                return new OperationResult(true, "fastsh is not installed.");

            var run = await RunProcessCaptureAsync(fastshExe, "uninstall", Path.GetDirectoryName(fastshExe)!, onLog, ct);
            return run.ExitCode == 0
                ? new OperationResult(true, "Uninstalled fastsh hooks & MCP registrations.")
                : new OperationResult(false, $"fastsh uninstall exited with code {run.ExitCode}.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"fastsh uninstall failed: {ex.Message}");
        }
    }

    private async Task<OperationResult> RunDshPluginCommandAsync(
        DshEnvironmentSnapshot snap,
        string[] pnpmArgs,
        Action<string>? onLog,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(snap.DshCliPath) || !File.Exists(snap.DshCliPath))
            return new OperationResult(false, "DeepSeek Harness Desktop CLI (dsh.cmd) not found.");

        var allArgs = new List<string> { "plugin", "--profile", snap.ActiveProfile };
        allArgs.AddRange(pnpmArgs);

        var argLine = string.Join(" ", allArgs.Select(QuoteArg));
        onLog?.Invoke($"[DSH CLI] dsh.cmd {argLine}");

        var (exitCode, output) = await RunProcessCaptureAsync("cmd.exe", $"/c \"\"{snap.DshCliPath}\" {argLine}\"", snap.ProfileDir, onLog, ct);
        if (exitCode == 0)
            return new OperationResult(true, "Plugin operation completed.");

        // Surface helpful diagnostic snippet
        var lastLine = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .LastOrDefault(l => l.Contains("error", StringComparison.OrdinalIgnoreCase) || l.Contains("rejected", StringComparison.OrdinalIgnoreCase) || l.Contains("ERR_", StringComparison.OrdinalIgnoreCase))
            ?? $"dsh plugin command failed (exit {exitCode}). See Hardware & Logs tab for details.";
        return new OperationResult(false, lastLine.Trim());
    }

    private static async Task<(int ExitCode, string Output)> RunProcessCaptureAsync(
        string fileName,
        string arguments,
        string workingDir,
        Action<string>? onLog,
        CancellationToken ct)
    {
        var sb = new StringBuilder();
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            WorkingDirectory = Directory.Exists(workingDir) ? workingDir : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        var dshRt = BundledRuntimeService.ResolveDshRuntime();
        if (!string.IsNullOrEmpty(dshRt.PrimaryRuntimeDir) && Directory.Exists(dshRt.PrimaryRuntimeDir))
            psi.Environment["DSH_PRIMARY_RUNTIME"] = dshRt.PrimaryRuntimeDir;

        using var proc = new Process { StartInfo = psi };
        proc.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (sb) sb.AppendLine(e.Data);
            onLog?.Invoke(e.Data);
        };
        proc.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (sb) sb.AppendLine(e.Data);
            onLog?.Invoke(e.Data);
        };

        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        await proc.WaitForExitAsync(ct);

        return (proc.ExitCode, sb.ToString());
    }

    private static void EnsureProfileInitialized(DshEnvironmentSnapshot snap, Action<string>? onLog)
    {
        Directory.CreateDirectory(snap.ProfileDir);
        var pkgPath = Path.Combine(snap.ProfileDir, "package.json");
        if (!File.Exists(pkgPath))
        {
            var initial = new JsonObject
            {
                ["name"] = $"dsh-profile-{snap.ActiveProfile}",
                ["private"] = true,
                ["dependencies"] = new JsonObject(),
                ["dsh"] = new JsonObject
                {
                    ["profile"] = new JsonObject
                    {
                        ["bundles"] = new JsonArray("@deepseek-ai/dsh-base", "@deepseek-ai/dsh-web-app"),
                    },
                },
            };
            File.WriteAllText(pkgPath, initial.ToJsonString(JsonWriteOptions) + "\n", new UTF8Encoding(false));
            onLog?.Invoke($"[DSH] Initialized profile manifest at {pkgPath}");
        }

        var wsPath = Path.Combine(snap.ProfileDir, "pnpm-workspace.yaml");
        if (!File.Exists(wsPath))
        {
            File.WriteAllText(wsPath, "packages:\n  - .\n\nnodeLinker: hoisted\nautoInstallPeers: false\n", new UTF8Encoding(false));
        }

        var ymlPath = Path.Combine(snap.ProfileDir, "cordis.yml");
        if (!File.Exists(ymlPath))
        {
            File.WriteAllText(ymlPath, "[]\n", new UTF8Encoding(false));
        }
    }

    private static bool EnsureBundleEnabledInManifest(string profileDir, string packageName, bool enabled)
    {
        var pkgPath = Path.Combine(profileDir, "package.json");
        if (!File.Exists(pkgPath)) return false;

        var root = JsonNode.Parse(File.ReadAllText(pkgPath, Encoding.UTF8))?.AsObject();
        if (root is null) return false;

        var dshObj = root["dsh"]?.AsObject() ?? new JsonObject();
        root["dsh"] = dshObj;
        var profObj = dshObj["profile"]?.AsObject() ?? new JsonObject();
        dshObj["profile"] = profObj;
        var bundles = profObj["bundles"]?.AsArray() ?? new JsonArray("@deepseek-ai/dsh-base", "@deepseek-ai/dsh-web-app");
        profObj["bundles"] = bundles;

        var existingIdx = -1;
        for (int i = 0; i < bundles.Count; i++)
        {
            if (string.Equals(bundles[i]?.GetValue<string>(), packageName, StringComparison.OrdinalIgnoreCase))
            {
                existingIdx = i;
                break;
            }
        }

        bool changed = false;
        if (enabled && existingIdx < 0)
        {
            bundles.Add(packageName);
            changed = true;
        }
        else if (!enabled && existingIdx >= 0)
        {
            bundles.RemoveAt(existingIdx);
            changed = true;
        }

        if (changed)
        {
            File.Copy(pkgPath, pkgPath + ".bak", overwrite: true);
            var tmp = pkgPath + ".tmp";
            File.WriteAllText(tmp, root.ToJsonString(JsonWriteOptions) + "\n", new UTF8Encoding(false));
            File.Move(tmp, pkgPath, overwrite: true);
        }

        return changed;
    }

    private static OperationResult PrepareLocalArchiveForPnpm(string archivePath, string expectedPkg, Action<string>? onLog)
    {
        var (ok, tgzPath, _, err) = PrepareAnyArchiveForPnpm(archivePath, onLog);
        return ok && !string.IsNullOrEmpty(tgzPath)
            ? new OperationResult(true, tgzPath)
            : new OperationResult(false, err ?? $"Failed to prepare archive for {expectedPkg}.");
    }

    private static (bool Ok, string? TgzPath, string? PkgName, string? Error) PrepareAnyArchiveForPnpm(string archivePath, Action<string>? onLog)
    {
        try
        {
            var localPluginsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh", "local-plugins");
            Directory.CreateDirectory(localPluginsDir);

            // Case 1: Already a .tgz tarball — copy permanently into ~/.dsh/local-plugins/
            if (archivePath.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase) || archivePath.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase))
            {
                var dest = Path.Combine(localPluginsDir, Path.GetFileName(archivePath));
                if (!Path.GetFullPath(archivePath).Equals(Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
                    File.Copy(archivePath, dest, overwrite: true);

                string? pkgName = ReadPkgNameFromTgz(dest);
                onLog?.Invoke($"[Pack] Prepared local tarball: {dest} ({pkgName ?? "package"})");
                return (true, dest, pkgName, null);
            }

            // Case 2: .zip archive — extract package root and pack cleanly into npm-format .tgz (package/ prefix)
            using var zip = ZipFile.OpenRead(archivePath);
            var pkgEntry = zip.Entries
                .Where(e => e.Name.Equals("package.json", StringComparison.OrdinalIgnoreCase) &&
                            !e.FullName.Contains("node_modules/", StringComparison.OrdinalIgnoreCase) &&
                            !e.FullName.Contains("/test/", StringComparison.OrdinalIgnoreCase) &&
                            !e.FullName.Contains("/tests/", StringComparison.OrdinalIgnoreCase) &&
                            !e.FullName.Contains("/example", StringComparison.OrdinalIgnoreCase))
                .OrderBy(e => e.FullName.Contains("/.dsh/packages/", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(e => e.FullName.Count(c => c == '/'))
                .FirstOrDefault();

            if (pkgEntry is null)
                return (false, null, null, $"No package.json found inside {Path.GetFileName(archivePath)}.");

            string rootPrefix = pkgEntry.FullName[..^"package.json".Length];
            string pkgNameFromZip;
            string pkgVerFromZip;
            using (var sr = new StreamReader(pkgEntry.Open(), Encoding.UTF8))
            {
                var j = JsonNode.Parse(sr.ReadToEnd())?.AsObject();
                pkgNameFromZip = j?["name"]?.GetValue<string>() ?? Path.GetFileNameWithoutExtension(archivePath);
                pkgVerFromZip = j?["version"]?.GetValue<string>() ?? "0.0.0";
            }

            string safeFileName = $"{pkgNameFromZip.Replace('@', '_').Replace('/', '-')}-{pkgVerFromZip}.tgz";
            string outTgz = Path.Combine(localPluginsDir, safeFileName);

            using (var fs = File.Create(outTgz))
            using (var gz = new GZipStream(fs, CompressionLevel.Optimal))
            using (var tar = new TarWriter(gz, TarEntryFormat.Pax))
            {
                foreach (var entry in zip.Entries)
                {
                    if (!entry.FullName.StartsWith(rootPrefix, StringComparison.Ordinal)) continue;
                    if (entry.FullName.EndsWith('/')) continue;
                    string rel = entry.FullName[rootPrefix.Length..];
                    if (string.IsNullOrEmpty(rel)) continue;

                    using var mem = new MemoryStream();
                    using (var es = entry.Open()) es.CopyTo(mem);
                    mem.Position = 0;

                    var tarEntry = new PaxTarEntry(TarEntryType.RegularFile, "package/" + rel.Replace('\\', '/'))
                    {
                        DataStream = mem,
                    };
                    tar.WriteEntry(tarEntry);
                }
            }

            onLog?.Invoke($"[Pack] Converted {Path.GetFileName(archivePath)} → {outTgz} ({pkgNameFromZip}@{pkgVerFromZip})");
            return (true, outTgz, pkgNameFromZip, null);
        }
        catch (Exception ex)
        {
            return (false, null, null, $"Archive preparation failed: {ex.Message}");
        }
    }

    private static (bool Ok, string? TgzPath, string? PkgName, string? Error) PackDirectoryToPermanentTgz(string dirPath, Action<string>? onLog)
    {
        try
        {
            var pkgJson = JsonNode.Parse(File.ReadAllText(Path.Combine(dirPath, "package.json"), Encoding.UTF8))?.AsObject();
            string pkgName = pkgJson?["name"]?.GetValue<string>() ?? Path.GetFileName(dirPath);
            string pkgVer = pkgJson?["version"]?.GetValue<string>() ?? "0.0.0";

            var localPluginsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh", "local-plugins");
            Directory.CreateDirectory(localPluginsDir);
            string safeFileName = $"{pkgName.Replace('@', '_').Replace('/', '-')}-{pkgVer}.tgz";
            string outTgz = Path.Combine(localPluginsDir, safeFileName);

            using (var fs = File.Create(outTgz))
            using (var gz = new GZipStream(fs, CompressionLevel.Optimal))
            using (var tar = new TarWriter(gz, TarEntryFormat.Pax))
            {
                foreach (var file in Directory.GetFiles(dirPath, "*", SearchOption.AllDirectories))
                {
                    var rel = Path.GetRelativePath(dirPath, file).Replace('\\', '/');
                    if (rel.StartsWith("node_modules/", StringComparison.OrdinalIgnoreCase) || rel.StartsWith(".git/", StringComparison.OrdinalIgnoreCase))
                        continue;

                    using var fileStream = File.OpenRead(file);
                    var tarEntry = new PaxTarEntry(TarEntryType.RegularFile, "package/" + rel)
                    {
                        DataStream = fileStream,
                    };
                    tar.WriteEntry(tarEntry);
                }
            }

            onLog?.Invoke($"[Pack] Packed directory {dirPath} → {outTgz}");
            return (true, outTgz, pkgName, null);
        }
        catch (Exception ex)
        {
            return (false, null, null, $"Could not pack folder: {ex.Message}");
        }
    }

    private static string? ReadPkgNameFromTgz(string tgzPath)
    {
        try
        {
            using var fs = File.OpenRead(tgzPath);
            using var gz = new GZipStream(fs, CompressionMode.Decompress);
            using var tar = new TarReader(gz);
            while (tar.GetNextEntry() is { } entry)
            {
                if (entry.Name.Equals("package/package.json", StringComparison.OrdinalIgnoreCase) && entry.DataStream is not null)
                {
                    using var sr = new StreamReader(entry.DataStream, Encoding.UTF8);
                    var j = JsonNode.Parse(sr.ReadToEnd())?.AsObject();
                    return j?["name"]?.GetValue<string>();
                }
            }
        }
        catch { /* Best-effort */ }
        return null;
    }

    private static void ExtractPlanningWithFilesSkill(string? zipPath, Action<string>? onLog)
    {
        if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath)) return;
        try
        {
            var dest = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".agents", "skills", "planning-with-files");
            Directory.CreateDirectory(dest);

            using var zip = ZipFile.OpenRead(zipPath);
            const string marker = "/.agents/skills/planning-with-files/";
            int count = 0;
            foreach (var e in zip.Entries)
            {
                int idx = e.FullName.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (idx < 0 || e.FullName.EndsWith('/')) continue;
                string rel = e.FullName[(idx + marker.Length)..].Replace('/', Path.DirectorySeparatorChar);
                if (string.IsNullOrEmpty(rel)) continue;
                string outFile = Path.Combine(dest, rel);
                var parent = Path.GetDirectoryName(outFile);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                e.ExtractToFile(outFile, overwrite: true);
                count++;
            }
            if (count > 0)
                onLog?.Invoke($"[Skill] Installed planning-with-files skill ({count} files) into {dest}");
        }
        catch (Exception ex)
        {
            onLog?.Invoke($"[Skill] Warning extracting planning-with-files skill: {ex.Message}");
        }
    }

    private static string EnsureEmbeddedPluginsExtracted()
    {
        var outDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LimeHub",
            "EmbeddedPlugins");
        try
        {
            Directory.CreateDirectory(outDir);
            var asm = typeof(DshPluginService).Assembly;
            const string prefix = "EmbeddedPlugin:";
            foreach (var resName in asm.GetManifestResourceNames())
            {
                if (!resName.StartsWith(prefix, StringComparison.Ordinal)) continue;
                var fileName = resName[prefix.Length..];
                var dest = Path.Combine(outDir, fileName);
                using var src = asm.GetManifestResourceStream(resName);
                if (src is null) continue;
                if (!File.Exists(dest) || new FileInfo(dest).Length != src.Length)
                {
                    using var fs = File.Create(dest);
                    src.CopyTo(fs);
                }
            }
        }
        catch { /* Ignore extraction errors */ }
        return outDir;
    }

    private static List<string> DiscoverLocalArchives()
    {
        var embeddedDir = EnsureEmbeddedPluginsExtracted();
        var dirs = new List<string?>
        {
            AppContext.BaseDirectory,
            Path.Combine(AppContext.BaseDirectory, "Plugins"),
            embeddedDir,
            Directory.GetParent(AppContext.BaseDirectory.TrimEnd('\\', '/'))?.FullName,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Local AI Starter Pack"),
        };

        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var d in dirs)
        {
            if (string.IsNullOrWhiteSpace(d) || !Directory.Exists(d)) continue;
            try
            {
                foreach (var f in Directory.GetFiles(d, "*.*", SearchOption.TopDirectoryOnly))
                {
                    if (!f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase))
                        continue;
                    var full = Path.GetFullPath(f);
                    if (seen.Add(full)) results.Add(full);
                }
            }
            catch { /* Ignore */ }
        }
        return results;
    }

    private static string? ReadActualInstalledVersion(string profileDir, string pkgName)
    {
        try
        {
            var pkgJson = Path.Combine(profileDir, "node_modules", pkgName.Replace('/', Path.DirectorySeparatorChar), "package.json");
            if (!File.Exists(pkgJson)) return null;
            var obj = JsonNode.Parse(File.ReadAllText(pkgJson, Encoding.UTF8))?.AsObject();
            return obj?["version"]?.GetValue<string>();
        }
        catch { return null; }
    }

    private static bool IsVersion030OrNewer(string? version)
    {
        if (string.IsNullOrWhiteSpace(version)) return false;
        var clean = version.Trim().TrimStart('v', 'V');
        var dash = clean.IndexOf('-');
        var core = dash > 0 ? clean[..dash] : clean;
        var parts = core.Split('.');
        if (parts.Length >= 2 && int.TryParse(parts[0], out int maj) && int.TryParse(parts[1], out int min))
            return maj > 0 || min >= 3;
        return false;
    }

    /// <summary>
    /// Silently queries npm for installed plugins (when online) and returns a map of packageName -&gt; newerVersion
    /// ONLY when a newer version exists AND is compatible with the user's current DSH host version.
    /// </summary>
    public async Task<Dictionary<string, string>> CheckOutdatedPluginsAsync(
        DshEnvironmentSnapshot snap,
        CancellationToken ct = default)
    {
        var updates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (NetworkGuard.OfflineMode || !snap.IsDshInstalled) return updates;

        var candidates = snap.Plugins
            .Where(p => p.IsInstalled
                        && p.Kind != DshPluginKind.NativeFastsh
                        && p.StarterDef is not { LocalArchiveOnly: true }
                        && !string.IsNullOrWhiteSpace(p.InstalledVersion))
            .ToList();

        var tasks = candidates.Select(async pl =>
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(5));
                string url = $"{NpmOfficialRegistry}{Uri.EscapeDataString(pl.PackageName)}/latest";
                var json = await HubHttp.GetStringAsync(url, cts.Token);
                var root = JsonNode.Parse(json)?.AsObject();
                string? latest = root?["version"]?.GetValue<string>()?.Trim();
                if (string.IsNullOrWhiteSpace(latest)) return (pl.PackageName, (string?)null);

                if (TryParseSemVer(pl.InstalledVersion, out var cur) &&
                    TryParseSemVer(latest, out var lat) &&
                    lat.CompareTo(cur) > 0)
                {
                    string? engDsh = root?["engines"]?["dsh"]?.GetValue<string>();
                    if (string.IsNullOrWhiteSpace(engDsh) || SatisfiesSemverRange(snap.DshHostVersion, engDsh))
                        return (pl.PackageName, latest);
                }
            }
            catch { }
            return (pl.PackageName, (string?)null);
        }).ToArray();

        var results = await Task.WhenAll(tasks);
        foreach (var (pkg, ver) in results)
        {
            if (!string.IsNullOrWhiteSpace(ver))
                updates[pkg] = ver;
        }
        return updates;
    }

    /// <summary>
    /// Sets DeepSeek Harness's default agent preset ("minimal" for Max Speed, or "standard" to clear any
    /// override and use DeepSeek Harness's native Standard mode) inside cordis.patch.yml cleanly with a .bak backup.
    /// </summary>
    public static OperationResult SetDshAgentPresetDefault(string profileDir, string presetId, Action<string>? onLog = null)
    {
        if (string.IsNullOrWhiteSpace(profileDir))
            return new OperationResult(false, "Invalid DSH profile directory.");

        try
        {
            Directory.CreateDirectory(profileDir);
            string patchPath = Path.Combine(profileDir, "cordis.patch.yml");
            string existing = File.Exists(patchPath)
                ? File.ReadAllText(patchPath, Encoding.UTF8)
                : "# Your patch layer for this dsh profile\n";

            if (File.Exists(patchPath))
            {
                try { File.Copy(patchPath, patchPath + ".bak", overwrite: true); } catch { }
            }

            // Strip any previous LIME-managed agent preset block
            var managedPattern = new Regex(@"(?ms)\r?\n?# lime-agent-preset:start.*?# lime-agent-preset:end\r?\n?", RegexOptions.Compiled);
            string cleaned = managedPattern.Replace(existing, "\n").TrimEnd();

            string safeId = (presetId ?? "").Trim();
            if (string.IsNullOrWhiteSpace(safeId)
                || safeId.Equals("standard", StringComparison.OrdinalIgnoreCase)
                || safeId.Equals("default", StringComparison.OrdinalIgnoreCase))
            {
                File.WriteAllText(patchPath, cleaned + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                onLog?.Invoke("[DSH Preset] Cleared preset override — DeepSeek Harness will use native Standard mode.");
                return new OperationResult(true, "DeepSeek Harness set to native Standard mode.");
            }

            string block =
                "\n# lime-agent-preset:start\n" +
                "- id: agent-preset-registry\n" +
                "  name: \"@deepseek-ai/dsh-agent-preset-registry\"\n" +
                "  config:\n" +
                $"    default: {safeId}\n" +
                $"    selectedDefault: {safeId}\n" +
                "# lime-agent-preset:end\n";

            File.WriteAllText(patchPath, cleaned + block, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            onLog?.Invoke($"[DSH Preset] Set DeepSeek Harness default agent preset to '{safeId}' in cordis.patch.yml.");
            return new OperationResult(true, $"DeepSeek Harness default context preset set to '{safeId}'.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Failed to set DSH agent preset: {ex.Message}");
        }
    }

    /// <summary>
    /// Removes any leftover duplicate 'dsh-lime-style' plugin so only one theme plugin ('dsh-claude-style')
    /// is ever active (preventing overlapping double composer controls/mascots), and patches
    /// dsh-claude-style/lib/client.js so composer slot buttons never break native model-picker hiding.
    /// </summary>
    public static bool RepairLimeStyleComposerGlitch(string profileDir, Action<string>? onLog = null)
    {
        bool changed = false;
        try
        {
            // 1. Remove any leftover duplicate dsh-lime-style from package.json
            string pkgPath = Path.Combine(profileDir, "package.json");
            if (File.Exists(pkgPath))
            {
                try
                {
                    var node = JsonNode.Parse(File.ReadAllText(pkgPath, Encoding.UTF8)) as JsonObject;
                    bool pkgChanged = false;
                    if (node?["dependencies"] is JsonObject deps && deps.ContainsKey("dsh-lime-style"))
                    {
                        deps.Remove("dsh-lime-style");
                        pkgChanged = true;
                    }
                    if (node?["dsh"]?["profile"]?["bundles"] is JsonArray bundles)
                    {
                        for (int i = bundles.Count - 1; i >= 0; i--)
                        {
                            if (string.Equals(bundles[i]?.GetValue<string>(), "dsh-lime-style", StringComparison.OrdinalIgnoreCase))
                            {
                                bundles.RemoveAt(i);
                                pkgChanged = true;
                            }
                        }
                    }
                    if (pkgChanged)
                    {
                        File.WriteAllText(pkgPath, node!.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n",
                            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                        changed = true;
                        onLog?.Invoke("[LIME Theme] Removed duplicate 'dsh-lime-style' from package.json (using single dsh-claude-style theme).");
                    }
                }
                catch { }
            }

            // 2. Remove any leftover ui-skin-lime-style block from cordis.patch.yml
            string patchPath = Path.Combine(profileDir, "cordis.patch.yml");
            if (File.Exists(patchPath))
            {
                try
                {
                    var lines = File.ReadAllLines(patchPath, Encoding.UTF8);
                    var kept = new List<string>(lines.Length);
                    bool skipping = false;
                    bool patchChanged = false;
                    foreach (var ln in lines)
                    {
                        if (ln.StartsWith("- id: ui-skin-lime-style", StringComparison.Ordinal))
                        {
                            skipping = true;
                            patchChanged = true;
                            continue;
                        }
                        if (skipping)
                        {
                            if (ln.StartsWith("  ", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(ln))
                                continue;
                            skipping = false;
                        }
                        kept.Add(ln);
                    }
                    if (patchChanged)
                    {
                        File.WriteAllText(patchPath, string.Join("\n", kept).TrimEnd() + "\n",
                            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                        changed = true;
                        onLog?.Invoke("[LIME Theme] Removed duplicate 'ui-skin-lime-style' from cordis.patch.yml.");
                    }
                }
                catch { }
            }

            // 3. Delete leftover node_modules/dsh-lime-style & cached local-plugins/dsh-lime-style-*.tgz
            string dupDir = Path.Combine(profileDir, "node_modules", "dsh-lime-style");
            if (Directory.Exists(dupDir))
            {
                try { Directory.Delete(dupDir, recursive: true); changed = true; } catch { }
            }
            string localCacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh", "local-plugins");
            if (Directory.Exists(localCacheDir))
            {
                foreach (var dupTgz in Directory.GetFiles(localCacheDir, "dsh-lime-style-*.tgz"))
                {
                    try { File.Delete(dupTgz); changed = true; } catch { }
                }
            }

            // 4. Patch dsh-claude-style/lib/client.js composer selector if older copy is present
            string clientJs = Path.Combine(profileDir, "node_modules", "dsh-claude-style", "lib", "client.js");
            if (File.Exists(clientJs))
            {
                string text = File.ReadAllText(clientJs, Encoding.UTF8);
                bool jsChanged = false;

                const string oldCss = "body[data-dsh-claude-style][data-dsh-claude-composer-active] [data-dsh-claude-model-host]{display:none!important}";
                const string newCss = "body[data-dsh-claude-style] [data-dsh-claude-model-host]{display:none!important}";
                if (text.Contains(oldCss, StringComparison.Ordinal))
                {
                    text = text.Replace(oldCss, newCss, StringComparison.Ordinal);
                    jsChanged = true;
                }

                const string oldJs = "let y=p.querySelector(`:scope > :not([${nr}])`);y!==null&&y.toggleAttribute(\"data-dsh-claude-model-host\",te().effortSlider===!0)";
                const string newJs = "let y=p.querySelector(`:scope > :not([${nr}]):not([data-slot-item])`);y!==null&&y.toggleAttribute(\"data-dsh-claude-model-host\",te().modelPicker!==!1)";
                if (text.Contains(oldJs, StringComparison.Ordinal))
                {
                    text = text.Replace(oldJs, newJs, StringComparison.Ordinal);
                    jsChanged = true;
                }

                if (jsChanged)
                {
                    File.WriteAllText(clientJs, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                    changed = true;
                    onLog?.Invoke("[LIME Theme] Patched dsh-claude-style composer model-picker selector.");
                }
            }
        }
        catch { }
        return changed;
    }

    private static string QuoteArg(string arg) =>
        arg.Contains(' ') || arg.Contains('&') ? $"\"{arg.Replace("\"", "\\\"")}\"" : arg;
}
