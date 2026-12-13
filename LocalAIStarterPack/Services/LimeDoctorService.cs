using System.Diagnostics;
using System.Net.Http;

namespace LocalAIStarterPack.Services;

public enum DoctorSeverity
{
    Ok,
    Warning,
    Error,
}

public sealed class DoctorCheckItem
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public DoctorSeverity Severity { get; init; }
    public string? FixActionId { get; init; }
    public string? FixButtonLabel { get; init; }
}

/// <summary>
/// One-click Local AI Stack Diagnostics ("Doctor") inspecting Strata loopback API health,
/// cordis.patch.yml bridge validity, MCP runtimes (Node/npx &amp; uv/uvx), DSH plugin SemVer compatibility,
/// and leftover backup cleanup.
/// </summary>
public static class LimeDoctorService
{
    private static readonly HttpClient LocalHttp = new() { Timeout = TimeSpan.FromMilliseconds(1200) };

    public static async Task<List<DoctorCheckItem>> RunDiagnosticsAsync(
        CoreAppsSnapshot apps,
        DshEnvironmentSnapshot dsh,
        DshMcpSnapshot mcp,
        StrataEnvironmentSnapshot strata)
    {
        var list = new List<DoctorCheckItem>();

        // 1. Strata Desktop & Loopback API :47831
        bool apiUp = false;
        int modelCount = 0;
        try
        {
            using var resp = await LocalHttp.GetAsync($"{AppInstallerService.StrataLocalBaseUrl}/models");
            apiUp = resp.IsSuccessStatusCode;
            if (apiUp)
            {
                var body = await resp.Content.ReadAsStringAsync();
                if (body.Contains("\"id\"")) modelCount = 1;
            }
        }
        catch { }

        if (!apps.StrataInstalled)
        {
            list.Add(new DoctorCheckItem
            {
                Id = "strata",
                Title = "Strata Desktop not installed",
                Detail = "Local LLM engine is missing. Install Strata Desktop from the Setup tab.",
                Severity = DoctorSeverity.Error,
                FixActionId = "install_strata",
                FixButtonLabel = "Install Strata",
            });
        }
        else if (!apiUp)
        {
            list.Add(new DoctorCheckItem
            {
                Id = "strata_api",
                Title = "Strata local API (127.0.0.1:47831) is offline",
                Detail = apps.StrataRunning
                    ? "Strata is open, but the local OpenAI server is not responding yet (load a model in Strata)."
                    : "Strata Desktop is closed — launch Strata so DeepSeek Harness can reach local models.",
                Severity = DoctorSeverity.Warning,
                FixActionId = "launch_strata",
                FixButtonLabel = "Launch Strata",
            });
        }
        else
        {
            list.Add(new DoctorCheckItem
            {
                Id = "strata_api",
                Title = "Strata local API healthy (127.0.0.1:47831)",
                Detail = modelCount > 0 ? "Local OpenAI endpoint is live and serving a loaded model." : "Endpoint reachable (no model loaded yet).",
                Severity = DoctorSeverity.Ok,
            });
        }

        // 2. Strata <-> DSH Bridge & cordis.patch.yml integrity
        if (!apps.StrataBridgeConfigured)
        {
            list.Add(new DoctorCheckItem
            {
                Id = "bridge",
                Title = "Strata ↔ DeepSeek Harness bridge not wired",
                Detail = $"cordis.patch.yml in profile '{dsh.ActiveProfile}' is missing the 127.0.0.1:47831 local provider.",
                Severity = DoctorSeverity.Error,
                FixActionId = "fix_bridge",
                FixButtonLabel = "Connect Bridge",
            });
        }
        else
        {
            list.Add(new DoctorCheckItem
            {
                Id = "bridge",
                Title = "Strata ↔ DSH bridge wired",
                Detail = $"{apps.StrataBridgeModelCount} model entries configured in cordis.patch.yml.",
                Severity = DoctorSeverity.Ok,
            });
        }

        // 3. DSH Plugin SemVer Compatibility
        if (dsh.IncompatibleInstalledCount > 0)
        {
            list.Add(new DoctorCheckItem
            {
                Id = "plugin_compat",
                Title = $"{dsh.IncompatibleInstalledCount} plugin(s) incompatible with DSH v{dsh.DshHostVersion ?? "?"}",
                Detail = "Some installed plugins require a different DeepSeek Harness version. Update plugins or downgrade DSH.",
                Severity = DoctorSeverity.Warning,
                FixActionId = "open_plugins",
                FixButtonLabel = "Inspect Plugins",
            });
        }
        else if (dsh.IsDshInstalled)
        {
            list.Add(new DoctorCheckItem
            {
                Id = "plugin_compat",
                Title = "All installed DSH plugins compatible",
                Detail = $"{dsh.Plugins.Count(p => p.IsInstalled)} plugin(s) verified against DeepSeek Harness v{dsh.DshHostVersion ?? "?"}.",
                Severity = DoctorSeverity.Ok,
            });
        }

        // 4. MCP Runtimes (Node/npx & uv/uvx)
        bool needsNode = mcp.Servers.Any(s => s.IsInDsh && s.Config.Command.Equals("npx", StringComparison.OrdinalIgnoreCase));
        bool needsUv = mcp.Servers.Any(s => s.IsInDsh && s.Config.Command.Equals("uvx", StringComparison.OrdinalIgnoreCase));
        bool hasNode = HasExecutable("npx");
        bool hasUv = HasExecutable("uvx");

        if ((needsNode && !hasNode) || (needsUv && !hasUv))
        {
            var missing = new List<string>();
            if (needsNode && !hasNode) missing.Add("Node.js (npx)");
            if (needsUv && !hasUv) missing.Add("Astral uv (uvx)");
            list.Add(new DoctorCheckItem
            {
                Id = "mcp_runtimes",
                Title = $"Missing MCP runtime(s): {string.Join(", ", missing)}",
                Detail = "One or more active MCP servers need these runtimes to launch.",
                Severity = DoctorSeverity.Error,
                FixActionId = "install_runtimes",
                FixButtonLabel = "Install Runtimes",
            });
        }
        else
        {
            list.Add(new DoctorCheckItem
            {
                Id = "mcp_runtimes",
                Title = "MCP runtimes ready",
                Detail = $"npx: {(hasNode ? "OK" : "Not needed")}  •  uvx: {(hasUv ? "OK" : "Not needed")}  •  {mcp.ActiveCount} active MCP(s).",
                Severity = DoctorSeverity.Ok,
            });
        }

        // 5. Leftover .bak cleanup check in Strata configs
        int bakCount = 0;
        try
        {
            if (Directory.Exists(strata.DataDir))
                bakCount = Directory.EnumerateFiles(strata.DataDir, "*.bak", SearchOption.AllDirectories).Count();
        }
        catch { }

        if (bakCount > 12)
        {
            list.Add(new DoctorCheckItem
            {
                Id = "bak_cleanup",
                Title = $"{bakCount} old .bak backup files in Strata folder",
                Detail = "Safe to prune older backups (keeps the newest backup per model).",
                Severity = DoctorSeverity.Warning,
                FixActionId = "prune_baks",
                FixButtonLabel = "Prune Old .bak",
            });
        }

        return list;
    }

    private static bool HasExecutable(string name)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = "where.exe",
                Arguments = name,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (p is null) return false;
            p.WaitForExit(1500);
            return p.ExitCode == 0;
        }
        catch { return false; }
    }
}
