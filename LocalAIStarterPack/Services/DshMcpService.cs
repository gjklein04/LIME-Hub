using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LocalAIStarterPack.Services;

public sealed class McpServerConfig
{
    public string Id { get; set; } = "";
    public string ServerName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "Custom";
    public string Transport { get; set; } = "stdio"; // "stdio" | "streamable-http"
    public string Command { get; set; } = "";
    public List<string> Args { get; set; } = [];
    public string Url { get; set; } = "";
    public Dictionary<string, string> Env { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Headers { get; set; } = new(StringComparer.Ordinal);
    public bool FailOnStartupError { get; set; } = false;

    public McpServerConfig Clone() => new()
    {
        Id = Id,
        ServerName = ServerName,
        DisplayName = DisplayName,
        Description = Description,
        Category = Category,
        Transport = Transport,
        Command = Command,
        Args = [.. Args],
        Url = Url,
        Env = new Dictionary<string, string>(Env, StringComparer.Ordinal),
        Headers = new Dictionary<string, string>(Headers, StringComparer.Ordinal),
        FailOnStartupError = FailOnStartupError,
    };

    public string SummaryLine()
    {
        if (Transport.Equals("streamable-http", StringComparison.OrdinalIgnoreCase))
            return $"HTTP  •  {Url}";
        var argPreview = Args.Count > 0 ? " " + string.Join(" ", Args) : "";
        return $"stdio  •  {Path.GetFileName(Command)}{argPreview}";
    }
}

public sealed class McpServerRowState
{
    public McpServerConfig Config { get; set; } = new();
    public bool IsInDsh { get; set; }
    public bool IsSavedDisabled { get; set; }
    public bool IsBuiltInPreset { get; set; }
    public bool IsManagedByFastshBlock { get; set; }
    public string? LocalDetectNote { get; set; }
}

public sealed class DshMcpSnapshot
{
    public string Profile { get; set; } = "desktop";
    public string PatchFilePath { get; set; } = "";
    public List<McpServerRowState> Servers { get; } = [];
    public int ActiveCount => Servers.Count(s => s.IsInDsh);
}

public sealed class DshMcpService
{
    private const string BlockStart = "# lime-hub-mcp:start";
    private const string BlockEnd = "# lime-hub-mcp:end";

    public static List<McpServerConfig> BuildCuratedPresets()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

        // 1. Godot Engine MCP (auto-detect installed Godot executable)
        string? godotExe = FindFirstExe(Path.Combine(progFiles, "Godot"), "godot*.exe");
        var godotEnv = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrEmpty(godotExe)) godotEnv["GODOT_PATH"] = godotExe;

