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

    public bool ComfyUiInstalled { get; set; }
    public string? ComfyUiExePath { get; set; }
    public string? ComfyUiVersion { get; set; }
    public bool ComfyUiRunning { get; set; }
    public string? ComfyUiBaseDir { get; set; }
    public string? ComfyUiCheckpointsDir { get; set; }
    public bool ComfyHasHunyuan3D { get; set; }
    public bool ComfyHasTrellis2 { get; set; }
    public bool ComfyHasFluxSchnell { get; set; }
    public bool ComfyTextTo3DReady => (ComfyHasHunyuan3D || ComfyHasTrellis2) && ComfyHasFluxSchnell;
    public ReleaseAssetInfo? ComfyUiLatest { get; set; }
}

public sealed class AppInstallerService
{
    public const string StrataLatestJsonUrl = "https://github.com/Niko1221/Strata/releases/latest/download/latest.json";
    public const string DshFeedUrl = "https://download.deepseek.com/dsh-desk/feeds/win-x64/nightly.yml";
    public const string ComfyUiLatestApiUrl = "https://api.github.com/repos/Comfy-Org/desktop/releases/latest";
    public const string ComfyUiWindowsInstallerUrl = "https://download.comfy.org/windows/nsis/x64";
    public const string Hunyuan3Dv21ModelUrl = "https://huggingface.co/Comfy-Org/hunyuan3D_2.1_repackaged/resolve/main/hunyuan_3d_v2.1.safetensors";
    public const string FluxSchnellFp8ModelUrl = "https://huggingface.co/Comfy-Org/flux1-schnell/resolve/main/flux1-schnell-fp8.safetensors?download=true";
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

        // 1. Strata Runtime (Bundled -> Managed -> Installed Desktop)
        var strataRt = BundledRuntimeService.ResolveStrataRuntime();
        if (strataRt.IsAvailable)
        {
            snap.StrataInstalled = true;
            snap.StrataExePath = strataRt.DesktopExePath ?? strataRt.HostEntryPath;
            snap.StrataVersion = CleanVersion(strataRt.Version);
        }
        snap.StrataRunning = IsProcessRunning("strata-desktop");

