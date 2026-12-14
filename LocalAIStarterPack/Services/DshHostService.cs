using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LocalAIStarterPack.Services;

/// <summary>
/// Supervises DeepSeek Harness headlessly via a synced web-compatible runtime profile
/// (`dsh --profile lime-embedded --no-open --host 127.0.0.1 --port <port>`)
/// so LIME Hub embeds the complete DeepSeek Harness UI + all installed Cordis plugins, skills, and MCP servers
/// directly inside LIME Hub's Chat tab (WebView2) with zero separate Electron window.
/// </summary>
public sealed class DshHostService : IDisposable
{
    public const string DefaultEmbeddedProfile = "lime-embedded";

    private static readonly HttpClient ProbeHttp = new()
    {
        Timeout = TimeSpan.FromMilliseconds(1200),
    };

    private static readonly Regex UrlRegex = new(
        @"https?://(?:127\.0\.0\.1|localhost):\d+[^\s'""<>]*",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly JsonSerializerOptions PrettyJson = new()
    {
        WriteIndented = true,
    };

    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private Process? _process;
    private bool _disposed;

    public string? CurrentUrl { get; private set; }
    public int CurrentPort { get; private set; }
    public string ActiveProfile { get; private set; } = "desktop";
    public string RuntimeProfile { get; private set; } = DefaultEmbeddedProfile;
    public bool IsRunning => _process is { HasExited: false } && !string.IsNullOrEmpty(CurrentUrl);

    public event Action<string>? LogReceived;

    public static bool IsInternalEmbeddedProfile(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        string trimmed = name.Trim();
        return trimmed.Equals(DefaultEmbeddedProfile, StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith(DefaultEmbeddedProfile + "-", StringComparison.OrdinalIgnoreCase);
    }

    public static string ResolveRuntimeProfileName(string sourceProfile)
    {
        string src = string.IsNullOrWhiteSpace(sourceProfile) ? "desktop" : sourceProfile.Trim();
        if (src.Equals("desktop", StringComparison.OrdinalIgnoreCase) ||
            src.Equals(DefaultEmbeddedProfile, StringComparison.OrdinalIgnoreCase))
        {
            return DefaultEmbeddedProfile;
        }

        if (src.StartsWith(DefaultEmbeddedProfile + "-", StringComparison.OrdinalIgnoreCase))
            return src;

        var safe = Regex.Replace(src.ToLowerInvariant(), @"[^a-z0-9_-]+", "-").Trim('-');
        return string.IsNullOrEmpty(safe) ? DefaultEmbeddedProfile : $"{DefaultEmbeddedProfile}-{safe}";
    }

    public async Task<OperationResult> EnsureStartedAsync(
        string profile = "desktop",
        Action<string>? onLog = null,
        CancellationToken ct = default)
    {
        await _lifecycleLock.WaitAsync(ct);
        try
        {
            string targetProfile = string.IsNullOrWhiteSpace(profile) ? "desktop" : profile.Trim();
            if (IsRunning && targetProfile.Equals(ActiveProfile, StringComparison.OrdinalIgnoreCase))
            {
                return new OperationResult(true, $"Embedded DeepSeek Harness is running at {CurrentUrl}");
            }

            var rt = BundledRuntimeService.ResolveDshRuntime();
            if (!rt.IsAvailable || string.IsNullOrEmpty(rt.CliCmdPath) || !File.Exists(rt.CliCmdPath))
            {
                return new OperationResult(false, "DeepSeek Harness runtime (dsh.cmd) was not found. Run Auto-Setup or bundle runtimes first.");
            }

            StopProcessUnlocked();

            ActiveProfile = targetProfile;
            string runtimeProfile = ResolveRuntimeProfileName(targetProfile);
            RuntimeProfile = runtimeProfile;

            int port = AllocateFreeLoopbackPort();
            CurrentPort = port;
            CurrentUrl = null;

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string runtimeProfileDir = SyncEmbeddedProfile(userProfile, targetProfile, runtimeProfile, onLog);

            // Launch headless DSH web server using our synced web-compatible runtime profile.
            // Note: DSH CLI rejects `--profile desktop` ("managed exclusively by the Electron application")
            // and `web` is itself a profile name rather than a subcommand, so we boot `--profile <runtimeProfile>`
            // directly with `@deepseek-ai/dsh-web-app` flags (--no-open --host --port).
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"\"{rt.CliCmdPath}\" --profile \"{runtimeProfile}\" --no-open --host 127.0.0.1 --port {port}\"",
                WorkingDirectory = runtimeProfileDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

            if (!string.IsNullOrEmpty(rt.PrimaryRuntimeDir) && Directory.Exists(rt.PrimaryRuntimeDir))
            {
                psi.Environment["DSH_PRIMARY_RUNTIME"] = rt.PrimaryRuntimeDir;
            }
            psi.Environment["NO_COLOR"] = "1";
            psi.Environment["BROWSER"] = "none";

            onLog?.Invoke($"[DSH Host] Starting embedded DeepSeek Harness ({rt.SourceLabel}, synced '{targetProfile}' → '{runtimeProfile}') on 127.0.0.1:{port}...");

            var urlTcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            string? lastErrorLine = null;

            void InspectLine(string raw)
            {
                string clean = StripAnsi(raw).Trim();
                if (string.IsNullOrEmpty(clean)) return;
                string line = $"[DSH] {clean}";
                onLog?.Invoke(line);
                LogReceived?.Invoke(line);

                if (clean.Contains("error", StringComparison.OrdinalIgnoreCase) ||
                    clean.Contains("failed", StringComparison.OrdinalIgnoreCase))
                {
                    lastErrorLine = clean;
                }

                var m = UrlRegex.Match(clean);
                if (m.Success)
                {
                    string found = m.Value.TrimEnd('.', ',', ';', ')');
                    // Prefer the tokenized entry URL when authentication-token prints one
                    if (found.Contains("token=", StringComparison.OrdinalIgnoreCase))
                    {
                        CurrentUrl = found;
                        urlTcs.TrySetResult(found);
                    }
                    else if (string.IsNullOrEmpty(CurrentUrl))
                    {
                        CurrentUrl = found;
                    }
                }
            }

            var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            proc.OutputDataReceived += (_, e) => { if (e.Data is not null) InspectLine(e.Data); };
            proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) InspectLine(e.Data); };
            proc.Exited += (_, _) => urlTcs.TrySetResult(null);

            if (!proc.Start())
                return new OperationResult(false, "Failed to spawn embedded DeepSeek Harness host.");

            ProcessJobGuard.Instance.TryAssign(proc);
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            _process = proc;

            // Wait up to 35s for either a tokenized entry URL on stdout OR a responsive HTTP listener on 127.0.0.1:<port>
            var deadline = DateTime.UtcNow.AddSeconds(35);
            while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
            {
                if (urlTcs.Task.IsCompleted)
                {
                    if (!string.IsNullOrEmpty(CurrentUrl) && !proc.HasExited)
                        break;
                    if (proc.HasExited)
                        break;
                }

                if (!string.IsNullOrEmpty(CurrentUrl) && await ProbePortAsync(port, ct))
                {
                    // Give token line 600ms to arrive in case base URL printed just before tokenized URL
                    await Task.WhenAny(urlTcs.Task, Task.Delay(600, ct));
                    break;
                }

                if (await ProbePortAsync(port, ct))
                {
                    await Task.WhenAny(urlTcs.Task, Task.Delay(800, ct));
                    CurrentUrl ??= $"http://127.0.0.1:{port}/";
                    break;
                }

                await Task.Delay(350, ct);
            }

            if (proc.HasExited)
            {
                string reason = string.IsNullOrWhiteSpace(lastErrorLine)
                    ? $"Exited with code {proc.ExitCode}."
                    : lastErrorLine;
                return new OperationResult(false, $"Embedded DeepSeek Harness exited during startup: {reason}");
            }

            if (string.IsNullOrEmpty(CurrentUrl))
            {
                return new OperationResult(false, "Timed out waiting for embedded DeepSeek Harness server to start.");
            }

            onLog?.Invoke($"[DSH Host] Embedded DeepSeek Harness ready at {RedactToken(CurrentUrl)}");
            return new OperationResult(true, "Embedded DeepSeek Harness is ready inside LIME Hub.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Could not start embedded DeepSeek Harness: {ex.Message}");
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public async Task<OperationResult> RestartAsync(string? profile = null, Action<string>? onLog = null, CancellationToken ct = default)
    {
        await StopAsync(onLog, ct);
        await Task.Delay(400, ct);
        return await EnsureStartedAsync(profile ?? ActiveProfile, onLog, ct);
    }

    public async Task StopAsync(Action<string>? onLog = null, CancellationToken ct = default)
    {
        await _lifecycleLock.WaitAsync(ct);
        try
        {
            if (_process is { HasExited: false })
                onLog?.Invoke("[DSH Host] Stopping embedded DeepSeek Harness server...");
            StopProcessUnlocked();
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    private static async Task<bool> ProbePortAsync(int port, CancellationToken ct)
    {
        try
        {
            using var resp = await ProbeHttp.GetAsync($"http://127.0.0.1:{port}/", ct);
            // 200, 302, or 401 all prove the DSH webserver is live and accepting connections
            return (int)resp.StatusCode is >= 200 and < 500;
        }
        catch
        {
            return false;
        }
    }

    private static int AllocateFreeLoopbackPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static string SyncEmbeddedProfile(
        string userProfile,
        string sourceProfile,
        string runtimeProfile,
        Action<string>? onLog)
    {
        string profilesRoot = Path.Combine(userProfile, ".dsh", "profiles");
        string sourceDir = Path.Combine(profilesRoot, sourceProfile);
        string runtimeDir = Path.Combine(profilesRoot, runtimeProfile);
        Directory.CreateDirectory(sourceDir);
        Directory.CreateDirectory(runtimeDir);

        // 1. Sync cordis.yml
        string srcCordis = Path.Combine(sourceDir, "cordis.yml");
        string dstCordis = Path.Combine(runtimeDir, "cordis.yml");
        if (File.Exists(srcCordis))
            File.Copy(srcCordis, dstCordis, overwrite: true);
        else if (!File.Exists(dstCordis))
            File.WriteAllText(dstCordis, "[]\n", new UTF8Encoding(false));

        // 2. Smart two-way cordis.patch.yml sync so Web UI edits persist AND LIME Hub edits always win when newer
        SyncCordisPatch(sourceDir, runtimeDir);

        // 3. Copy pnpm-workspace.yaml & any local relative hook/plugin scripts (e.g. fastsh-guard.mjs)
        try
        {
            foreach (var file in Directory.GetFiles(sourceDir))
            {
                string name = Path.GetFileName(file);
                if (name.Equals("package.json", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("cordis.yml", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("cordis.patch.yml", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("pnpm-lock.yaml", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (name.Equals("pnpm-workspace.yaml", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".mjs", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".js", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".cjs", StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(file, Path.Combine(runtimeDir, name), overwrite: true);
                }
            }
        }
        catch { /* Best-effort */ }

        // 4. Build web-compatible package.json (keeps all installed plugins & dependencies, removes Electron-only dsh-desktop-host)
        string srcPkgPath = Path.Combine(sourceDir, "package.json");
        string dstPkgPath = Path.Combine(runtimeDir, "package.json");
        JsonObject? srcPkg = null;
        if (File.Exists(srcPkgPath))
        {
            try { srcPkg = JsonNode.Parse(File.ReadAllText(srcPkgPath, Encoding.UTF8))?.AsObject(); }
            catch { srcPkg = null; }
        }

        var dstPkg = new JsonObject
        {
            ["name"] = $"dsh-profile-{runtimeProfile}",
            ["private"] = true,
        };

        if (srcPkg?["dependencies"] is JsonObject srcDeps)
            dstPkg["dependencies"] = srcDeps.DeepClone();
        else
            dstPkg["dependencies"] = new JsonObject();

        var seenBundles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "@deepseek-ai/dsh-base",
            "@deepseek-ai/dsh-web-app",
            "@deepseek-ai/dsh-desktop-host",
        };
        var bundles = new JsonArray
        {
            "@deepseek-ai/dsh-base",
            "@deepseek-ai/dsh-web-app",
        };
        if (srcPkg?["dsh"]?["profile"]?["bundles"] is JsonArray srcBundles)
        {
            foreach (var node in srcBundles)
            {
                string? b = node?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(b)) continue;
                if (seenBundles.Add(b.Trim()))
                    bundles.Add(b.Trim());
            }
        }

        dstPkg["dsh"] = new JsonObject
        {
            ["profile"] = new JsonObject
            {
                ["bundles"] = bundles,
                ["patchReload"] = "live",
            },
        };

        File.WriteAllText(dstPkgPath, dstPkg.ToJsonString(PrettyJson) + "\n", new UTF8Encoding(false));

        // 5. Link node_modules via Windows NTFS directory junction so all installed plugins load with zero copy overhead
        string srcNodeModules = Path.Combine(sourceDir, "node_modules");
        string dstNodeModules = Path.Combine(runtimeDir, "node_modules");
        if (Directory.Exists(srcNodeModules))
        {
            EnsureDirectoryJunction(dstNodeModules, srcNodeModules, onLog);
        }

        return runtimeDir;
    }

    private static void SyncCordisPatch(string sourceDir, string runtimeDir)
    {
        string srcPatch = Path.Combine(sourceDir, "cordis.patch.yml");
        string dstPatch = Path.Combine(runtimeDir, "cordis.patch.yml");
        string markerPath = Path.Combine(runtimeDir, ".lime-sync-utc.txt");

        DateTime lastSyncUtc = DateTime.MinValue;
        if (File.Exists(markerPath))
        {
            try
            {
                var raw = File.ReadAllText(markerPath, Encoding.UTF8).Trim();
                if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
                    lastSyncUtc = parsed;
            }
            catch { /* Ignore */ }
        }

        bool srcExists = File.Exists(srcPatch);
        bool dstExists = File.Exists(dstPatch);

        if (srcExists && dstExists && lastSyncUtc > DateTime.MinValue)
        {
            var srcMtime = File.GetLastWriteTimeUtc(srcPatch);
            var dstMtime = File.GetLastWriteTimeUtc(dstPatch);
            // If user changed settings inside Embedded Chat (dst newer than last sync) and source wasn't touched,
            // preserve those edits back to the source profile first.
            if (dstMtime > lastSyncUtc.AddSeconds(1) && srcMtime <= lastSyncUtc.AddSeconds(1))
            {
                try { File.Copy(dstPatch, srcPatch, overwrite: true); } catch { /* Best-effort */ }
            }
        }

        if (File.Exists(srcPatch))
            File.Copy(srcPatch, dstPatch, overwrite: true);
        else if (!dstExists)
            File.WriteAllText(dstPatch, "[]\n", new UTF8Encoding(false));

        try
        {
            var syncedAt = File.Exists(dstPatch) ? File.GetLastWriteTimeUtc(dstPatch) : DateTime.UtcNow;
            File.WriteAllText(markerPath, syncedAt.ToString("O", CultureInfo.InvariantCulture), new UTF8Encoding(false));
        }
        catch { /* Best-effort */ }
    }

    private static void FlushRuntimePatchBackUnlocked(string sourceProfile, string runtimeProfile)
    {
        try
        {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string profilesRoot = Path.Combine(userProfile, ".dsh", "profiles");
            string sourceDir = Path.Combine(profilesRoot, sourceProfile);
            string runtimeDir = Path.Combine(profilesRoot, runtimeProfile);
            if (!Directory.Exists(sourceDir) || !Directory.Exists(runtimeDir)) return;
            SyncCordisPatch(sourceDir, runtimeDir);
        }
        catch { /* Best-effort */ }
    }

    private static void EnsureDirectoryJunction(string linkPath, string targetPath, Action<string>? onLog)
    {
        try
        {
            string fullTarget = Path.GetFullPath(targetPath).TrimEnd('\\', '/');
            if (Directory.Exists(linkPath))
            {
                var attrs = File.GetAttributes(linkPath);
                bool isReparse = (attrs & FileAttributes.ReparsePoint) != 0;
                if (isReparse)
                {
                    var info = new DirectoryInfo(linkPath);
                    string? existingTarget = info.LinkTarget?.TrimEnd('\\', '/');
                    if (!string.IsNullOrEmpty(existingTarget) &&
                        Path.GetFullPath(existingTarget).Equals(fullTarget, StringComparison.OrdinalIgnoreCase))
                    {
                        return; // Already linked to the exact target
                    }
                    // Safely removes ONLY the junction entry, never the target folder contents
                    Directory.Delete(linkPath, recursive: false);
                }
                else
                {
                    // Existing non-junction directory — leave intact if populated to avoid data loss
                    if (Directory.EnumerateFileSystemEntries(linkPath).Any())
                        return;
                    Directory.Delete(linkPath, recursive: false);
                }
            }

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c mklink /J \"{linkPath}\" \"{fullTarget}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using var p = Process.Start(psi);
            p?.WaitForExit(5000);
        }
        catch (Exception ex)
        {
            onLog?.Invoke($"[DSH Host] Warning: could not link node_modules junction ({ex.Message}).");
        }
    }

    private static string StripAnsi(string input) =>
        Regex.Replace(input, @"\x1B\[[0-9;]*[A-Za-z]", "");

    private static string RedactToken(string url) =>
        Regex.Replace(url, @"([?&]token=)[^&\s]+", "$1***", RegexOptions.IgnoreCase);

    private void StopProcessUnlocked()
    {
        FlushRuntimePatchBackUnlocked(ActiveProfile, RuntimeProfile);
        CurrentUrl = null;
        CurrentPort = 0;

        var proc = _process;
        _process = null;
        if (proc is null) return;

        try
        {
            if (!proc.HasExited)
                proc.Kill(entireProcessTree: true);
        }
        catch { /* Best-effort */ }
        finally
        {
            proc.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopProcessUnlocked();
        _lifecycleLock.Dispose();
    }
}
