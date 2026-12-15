using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

namespace LocalAIStarterPack.Services;

public sealed record ResolvedStrataRuntime(
    bool IsAvailable,
    bool IsBundled,
    string SourceLabel,
    string? RootDir,
    string? NodeExePath,
    string? HostEntryPath,
    string? HostDistDir,
    string? ControlDir,
    string? DesktopExePath,
    string? Version);

public sealed record ResolvedDshRuntime(
    bool IsAvailable,
    bool IsBundled,
    string SourceLabel,
    string? RootDir,
    string? CliCmdPath,
    string? PrimaryRuntimeDir,
    string? DesktopExePath,
    string? Version);

/// <summary>
/// Resolves Strata and DeepSeek Harness headless runtimes in unified priority order:
/// 1. Bundled alongside LIME Harness.exe (<AppDir>\runtimes\strata and <AppDir>\runtimes\dsh)
/// 2. Managed private runtimes under %LOCALAPPDATA%\LimeHub\runtimes\
/// 3. Existing Windows installs under %LOCALAPPDATA%\Programs\Strata and %LOCALAPPDATA%\Programs\DeepSeek Harness
///
/// This guarantees that unified portable builds run 100% self-contained from LIME Harness,
/// while developer builds and upgrades seamlessly pick up existing installations and ~/.dsh plugins.
/// </summary>
public static class BundledRuntimeService
{
    public static string AppRuntimesRoot => Path.Combine(AppContext.BaseDirectory, "runtimes");