        // 2. DeepSeek Harness Runtime (Bundled -> Managed -> Installed Desktop)
        var dshRt = BundledRuntimeService.ResolveDshRuntime();
        if (dshRt.IsAvailable)
        {
            snap.DshInstalled = true;
            snap.DshExePath = dshRt.DesktopExePath ?? dshRt.CliCmdPath;
            snap.DshCliPath = dshRt.CliCmdPath;
            snap.DshVersion = dshRt.Version;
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

        // 4. ComfyUI Desktop (Optional Local Image & 3D AI engine)
        string[] comfyCandidates =
        [
            Path.Combine(localAppData, "Programs", "ComfyUI", "ComfyUI.exe"),
            Path.Combine(localAppData, "Programs", "@comfyorgcomfyui-electron", "ComfyUI.exe"),
            Path.Combine(localAppData, "Programs", "comfyui-desktop", "ComfyUI.exe"),
        ];
        foreach (var cand in comfyCandidates)
        {
            if (!File.Exists(cand)) continue;
            snap.ComfyUiInstalled = true;
            snap.ComfyUiExePath = cand;
            try
            {
                var vi = FileVersionInfo.GetVersionInfo(cand);
                snap.ComfyUiVersion = CleanVersion(string.IsNullOrWhiteSpace(vi.ProductVersion) ? vi.FileVersion : vi.ProductVersion);
            }
            catch { /* Ignore */ }
            break;
        }
        snap.ComfyUiRunning = IsProcessRunning("ComfyUI");

        // Resolve ComfyUI checkpoints directory (from %APPDATA%\ComfyUI\config.json basePath or Documents\ComfyUI)
        string comfyBase = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ComfyUI");
        try
        {
            var cfgPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ComfyUI", "config.json");
            if (File.Exists(cfgPath))
            {
                var cfgNode = JsonNode.Parse(File.ReadAllText(cfgPath, Encoding.UTF8))?.AsObject();
                var bp = cfgNode?["basePath"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(bp)) comfyBase = bp.Trim();
            }
        }
        catch { /* Fallback to Documents\ComfyUI */ }

        string ckptDir = Path.Combine(comfyBase, "models", "checkpoints");
        snap.ComfyUiBaseDir = comfyBase;
        snap.ComfyUiCheckpointsDir = ckptDir;
        snap.ComfyHasTrellis2 = File.Exists(Path.Combine(comfyBase, "custom_nodes", "ComfyUI-TRELLIS2", "nodes", "nodes_loader.py"));
        if (Directory.Exists(ckptDir))
        {
            try
            {
                var files = Directory.GetFiles(ckptDir, "*.safetensors", SearchOption.TopDirectoryOnly)
                    .Select(Path.GetFileName)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Cast<string>()
                    .ToList();
                snap.ComfyHasHunyuan3D = files.Any(f =>
                    f.Contains("hunyuan_3d", StringComparison.OrdinalIgnoreCase) ||
                    f.Contains("hunyuan3d", StringComparison.OrdinalIgnoreCase));
                snap.ComfyHasFluxSchnell = files.Any(f =>
                    !f.Contains("hunyuan_3d", StringComparison.OrdinalIgnoreCase) &&
                    !f.Contains("hunyuan3d", StringComparison.OrdinalIgnoreCase));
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

    private static readonly string[] KnownDshVersions =
    [
        "0.3.0-rc.1",
        "0.2.2-rc.5",
        "0.2.2-rc.4",
        "0.2.2-rc.3",
        "0.2.2-rc.2",
        "0.2.2-rc.1",
        "0.2.1",
        "0.2.0",
    ];

    public static string BuildDshDownloadUrl(string version) =>
        $"https://download.deepseek.com/dsh-desk/bin/win-x64/stable/deepseek-harness-{version.Trim().TrimStart('v', 'V')}-win-x64.exe";

    /// <summary>
    /// Discovers installable DeepSeek Harness versions for upgrading or downgrading:
    /// combines the live feed, locally cached installers, and fast parallel HEAD probes of official builds.
    /// </summary>
    public async Task<List<ReleaseAssetInfo>> FetchAvailableDshVersionsAsync(
        ReleaseAssetInfo? latestFromFeed = null,
        CancellationToken ct = default)
    {
        var byVer = new Dictionary<string, ReleaseAssetInfo>(StringComparer.OrdinalIgnoreCase);

        if (latestFromFeed is not null && !string.IsNullOrWhiteSpace(latestFromFeed.Version))
            byVer[latestFromFeed.Version] = latestFromFeed;

        // 1. Scan local Downloads & cache folders for existing installers (works offline too!)
        var dirs = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LocalAIStarterPack", "Downloads"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
        };
        foreach (var dir in dirs)
        {
            if (!Directory.Exists(dir)) continue;
            try
            {
                foreach (var file in Directory.EnumerateFiles(dir, "deepseek-harness-*-win-x64.exe"))
                {
                    var m = Regex.Match(Path.GetFileName(file), @"^deepseek-harness-(.+)-win-x64\.exe$", RegexOptions.IgnoreCase);
                    if (!m.Success) continue;
                    string ver = m.Groups[1].Value;
                    if (!byVer.ContainsKey(ver))
                    {
                        byVer[ver] = new ReleaseAssetInfo
                        {
                            Version = ver,
                            DownloadUrl = BuildDshDownloadUrl(ver),
                            SizeBytes = new FileInfo(file).Length,
                            ReleaseDate = "Cached on PC",
                        };
                    }
                }
            }
            catch { }
        }

        // 2. When online, probe known official DSH versions in parallel (fast HEAD, 4s timeout)
        if (!NetworkGuard.OfflineMode)
        {
            var probeTasks = KnownDshVersions
                .Where(v => !byVer.ContainsKey(v))
                .Select(async ver =>
                {
                    string url = BuildDshDownloadUrl(ver);
                    try
                    {
                        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        cts.CancelAfter(TimeSpan.FromSeconds(4));
                        using var req = new HttpRequestMessage(HttpMethod.Head, url);
                        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
                        if (resp.IsSuccessStatusCode)
                        {
                            return new ReleaseAssetInfo
                            {
                                Version = ver,
                                DownloadUrl = url,
                                SizeBytes = resp.Content.Headers.ContentLength ?? 0,
                                ReleaseDate = resp.Content.Headers.LastModified?.ToString("yyyy-MM-dd"),
                            };
                        }
                    }
                    catch { }
                    return null;
                })
                .ToArray();

            var results = await Task.WhenAll(probeTasks);
            foreach (var r in results)
            {
                if (r is not null && !byVer.ContainsKey(r.Version))
                    byVer[r.Version] = r;
            }
        }

        return byVer.Values
            .OrderByDescending(x => x.Version, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Installs a local DeepSeek Harness NSIS installer (.exe) directly (useful for offline downgrade/upgrade).
    /// </summary>
    public async Task<OperationResult> InstallLocalDshInstallerAsync(
        string installerExePath,
        Action<float, string>? onProgress = null,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(installerExePath) || !File.Exists(installerExePath))
            return new OperationResult(false, "Selected DeepSeek Harness installer file does not exist.");

        string name = Path.GetFileName(installerExePath);
        CloseProcessesQuietly("DeepSeek Harness");
        await Task.Delay(500, ct);

        onProgress?.Invoke(60f, $"Installing {name} silently…");
        onLog?.Invoke($"[DSH] Running local NSIS installer: \"{installerExePath}\" /S");

        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = installerExePath,
                Arguments = "/S",
                UseShellExecute = true,
            });
            if (proc is null)
                return new OperationResult(false, "Failed to launch DeepSeek Harness installer.");

            await proc.WaitForExitAsync(ct);
            onProgress?.Invoke(100f, $"Installed {name}!");
            onLog?.Invoke($"[DSH] Installer exited with code {proc.ExitCode}.");
            return proc.ExitCode == 0
                ? new OperationResult(true, $"Installed DeepSeek Harness from {name}.")
                : new OperationResult(false, $"DeepSeek Harness installer exited with code {proc.ExitCode}.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"DeepSeek Harness installation failed: {ex.Message}");
        }
    }

    public async Task<ReleaseAssetInfo?> FetchLatestComfyUiReleaseAsync(CancellationToken ct = default)
    {
        if (NetworkGuard.OfflineMode) return null;
        string ver = "latest";
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            var json = await Http.GetStringAsync(ComfyUiLatestApiUrl, cts.Token);
            var root = JsonNode.Parse(json)?.AsObject();
            var tag = root?["tag_name"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(tag))
                ver = tag.Trim().TrimStart('v', 'V');
        }
        catch { /* Fallback to direct official installer URL */ }

        return new ReleaseAssetInfo
        {
            Version = ver,
            DownloadUrl = ComfyUiWindowsInstallerUrl,
        };
    }

