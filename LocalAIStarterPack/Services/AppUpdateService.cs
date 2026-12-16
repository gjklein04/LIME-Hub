using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LocalAIStarterPack.Services;

public sealed class LimeUpdateInfo
{
    public string Version { get; set; } = "";
    public string TagName { get; set; } = "";
    public string DownloadUrl { get; set; } = "";
    public string AssetName { get; set; } = "";
    public long SizeBytes { get; set; }
    public bool IsZip { get; set; }
    public bool IsInstaller { get; set; }
    public string Sha256 { get; set; } = "";
}

/// <summary>
/// Result of a GitHub release check. Info is null when the running build is current.
/// Error explains an offline block, a failed request or a release with no usable file.
/// </summary>
public sealed record LimeUpdateCheckResult(LimeUpdateInfo? Info, string? Error);

/// <summary>
/// Checks the official LIME Harness GitHub releases and updates the running LIME Harness.exe in place.
/// Only GitHub-hosted assets are accepted, and downloads are checked against the published digest.
/// </summary>
public sealed class AppUpdateService
{
    public const string ReleasesApiUrl = "https://api.github.com/repos/synklein/LIME-Hub/releases/latest";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("LIMEHub-Updater/1.0 (+Windows)");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return c;
    }

    public static string CurrentVersion
    {
        get
        {
            try
            {
                var asm = typeof(AppUpdateService).Assembly;
                string? info = asm.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                    .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
                    .FirstOrDefault()?.InformationalVersion;
                string raw = string.IsNullOrWhiteSpace(info) ? asm.GetName().Version?.ToString(3) ?? "1.0.0" : info;
                int plus = raw.IndexOf('+');
                if (plus > 0) raw = raw[..plus];
                return raw.Trim();
            }
            catch
            {
                return "1.0.0";
            }
        }
    }

    public static string UpdatesDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LimeHub",
        "updates");

    /// <summary>Returns the newer release, or null when the running build is current (or offline).</summary>
    public async Task<LimeUpdateInfo?> CheckForUpdateAsync(Action<string>? onLog = null, CancellationToken ct = default)
        => (await CheckForUpdateResultAsync(onLog, ct)).Info;

    /// <summary>
    /// Asks GitHub for the newest release. Info is null when the running build is current;
    /// Error explains an offline block, a failed request or a release without a usable file.
    /// </summary>
    public async Task<LimeUpdateCheckResult> CheckForUpdateResultAsync(
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (!NetworkGuard.AllowNetwork("LIME Harness update check", out string reason))
        {
            onLog?.Invoke(reason);
            return new LimeUpdateCheckResult(null, reason);
        }

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(15));
            var json = await Http.GetStringAsync(ReleasesApiUrl, cts.Token);
            var root = JsonNode.Parse(json)?.AsObject();
            if (root is null)
                return new LimeUpdateCheckResult(null, "[Update] GitHub returned no release data.");

            string tag = root["tag_name"]?.GetValue<string>()?.Trim() ?? "";
            string version = tag.TrimStart('v', 'V');
            if (string.IsNullOrWhiteSpace(version))
                return new LimeUpdateCheckResult(null, "[Update] GitHub returned a release without a version tag.");
            if (CompareVersions(version, CurrentVersion) <= 0)
            {
                onLog?.Invoke($"[Update] LIME Harness v{CurrentVersion} is the latest version.");
                return new LimeUpdateCheckResult(null, null);
            }

            LimeUpdateInfo? best = null;
            int bestRank = int.MaxValue;
            if (root["assets"] is JsonArray assets)
            {
                foreach (var a in assets.OfType<JsonObject>())
                {
                    string name = a["name"]?.GetValue<string>() ?? "";
                    string url = a["browser_download_url"]?.GetValue<string>() ?? "";
                    if (!IsTrustedAssetUrl(url)) continue;
                    bool isExe = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
                    bool isZip = name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
                    bool isLimeAsset = name.StartsWith("LIME-Harness", StringComparison.OrdinalIgnoreCase) ||
                                       name.StartsWith("LIME-Hub", StringComparison.OrdinalIgnoreCase) ||
                                       name.Contains("LIME", StringComparison.OrdinalIgnoreCase);
                    if ((!isExe && !isZip) || !isLimeAsset) continue;
                    bool isInstaller = isExe && name.EndsWith("-Setup.exe", StringComparison.OrdinalIgnoreCase);
                    if (name.Contains("Preview", StringComparison.OrdinalIgnoreCase)) continue;

                    int rank = AssetRank(name, isExe, isInstaller);
                    if (rank == int.MaxValue || rank >= bestRank || ParseSha256(a["digest"]).Length != 64) continue;
                    bestRank = rank;
                    best = new LimeUpdateInfo
                    {
                        Version = version,
                        TagName = tag,
                        AssetName = name,
                        DownloadUrl = url,
                        SizeBytes = TryGetLong(a["size"]),
                        IsZip = isZip,
                        IsInstaller = isInstaller,
                        Sha256 = ParseSha256(a["digest"]),
                    };
                    if (rank < 0) break;
                }
            }

            if (best is null)
            {
                string msg = $"[Update] LIME Harness v{version} exists, but it has no supported asset with a SHA-256 digest.";
                onLog?.Invoke(msg);
                return new LimeUpdateCheckResult(null, msg);
            }

            onLog?.Invoke($"[Update] New LIME Harness release found: v{version} ({best.AssetName}).");
            return new LimeUpdateCheckResult(best, null);
        }
        catch (Exception ex)
        {
            string msg = $"[Update] Update check failed: {ex.Message}";
            onLog?.Invoke(msg);
            return new LimeUpdateCheckResult(null, msg);
        }
    }

    /// <summary>
    /// Picks the safest file to install. Accepts both LIME-Harness-* and legacy LIME-Hub-* assets.
    /// Use versioned Setup installations so runtimes and adapters update together.
    /// Never apply a Unified archive with the legacy executable-only updater.
    /// </summary>
    private static int AssetRank(string name, bool isExe, bool isInstaller)
    {
        if (isInstaller) return -1;
        bool portable = name.Contains("Portable", StringComparison.OrdinalIgnoreCase);
        bool lite = name.Contains("Lite", StringComparison.OrdinalIgnoreCase);
        bool unified = name.Contains("Unified", StringComparison.OrdinalIgnoreCase);
        if (isExe && portable) return 0;
        if (!isExe && portable) return 1;
        if (isExe && !lite) return 2;
        if (isExe) return 3;
        return unified ? int.MaxValue : 4;
    }

    private static string ParseSha256(JsonNode? node)
    {
        string raw = "";
        try { raw = node?.GetValue<string>() ?? ""; } catch { /* Ignore malformed digests */ }
        int colon = raw.IndexOf(':');
        return (colon >= 0 ? raw[(colon + 1)..] : raw).Trim();
    }

    /// <summary>
    /// Downloads the new build, then starts a small helper script that waits for LIME Harness to exit,
    /// replaces LIME Harness.exe and starts the new version. The caller must close the app after Success.
    /// </summary>
    public async Task<OperationResult> DownloadAndApplyAsync(
        LimeUpdateInfo info,
        Action<float, string>? onProgress = null,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (!NetworkGuard.AllowNetwork("LIME Harness auto-update", out string offlineReason))
            return new OperationResult(false, offlineReason);

        if (!IsTrustedAssetUrl(info.DownloadUrl))
            return new OperationResult(false, "Update blocked: the download is not hosted on the official LIME Harness GitHub release.");

        if (info.Sha256?.Length != 64)
            return new OperationResult(false, "Update blocked. GitHub did not supply a SHA-256 digest.");
        bool isInstaller = info.IsInstaller ||
                           (!info.IsZip && info.AssetName.Contains("Setup", StringComparison.OrdinalIgnoreCase));

        string? targetExe = null;
        if (!isInstaller)
        {
            targetExe = RunningExePath();
            if (targetExe is null)
                return new OperationResult(false, "Auto-update only works from a published LIME Harness.exe build. Download the new release from GitHub instead.");

            string targetDir = Path.GetDirectoryName(targetExe) ?? "";
            if (!CanWriteTo(targetDir))
            {
                return new OperationResult(false,
                    $"Update blocked: LIME Harness cannot write to '{targetDir}'. Move LIME Harness to a folder you own, or download the release from GitHub.");
            }
        }

        Directory.CreateDirectory(UpdatesDir);
        string downloadPath = Path.Combine(
            UpdatesDir,
            isInstaller ? "LIME-Harness-Setup.exe" : info.IsZip ? "LimeHubUpdate.zip" : "LimeHubUpdate.exe");
        string extractDir = Path.Combine(UpdatesDir, "extract");

        try
        {
            onProgress?.Invoke(3f, $"Downloading LIME Harness v{info.Version}…");
            var dl = await AppInstallerService.DownloadFileAsync(
                info.DownloadUrl,
                downloadPath,
                $"LIME Harness v{info.Version}",
                (pct, msg) => onProgress?.Invoke(3f + pct * 0.87f, msg),
                onLog,
                ct);
            if (!dl.Success) return dl;

            if (!string.IsNullOrWhiteSpace(info.Sha256))
            {
                onProgress?.Invoke(91f, "Checking the download against the GitHub SHA-256 digest…");
                string actual;
                using (var stream = File.OpenRead(downloadPath))
                    actual = Convert.ToHexString(SHA256.HashData(stream));
                if (!actual.Equals(info.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    return new OperationResult(false,
                        "Update blocked: the downloaded file does not match the SHA-256 digest published on GitHub.");
                }
            }

            if (isInstaller)
            {
                var prefs = UserPrefsService.PrefsFilePath;
                if (File.Exists(prefs)) File.Copy(prefs, prefs + ".before-update", true);
                onProgress?.Invoke(96f, $"Launching LIME Harness v{info.Version} installer…");
                Process.Start(new ProcessStartInfo(downloadPath)
                {
                    UseShellExecute = true,
                });
                onLog?.Invoke($"[Update] Launched installer {Path.GetFileName(downloadPath)} for v{info.Version}.");
                onProgress?.Invoke(100f, $"LIME Harness v{info.Version} installer launched. Closing current app…");
                return new OperationResult(true, $"LIME Harness v{info.Version} installer launched. Follow the setup window to finish updating.");
            }

            string newExe;
            if (info.IsZip)
            {
                onProgress?.Invoke(92f, "Extracting LIME Harness update archive…");
                if (Directory.Exists(extractDir))
                {
                    try { Directory.Delete(extractDir, recursive: true); } catch { /* Ignore */ }
                }
                Directory.CreateDirectory(extractDir);
                System.IO.Compression.ZipFile.ExtractToDirectory(downloadPath, extractDir, overwriteFiles: true);
                newExe = Directory.GetFiles(extractDir, "LIME Harness.exe", SearchOption.AllDirectories).FirstOrDefault()
                         ?? Directory.GetFiles(extractDir, "LIME Hub.exe", SearchOption.AllDirectories).FirstOrDefault()
                         ?? Directory.GetFiles(extractDir, "*.exe", SearchOption.TopDirectoryOnly).FirstOrDefault()
                         ?? Directory.GetFiles(extractDir, "*.exe", SearchOption.AllDirectories).FirstOrDefault()
                         ?? "";
                if (string.IsNullOrWhiteSpace(newExe))
                    return new OperationResult(false, "The update archive did not contain LIME Harness.exe or LIME Hub.exe.");
            }
            else
            {
                newExe = downloadPath;
            }

            onProgress?.Invoke(96f, "Closing LIME Harness to install the update…");
            string script = WriteUpdaterScript(newExe, targetExe!, downloadPath, info.IsZip ? extractDir : null);
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"\"{script}\"\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            });

            onLog?.Invoke($"[Update] Updater script started. LIME Harness will restart as v{info.Version}.");
            onProgress?.Invoke(100f, $"LIME Harness v{info.Version} downloaded. Restarting now…");
            return new OperationResult(true, $"Update v{info.Version} downloaded. LIME Harness will restart automatically.");
        }
        catch (Exception ex)
        {
            onLog?.Invoke($"[Update] Error: {ex.Message}");
            return new OperationResult(false, $"Update failed: {ex.Message}");
        }
    }

    private static string? RunningExePath()
    {
        try
        {
            string? path = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
            string name = Path.GetFileNameWithoutExtension(path);
            if (!name.Contains("LIME", StringComparison.OrdinalIgnoreCase)) return null;
            return path;
        }
        catch
        {
            return null;
        }
    }

    private static bool CanWriteTo(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) return false;
        try
        {
            string probe = Path.Combine(directory, $".lime-write-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "test");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string WriteUpdaterScript(string newExe, string targetExe, string downloadPath, string? extractDir)
    {
        int pid = Environment.ProcessId;
        string scriptPath = Path.Combine(UpdatesDir, "apply-update.cmd");
        var sb = new StringBuilder();
        sb.AppendLine("@echo off");
        sb.AppendLine("setlocal");
        sb.AppendLine(":waitloop");
        sb.AppendLine($"tasklist /FI \"PID eq {pid}\" 2>nul | find \"{pid}\" >nul");
        sb.AppendLine("if not errorlevel 1 (");
        sb.AppendLine("  ping -n 2 127.0.0.1 >nul");
        sb.AppendLine("  goto waitloop");
        sb.AppendLine(")");
        sb.AppendLine($"copy /Y \"{newExe}\" \"{targetExe}\" >nul");
        sb.AppendLine("if errorlevel 1 goto launch");
        sb.AppendLine($"del /Q \"{downloadPath}\" >nul 2>&1");
        if (!string.IsNullOrWhiteSpace(extractDir))
            sb.AppendLine($"rmdir /S /Q \"{extractDir}\" >nul 2>&1");
        sb.AppendLine(":launch");
        sb.AppendLine($"start \"\" \"{targetExe}\"");
        sb.AppendLine("del \"%~f0\"");
        File.WriteAllText(scriptPath, sb.ToString(), new UTF8Encoding(false));
        return scriptPath;
    }

    private static bool IsTrustedAssetUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttps) return false;
        return uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
               uri.Host.EndsWith("githubusercontent.com", StringComparison.OrdinalIgnoreCase);
    }

    public static int CompareVersions(string a, string b)
    {
        static int[] Parts(string v) => Regex.Matches(v, @"\d+").Select(m => int.TryParse(m.Value, out int n) ? n : 0).ToArray();
        var pa = Parts(a);
        var pb = Parts(b);
        int len = Math.Max(pa.Length, pb.Length);
        for (int i = 0; i < len; i++)
        {
            int x = i < pa.Length ? pa[i] : 0;
            int y = i < pb.Length ? pb[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        return 0;
    }

    private static long TryGetLong(JsonNode? node)
    {
        if (node is null) return 0;
        try { return node.GetValue<long>(); }
        catch
        {
            long.TryParse(node.ToString(), out long v);
            return v;
        }
    }
}