    public static string ManagedRuntimesRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LimeHub",
        "runtimes");

    public static ResolvedStrataRuntime ResolveStrataRuntime()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var candidates = new (string Label, bool Bundled, string Root)[]
        {
            ("Bundled in LIME Harness", true, Path.Combine(AppRuntimesRoot, "strata")),
            ("LIME Harness Managed Runtime", true, Path.Combine(ManagedRuntimesRoot, "strata")),
            ("Strata Desktop Install", false, Path.Combine(localAppData, "Programs", "Strata")),
        };

        foreach (var (label, bundled, root) in candidates)
        {
            if (!Directory.Exists(root)) continue;

            var nodeExe = FirstExisting(
                Path.Combine(root, "node", "node.exe"),
                Path.Combine(root, "resources", "node", "node.exe"),
                Path.Combine(root, "node.exe"));

            var hostEntry = FirstExisting(
                Path.Combine(root, "host", "server", "index.mjs"),
                Path.Combine(root, "resources", "host", "server", "index.mjs"),
                Path.Combine(root, "app", "host", "server", "index.mjs"));

            var hostDist = FirstExistingDir(
                Path.Combine(root, "host", "dist"),
                Path.Combine(root, "resources", "host", "dist"),
                Path.Combine(root, "app", "host", "dist"));

            var controlDir = FirstExistingDir(
                Path.Combine(root, "control"),
                Path.Combine(root, "resources", "control"),
                Path.Combine(localAppData, "Strata", "control"));

            var desktopExe = FirstExisting(
                Path.Combine(root, "strata-desktop.exe"));

            // Headless host works whenever host/server/index.mjs + a Node executable exist (bundled or system node)
            if (hostEntry is not null && (nodeExe is not null || !string.IsNullOrEmpty(FindSystemNode())))
            {
                string? ver = ReadStrataVersion(root, desktopExe);
                return new ResolvedStrataRuntime(
                    IsAvailable: true,
                    IsBundled: bundled,
                    SourceLabel: label,
                    RootDir: root,
                    NodeExePath: nodeExe ?? FindSystemNode(),
                    HostEntryPath: hostEntry,
                    HostDistDir: hostDist ?? Path.GetDirectoryName(Path.GetDirectoryName(hostEntry)),
                    ControlDir: controlDir,
                    DesktopExePath: desktopExe,
                    Version: ver);
            }

            if (desktopExe is not null)
            {
                return new ResolvedStrataRuntime(
                    IsAvailable: true,
                    IsBundled: bundled,
                    SourceLabel: label,
                    RootDir: root,
                    NodeExePath: nodeExe,
                    HostEntryPath: hostEntry,
                    HostDistDir: hostDist,
                    ControlDir: controlDir,
                    DesktopExePath: desktopExe,
                    Version: ReadStrataVersion(root, desktopExe));
            }
        }

        return new ResolvedStrataRuntime(false, false, "Not installed", null, null, null, null, null, null, null);
    }

    public static ResolvedDshRuntime ResolveDshRuntime()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var candidates = new (string Label, bool Bundled, string Root)[]
        {
            ("Bundled in LIME Harness", true, Path.Combine(AppRuntimesRoot, "dsh")),
            ("LIME Harness Managed Runtime", true, Path.Combine(ManagedRuntimesRoot, "dsh")),
            ("DeepSeek Harness Install", false, Path.Combine(localAppData, "Programs", "DeepSeek Harness")),
        };

        foreach (var (label, bundled, root) in candidates)
        {
            if (!Directory.Exists(root)) continue;

            var cliCmd = FirstExisting(
                Path.Combine(root, "runtime", "cli", "bin", "dsh.cmd"),
                Path.Combine(root, "cli", "bin", "dsh.cmd"),
                Path.Combine(root, "resources", "runtime", "cli", "bin", "dsh.cmd"),
                Path.Combine(root, "bin", "dsh.cmd"));

            var primaryRuntime = FirstExistingDir(
                Path.Combine(root, "runtime", "primary-runtime"),
                Path.Combine(root, "primary-runtime"),
                Path.Combine(root, "resources", "runtime", "primary-runtime"),
                Path.Combine(userProfile, ".dsh", "dsh-runtimes", "dsh-primary-runtime"));

            var desktopExe = FirstExisting(
                Path.Combine(root, "DeepSeek Harness.exe"));

            if (cliCmd is not null || desktopExe is not null)
            {
                string? ver = ReadDshVersion(root, primaryRuntime, userProfile, localAppData);
                return new ResolvedDshRuntime(
                    IsAvailable: true,
                    IsBundled: bundled,
                    SourceLabel: label,
                    RootDir: root,
                    CliCmdPath: cliCmd,
                    PrimaryRuntimeDir: primaryRuntime,
                    DesktopExePath: desktopExe,
                    Version: ver);
            }
        }

        return new ResolvedDshRuntime(false, false, "Not installed", null, null, null, null, null);
    }

    public static string? FindSystemNode()
    {
        try
        {
            var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var segment in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var cand = Path.Combine(segment.Trim(), "node.exe");
                if (File.Exists(cand)) return cand;
            }
        }
        catch { /* Ignore */ }
        return null;
    }

    private static string? ReadStrataVersion(string root, string? desktopExe)
    {
        var manifest = FirstExisting(
            Path.Combine(root, "version.txt"),
            Path.Combine(root, "host", "package.json"),
            Path.Combine(root, "resources", "host", "package.json"));

        if (manifest is not null)
        {
            try
            {
                var text = File.ReadAllText(manifest, Encoding.UTF8).Trim();
                if (manifest.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    var v = JsonNode.Parse(text)?["version"]?.GetValue<string>();
                    if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
                }
                else if (!string.IsNullOrWhiteSpace(text))
                {
                    return text.TrimStart('v', 'V');
                }
            }
            catch { /* Ignore */ }
        }

        if (desktopExe is not null && File.Exists(desktopExe))
        {
            try
            {
                var vi = FileVersionInfo.GetVersionInfo(desktopExe);
                var raw = string.IsNullOrWhiteSpace(vi.ProductVersion) ? vi.FileVersion : vi.ProductVersion;
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    int plus = raw.IndexOf('+');
                    return (plus > 0 ? raw[..plus] : raw).Trim();
                }
            }
            catch { /* Ignore */ }
        }

        return null;
    }

    private static string? ReadDshVersion(string root, string? primaryRuntime, string userProfile, string localAppData)
    {
        var candidates = new[]
        {
            primaryRuntime is not null ? Path.Combine(primaryRuntime, "runtime.json") : "",
            Path.Combine(root, "runtime", "versions.json"),
            Path.Combine(root, "resources", "runtime", "versions.json"),
            Path.Combine(root, "version.txt"),
        };

        foreach (var f in candidates)
        {
            if (string.IsNullOrEmpty(f) || !File.Exists(f)) continue;
            try
            {
                var text = File.ReadAllText(f, Encoding.UTF8).Trim();
                if (f.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    var node = JsonNode.Parse(text)?.AsObject();
                    var v = node?["desktopVersion"]?.GetValue<string>() ?? node?["dsh"]?.GetValue<string>() ?? node?["version"]?.GetValue<string>();
                    if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
                }
                else if (!string.IsNullOrWhiteSpace(text))
                {
                    return text.TrimStart('v', 'V');
                }
            }
            catch { /* Ignore */ }
        }

        return AppInstallerService.DetectDshDesktopVersion(userProfile, localAppData);
    }

    private static string? FirstExisting(params string[] paths)
    {
        foreach (var p in paths)
            if (!string.IsNullOrWhiteSpace(p) && File.Exists(p)) return p;
        return null;
    }

    private static string? FirstExistingDir(params string[] paths)
    {
        foreach (var p in paths)
            if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p)) return p;
        return null;
    }
}