    public async Task<OperationResult> DownloadAndInstallComfyUiAsync(
        ReleaseAssetInfo? release,
        Action<float, string>? onProgress = null,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (!NetworkGuard.AllowNetwork("ComfyUI Desktop download", out string offlineReason))
            return new OperationResult(false, offlineReason);

        release ??= await FetchLatestComfyUiReleaseAsync(ct) ?? new ReleaseAssetInfo { Version = "latest", DownloadUrl = ComfyUiWindowsInstallerUrl };

        onLog?.Invoke($"[ComfyUI] Preparing official ComfyUI Desktop ({release.Version}) Windows installer...");
        var cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LocalAIStarterPack", "Downloads");
        Directory.CreateDirectory(cacheDir);

        string destPath = Path.Combine(cacheDir, $"ComfyUI-Setup-{release.Version}.exe");
        if (!File.Exists(destPath) || new FileInfo(destPath).Length < 50 * 1024 * 1024)
        {
            var dl = await DownloadFileAsync(release.DownloadUrl, destPath, $"ComfyUI Desktop ({release.Version})", onProgress, onLog, ct);
            if (!dl.Success) return dl;
        }
        else
        {
            onLog?.Invoke($"[ComfyUI] Reusing cached installer: {destPath}");
        }

        CloseProcessesQuietly("ComfyUI");
        await Task.Delay(500, ct);

        onProgress?.Invoke(92f, $"Installing ComfyUI Desktop ({release.Version}) silently…");
        onLog?.Invoke($"[ComfyUI] Running official NSIS silent installer: \"{destPath}\" /S");

        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = destPath,
                Arguments = "/S",
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (proc is null)
                return new OperationResult(false, "Failed to launch ComfyUI Desktop installer.");

            await proc.WaitForExitAsync(ct);
            onProgress?.Invoke(100f, $"ComfyUI Desktop ({release.Version}) installed!");
            onLog?.Invoke($"[ComfyUI] Installer exited with code {proc.ExitCode}.");
            return proc.ExitCode == 0
                ? new OperationResult(true, $"Installed ComfyUI Desktop ({release.Version})! Launch it and enable DSH ComfyUI Bridge to connect.")
                : new OperationResult(false, $"ComfyUI installer exited with code {proc.ExitCode}.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"ComfyUI installation failed: {ex.Message}");
        }
    }

    public async Task<OperationResult> LaunchOrRestartComfyUiAsync(CoreAppsSnapshot snap, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(snap.ComfyUiExePath) || !File.Exists(snap.ComfyUiExePath))
            return new OperationResult(false, "ComfyUI Desktop is not installed yet.");