        // 2. Blender MCP (prefer user's local Desktop\MCPServers venv exe if present, else uvx mcp-for-blender)
        string localBlenderExe = Path.Combine(desktop, "MCPServers", "Blender MCP", "mcp", ".venv", "Scripts", "blender-mcp.exe");
        string? blenderBin = FindFirstExe(Path.Combine(progFiles, "Blender Foundation"), "blender.exe", searchSubdirs: true);
        var blenderEnv = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrEmpty(blenderBin)) blenderEnv["BLENDER_PATH"] = blenderBin;
        bool hasLocalBlender = File.Exists(localBlenderExe);

        // 3. REA MCP (auto-detect global rea-agents + Ghidra + JDK)
        string globalReaMjs = Path.Combine(progFiles, "nodejs", "node_modules", "rea-agents", "scripts", "rea.mjs");
        string nodeExe = Path.Combine(progFiles, "nodejs", "node.exe");
        bool hasLocalRea = File.Exists(globalReaMjs) && File.Exists(nodeExe);
        var reaEnv = new Dictionary<string, string>(StringComparer.Ordinal);
        string? ghidraDir = FindGhidraDir(Path.Combine(desktop, "MCPServers"));
        if (!string.IsNullOrEmpty(ghidraDir)) reaEnv["GHIDRA_INSTALL_DIR"] = ghidraDir;
        string? jdkDir = FindFirstDir(Path.Combine(progFiles, "Java"), "jdk-*");
        if (!string.IsNullOrEmpty(jdkDir)) reaEnv["JAVA_HOME"] = jdkDir;

        // 4. Fastsh MCP
        string fastshExe = Path.Combine(localAppData, "fastsh", "fastsh.exe");

        return
        [
            new McpServerConfig
            {
                Id = "mcp-godot",
                ServerName = "godot",
                DisplayName = "Godot Engine MCP",
                Description = "Create scenes, add nodes, run/debug projects & inspect Godot 4 scenes",
                Category = "Game Engine",
                Transport = "stdio",
                Command = "cmd.exe",
                Args = ["/c", "npx", "-y", "@coding-solo/godot-mcp"],
                Env = godotEnv,
            },
            new McpServerConfig
            {
                Id = "mcp-unity",
                ServerName = "unityMCP",
                DisplayName = "Unity Engine MCP",
                Description = "Connect directly to Unity Editor MCP server over Streamable HTTP (port 8080)",
                Category = "Game Engine",
                Transport = "streamable-http",
                Url = "http://127.0.0.1:8080/mcp",
            },
            new McpServerConfig
            {
                Id = "mcp-blender",
                ServerName = "blender",
                DisplayName = "Blender 3D MCP",
                Description = "Execute Blender Python, inspect scenes, render viewports & sculpt 3D assets",
                Category = "3D / Art",
                Transport = "stdio",
                Command = hasLocalBlender ? localBlenderExe : "uvx",
                Args = hasLocalBlender ? [] : ["mcp-for-blender"],
                Env = hasLocalBlender ? blenderEnv : new Dictionary<string, string>(StringComparer.Ordinal),
            },
            new McpServerConfig
            {
                Id = "mcp-figma",
                ServerName = "figma",
                DisplayName = "Figma Design MCP",
                Description = "Figma Desktop local Dev Mode MCP (http://127.0.0.1:3845/mcp — or edit for API key)",
                Category = "Design",
                Transport = "streamable-http",
                Url = "http://127.0.0.1:3845/mcp",
            },
            new McpServerConfig
            {
                Id = "mcp-rea",
                ServerName = "rea",
                DisplayName = "REA (Reverse Engineer Anything)",
                Description = "Decompile binaries, Ghidra analysis, Electron/APK/firmware & native inspection",
                Category = "Reverse Eng",
                Transport = "stdio",
                Command = hasLocalRea ? nodeExe : "cmd.exe",
                Args = hasLocalRea ? [globalReaMjs, "mcp"] : ["/c", "npx", "-y", "rea-agents", "mcp"],
                Env = reaEnv,
            },
            new McpServerConfig
            {
                Id = "mcp-roblox-studio",
                ServerName = "Roblox_Studio",
                DisplayName = "Roblox Studio MCP",
                Description = "Live Roblox Studio game tree, Luau scripting, asset generation & playtest control",
                Category = "Game Engine",
                Transport = "stdio",
                Command = "cmd.exe",
                Args = ["/c", @"cd /d %LOCALAPPDATA%\Roblox && .\mcp.bat"],
            },
            new McpServerConfig
            {
                Id = "mcp-unreal-engine",
                ServerName = "unreal",
                DisplayName = "Unreal Engine MCP",
                Description = "Control Unreal Editor actors, Blueprints, Python & levels via Unreal Remote Execution MCP",
                Category = "Game Engine",
                Transport = "stdio",
                Command = "cmd.exe",
                Args = ["/c", "npx", "-y", "@runreal/unreal-mcp"],
            },
            new McpServerConfig
            {
                Id = "mcp-fastsh",
                ServerName = "fastsh",
                DisplayName = "Fastsh Native Shell MCP",
                Description = "0.03 ms native Windows command runner, ripgrep/fd search & web distiller",
                Category = "System",
                Transport = "stdio",
                Command = File.Exists(fastshExe) ? fastshExe : "fastsh",
                Args = ["mcp"],
            },
            new McpServerConfig
            {
                Id = "mcp-context7",
                ServerName = "context7",
                DisplayName = "Context7 Live Docs MCP",
                Description = "Pulls exact versioned library & framework docs on demand — stops stale-API hallucinations on local models",
                Category = "AI Quality",
                Transport = "stdio",
                Command = "cmd.exe",
                Args = ["/c", "npx", "-y", "@upstash/context7-mcp"],
            },
            new McpServerConfig
            {
                Id = "mcp-serena",
                ServerName = "serena",
                DisplayName = "Serena AST Code Intelligence MCP",
                Description = "Semantic AST symbol outline, find-references & surgical edits — cuts prefill token bloat by 80%+",
                Category = "AI Quality",
                Transport = "stdio",
                Command = "uvx",
                Args = ["--from", "git+https://github.com/oraios/serena", "serena", "start-mcp-server", "--context", "ide-assistant"],
            },
            new McpServerConfig
            {
                Id = "mcp-playwright",
                ServerName = "playwright",
                DisplayName = "Playwright Visual Verifier MCP",
                Description = "Headless browser DOM, layout & console-error verification for web/UI projects",
                Category = "AI Quality",
                Transport = "stdio",
                Command = "cmd.exe",
                Args = ["/c", "npx", "-y", "@playwright/mcp@latest", "--headless"],
            },
        ];
    }

    public DshMcpSnapshot ScanProfile(string profile, UserPreferences prefs)
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var patchPath = Path.Combine(userProfile, ".dsh", "profiles", profile, "cordis.patch.yml");
        var snap = new DshMcpSnapshot
        {
            Profile = profile,
            PatchFilePath = patchPath,
        };

        var activeEntries = ParseDshMcpEntries(patchPath);
        var presets = BuildCuratedPresets();
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var preset in presets)
        {
            seenNames.Add(preset.ServerName);
            var existing = activeEntries.FirstOrDefault(e =>
                e.Config.ServerName.Equals(preset.ServerName, StringComparison.OrdinalIgnoreCase) ||
                e.Config.Id.Equals(preset.Id, StringComparison.OrdinalIgnoreCase));

            if (existing is not null)
            {
                var cfg = existing.Config.Clone();
                cfg.DisplayName = preset.DisplayName;
                cfg.Description = preset.Description;
                cfg.Category = preset.Category;
                snap.Servers.Add(new McpServerRowState
                {
                    Config = cfg,
                    IsInDsh = true,
                    IsBuiltInPreset = true,
                    IsManagedByFastshBlock = existing.InFastshBlock,
                    LocalDetectNote = DetectLocalReadiness(cfg),
                });
            }
            else if (prefs.SavedMcpServers.TryGetValue(preset.ServerName, out var saved))
            {
                var cfg = saved.Clone();
                // Auto-upgrade stale/broken saved presets:
                // 1) Local Blender Lab MCP binary present while saved entry still points to uvx mcp-for-blender
                bool staleBlender = preset.ServerName.Equals("blender", StringComparison.OrdinalIgnoreCase)
                    && File.Exists(preset.Command)
                    && cfg.Args.Any(a => a.Equals("mcp-for-blender", StringComparison.OrdinalIgnoreCase));
                // 2) Old broken PyPI 'unreal-mcp' (404) -> real '@runreal/unreal-mcp'
                bool staleUnreal = preset.ServerName.Equals("unreal", StringComparison.OrdinalIgnoreCase)
                    && cfg.Args.Any(a => a.Equals("unreal-mcp", StringComparison.OrdinalIgnoreCase));
                if (staleBlender || staleUnreal)
                    cfg = preset.Clone();
                if (string.IsNullOrWhiteSpace(cfg.DisplayName)) cfg.DisplayName = preset.DisplayName;
                if (string.IsNullOrWhiteSpace(cfg.Description)) cfg.Description = preset.Description;
                if (string.IsNullOrWhiteSpace(cfg.Category)) cfg.Category = preset.Category;
                snap.Servers.Add(new McpServerRowState
                {
                    Config = cfg,
                    IsInDsh = false,
                    IsSavedDisabled = true,
                    IsBuiltInPreset = true,
                    LocalDetectNote = DetectLocalReadiness(cfg),
                });
            }
            else
            {
                snap.Servers.Add(new McpServerRowState
                {
                    Config = preset,
                    IsInDsh = false,
                    IsBuiltInPreset = true,
                    LocalDetectNote = DetectLocalReadiness(preset),
                });
            }
        }

        // Add any extra custom active MCP servers found in cordis.patch.yml
        foreach (var entry in activeEntries)
        {
            if (seenNames.Contains(entry.Config.ServerName)) continue;
            seenNames.Add(entry.Config.ServerName);
            var cfg = entry.Config.Clone();
            if (string.IsNullOrWhiteSpace(cfg.DisplayName)) cfg.DisplayName = cfg.ServerName;
            if (string.IsNullOrWhiteSpace(cfg.Description)) cfg.Description = "Custom MCP server in DeepSeek Harness";
            snap.Servers.Add(new McpServerRowState
            {
                Config = cfg,
                IsInDsh = true,
                IsBuiltInPreset = false,
                IsManagedByFastshBlock = entry.InFastshBlock,
                LocalDetectNote = DetectLocalReadiness(cfg),
            });
        }

        // Add any saved/disabled custom MCP servers from UserPreferences
        foreach (var kv in prefs.SavedMcpServers)
        {
            if (seenNames.Contains(kv.Key)) continue;
            seenNames.Add(kv.Key);
            var cfg = kv.Value.Clone();
            if (string.IsNullOrWhiteSpace(cfg.DisplayName)) cfg.DisplayName = cfg.ServerName;
            if (string.IsNullOrWhiteSpace(cfg.Description)) cfg.Description = "Saved custom MCP server (currently off)";
            snap.Servers.Add(new McpServerRowState
            {
                Config = cfg,
                IsInDsh = false,
                IsSavedDisabled = true,
                IsBuiltInPreset = false,
                LocalDetectNote = DetectLocalReadiness(cfg),
            });
        }

        return snap;
    }

    /// <summary>
    /// Adds or updates an MCP server cleanly inside ~/.dsh/profiles/&lt;profile&gt;/cordis.patch.yml (with .bak backup).
    /// </summary>
    public OperationResult UpsertMcpServer(string profile, McpServerConfig config, UserPreferences prefs, Action<string>? onLog = null)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(config.ServerName))
                return new OperationResult(false, "Server Name cannot be empty.");

            if (config.Transport.Equals("streamable-http", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(config.Url) || !Uri.TryCreate(config.Url, UriKind.Absolute, out _))
                    return new OperationResult(false, "Enter a valid HTTP/HTTPS MCP server URL (e.g. http://127.0.0.1:8080/mcp).");
            }
            else
            {
                if (string.IsNullOrWhiteSpace(config.Command))
                    return new OperationResult(false, "Command cannot be empty for stdio MCP servers.");
            }

            if (string.IsNullOrWhiteSpace(config.Id))
                config.Id = MakeMcpId(config.ServerName);

            prefs.SavedMcpServers[config.ServerName] = config.Clone();
            UserPrefsService.Save(prefs);

            var patchPath = GetPatchPath(profile);
            Directory.CreateDirectory(Path.GetDirectoryName(patchPath)!);

            string yaml = File.Exists(patchPath) ? File.ReadAllText(patchPath, Encoding.UTF8) : "";
            if (File.Exists(patchPath))
                File.Copy(patchPath, patchPath + ".bak", overwrite: true);

            // Parse existing managed LIME Harness MCP servers + strip any duplicate outside our block
            var managed = ParseManagedLimeBlock(yaml);
            yaml = RemoveManagedLimeBlock(yaml);
            yaml = RemoveMcpEntryOutsideFastsh(yaml, config.Id, config.ServerName);

            managed.RemoveAll(m =>
                m.ServerName.Equals(config.ServerName, StringComparison.OrdinalIgnoreCase) ||
                m.Id.Equals(config.Id, StringComparison.OrdinalIgnoreCase));
            managed.Add(config.Clone());

            string nextYaml = AppendManagedLimeBlock(yaml, managed);
            WriteAtomicUtf8(patchPath, nextYaml);
            onLog?.Invoke($"[MCP] Saved '{config.ServerName}' ({config.Transport}) into {patchPath}");
            return new OperationResult(true, $"Enabled MCP server '{config.DisplayName}' in DSH ({profile}).");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Failed to write MCP config: {ex.Message}");
        }
    }

    public OperationResult RemoveMcpServer(string profile, McpServerConfig config, bool keepSavedPreset, UserPreferences prefs, Action<string>? onLog = null)
    {
        try
        {
            if (keepSavedPreset)
                prefs.SavedMcpServers[config.ServerName] = config.Clone();
            else
                prefs.SavedMcpServers.Remove(config.ServerName);
            UserPrefsService.Save(prefs);

            var patchPath = GetPatchPath(profile);
            if (!File.Exists(patchPath))
                return new OperationResult(true, $"Disabled '{config.DisplayName}'.");

            File.Copy(patchPath, patchPath + ".bak", overwrite: true);
            string yaml = File.ReadAllText(patchPath, Encoding.UTF8);

            var managed = ParseManagedLimeBlock(yaml);
            yaml = RemoveManagedLimeBlock(yaml);
            yaml = RemoveMcpEntryOutsideFastsh(yaml, config.Id, config.ServerName);

            managed.RemoveAll(m =>
                m.ServerName.Equals(config.ServerName, StringComparison.OrdinalIgnoreCase) ||
                m.Id.Equals(config.Id, StringComparison.OrdinalIgnoreCase));

            string nextYaml = managed.Count > 0 ? AppendManagedLimeBlock(yaml, managed) : yaml.TrimEnd() + "\n";
            WriteAtomicUtf8(patchPath, nextYaml);
            onLog?.Invoke($"[MCP] {(keepSavedPreset ? "Disabled" : "Removed")} '{config.ServerName}' from {patchPath}");
            return new OperationResult(true, keepSavedPreset
                ? $"Disabled '{config.DisplayName}' in DSH (settings kept)."
                : $"Removed '{config.DisplayName}' from DSH.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Failed to remove MCP server: {ex.Message}");
        }
    }

    /// <summary>
    /// Scans other local AI client MCP config files installed on this PC to import existing MCP servers in 1 click.
    /// </summary>
    public List<(string SourceClient, McpServerConfig Config)> ScanOtherAiClientMcps()
    {
        var results = new List<(string SourceClient, McpServerConfig Config)>();
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var sources = new (string Client, string Path)[]
        {
            ("Local AI Config", Path.Combine(userProfile, ".gemini", "config", "mcp_config.json")),
            ("Local AI Config", Path.Combine(userProfile, ".gemini", "antigravity", "mcp_config.json")),
            ("Local AI Config", Path.Combine(userProfile, ".claude.json")),
            ("Local AI Config", Path.Combine(userProfile, ".cursor", "mcp.json")),
        };

        foreach (var (client, path) in sources)
        {
            if (!File.Exists(path)) continue;
            try
            {
                var root = JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8))?.AsObject();
                if (root?["mcpServers"] is not JsonObject servers) continue;

                foreach (var kv in servers)
                {
                    if (kv.Value is not JsonObject obj) continue;
                    string name = kv.Key.Trim();
                    if (string.IsNullOrEmpty(name) || !seen.Add(name)) continue;

                    var cfg = new McpServerConfig
                    {
                        Id = MakeMcpId(name),
                        ServerName = name,
                        DisplayName = name,
                        Description = $"Imported from {client}",
                        Category = "Imported",
                        FailOnStartupError = false,
                    };

                    var serverUrl = obj["serverUrl"]?.GetValue<string>() ?? obj["url"]?.GetValue<string>();
                    if (!string.IsNullOrWhiteSpace(serverUrl))
                    {
                        cfg.Transport = "streamable-http";
                        cfg.Url = serverUrl.Trim();
                    }
                    else
                    {
                        cfg.Transport = "stdio";
                        cfg.Command = obj["command"]?.GetValue<string>() ?? "";
                        if (obj["args"] is JsonArray arr)
                        {
                            foreach (var a in arr)
                            {
                                var s = a?.GetValue<string>();
                                if (s is not null) cfg.Args.Add(s);
                            }
                        }
                        if (obj["env"] is JsonObject envObj)
                        {
                            foreach (var ekv in envObj)
                            {
                                var val = ekv.Value?.GetValue<string>();
                                if (val is not null) cfg.Env[ekv.Key] = val;
                            }
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(cfg.Command) || !string.IsNullOrWhiteSpace(cfg.Url))
                        results.Add((client, cfg));
                }
            }
            catch { /* Ignore unreadable config */ }
        }

        return results;
    }

    public static string MakeMcpId(string serverName)
    {
        var slug = Regex.Replace(serverName.Trim().ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
        return string.IsNullOrEmpty(slug) ? "mcp-custom" : (slug.StartsWith("mcp-", StringComparison.Ordinal) ? slug : "mcp-" + slug);
    }

    private static string GetPatchPath(string profile) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh", "profiles", profile, "cordis.patch.yml");

    private static string? DetectLocalReadiness(McpServerConfig cfg)
    {
        if (cfg.Transport.Equals("streamable-http", StringComparison.OrdinalIgnoreCase))
            return cfg.Url;

        if (cfg.ServerName.Equals("Roblox_Studio", StringComparison.OrdinalIgnoreCase))
        {
            var bat = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "mcp.bat");
            return File.Exists(bat) ? "Roblox mcp.bat ready" : "Requires Roblox Studio MCP (mcp.bat)";
        }

        string cmd = (cfg.Command ?? "").Trim();
        string cmdFile = Path.GetFileName(cmd);
        bool usesNpx = cmdFile.Equals("npx", StringComparison.OrdinalIgnoreCase)
            || cmdFile.Equals("npx.cmd", StringComparison.OrdinalIgnoreCase)
            || cmdFile.Equals("node", StringComparison.OrdinalIgnoreCase)
            || cmdFile.Equals("node.exe", StringComparison.OrdinalIgnoreCase)
            || (cmdFile.Equals("cmd.exe", StringComparison.OrdinalIgnoreCase)
                && cfg.Args.Any(a => a.Equals("npx", StringComparison.OrdinalIgnoreCase) || a.EndsWith("npx.cmd", StringComparison.OrdinalIgnoreCase)));

        if (usesNpx)
        {
            bool hasNode = !string.IsNullOrEmpty(FindExecutableOnSystem("npx.cmd", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs", "npx.cmd")));
            if (cfg.Env.TryGetValue("GODOT_PATH", out var gp) && File.Exists(gp))
                return hasNode ? $"Godot + Node/npx ready ({Path.GetFileName(gp)})" : $"Godot found • Auto-installs Node.js on Apply";
            return hasNode ? "Node/npx ready" : "Needs Node.js — auto-installs on Apply";
        }
        if (cmdFile.Equals("uvx", StringComparison.OrdinalIgnoreCase) || cmdFile.Equals("uvx.exe", StringComparison.OrdinalIgnoreCase)
            || cmdFile.Equals("uv", StringComparison.OrdinalIgnoreCase) || cmdFile.Equals("uv.exe", StringComparison.OrdinalIgnoreCase))
        {
            bool hasUv = !string.IsNullOrEmpty(FindUvxExecutable());
            if (cfg.Args.Any(a => a.Equals("mcp-for-blender", StringComparison.OrdinalIgnoreCase)))
                return hasUv ? "uvx mcp-for-blender (installs addon on Apply)" : "Needs uv/uvx — auto-installs on Apply";
            return hasUv ? "uv/uvx ready" : "Needs uv/uvx — auto-installs on Apply";
        }
        if (cfg.ServerName.Equals("fastsh", StringComparison.OrdinalIgnoreCase))
        {
            var fExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "fastsh", "fastsh.exe");
            return File.Exists(fExe) ? "fastsh.exe ready" : "Needs fastsh — auto-downloads on Apply";
        }

        if (File.Exists(cmd))
        {
            if (cfg.ServerName.Equals("blender", StringComparison.OrdinalIgnoreCase))
                return "Blender Lab MCP binary ready (keep Blender open)";
            return "Local binary ready";
        }
        if (cfg.Env.TryGetValue("GHIDRA_INSTALL_DIR", out var gh) && Directory.Exists(gh))
            return "Ghidra + REA ready";
        return null;
    }

    /// <summary>
    /// Ensures all required runtimes and packages needed to run an MCP server are installed (Node.js/npx, Astral uv/uvx,
    /// fastsh, plus warming npm/uv tool caches so DeepSeek Harness launches the MCP cleanly on first run).
    /// </summary>
    public async Task<OperationResult> EnsureMcpPrerequisitesAsync(
        McpServerConfig cfg,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        try
        {
            if (cfg.Transport.Equals("streamable-http", StringComparison.OrdinalIgnoreCase))
            {
                onLog?.Invoke($"[MCP Prereq] {cfg.DisplayName} uses HTTP ({cfg.Url}) — no local CLI install needed.");
                return new OperationResult(true, $"{cfg.DisplayName} HTTP endpoint ready.");
            }

            if (NetworkGuard.OfflineMode)
            {
                string offlineCmd = Path.GetFileName((cfg.Command ?? "").Trim()).ToLowerInvariant();
                bool needsDownload = offlineCmd is "npx" or "npx.cmd" or "node" or "node.exe"
                    ? FindExecutableOnSystem("npx.cmd", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs", "npx.cmd")) is null
                    : offlineCmd is "uvx" or "uvx.exe" or "uv" or "uv.exe" ? FindUvxExecutable() is null : false;

                if (needsDownload)
                    return new OperationResult(false,
                        $"{cfg.DisplayName}: Offline Mode blocks runtime downloads. Install Node.js or uv first, or turn Offline Mode off.");
            }

            string cmd = (cfg.Command ?? "").Trim();
            string cmdLower = Path.GetFileName(cmd).ToLowerInvariant();
            bool isCmdWrappedNpx = cmdLower is "cmd" or "cmd.exe"
                && cfg.Args.Any(a => a.Equals("npx", StringComparison.OrdinalIgnoreCase) || a.EndsWith("npx.cmd", StringComparison.OrdinalIgnoreCase));
            var installedNotes = new List<string>();

            // 1. Node.js / npx runtime + Windows cmd.exe wrapper + npm package pre-warm
            if (cmdLower is "npx" or "npx.cmd" or "node" or "node.exe" || isCmdWrappedNpx)
            {
                string? npxPath = FindExecutableOnSystem("npx.cmd", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs", "npx.cmd"));
                if (string.IsNullOrEmpty(npxPath))
                {
                    onLog?.Invoke($"[MCP Prereq] Node.js/npx not found — installing OpenJS.NodeJS.LTS via winget for {cfg.DisplayName}...");
                    var (code, _) = await RunHelperProcessAsync("winget", "install -e --id OpenJS.NodeJS.LTS --silent --accept-package-agreements --accept-source-agreements", onLog, 180, ct);
                    npxPath = FindExecutableOnSystem("npx.cmd", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs", "npx.cmd"));
                    if (string.IsNullOrEmpty(npxPath))
                        return new OperationResult(false, $"Could not auto-install Node.js (winget exit {code}). Install Node.js LTS from nodejs.org.");
                    installedNotes.Add("Installed Node.js LTS");
                }

                // On Windows, raw `npx` / `npx.cmd` cannot be spawned directly without a shell (ENOENT/EINVAL).
                // Normalize to `cmd.exe /c npx ...` so DeepSeek Harness launches it cleanly every time!
                if (cmdLower is "npx" or "npx.cmd")
                {
                    var origArgs = cfg.Args.ToList();
                    cfg.Command = "cmd.exe";
                    cfg.Args = ["/c", npxPath, .. origArgs];
                    onLog?.Invoke($"[MCP Prereq] Wrapped '{cmd}' via cmd.exe /c for reliable Windows spawning.");
                }
                else if (isCmdWrappedNpx && File.Exists(npxPath))
                {
                    for (int i = 0; i < cfg.Args.Count; i++)
                    {
                        if (cfg.Args[i].Equals("npx", StringComparison.OrdinalIgnoreCase))
                        {
                            cfg.Args[i] = npxPath;
                            break;
                        }
                    }
                }

                // Pre-cache npm package (e.g. @coding-solo/godot-mcp, @runreal/unreal-mcp, rea-agents)
                string? npmPkg = cfg.Args.FirstOrDefault(a =>
                    !a.StartsWith('-')
                    && !a.Equals("/c", StringComparison.OrdinalIgnoreCase)
                    && !a.Equals("npx", StringComparison.OrdinalIgnoreCase)
                    && !a.EndsWith("npx.cmd", StringComparison.OrdinalIgnoreCase)
                    && !a.EndsWith(".mjs", StringComparison.OrdinalIgnoreCase)
                    && !a.EndsWith(".js", StringComparison.OrdinalIgnoreCase)
                    && !a.Equals("mcp", StringComparison.OrdinalIgnoreCase));
                string? npmCmd = FindExecutableOnSystem("npm.cmd", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs", "npm.cmd"));
                if (!string.IsNullOrWhiteSpace(npmPkg) && !string.IsNullOrEmpty(npmCmd))
                {
                    onLog?.Invoke($"[MCP Prereq] Pre-caching npm MCP package '{npmPkg}'...");
                    var (cCode, _) = await RunHelperProcessAsync("cmd.exe", $"/c \"\"{npmCmd}\" cache add {npmPkg}\"", onLog, 90, ct);
                    if (cCode == 0) installedNotes.Add($"Cached {npmPkg}");
                }
            }
            // 2. Astral uv / uvx runtime + Python tool pre-install (Blender MCP, etc.)
            else if (cmdLower is "uvx" or "uvx.exe" or "uv" or "uv.exe")
            {
                string? uvxPath = FindUvxExecutable();
                if (string.IsNullOrEmpty(uvxPath))
                {
                    onLog?.Invoke($"[MCP Prereq] uv/uvx not found — installing Astral uv for {cfg.DisplayName}...");
                    var (code, _) = await RunHelperProcessAsync("winget", "install -e --id astral-sh.uv --silent --accept-package-agreements --accept-source-agreements", onLog, 120, ct);
                    uvxPath = FindUvxExecutable();

                    if (string.IsNullOrEmpty(uvxPath))
                    {
                        onLog?.Invoke("[MCP Prereq] Trying official Astral uv PowerShell installer...");
                        await RunHelperProcessAsync("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"irm https://astral.sh/uv/install.ps1 | iex\"", onLog, 120, ct);
                        uvxPath = FindUvxExecutable();
                    }

                    if (string.IsNullOrEmpty(uvxPath))
                        return new OperationResult(false, $"Could not auto-install uv/uvx (exit {code}). Install from https://docs.astral.sh/uv/");

                    installedNotes.Add("Installed uv/uvx");
                }

                // Point directly to resolved uvx.exe so DSH finds it immediately without a Windows reboot
                if (cmdLower is "uvx" or "uvx.exe" && File.Exists(uvxPath))
                    cfg.Command = uvxPath;

                // Pre-install the Python MCP tool package via uv tool install so dependencies are ready immediately
                string? uvPath = FindUvExecutable();
                string? uvPkg = cfg.Args.FirstOrDefault(a => !a.StartsWith('-'));
                if (!string.IsNullOrWhiteSpace(uvPkg) && !string.IsNullOrEmpty(uvPath))
                {
                    onLog?.Invoke($"[MCP Prereq] Pre-installing Python MCP tool '{uvPkg}' via uv...");
                    var (tCode, _) = await RunHelperProcessAsync(uvPath, $"tool install --upgrade \"{uvPkg}\"", onLog, 120, ct);
                    if (tCode == 0) installedNotes.Add($"Installed {uvPkg}");

                    // For mcp-for-blender, also auto-install the matching Blender addon into Blender's addons folder!
                    if (uvPkg.Equals("mcp-for-blender", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(uvxPath))
                    {
                        onLog?.Invoke("[MCP Prereq] Installing mcp-for-blender addon into detected Blender installations...");
                        var (aCode, _) = await RunHelperProcessAsync(uvxPath, "mcp-for-blender install-addon", onLog, 45, ct);
                        if (aCode == 0) installedNotes.Add("Installed Blender addon");
                    }
                }
            }
            // 3. Fastsh native binary
            else if (cfg.ServerName.Equals("fastsh", StringComparison.OrdinalIgnoreCase) || cmdLower is "fastsh" or "fastsh.exe")
            {
                string fastshDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "fastsh");
                string fastshExe = Path.Combine(fastshDir, "fastsh.exe");
                if (!File.Exists(fastshExe))
                {
                    Directory.CreateDirectory(fastshDir);
                    onLog?.Invoke("[MCP Prereq] Downloading fastsh v1.4.3 Windows binary...");
                    var dl = await AppInstallerService.DownloadFileAsync(DshPluginService.FastshReleaseUrlX64, fastshExe, "fastsh v1.4.3", null, onLog, ct);
                    if (!dl.Success) return dl;
                    installedNotes.Add("Downloaded fastsh v1.4.3");
                }
                cfg.Command = fastshExe;
            }
            // 4. Roblox Studio check
            else if (cfg.ServerName.Equals("Roblox_Studio", StringComparison.OrdinalIgnoreCase))
            {
                string bat = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "mcp.bat");
                if (!File.Exists(bat))
                    onLog?.Invoke("[MCP Prereq] Note: Roblox Studio's mcp.bat was not found yet — enable Assistant MCP inside Roblox Studio.");
            }

            string summary = installedNotes.Count > 0
                ? $"{cfg.DisplayName}: {string.Join(", ", installedNotes)}"
                : $"{cfg.DisplayName}: prerequisites verified";
            return new OperationResult(true, summary);
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Prerequisite setup failed for {cfg.DisplayName}: {ex.Message}");
        }
    }

    private static string? FindUvxExecutable()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return FindExecutableOnSystem(
            "uvx.exe",
            Path.Combine(userProfile, ".local", "bin", "uvx.exe"),
            Path.Combine(userProfile, ".cargo", "bin", "uvx.exe"),
            Path.Combine(localAppData, "Microsoft", "WinGet", "Links", "uvx.exe"));
    }

    private static string? FindUvExecutable()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return FindExecutableOnSystem(
            "uv.exe",
            Path.Combine(userProfile, ".local", "bin", "uv.exe"),
            Path.Combine(userProfile, ".cargo", "bin", "uv.exe"),
            Path.Combine(localAppData, "Microsoft", "WinGet", "Links", "uv.exe"));
    }

    private static string? FindExecutableOnSystem(string fileName, params string[] extraCandidates)
    {
        foreach (var cand in extraCandidates)
        {
            if (!string.IsNullOrWhiteSpace(cand) && File.Exists(cand))
                return cand;
        }
        var pathEnv = (Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Process) ?? "") + ";" +
                      (Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? "") + ";" +
                      (Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine) ?? "");
        foreach (var dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var full = Path.Combine(dir, fileName);
                if (File.Exists(full)) return full;
            }
            catch { /* Ignore invalid PATH segment */ }
        }
        return null;
    }

    private static async Task<(int ExitCode, string Output)> RunHelperProcessAsync(
        string fileName,
        string arguments,
        Action<string>? onLog,
        int timeoutSeconds,
        CancellationToken ct)
    {
        var sb = new StringBuilder();
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        using var proc = new Process { StartInfo = psi };
        proc.OutputDataReceived += (_, e) => { if (e.Data is not null) { lock (sb) sb.AppendLine(e.Data); onLog?.Invoke(e.Data); } };
        proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) { lock (sb) sb.AppendLine(e.Data); onLog?.Invoke(e.Data); } };
        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        try
        {
            await proc.WaitForExitAsync(timeoutCts.Token);
            return (proc.ExitCode, sb.ToString());
        }
        catch (OperationCanceledException)
        {
            try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { /* Ignore */ }
            return (-1, sb.ToString());
        }
    }

    // ==================== LIGHTWEIGHT SAFE YAML PARSER & SERIALIZER FOR DSH cordis.patch.yml ====================
    private sealed record ParsedMcpEntry(McpServerConfig Config, bool InFastshBlock);

    private static List<ParsedMcpEntry> ParseDshMcpEntries(string patchPath)
    {
        var list = new List<ParsedMcpEntry>();
        if (!File.Exists(patchPath)) return list;

        var lines = File.ReadAllLines(patchPath, Encoding.UTF8);
        bool inFastsh = false;

        for (int i = 0; i < lines.Length; i++)
        {
            string trimmed = lines[i].Trim();
            if (trimmed == "# fastsh:start") { inFastsh = true; continue; }
            if (trimmed == "# fastsh:end") { inFastsh = false; continue; }

            // Look for "- id: ..." followed within 2 lines by name: "@deepseek-ai/dsh-mcp-client"
            var idMatch = Regex.Match(lines[i], @"^(\s*)-\s+id:\s*(.+)$");
            if (!idMatch.Success) continue;

            int baseIndent = idMatch.Groups[1].Value.Length;
            string entryId = UnquoteYaml(idMatch.Groups[2].Value);

            // Collect block lines belonging to this list item
            var block = new List<string> { lines[i] };
            int j = i + 1;
            while (j < lines.Length)
            {
                string l = lines[j];
                string lt = l.Trim();
                if (lt.StartsWith('#')) break;
                if (lt.Length == 0) { j++; continue; }
                int ind = CountLeadingSpaces(l);
                if (ind <= baseIndent) break;
                block.Add(l);
                j++;
            }

            if (!block.Any(l => l.Contains("@deepseek-ai/dsh-mcp-client", StringComparison.OrdinalIgnoreCase)))
                continue;

            var cfg = ParseSingleMcpBlock(entryId, block);
            if (cfg is not null)
                list.Add(new ParsedMcpEntry(cfg, inFastsh));
            i = j - 1;
        }

        return list;
    }

    private static McpServerConfig? ParseSingleMcpBlock(string entryId, List<string> block)
    {
        var cfg = new McpServerConfig { Id = entryId };
        bool inArgs = false;
        bool inEnv = false;
        bool inHeaders = false;
        int sectionIndent = 0;

        foreach (var raw in block.Skip(1))
        {
            string trimmed = raw.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#')) continue;
            int ind = CountLeadingSpaces(raw);

            if ((inArgs || inEnv || inHeaders) && ind <= sectionIndent)
            {
                inArgs = inEnv = inHeaders = false;
            }

            if (inArgs && trimmed.StartsWith("- ", StringComparison.Ordinal))
            {
                cfg.Args.Add(UnquoteYaml(trimmed[2..]));
                continue;
            }
            if (inEnv)
            {
                int colon = trimmed.IndexOf(':');
                if (colon > 0)
                    cfg.Env[UnquoteYaml(trimmed[..colon])] = UnquoteYaml(trimmed[(colon + 1)..]);
                continue;
            }
            if (inHeaders)
            {
                int colon = trimmed.IndexOf(':');
                if (colon > 0)
                    cfg.Headers[UnquoteYaml(trimmed[..colon])] = UnquoteYaml(trimmed[(colon + 1)..]);
                continue;
            }

            int c = trimmed.IndexOf(':');
            if (c <= 0) continue;
            string key = trimmed[..c].Trim();
            string val = trimmed[(c + 1)..].Trim();

            switch (key)
            {
                case "serverName": cfg.ServerName = UnquoteYaml(val); break;
                case "transport": cfg.Transport = UnquoteYaml(val); break;
                case "command": cfg.Command = UnquoteYaml(val); break;
                case "url": cfg.Url = UnquoteYaml(val); break;
                case "failOnStartupError": cfg.FailOnStartupError = val.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                case "args":
                    if (val == "[]") cfg.Args.Clear();
                    else { inArgs = true; sectionIndent = ind; }
                    break;
                case "env":
                    inEnv = true; sectionIndent = ind;
                    break;
                case "headers":
                    inHeaders = true; sectionIndent = ind;
                    break;
            }
        }

        if (string.IsNullOrWhiteSpace(cfg.ServerName))
            cfg.ServerName = entryId.StartsWith("mcp-", StringComparison.OrdinalIgnoreCase) ? entryId[4..] : entryId;
        return cfg;
    }

    private static List<McpServerConfig> ParseManagedLimeBlock(string yaml)
    {
        var list = new List<McpServerConfig>();
        int s = yaml.IndexOf(BlockStart, StringComparison.Ordinal);
        int e = yaml.IndexOf(BlockEnd, StringComparison.Ordinal);
        if (s < 0 || e < s) return list;

        string sub = yaml.Substring(s, e - s);
        var tmpFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tmpFile, sub, new UTF8Encoding(false));
            list.AddRange(ParseDshMcpEntries(tmpFile).Select(x => x.Config));
        }
        finally
        {
            try { File.Delete(tmpFile); } catch { /* Ignore */ }
        }
        return list;
    }

    private static string RemoveManagedLimeBlock(string yaml)
    {
        int s = yaml.IndexOf(BlockStart, StringComparison.Ordinal);
        if (s < 0) return yaml;
        int e = yaml.IndexOf(BlockEnd, s, StringComparison.Ordinal);
        if (e < 0) return yaml;
        int afterEnd = e + BlockEnd.Length;
        while (afterEnd < yaml.Length && (yaml[afterEnd] == '\r' || yaml[afterEnd] == '\n'))
            afterEnd++;
        return yaml[..s].TrimEnd() + "\n" + yaml[afterEnd..];
    }

    private static string RemoveMcpEntryOutsideFastsh(string yaml, string entryId, string serverName)
    {
        var lines = yaml.Replace("\r\n", "\n").Split('\n').ToList();
        bool inFastsh = false;

        for (int i = 0; i < lines.Count; i++)
        {
            string t = lines[i].Trim();
            if (t == "# fastsh:start") { inFastsh = true; continue; }
            if (t == "# fastsh:end") { inFastsh = false; continue; }
            if (inFastsh) continue;

            var m = Regex.Match(lines[i], @"^(\s*)-\s+id:\s*(.+)$");
            if (!m.Success) continue;

            int baseIndent = m.Groups[1].Value.Length;
            string foundId = UnquoteYaml(m.Groups[2].Value);

            int j = i + 1;
            while (j < lines.Count)
            {
                string l = lines[j];
                string lt = l.Trim();
                if (lt.StartsWith('#')) break;
                if (lt.Length == 0) { j++; continue; }
                if (CountLeadingSpaces(l) <= baseIndent) break;
                j++;
            }

            var slice = lines.GetRange(i, j - i);
            bool isMcp = slice.Any(l => l.Contains("@deepseek-ai/dsh-mcp-client", StringComparison.OrdinalIgnoreCase));
            bool matchesName = slice.Any(l => Regex.IsMatch(l, $@"^\s*serverName:\s*['""]?{Regex.Escape(serverName)}['""]?\s*$", RegexOptions.IgnoreCase));
            if (isMcp && (foundId.Equals(entryId, StringComparison.OrdinalIgnoreCase) || matchesName))
            {
                lines.RemoveRange(i, j - i);
                i--;
            }
        }

        // Clean up any now-empty "- insert:" block (where the next non-empty line is another top-level "-" or comment or EOF)
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Trim() != "- insert:") continue;
            int next = i + 1;
            while (next < lines.Count && string.IsNullOrWhiteSpace(lines[next])) next++;
            if (next >= lines.Count || CountLeadingSpaces(lines[next]) == 0)
            {
                lines.RemoveAt(i);
                i--;
            }
        }

        return string.Join("\n", lines);
    }

    private static string AppendManagedLimeBlock(string yaml, List<McpServerConfig> servers)
    {
        var sb = new StringBuilder();
        sb.Append(yaml.TrimEnd());
        if (sb.Length > 0) sb.Append('\n');
        sb.AppendLine(BlockStart);
        sb.AppendLine("- insert:");

        foreach (var s in servers)
        {
            sb.AppendLine($"    - id: {QuoteYamlIfNeeded(string.IsNullOrWhiteSpace(s.Id) ? MakeMcpId(s.ServerName) : s.Id)}");
            sb.AppendLine("      name: \"@deepseek-ai/dsh-mcp-client\"");
            sb.AppendLine("      config:");
            sb.AppendLine($"        serverName: {QuoteYamlIfNeeded(s.ServerName)}");
            sb.AppendLine($"        transport: {QuoteYamlIfNeeded(s.Transport)}");

            if (s.Transport.Equals("streamable-http", StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine($"        url: {QuoteYamlString(s.Url)}");
                if (s.Headers.Count > 0)
                {
                    sb.AppendLine("        headers:");
                    foreach (var kv in s.Headers)
                        sb.AppendLine($"          {QuoteYamlIfNeeded(kv.Key)}: {QuoteYamlString(kv.Value)}");
                }
            }
            else
            {
                sb.AppendLine($"        command: {QuoteYamlString(s.Command)}");
                if (s.Args.Count > 0)
                {
                    sb.AppendLine("        args:");
                    foreach (var a in s.Args)
                        sb.AppendLine($"          - {QuoteYamlString(a)}");
                }
                else
                {
                    sb.AppendLine("        args: []");
                }

                if (s.Env.Count > 0)
                {
                    sb.AppendLine("        env:");
                    foreach (var kv in s.Env)
                        sb.AppendLine($"          {QuoteYamlIfNeeded(kv.Key)}: {QuoteYamlString(kv.Value)}");
                }
            }

            sb.AppendLine($"        failOnStartupError: {(s.FailOnStartupError ? "true" : "false")}");
        }

        sb.AppendLine(BlockEnd);
        return sb.ToString();
    }

    private static string QuoteYamlString(string val) =>
        JsonSerializer.Serialize(val ?? "");

    private static string QuoteYamlIfNeeded(string val)
    {
        if (string.IsNullOrEmpty(val)) return "\"\"";
        if (Regex.IsMatch(val, @"^[A-Za-z0-9_.\-]+$")) return val;
        return QuoteYamlString(val);
    }

    private static string UnquoteYaml(string raw)
    {
        string s = raw.Trim();
        if (s.Length >= 2 && s[0] == '"' && s[^1] == '"')
        {
            try { return JsonSerializer.Deserialize<string>(s) ?? s[1..^1]; }
            catch { return s[1..^1]; }
        }
        if (s.Length >= 2 && s[0] == '\'' && s[^1] == '\'')
            return s[1..^1].Replace("''", "'");
        return s;
    }

    private static int CountLeadingSpaces(string s)
    {
        int n = 0;
        while (n < s.Length && s[n] == ' ') n++;
        return n;
    }

    private static void WriteAtomicUtf8(string path, string content)
    {
        var tmp = path + ".lime-tmp";
        File.WriteAllText(tmp, content, new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }

    private static string? FindFirstExe(string rootDir, string pattern, bool searchSubdirs = false)
    {
        if (!Directory.Exists(rootDir)) return null;
        try
        {
            var opt = searchSubdirs ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            return Directory.GetFiles(rootDir, pattern, opt).OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        }
        catch { return null; }
    }

    private static string? FindFirstDir(string rootDir, string pattern)
    {
        if (!Directory.Exists(rootDir)) return null;
        try
        {
            return Directory.GetDirectories(rootDir, pattern, SearchOption.TopDirectoryOnly)
                .OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        }
        catch { return null; }
    }

    private static string? FindGhidraDir(string mcpServersDir)
    {
        if (!Directory.Exists(mcpServersDir)) return null;
        try
        {
            foreach (var d in Directory.GetDirectories(mcpServersDir, "ghidra*", SearchOption.TopDirectoryOnly))
            {
                var nested = Directory.GetDirectories(d, "ghidra*", SearchOption.TopDirectoryOnly).FirstOrDefault();
                if (!string.IsNullOrEmpty(nested)) return nested;
                return d;
            }
        }
        catch { /* Ignore */ }
        return null;
    }

    /// <summary>
    /// Live health probe for an MCP server: pings HTTP/streamable-http endpoints (measuring ms latency)
    /// or verifies that the stdio command binary / runtime (npx, uvx, exe, bat) exists on disk / PATH.
    /// </summary>
    public static async Task<(bool Ok, string Message)> TestMcpServerAsync(McpServerConfig cfg, CancellationToken ct = default)
    {
        if (cfg.Transport.Equals("streamable-http", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(cfg.Url))
        {
            var sw = Stopwatch.StartNew();
            try
            {
                using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(3) };
                using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, cfg.Url);
                using var resp = await http.SendAsync(req, ct);
                sw.Stop();
                // MCP streamable-http servers often return 200, 400, 405, or 406 on GET — any HTTP response means the port is alive!
                return (true, $"Reachable at {cfg.Url} (HTTP {(int)resp.StatusCode}, {sw.ElapsedMilliseconds} ms)");
            }
            catch (Exception ex)
            {
                string hint = cfg.Url.Contains("127.0.0.1") || cfg.Url.Contains("localhost")
                    ? $"Local server not listening on {cfg.Url} — launch {cfg.DisplayName.Replace(" MCP", "")} first."
                    : $"Could not reach {cfg.Url}: {ex.Message}";
                return (false, hint);
            }
        }

        // Stdio transport: run a real MCP JSON-RPC `initialize` handshake so Test proves the server actually starts!
        string cmd = cfg.Command.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(cmd))
            return (false, "No command configured for stdio MCP server.");

        string cmdLower = Path.GetFileName(cmd).ToLowerInvariant();
        if (cmdLower is "npx" or "npx.cmd")
            return (false, "Raw 'npx' cannot spawn directly on Windows — toggle OFF/ON or press Apply & Save to wrap via cmd.exe /c.");

        if (Path.IsPathRooted(cmd) && !File.Exists(cmd))
            return (false, $"Binary missing: {cmd}");

        var swStdio = Stopwatch.StartNew();
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = cmd,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var a in cfg.Args)
                psi.ArgumentList.Add(a);
            foreach (var kv in cfg.Env)
                psi.Environment[kv.Key] = kv.Value;

            using var proc = Process.Start(psi);
            if (proc is null)
                return (false, $"Could not start '{cmd}'.");

            const string initJson =
                "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2024-11-05\",\"capabilities\":{},\"clientInfo\":{\"name\":\"lime-hub-test\",\"version\":\"2.6.1\"}}}";

            await proc.StandardInput.WriteLineAsync(initJson);
            await proc.StandardInput.FlushAsync();

            var errLines = new List<string>();
            var errTask = Task.Run(async () =>
            {
                try
                {
                    while (await proc.StandardError.ReadLineAsync() is { } line)
                    {
                        if (!string.IsNullOrWhiteSpace(line) && errLines.Count < 12)
                            errLines.Add(line.Trim());
                    }
                }
                catch { }
            }, ct);

            string? matchedResult = null;
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));

            try
            {
                while (!timeoutCts.IsCancellationRequested)
                {
                    var line = await proc.StandardOutput.ReadLineAsync(timeoutCts.Token);
                    if (line is null) break;
                    if (line.Contains("\"result\"", StringComparison.Ordinal) && line.Contains("\"jsonrpc\"", StringComparison.Ordinal))
                    {
                        matchedResult = line;
                        break;
                    }
                }
            }
            catch (OperationCanceledException) { }

            try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
            try { await Task.WhenAny(errTask, Task.Delay(300, ct)); } catch { }
            swStdio.Stop();

            if (!string.IsNullOrEmpty(matchedResult))
            {
                string serverLabel = cfg.DisplayName;
                try
                {
                    var node = JsonNode.Parse(matchedResult);
                    string? sName = node?["result"]?["serverInfo"]?["name"]?.GetValue<string>();
                    string? sVer = node?["result"]?["serverInfo"]?["version"]?.GetValue<string>();
                    if (!string.IsNullOrWhiteSpace(sName))
                        serverLabel = string.IsNullOrWhiteSpace(sVer) ? sName : $"{sName} v{sVer}";
                }
                catch { }
                return (true, $"MCP handshake OK — {serverLabel} ({swStdio.ElapsedMilliseconds} ms)");
            }

            string errHint = errLines.LastOrDefault() ?? "No MCP response within 10s (check if host app/addon is running).";
            if (errHint.Length > 150) errHint = errHint[..150] + "…";
            return (false, $"MCP did not respond: {errHint}");
        }
        catch (Exception ex)
        {
            return (false, $"Failed to launch MCP: {ex.Message}");
        }
    }
}
