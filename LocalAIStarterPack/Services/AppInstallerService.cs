using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LocalAIStarterPack.Services;

public sealed class ReleaseAssetInfo
{
    public string Version { get; set; } = "";
    public string DownloadUrl { get; set; } = "";
    public long SizeBytes { get; set; }
    public string? Sha256 { get; set; }
    public string? ReleaseDate { get; set; }
}

public sealed class CoreAppsSnapshot
{
    public bool StrataInstalled { get; set; }
    public string? StrataExePath { get; set; }
    public string? StrataVersion { get; set; }
    public bool StrataRunning { get; set; }
    public ReleaseAssetInfo? StrataLatest { get; set; }

    public bool DshInstalled { get; set; }
    public string? DshExePath { get; set; }
    public string? DshCliPath { get; set; }
    public string? DshVersion { get; set; }
    public bool DshRunning { get; set; }
    public ReleaseAssetInfo? DshLatest { get; set; }

    public bool StrataBridgeConfigured { get; set; }
    public int StrataBridgeModelCount { get; set; }
}

public sealed class AppInstallerService
{
    public const string StrataLatestJsonUrl = "https://github.com/Niko1221/Strata/releases/latest/download/latest.json";
    public const string DshFeedUrl = "https://download.deepseek.com/dsh-desk/feeds/win-x64/nightly.yml";
    public const string StrataLocalBaseUrl = "http://127.0.0.1:47831/v1";

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("LocalAIStarterPack/1.0 (+Windows)");
        return c;
    }

    public CoreAppsSnapshot ScanInstalledApps(string dshProfile = "desktop")
    {
        var snap = new CoreAppsSnapshot();
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        // 1. Strata Desktop
        var strataExe = Path.Combine(localAppData, "Programs", "Strata", "strata-desktop.exe");
        if (File.Exists(strataExe))
        {
            snap.StrataInstalled = true;
            snap.StrataExePath = strataExe;
            try
            {
                var vi = FileVersionInfo.GetVersionInfo(strataExe);
                snap.StrataVersion = CleanVersion(string.IsNullOrWhiteSpace(vi.ProductVersion) ? vi.FileVersion : vi.ProductVersion);
            }
            catch { /* Ignore */ }
        }
        snap.StrataRunning = IsProcessRunning("strata-desktop");

        // 2. DeepSeek Harness Desktop
        var dshExe = Path.Combine(localAppData, "Programs", "DeepSeek Harness", "DeepSeek Harness.exe");
        var dshCli = Path.Combine(localAppData, "Programs", "DeepSeek Harness", "resources", "runtime", "cli", "bin", "dsh.cmd");
        if (File.Exists(dshExe))
        {
            snap.DshInstalled = true;
            snap.DshExePath = dshExe;
            if (File.Exists(dshCli))
                snap.DshCliPath = dshCli;

            snap.DshVersion = DetectDshDesktopVersion(userProfile, localAppData);
        }
        snap.DshRunning = IsProcessRunning("DeepSeek Harness");

        // 3. Check Strata <-> DSH Bridge in cordis.patch.yml
        var patchPath = Path.Combine(userProfile, ".dsh", "profiles", dshProfile, "cordis.patch.yml");
        if (File.Exists(patchPath))
        {
            try
            {
                var yml = File.ReadAllText(patchPath, Encoding.UTF8);
                snap.StrataBridgeConfigured = yml.Contains("127.0.0.1:47831", StringComparison.OrdinalIgnoreCase) &&
                                              yml.Contains("strata:", StringComparison.OrdinalIgnoreCase);
                if (snap.StrataBridgeConfigured)
                {
                    snap.StrataBridgeModelCount = Regex.Matches(yml, @"^\s+-\s+id:\s+\S+", RegexOptions.Multiline).Count;
                }
            }
            catch { /* Ignore */ }
        }

        return snap;
    }

    public static string? DetectDshDesktopVersion(string userProfile, string localAppData)
    {
        // Primary runtime.json is the fastest & most accurate source
        var candidates = new[]
        {
            Path.Combine(userProfile, ".dsh", "dsh-runtimes", "dsh-primary-runtime", "runtime.json"),
            Path.Combine(localAppData, "Programs", "DeepSeek Harness", "resources", "runtime", "primary-runtime", "runtime.json"),
        };
        foreach (var f in candidates)
        {
            if (!File.Exists(f)) continue;
            try
            {
                var node = JsonNode.Parse(File.ReadAllText(f, Encoding.UTF8))?.AsObject();
                var v = node?["desktopVersion"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(v))
                    return v.Trim();
            }
            catch { /* Try next */ }
        }

        // Fallback: check bundled versions.json
        var verJson = Path.Combine(localAppData, "Programs", "DeepSeek Harness", "resources", "runtime", "versions.json");
        if (File.Exists(verJson))
        {
            try
            {
                var node = JsonNode.Parse(File.ReadAllText(verJson, Encoding.UTF8))?.AsObject();
                var v = node?["desktopVersion"]?.GetValue<string>() ?? node?["dsh"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
            }
            catch { /* Ignore */ }
        }

        return null;
    }

    public async Task<ReleaseAssetInfo?> FetchLatestStrataReleaseAsync(CancellationToken ct = default)
    {
        if (NetworkGuard.OfflineMode) return null;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(12));
            var json = await Http.GetStringAsync(StrataLatestJsonUrl, cts.Token);
            var root = JsonNode.Parse(json)?.AsObject();
            var ver = root?["version"]?.GetValue<string>();
            var win = root?["platforms"]?["windows-x86_64"]?.AsObject();
            var url = win?["url"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(ver) && !string.IsNullOrWhiteSpace(url))
            {
                return new ReleaseAssetInfo
                {
                    Version = ver.Trim(),
                    DownloadUrl = url.Trim(),
                    SizeBytes = win?["size"]?.GetValue<long>() ?? 0,
                    Sha256 = win?["sha256"]?.GetValue<string>(),
                    ReleaseDate = root?["pub_date"]?.GetValue<string>(),
                };
            }
        }
        catch { /* Fallback to GitHub Releases API */ }

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(12));
            var json = await Http.GetStringAsync("https://api.github.com/repos/Niko1221/Strata/releases/latest", cts.Token);
            var root = JsonNode.Parse(json)?.AsObject();
            var tag = root?["tag_name"]?.GetValue<string>()?.TrimStart('v', 'V') ?? "";
            if (root?["assets"] is JsonArray assets)
            {
                foreach (var a in assets)
                {
                    var name = a?["name"]?.GetValue<string>() ?? "";
                    if (name.EndsWith("-windows-x64-setup.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        return new ReleaseAssetInfo
                        {
                            Version = tag,
                            DownloadUrl = a?["browser_download_url"]?.GetValue<string>() ?? "",
                            SizeBytes = a?["size"]?.GetValue<long>() ?? 0,
                            ReleaseDate = root?["published_at"]?.GetValue<string>(),
                        };
                    }
                }
            }
        }
        catch { /* Offline or unreachable */ }

        return null;
    }

    public async Task<ReleaseAssetInfo?> FetchLatestDshReleaseAsync(CancellationToken ct = default)
    {
        if (NetworkGuard.OfflineMode) return null;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(12));
            var yml = await Http.GetStringAsync(DshFeedUrl, cts.Token);
            if (string.IsNullOrWhiteSpace(yml)) return null;

            string version = "";
            string url = "";
            long size = 0;
            string date = "";

            var mVer = Regex.Match(yml, @"^version:\s*['""]?([^\s'""]+)['""]?", RegexOptions.Multiline);
            if (mVer.Success) version = mVer.Groups[1].Value.Trim();

            var mUrl = Regex.Match(yml, @"https://[^\s'""]+deepseek-harness[^\s'""]+\.exe", RegexOptions.IgnoreCase);
            if (mUrl.Success) url = mUrl.Value.Trim();

            var mSize = Regex.Match(yml, @"size:\s*(\d+)");
            if (mSize.Success) long.TryParse(mSize.Groups[1].Value, out size);

            var mDate = Regex.Match(yml, @"releaseDate:\s*['""]?([^'""\r\n]+)['""]?");
            if (mDate.Success) date = mDate.Groups[1].Value.Trim();

            if (!string.IsNullOrWhiteSpace(version) && !string.IsNullOrWhiteSpace(url))
            {
                return new ReleaseAssetInfo
                {
                    Version = version,
                    DownloadUrl = url,
                    SizeBytes = size,
                    ReleaseDate = date,
                };
            }
        }
        catch { /* Offline or unreachable */ }

        return null;
    }

    public async Task<OperationResult> DownloadAndInstallStrataAsync(
        ReleaseAssetInfo? release,
        Action<float, string>? onProgress = null,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (!NetworkGuard.AllowNetwork("Strata download", out string offlineReason))
            return new OperationResult(false, offlineReason);
        release ??= await FetchLatestStrataReleaseAsync(ct);
        if (release is null || string.IsNullOrWhiteSpace(release.DownloadUrl))
            return new OperationResult(false, "Could not fetch Strata Desktop release info. Check your internet connection.");

        onLog?.Invoke($"[Strata] Preparing Strata Desktop v{release.Version} installer...");
        var cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LocalAIStarterPack", "Downloads");
        Directory.CreateDirectory(cacheDir);

        string fileName = $"Strata-{release.Version}-windows-x64-setup.exe";
        string destPath = Path.Combine(cacheDir, fileName);

        // Reuse existing installer in Downloads folder if already downloaded and size matches
        var userDl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", fileName);
        if (File.Exists(userDl) && (release.SizeBytes <= 0 || new FileInfo(userDl).Length == release.SizeBytes))
        {
            destPath = userDl;
            onLog?.Invoke($"[Strata] Reusing existing installer: {userDl}");
        }
        else if (!File.Exists(destPath) || (release.SizeBytes > 0 && new FileInfo(destPath).Length != release.SizeBytes))
        {
            var dl = await DownloadFileAsync(release.DownloadUrl, destPath, $"Strata v{release.Version}", onProgress, onLog, ct);
            if (!dl.Success) return dl;
        }

        // Close running Strata Desktop cleanly before NSIS silent install
        CloseProcessesQuietly("strata-desktop");
        await Task.Delay(500, ct);

        onProgress?.Invoke(92f, $"Installing Strata Desktop v{release.Version} silently…");
        onLog?.Invoke($"[Strata] Running NSIS silent installer: \"{destPath}\" /S");

        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = destPath,
                Arguments = "/S",
                UseShellExecute = true,
            });
            if (proc is null)
                return new OperationResult(false, "Failed to launch Strata installer.");

            await proc.WaitForExitAsync(ct);
            onProgress?.Invoke(100f, $"Strata Desktop v{release.Version} installed!");
            onLog?.Invoke($"[Strata] Installer exited with code {proc.ExitCode}.");
            return proc.ExitCode == 0
                ? new OperationResult(true, $"Installed Strata Desktop v{release.Version}.")
                : new OperationResult(false, $"Strata installer exited with code {proc.ExitCode}.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Strata installation failed: {ex.Message}");
        }
    }

    public async Task<OperationResult> DownloadAndInstallDshAsync(
        ReleaseAssetInfo? release,
        Action<float, string>? onProgress = null,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (!NetworkGuard.AllowNetwork("DeepSeek Harness download", out string offlineReason))
            return new OperationResult(false, offlineReason);
        release ??= await FetchLatestDshReleaseAsync(ct);
        if (release is null || string.IsNullOrWhiteSpace(release.DownloadUrl))
            return new OperationResult(false, "Could not fetch DeepSeek Harness release feed. Check your internet connection.");

        onLog?.Invoke($"[DSH] Preparing DeepSeek Harness v{release.Version} installer...");
        var cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LocalAIStarterPack", "Downloads");
        Directory.CreateDirectory(cacheDir);

        string fileName = $"deepseek-harness-{release.Version}-win-x64.exe";
        string destPath = Path.Combine(cacheDir, fileName);

        var userDl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", fileName);
        if (File.Exists(userDl) && (release.SizeBytes <= 0 || new FileInfo(userDl).Length == release.SizeBytes))
        {
            destPath = userDl;
            onLog?.Invoke($"[DSH] Reusing existing installer: {userDl}");
        }
        else if (!File.Exists(destPath) || (release.SizeBytes > 0 && new FileInfo(destPath).Length != release.SizeBytes))
        {
            var dl = await DownloadFileAsync(release.DownloadUrl, destPath, $"DeepSeek Harness v{release.Version}", onProgress, onLog, ct);
            if (!dl.Success) return dl;
        }

        CloseProcessesQuietly("DeepSeek Harness");
        await Task.Delay(500, ct);

        onProgress?.Invoke(92f, $"Installing DeepSeek Harness v{release.Version} silently…");
        onLog?.Invoke($"[DSH] Running NSIS silent installer: \"{destPath}\" /S");

        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = destPath,
                Arguments = "/S",
                UseShellExecute = true,
            });
            if (proc is null)
                return new OperationResult(false, "Failed to launch DeepSeek Harness installer.");

            await proc.WaitForExitAsync(ct);
            onProgress?.Invoke(100f, $"DeepSeek Harness v{release.Version} installed!");
            onLog?.Invoke($"[DSH] Installer exited with code {proc.ExitCode}.");
            return proc.ExitCode == 0
                ? new OperationResult(true, $"Installed DeepSeek Harness v{release.Version}.")
                : new OperationResult(false, $"DeepSeek Harness installer exited with code {proc.ExitCode}.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"DeepSeek Harness installation failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Ensures DeepSeek Harness Desktop's cordis.patch.yml has the local Strata provider (http://127.0.0.1:47831/v1)
    /// wired up cleanly so DeepSeek Harness can immediately use your Strata models with zero manual YAML editing.
    /// </summary>
    public OperationResult EnsureStrataDshBridge(string profile, IReadOnlyList<StrataModelConfig> installedModels, Action<string>? onLog = null)
    {
        try
        {
            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var profileDir = Path.Combine(userProfile, ".dsh", "profiles", profile);
            Directory.CreateDirectory(profileDir);

            var patchPath = Path.Combine(profileDir, "cordis.patch.yml");
            string existing = File.Exists(patchPath) ? File.ReadAllText(patchPath, Encoding.UTF8) : "";

            if (existing.Contains("127.0.0.1:47831", StringComparison.OrdinalIgnoreCase) &&
                existing.Contains("strata:", StringComparison.OrdinalIgnoreCase))
            {
                onLog?.Invoke($"[Bridge] Strata provider is already configured in {patchPath}.");
                return new OperationResult(true, "Strata ↔ DeepSeek Harness provider is already configured.");
            }

            if (File.Exists(patchPath))
                File.Copy(patchPath, patchPath + ".bak", overwrite: true);

            var sb = new StringBuilder();
            if (string.IsNullOrWhiteSpace(existing))
            {
                sb.AppendLine("# Local AI Starter Pack — DeepSeek Harness + Strata local provider bridge");
            }
            else
            {
                sb.AppendLine(existing.TrimEnd());
            }

            var modelEntries = installedModels.Where(m => !m.IsVirtualCatalogProfile).ToList();
            string defaultModelId = modelEntries.FirstOrDefault()?.ModelName ?? "qwen4-35b-a3b-ud-q4_k_xl";

            if (!existing.Contains("id: agent-default-model", StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine("- id: agent-default-model");
                sb.AppendLine("  name: \"@deepseek-ai/dsh-agent-default-model\"");
                sb.AppendLine("  config:");
                sb.AppendLine("    provider: strata");
                sb.AppendLine($"    model: {defaultModelId}");
                sb.AppendLine("    reasoningEffort: high");
            }

            sb.AppendLine("- id: llm-pi-ai");
            sb.AppendLine("  name: \"@deepseek-ai/dsh-llm-pi-ai\"");
            sb.AppendLine("  config:");
            sb.AppendLine("    providers:");
            sb.AppendLine("      strata:");
            sb.AppendLine("        displayName: Strata");
            sb.AppendLine("        api: openai-completions");
            sb.AppendLine($"        baseURL: {StrataLocalBaseUrl}");
            sb.AppendLine("        headers:");
            sb.AppendLine("          Authorization: Bearer local");
            sb.AppendLine("        streamIdleTimeoutMs: 3600000");
            sb.AppendLine("        compat:");
            sb.AppendLine("          supportsStore: false");
            sb.AppendLine("          supportsDeveloperRole: false");
            sb.AppendLine("          thinkingFormat: chat-template");
            sb.AppendLine("          chatTemplateKwargs:");
            sb.AppendLine("            enable_thinking:");
            sb.AppendLine("              $var: thinking.enabled");
            sb.AppendLine("            reasoning_effort:");
            sb.AppendLine("              $var: thinking.effort");
            sb.AppendLine("              omitWhenOff: true");
            sb.AppendLine("        models:");

            if (modelEntries.Count > 0)
            {
                foreach (var m in modelEntries)
                {
                    sb.AppendLine($"          - id: {m.ModelName}");
                    sb.AppendLine($"            name: {m.DisplayName} ({m.QuantTag})");
                    sb.AppendLine("            contextWindow: 131072");
                    sb.AppendLine("            input:");
                    sb.AppendLine("              - text");
                    sb.AppendLine("              - image");
                    sb.AppendLine("            reasoningEfforts:");
                    sb.AppendLine("              off: null");
                    sb.AppendLine("              low: low");
                    sb.AppendLine("              medium: medium");
                    sb.AppendLine("              high: high");
                }
            }
            else
            {
                sb.AppendLine("          - id: qwen4-35b-a3b-ud-q4_k_xl");
                sb.AppendLine("            name: Qwen4-35B-A3B (Strata)");
                sb.AppendLine("            contextWindow: 262144");
                sb.AppendLine("            input:");
                sb.AppendLine("              - text");
                sb.AppendLine("              - image");
            }

            File.WriteAllText(patchPath, sb.ToString(), new UTF8Encoding(false));
            onLog?.Invoke($"[Bridge] Wired Strata local API ({StrataLocalBaseUrl}) into {patchPath}.");
            return new OperationResult(true, "Connected DeepSeek Harness to Strata local API (127.0.0.1:47831).");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Could not configure Strata bridge: {ex.Message}");
        }
    }

    public async Task<OperationResult> LaunchOrRestartDshAsync(CoreAppsSnapshot snap)
    {
        if (string.IsNullOrWhiteSpace(snap.DshExePath) || !File.Exists(snap.DshExePath))
            return new OperationResult(false, "DeepSeek Harness.exe was not found. Install DeepSeek Harness first.");

        return await Task.Run(async () =>
        {
            try
            {
                bool wasRunning = IsProcessRunning("DeepSeek Harness");
                if (wasRunning)
                {
                    CloseProcessesQuietly("DeepSeek Harness");
                    await Task.Delay(700);
                }

                Process.Start(new ProcessStartInfo
                {
                    FileName = snap.DshExePath,
                    WorkingDirectory = Path.GetDirectoryName(snap.DshExePath) ?? "",
                    UseShellExecute = true,
                });

                return new OperationResult(true, wasRunning ? "DeepSeek Harness restarted cleanly." : "Launched DeepSeek Harness.");
            }
            catch (Exception ex)
            {
                return new OperationResult(false, $"Could not launch DeepSeek Harness: {ex.Message}");
            }
        });
    }

    public static async Task<OperationResult> DownloadFileAsync(
        string url,
        string destPath,
        string label,
        Action<float, string>? onProgress,
        Action<string>? onLog,
        CancellationToken ct)
    {
        string tmp = destPath + ".part";
        try
        {
            onLog?.Invoke($"[Download] GET {url}");
            using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();
            long? total = resp.Content.Headers.ContentLength;

            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using (var dst = File.Create(tmp))
            {
                var buffer = new byte[81920];
                long readTotal = 0;
                int lastPct = -1;
                int n;
                while ((n = await src.ReadAsync(buffer, ct)) > 0)
                {
                    await dst.WriteAsync(buffer.AsMemory(0, n), ct);
                    readTotal += n;
                    if (total is > 0)
                    {
                        float pct = (float)readTotal / total.Value * 90f;
                        int whole = (int)pct;
                        if (whole != lastPct)
                        {
                            lastPct = whole;
                            double mb = readTotal / (1024.0 * 1024.0);
                            double totMb = total.Value / (1024.0 * 1024.0);
                            onProgress?.Invoke(pct, $"Downloading {label}: {mb:0.1} / {totMb:0.1} MB ({readTotal * 100 / total.Value}%)");
                        }
                    }
                    else
                    {
                        double mb = readTotal / (1024.0 * 1024.0);
                        onProgress?.Invoke(45f, $"Downloading {label}: {mb:0.1} MB…");
                    }
                }
            }

            File.Move(tmp, destPath, overwrite: true);
            onLog?.Invoke($"[Download] Saved {destPath}");
            return new OperationResult(true, $"Downloaded {label}.");
        }
        catch (Exception ex)
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* Ignore */ }
            onLog?.Invoke($"[Download] Error: {ex.Message}");
            return new OperationResult(false, $"Download failed ({label}): {ex.Message}");
        }
    }

    public static bool IsProcessRunning(string processName)
    {
        try
        {
            var ps = Process.GetProcessesByName(processName);
            bool any = ps.Length > 0;
            foreach (var p in ps) p.Dispose();
            return any;
        }
        catch { return false; }
    }

    public static void CloseProcessesQuietly(string processName)
    {
        try
        {
            var procs = Process.GetProcessesByName(processName);
            foreach (var p in procs)
            {
                try { if (!p.HasExited) p.CloseMainWindow(); } catch { /* Ignore */ }
            }
            var deadline = DateTime.UtcNow.AddSeconds(4);
            while (DateTime.UtcNow < deadline && procs.Any(p => { try { return !p.HasExited; } catch { return false; } }))
                Thread.Sleep(150);

            foreach (var p in procs)
            {
                try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch { /* Ignore */ }
                finally { p.Dispose(); }
            }
        }
        catch { /* Best-effort */ }
    }

    private static string CleanVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var clean = raw.Trim();
        int plus = clean.IndexOf('+');
        if (plus > 0) clean = clean[..plus];
        return clean;
    }
}