        try
        {
            if (IsProcessRunning("ComfyUI"))
            {
                CloseProcessesQuietly("ComfyUI");
                await Task.Delay(900, ct);
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = snap.ComfyUiExePath,
                WorkingDirectory = Path.GetDirectoryName(snap.ComfyUiExePath) ?? "",
                UseShellExecute = true,
            });
            return new OperationResult(true, "Launched ComfyUI Desktop.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Could not launch ComfyUI Desktop: {ex.Message}");
        }
    }

    /// <summary>
    /// Downloads the 100% free, offline Text-to-3D model checkpoints (Hunyuan3D 2.1 + FLUX.1 schnell FP8)
    /// directly into ComfyUI's models\checkpoints folder, skipping any file already downloaded.
    /// </summary>
    public async Task<OperationResult> DownloadOfflineTextTo3DPackAsync(
        CoreAppsSnapshot snap,
        Action<float, string>? onProgress = null,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (!NetworkGuard.AllowNetwork("Offline Text-to-3D model download", out string offlineReason))
            return new OperationResult(false, offlineReason);

        string ckptDir = snap.ComfyUiCheckpointsDir
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ComfyUI", "models", "checkpoints");
        Directory.CreateDirectory(ckptDir);

        var downloads = new List<(string Name, string Url, string DestPath)>();
        if (!snap.ComfyHasHunyuan3D)
        {
            downloads.Add(("Hunyuan3D 2.1 (6.9 GB)", Hunyuan3Dv21ModelUrl, Path.Combine(ckptDir, "hunyuan_3d_v2.1.safetensors")));
        }
        if (!snap.ComfyHasFluxSchnell)
        {
            downloads.Add(("FLUX.1 [schnell] FP8 (16.1 GB)", FluxSchnellFp8ModelUrl, Path.Combine(ckptDir, "flux1-schnell-fp8.safetensors")));
        }

        if (downloads.Count == 0)
            return new OperationResult(true, "Offline Text-to-3D models (Hunyuan3D 2.1 + FLUX Schnell) are already installed!");

        for (int i = 0; i < downloads.Count; i++)
        {
            var (label, url, dest) = downloads[i];
            float sliceStart = i * (95f / downloads.Count);
            float sliceSpan = 95f / downloads.Count;
            onLog?.Invoke($"[3D Pack] Downloading {label} -> {dest}");

            var dl = await DownloadFileAsync(
                url,
                dest,
                label,
                (pct, msg) => onProgress?.Invoke(sliceStart + (pct / 100f) * sliceSpan, msg),
                onLog,
                ct);
            if (!dl.Success) return dl;
        }

        onProgress?.Invoke(100f, "Offline Text-to-3D pack ready!");
        return new OperationResult(true, $"Downloaded {downloads.Count} offline Text-to-3D model{(downloads.Count == 1 ? "" : "s")} into {ckptDir}!");
    }

    /// <summary>
    /// Installs Microsoft TRELLIS.2 (4B Full PBR) via PozzettiAndrea/ComfyUI-TRELLIS2 into ComfyUI Desktop's
    /// custom_nodes folder using isolated comfy-env/pixi + prebuilt Windows CUDA wheels.
    /// </summary>
    public async Task<OperationResult> InstallTrellis2PackAsync(
        CoreAppsSnapshot snap,
        Action<float, string>? onProgress = null,
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        if (!NetworkGuard.AllowNetwork("TRELLIS.2 PBR install", out string offlineReason))
            return new OperationResult(false, offlineReason);

        string comfyBase = snap.ComfyUiBaseDir
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ComfyUI");
        string customNodesDir = Path.Combine(comfyBase, "custom_nodes");
        string trellisDir = Path.Combine(customNodesDir, "ComfyUI-TRELLIS2");
        string pyExe = Path.Combine(comfyBase, ".venv", "Scripts", "python.exe");
        if (!File.Exists(pyExe))
            return new OperationResult(false, $"ComfyUI Python environment not found at {pyExe}. Launch ComfyUI Desktop once first to initialize its environment.");

        Directory.CreateDirectory(customNodesDir);

        async Task<(int Code, string Out)> RunAsync(string file, string args, string wd)
        {
            var psi = new ProcessStartInfo(file, args)
            {
                WorkingDirectory = wd,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            using var proc = Process.Start(psi) ?? throw new InvalidOperationException($"Failed to start {file}");
            var sb = new StringBuilder();
            proc.OutputDataReceived += (_, e) => { if (e.Data is not null) { sb.AppendLine(e.Data); onLog?.Invoke($"[TRELLIS.2] {e.Data}"); } };
            proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) { sb.AppendLine(e.Data); onLog?.Invoke($"[TRELLIS.2] {e.Data}"); } };
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            await proc.WaitForExitAsync(ct);
            return (proc.ExitCode, sb.ToString());
        }

        if (!Directory.Exists(trellisDir))
        {
            onProgress?.Invoke(15f, "Cloning ComfyUI-TRELLIS2 repository...");
            var cl = await RunAsync("git", "clone --depth 1 https://github.com/PozzettiAndrea/ComfyUI-TRELLIS2.git ComfyUI-TRELLIS2", customNodesDir);
            if (cl.Code != 0)
                return new OperationResult(false, "git clone ComfyUI-TRELLIS2 failed. Make sure Git is installed and internet is connected.");
        }
        else
        {
            onProgress?.Invoke(15f, "Updating ComfyUI-TRELLIS2 repository...");
            await RunAsync("git", "pull --ff-only", trellisDir);
        }

        onProgress?.Invoke(38f, "Installing TRELLIS.2 Python requirements...");
        var req = await RunAsync(pyExe, "-m pip install -r requirements.txt --upgrade", trellisDir);
        if (req.Code != 0)
            return new OperationResult(false, "Failed installing ComfyUI-TRELLIS2 requirements.txt. Check Hardware → Activity Log.");

        onProgress?.Invoke(60f, "Installing isolated CUDA wheels (cumesh, o_voxel, flash-attn, sageattention)...");
        var inst = await RunAsync(pyExe, "install.py", trellisDir);
        if (inst.Code != 0)
            return new OperationResult(false, "ComfyUI-TRELLIS2 install.py failed. Check Hardware → Activity Log.");

        onProgress?.Invoke(100f, "TRELLIS.2 (4B Full PBR) installed!");
        return new OperationResult(true, "Microsoft TRELLIS.2 (4B Full PBR) installed! Restart ComfyUI to load all 24 TRELLIS.2 PBR nodes.");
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
    /// Ensures cordis.patch.yml includes non-blocking onboarding/welcome defaults so local
    /// Strata models work immediately without a DeepSeek login wall, while NEVER overwriting
    /// existing user account/general entries (preserving optional DeepSeek Cloud sign-in &amp; API keys).
    /// </summary>
    public static bool EnsureLocalNoLoginDefaults(string patchPath)
    {
        if (string.IsNullOrWhiteSpace(patchPath))
            return false;

        try
        {
            string? dir = Path.GetDirectoryName(patchPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string existing = File.Exists(patchPath) ? File.ReadAllText(patchPath, Encoding.UTF8) : "";

            bool hasAccount = HasPatchEntry(existing, "ui-settings-account");
            bool hasGeneral = HasPatchEntry(existing, "ui-settings-general");
            bool hasStrataProvider = existing.Contains("127.0.0.1:47831", StringComparison.OrdinalIgnoreCase) &&
                                     existing.Contains("strata:", StringComparison.OrdinalIgnoreCase);
            bool hasDefaultModel = HasPatchEntry(existing, "agent-default-model");

            bool needAccount = !hasAccount;
            bool needGeneral = !hasGeneral;
            bool needDefaultModel = hasStrataProvider && !hasDefaultModel;

            if (!needAccount && !needGeneral && !needDefaultModel)
                return false;

            string cleaned = StripEmptyYamlArray(existing);
            string nl = cleaned.Contains("\r\n") ? "\r\n" : "\n";
            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(cleaned))
            {
                sb.Append(cleaned.TrimEnd());
                sb.Append(nl);
            }

            if (needAccount)
            {
                sb.Append("- id: ui-settings-account").Append(nl);
                sb.Append("  name: \"@deepseek-ai/dsh-client-ui-settings-account\"").Append(nl);
                sb.Append("  config:").Append(nl);
                sb.Append("    version: 1").Append(nl);
                sb.Append("    step: done").Append(nl);
                sb.Append("    usage: detailed").Append(nl);
                sb.Append("    developerTools: true").Append(nl);
                sb.Append("    purpose: null").Append(nl);
                sb.Append("    process: standard").Append(nl);
                sb.Append("    completion: api-key").Append(nl);
            }

            if (needGeneral)
            {
                sb.Append("- id: ui-settings-general").Append(nl);
                sb.Append("  name: \"@deepseek-ai/dsh-client-ui-settings-general\"").Append(nl);
                sb.Append("  config:").Append(nl);
                sb.Append("    welcomeNoticeVersion: 2026-08-13.1").Append(nl);
            }

            if (needDefaultModel)
            {
                sb.Append("- id: agent-default-model").Append(nl);
                sb.Append("  name: \"@deepseek-ai/dsh-agent-default-model\"").Append(nl);
                sb.Append("  config:").Append(nl);
                sb.Append("    provider: strata").Append(nl);
                sb.Append("    model: lime-active-model").Append(nl);
                sb.Append("    reasoningEffort: high").Append(nl);
            }

            File.WriteAllText(patchPath, sb.ToString(), new UTF8Encoding(false));
            return true;
        }
        catch
        {
            return false;
        }
    }

    internal static bool HasPatchEntry(string yaml, string entryId)
    {
        if (string.IsNullOrWhiteSpace(yaml) || string.IsNullOrWhiteSpace(entryId))
            return false;

        string pattern = $@"(?m)^\s*(?:-\s+)?id:\s*['""]?{Regex.Escape(entryId)}['""]?[ \t]*(?:#[^\r\n]*)?\r?$";
        return Regex.IsMatch(yaml, pattern, RegexOptions.IgnoreCase);
    }

    internal static string StripEmptyYamlArray(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
            return "";
        if (Regex.IsMatch(content, @"^\s*(?:#[^\r\n]*\r?\n\s*)*\[\]\s*$"))
            return Regex.Replace(content, @"(?m)^\s*\[\]\s*$", "").TrimEnd();
        return content;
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

            bool hasStrataProvider = existing.Contains("127.0.0.1:47831", StringComparison.OrdinalIgnoreCase) &&
                                     existing.Contains("strata:", StringComparison.OrdinalIgnoreCase);
            // A default-model reference alone does not register a model in the provider catalog.
            var strataModels = Regex.Match(existing,
                @"(?m)^      strata:[ \t]*\r?\n(?:^        [^\n]*\n)*?^        models:[ \t]*\r?\n");
            bool hasAutoModel = strataModels.Success && Regex.IsMatch(
                existing[(strataModels.Index + strataModels.Length)..],
                """\A(?:          [^\n]*\n)*?          - id: ["']?lime-active-model["']?(?:\s|$)""");

            if (hasStrataProvider && hasAutoModel)
            {
                if (EnsureLocalNoLoginDefaults(patchPath))
                    onLog?.Invoke($"[Bridge] Applied local onboarding defaults (no DeepSeek login required) in {patchPath}.");
                onLog?.Invoke($"[Bridge] Strata auto-model provider (lime-active-model) is already configured in {patchPath}.");
                return new OperationResult(true, "Strata ↔ DeepSeek Harness auto-model bridge is already configured.");
            }

            if (File.Exists(patchPath))
                File.Copy(patchPath, patchPath + ".bak", overwrite: true);

            // If Strata provider already existed from an older LIME Harness version, inject lime-active-model
            // right into providers.strata.models so chats automatically follow the active loaded model!
            if (hasStrataProvider && !hasAutoModel)
            {
                if (!strataModels.Success)
                    return new OperationResult(false, "Could not locate the Strata model list in the DSH profile.");
                var updated = existing.Insert(strataModels.Index + strataModels.Length,
                    "          - id: lime-active-model\r\n" +
                    "            name: Auto (Active Loaded Strata Model)\r\n" +
                    "            contextWindow: 131072\r\n" +
                    "            input:\r\n" +
                    "              - text\r\n" +
                    "              - image\r\n" +
                    "            reasoningEfforts:\r\n" +
                    "              off: null\r\n" +
                    "              low: low\r\n" +
                    "              medium: medium\r\n" +
                    "              high: high\r\n");
                File.WriteAllText(patchPath, updated, new UTF8Encoding(false));
                EnsureLocalNoLoginDefaults(patchPath);
                onLog?.Invoke($"[Bridge] Upgraded {patchPath} with lime-active-model auto-routing.");
                return new OperationResult(true, "Upgraded Strata ↔ DeepSeek Harness bridge with Auto-Active-Model routing.");
            }

            string cleanedExisting = StripEmptyYamlArray(existing);
            var sb = new StringBuilder();
            if (string.IsNullOrWhiteSpace(cleanedExisting))
            {
                sb.AppendLine("# LIME Harness — Unified DeepSeek Harness + Strata local auto-model bridge");
            }
            else
            {
                sb.AppendLine(cleanedExisting.TrimEnd());
            }

            var modelEntries = installedModels.Where(m => !m.IsVirtualCatalogProfile).ToList();

            if (!HasPatchEntry(existing, "agent-default-model"))
            {
                sb.AppendLine("- id: agent-default-model");
                sb.AppendLine("  name: \"@deepseek-ai/dsh-agent-default-model\"");
                sb.AppendLine("  config:");
                sb.AppendLine("    provider: strata");
                sb.AppendLine("    model: lime-active-model");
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
            // Virtual auto-routed model: Strata's native-gateway.mjs routes any non-catalog ID
            // straight to whichever model is currently loaded in VRAM (zero restarts needed!)
            sb.AppendLine("          - id: lime-active-model");
            sb.AppendLine("            name: Auto (Active Loaded Strata Model)");
            sb.AppendLine("            contextWindow: 131072");
            sb.AppendLine("            input:");
            sb.AppendLine("              - text");
            sb.AppendLine("              - image");
            sb.AppendLine("            reasoningEfforts:");
            sb.AppendLine("              off: null");
            sb.AppendLine("              low: low");
            sb.AppendLine("              medium: medium");
            sb.AppendLine("              high: high");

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

            File.WriteAllText(patchPath, sb.ToString(), new UTF8Encoding(false));
            EnsureLocalNoLoginDefaults(patchPath);
            onLog?.Invoke($"[Bridge] Wired Strata local auto-model API ({StrataLocalBaseUrl}) into {patchPath}.");
            return new OperationResult(true, "Connected DeepSeek Harness to Strata auto-model API (127.0.0.1:47831).");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Could not configure Strata bridge: {ex.Message}");
        }
    }

    /// <summary>
    /// Updates `contextWindow:` for `lime-active-model` (and matching `modelId`) inside both the source DSH profile
    /// and the embedded `lime-embedded` runtime profile so Chat's context meter reflects Strata's configured `--max-context`.
    /// </summary>
    public static bool SyncStrataContextWindowToDsh(
        string profile,
        string modelId,
        int contextLength,
        Action<string>? onLog = null)
    {
        if (contextLength <= 0) return false;

        string srcProfile = string.IsNullOrWhiteSpace(profile) ? "desktop" : profile.Trim();
        string runtimeProfile = DshHostService.ResolveRuntimeProfileName(srcProfile);
        string profilesRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".dsh",
            "profiles");

        var targets = new List<string>
        {
            Path.Combine(profilesRoot, srcProfile, "cordis.patch.yml"),
        };
        string rtPatch = Path.Combine(profilesRoot, runtimeProfile, "cordis.patch.yml");
        if (!rtPatch.Equals(targets[0], StringComparison.OrdinalIgnoreCase))
            targets.Add(rtPatch);

        bool anyUpdated = false;
        foreach (var patchPath in targets)
        {
            if (!File.Exists(patchPath)) continue;
            try
            {
                string raw = File.ReadAllText(patchPath, Encoding.UTF8);
                string nl = raw.Contains("\r\n") ? "\r\n" : "\n";
                var lines = raw.Replace("\r\n", "\n").Split('\n').ToList();

                int strataIndent = -1;
                int modelsIndent = -1;
                int itemIndent = -1;
                bool targetItem = false;
                bool sawContextWindow = false;
                int insertAfterIdx = -1;
                bool fileChanged = false;

                void FlushInsertIfMissing()
                {
                    if (targetItem && !sawContextWindow && insertAfterIdx >= 0 && insertAfterIdx < lines.Count)
                    {
                        string propIndent = new string(' ', itemIndent + 2);
                        lines.Insert(insertAfterIdx + 1, $"{propIndent}contextWindow: {contextLength}");
                        fileChanged = true;
                    }
                    targetItem = false;
                    sawContextWindow = false;
                    insertAfterIdx = -1;
                }

                for (int i = 0; i < lines.Count; i++)
                {
                    string line = lines[i];
                    string trimmed = line.Trim();
                    if (trimmed.Length == 0 || trimmed.StartsWith('#')) continue;
                    int indent = line.Length - line.TrimStart().Length;

                    if (strataIndent >= 0 && indent <= strataIndent)
                    {
                        FlushInsertIfMissing();
                        strataIndent = -1;
                        modelsIndent = -1;
                    }

                    if (strataIndent < 0)
                    {
                        if (trimmed.Equals("strata:", StringComparison.OrdinalIgnoreCase))
                            strataIndent = indent;
                        continue;
                    }

                    if (modelsIndent >= 0 && indent <= modelsIndent && !trimmed.StartsWith("- ", StringComparison.Ordinal))
                    {
                        FlushInsertIfMissing();
                        modelsIndent = -1;
                    }

                    if (modelsIndent < 0)
                    {
                        if (trimmed.Equals("models:", StringComparison.OrdinalIgnoreCase))
                            modelsIndent = indent;
                        continue;
                    }

                    if (trimmed.StartsWith("- id:", StringComparison.OrdinalIgnoreCase))
                    {
                        FlushInsertIfMissing();
                        itemIndent = indent;
                        string idVal = trimmed[5..].Split(" #")[0].Trim().Trim('"', '\'');
                        targetItem = idVal.Equals("lime-active-model", StringComparison.OrdinalIgnoreCase) ||
                                     (!string.IsNullOrWhiteSpace(modelId) && idVal.Equals(modelId.Trim(), StringComparison.OrdinalIgnoreCase));
                        sawContextWindow = false;
                        insertAfterIdx = i;
                        continue;
                    }

                    if (targetItem && indent > itemIndent)
                    {
                        if (trimmed.StartsWith("contextWindow:", StringComparison.OrdinalIgnoreCase))
                        {
                            string propIndent = line[..indent];
                            string desired = $"{propIndent}contextWindow: {contextLength}";
                            if (!string.Equals(line, desired, StringComparison.Ordinal))
                            {
                                lines[i] = desired;
                                fileChanged = true;
                            }
                            sawContextWindow = true;
                        }
                        else if (trimmed.StartsWith("name:", StringComparison.OrdinalIgnoreCase))
                        {
                            insertAfterIdx = i;
                        }
                    }
                }

                FlushInsertIfMissing();

                if (fileChanged)
                {
                    File.WriteAllText(patchPath, string.Join(nl, lines), new UTF8Encoding(false));
                    anyUpdated = true;
                    onLog?.Invoke($"[Bridge] Synced Strata contextWindow ({contextLength:N0}) into {patchPath}.");
                }
            }
            catch (Exception ex)
            {
                onLog?.Invoke($"[Bridge] Warning: could not sync contextWindow into {patchPath}: {ex.Message}");
            }
        }

        // Keep lime-embedded sync marker aligned so future DSH restarts preserve the updated contextWindow
        if (anyUpdated && File.Exists(rtPatch))
        {
            try
            {
                string markerPath = Path.Combine(Path.GetDirectoryName(rtPatch)!, ".lime-sync-utc.txt");
                var syncedAt = File.GetLastWriteTimeUtc(rtPatch);
                File.WriteAllText(markerPath, syncedAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture), new UTF8Encoding(false));
            }
            catch { /* Best-effort */ }
        }

        return anyUpdated;
    }

    /// <summary>
    /// Updates the display `name:` (and optional `contextWindow:`) of `lime-active-model` inside both the source
    /// and embedded `lime-embedded` DSH profiles so the Chat UI immediately shows whichever model is currently
    /// running in Strata without manual model picking.
    /// </summary>
    public static bool SyncActiveStrataModelAliasToDsh(
        string profile,
        string? activeModelLabel,
        int? contextLength = null,
        Action<string>? onLog = null)
    {
        string cleanLabel = (activeModelLabel ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        string desiredDisplayName = string.IsNullOrEmpty(cleanLabel)
            ? "Auto (Active Loaded Strata Model)"
            : $"Auto · {cleanLabel}";
        string formattedName = FormatYamlInlineScalar(desiredDisplayName);

        string srcProfile = string.IsNullOrWhiteSpace(profile) ? "desktop" : profile.Trim();
        string runtimeProfile = DshHostService.ResolveRuntimeProfileName(srcProfile);
        string profilesRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".dsh",
            "profiles");

        var targets = new List<string>
        {
            Path.Combine(profilesRoot, srcProfile, "cordis.patch.yml"),
        };
        string rtPatch = Path.Combine(profilesRoot, runtimeProfile, "cordis.patch.yml");
        if (!rtPatch.Equals(targets[0], StringComparison.OrdinalIgnoreCase))
            targets.Add(rtPatch);

        bool anyUpdated = false;
        lock (DshHostService.PatchFileLock)
        {
            foreach (var patchPath in targets)
            {
                if (!File.Exists(patchPath)) continue;
                try
                {
                    string raw = File.ReadAllText(patchPath, Encoding.UTF8);
                    string nl = raw.Contains("\r\n") ? "\r\n" : "\n";
                    var lines = raw.Replace("\r\n", "\n").Split('\n').ToList();

                    int strataIndent = -1;
                    int modelsIndent = -1;
                    int itemIndent = -1;
                    bool isAliasItem = false;
                    bool sawName = false;
                    bool sawContextWindow = false;
                    int idLineIdx = -1;
                    int nameLineIdx = -1;
                    bool fileChanged = false;

                    void FlushMissing()
                    {
                        if (!isAliasItem || idLineIdx < 0 || idLineIdx >= lines.Count)
                        {
                            isAliasItem = false;
                            return;
                        }
                        string propIndent = new string(' ', itemIndent + 2);
                        int insertAfter = idLineIdx;
                        if (!sawName)
                        {
                            lines.Insert(insertAfter + 1, $"{propIndent}name: {formattedName}");
                            insertAfter++;
                            fileChanged = true;
                        }
                        else if (nameLineIdx >= 0)
                        {
                            insertAfter = nameLineIdx;
                        }

                        if (contextLength is > 0 && !sawContextWindow)
                        {
                            lines.Insert(insertAfter + 1, $"{propIndent}contextWindow: {contextLength.Value}");
                            fileChanged = true;
                        }
                        isAliasItem = false;
                        sawName = false;
                        sawContextWindow = false;
                        idLineIdx = -1;
                        nameLineIdx = -1;
                    }

                    for (int i = 0; i < lines.Count; i++)
                    {
                        string line = lines[i];
                        string trimmed = line.Trim();
                        if (trimmed.Length == 0 || trimmed.StartsWith('#')) continue;
                        int indent = line.Length - line.TrimStart().Length;

                        if (strataIndent >= 0 && indent <= strataIndent)
                        {
                            FlushMissing();
                            strataIndent = -1;
                            modelsIndent = -1;
                        }

                        if (strataIndent < 0)
                        {
                            if (trimmed.Equals("strata:", StringComparison.OrdinalIgnoreCase))
                                strataIndent = indent;
                            continue;
                        }

                        if (modelsIndent >= 0 && indent <= modelsIndent && !trimmed.StartsWith("- ", StringComparison.Ordinal))
                        {
                            FlushMissing();
                            modelsIndent = -1;
                        }

                        if (modelsIndent < 0)
                        {
                            if (trimmed.Equals("models:", StringComparison.OrdinalIgnoreCase))
                                modelsIndent = indent;
                            continue;
                        }

                        if (trimmed.StartsWith("- id:", StringComparison.OrdinalIgnoreCase))
                        {
                            FlushMissing();
                            itemIndent = indent;
                            string idVal = trimmed[5..].Split(" #")[0].Trim().Trim('"', '\'');
                            isAliasItem = idVal.Equals("lime-active-model", StringComparison.OrdinalIgnoreCase);
                            sawName = false;
                            sawContextWindow = false;
                            idLineIdx = i;
                            nameLineIdx = -1;
                            continue;
                        }

                        if (isAliasItem && indent > itemIndent)
                        {
                            if (trimmed.StartsWith("name:", StringComparison.OrdinalIgnoreCase))
                            {
                                string propIndent = line[..indent];
                                string desired = $"{propIndent}name: {formattedName}";
                                if (!string.Equals(line, desired, StringComparison.Ordinal))
                                {
                                    lines[i] = desired;
                                    fileChanged = true;
                                }
                                sawName = true;
                                nameLineIdx = i;
                            }
                            else if (contextLength is > 0 && trimmed.StartsWith("contextWindow:", StringComparison.OrdinalIgnoreCase))
                            {
                                string propIndent = line[..indent];
                                string desired = $"{propIndent}contextWindow: {contextLength.Value}";
                                if (!string.Equals(line, desired, StringComparison.Ordinal))
                                {
                                    lines[i] = desired;
                                    fileChanged = true;
                                }
                                sawContextWindow = true;
                            }
                        }
                    }

                    FlushMissing();

                    if (fileChanged)
                    {
                        File.WriteAllText(patchPath, string.Join(nl, lines), new UTF8Encoding(false));
                        anyUpdated = true;
                    }
                }
                catch (Exception ex)
                {
                    onLog?.Invoke($"[Bridge] Warning: could not sync active Strata alias name in {patchPath}: {ex.Message}");
                }
            }

            if (anyUpdated && File.Exists(rtPatch))
            {
                try
                {
                    string markerPath = Path.Combine(Path.GetDirectoryName(rtPatch)!, ".lime-sync-utc.txt");
                    var syncedAt = File.GetLastWriteTimeUtc(rtPatch);
                    File.WriteAllText(markerPath, syncedAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture), new UTF8Encoding(false));
                }
                catch { /* Best-effort */ }
            }
        }

        if (anyUpdated && !string.IsNullOrEmpty(cleanLabel))
            onLog?.Invoke($"[Bridge] Synced active Strata model label ({cleanLabel}) to LIME Chat.");

        return anyUpdated;
    }

    private static string FormatYamlInlineScalar(string value)
    {
        if (string.IsNullOrEmpty(value))
            return "\"\"";
        bool needsQuotes = value.StartsWith('-') || value.StartsWith('?') ||
                           value.IndexOfAny([':', '#', '\'', '"', '[', ']', '{', '}', ',', '&', '*', '!', '|', '>', '%', '@', '`']) >= 0;
        return needsQuotes
            ? "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""
            : value;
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
        string marker = tmp + ".etag";
        // Persist only the URL fingerprint and strong ETag, never a signed URL.
        string key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(url)));
        try
        {
            onLog?.Invoke($"[Download] {label}");
            long offset = 0;
            using var request = new HttpRequestMessage(HttpMethod.Get,url);
            if (File.Exists(tmp) && File.Exists(marker) && File.ReadAllLines(marker) is [var hash, var tag] &&
                hash == key && System.Net.Http.Headers.EntityTagHeaderValue.TryParse(tag,out var etag) && !etag.IsWeak)
            {
                offset = new FileInfo(tmp).Length;
                if (offset > 0)
                {
                    request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(offset,null);
                    request.Headers.IfRange = new System.Net.Http.Headers.RangeConditionHeaderValue(etag);
                }
            }
            using var resp = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (resp.StatusCode == System.Net.HttpStatusCode.RequestedRangeNotSatisfiable && offset > 0)
            {
                File.Delete(marker);
                return await DownloadFileAsync(url,destPath,label,onProgress,onLog,ct);
            }
            resp.EnsureSuccessStatusCode();
            if (resp.StatusCode == System.Net.HttpStatusCode.PartialContent)
            {
                if (offset == 0 || resp.Content.Headers.ContentRange?.From != offset ||
                    resp.Headers.ETag?.Tag != request.Headers.IfRange?.EntityTag?.Tag)
                {
                    File.Delete(marker);
                    throw new InvalidDataException("The remote file changed. Retry for a fresh download.");
                }
            }
            else { offset = 0; File.Delete(marker); }
            long? total = resp.Content.Headers.ContentRange?.Length ?? resp.Content.Headers.ContentLength + offset;
            var clock = Stopwatch.StartNew();

            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using (var dst = new FileStream(tmp,offset > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write,FileShare.None))
            {
                if (dst.Length != offset) throw new IOException("Download changed on disk.");
                if (resp.Headers.ETag is { IsWeak: false } version) File.WriteAllLines(marker,[key,version.ToString()]);
                var buffer = new byte[81920];
                long readTotal = offset;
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
                            double seconds = (total.Value-readTotal)*clock.Elapsed.TotalSeconds/Math.Max(1,readTotal-offset);
                            string eta = seconds is > 1 and < 86400 ? $" · ~{TimeSpan.FromSeconds(seconds):g} left" : "";
                            onProgress?.Invoke(pct, $"Downloading {label}: {mb:0.1} / {totMb:0.1} MB ({readTotal * 100 / total.Value}%){eta}");
                        }
                    }
                    else
                    {
                        double mb = readTotal / (1024.0 * 1024.0);
                        onProgress?.Invoke(45f, $"Downloading {label}: {mb:0.1} MB…");
                    }
                }
            }

            if (total.HasValue && new FileInfo(tmp).Length != total) throw new IOException("Incomplete download. Retry to resume.");
            File.Delete(marker);
            File.Move(tmp, destPath, overwrite: true);
            onLog?.Invoke($"[Download] Saved {destPath}");
            return new OperationResult(true, $"Downloaded {label}.");
        }
        catch (Exception ex)
        {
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
