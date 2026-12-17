using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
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
/// so LIME Harness embeds the complete DeepSeek Harness UI + all installed Cordis plugins, skills, and MCP servers
/// directly inside LIME Harness's Chat tab (WebView2) with zero separate Electron window.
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

    private static readonly Regex AgentDefaultModelHeaderRegex = new(
        @"(?m)^-\s+id:\s*['""]?agent-default-model['""]?[ \t]*(?:#[^\r\n]*)?(?:\r?\n|$)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex NextTopLevelItemRegex = new(
        @"(?m)^-\s+",
        RegexOptions.Compiled);

    private static readonly Regex ProviderReadRegex = new(
        @"(?m)^[ \t]+provider:[ \t]*(?:'([^']*)'|""([^""]*)""|([^\s#]+))",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex ModelReadRegex = new(
        @"(?m)^[ \t]+model:[ \t]*(?:'([^']*)'|""([^""]*)""|([^\s#]+))",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex ProviderReplaceRegex = new(
        @"(?m)^([ \t]+)provider:[ \t]*[^\r\n]*",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex ModelReplaceRegex = new(
        @"(?m)^([ \t]+)model:[ \t]*[^\r\n]*",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex ConfigHeaderRegex = new(
        @"(?m)^([ \t]+)config:[ \t]*(?:#[^\r\n]*)?(?:\r?\n|$)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    internal static readonly object PatchFileLock = new();

    private static readonly JsonSerializerOptions PrettyJson = new()
    {
        WriteIndented = true,
    };

    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private Process? _process;
    public bool ExitedUnexpectedly => _process is { HasExited: true };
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
                Arguments = $"/c \"\"{rt.CliCmdPath}\" --profile \"{runtimeProfile}\" --patch lime-context.yml --no-open --host 127.0.0.1 --port {port}\"",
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
            // Use the embedded child process only. Preserve custom skill roots.
            var guides = Path.Combine(AppContext.BaseDirectory, "Knowledge");
            if (Directory.Exists(guides) && !psi.Environment.ContainsKey("DSH_BUNDLED_SKILL_DIR"))
                psi.Environment["DSH_BUNDLED_SKILL_DIR"] = guides;
            // An overlay avoids writing the plugin into the user's own DSH settings.
            using (var source = typeof(DshHostService).Assembly.GetManifestResourceStream("LimeContext.mjs")!)
            using (var output = File.Create(Path.Combine(runtimeProfileDir, "lime-context.mjs")))
                source.CopyTo(output);
            File.WriteAllText(Path.Combine(runtimeProfileDir, "lime-context.yml"),
                "- insert:\n    - id: lime-message-context\n      name: ./lime-context.mjs\n");
            _contextPipe = $"lime-chat-{Guid.NewGuid():N}";
            psi.Environment["LIME_CONTEXT_PIPE"] = _contextPipe;
            psi.Environment["LIME_CHAT_PREFERENCES"] = UserPrefsService.PrefsFilePath;
            psi.Environment["NO_COLOR"] = "1";
            psi.Environment["BROWSER"] = "none";

            onLog?.Invoke($"[DSH Host] Starting embedded DeepSeek Harness ({rt.SourceLabel}, synced '{targetProfile}' → '{runtimeProfile}') on 127.0.0.1:{port}...");

            var urlTcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            string? lastErrorLine = null;
            string? untokenizedUrl = null;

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

                foreach (Match m in UrlRegex.Matches(clean))
                {
                    string found = m.Value.TrimEnd('.', ',', ';', ')', ']', '}');
                    if (!Uri.TryCreate(found, UriKind.Absolute, out var u))
                        continue;

                    // Strictly ignore URLs from unrelated plugins/services on other ports (e.g. dsh-pocket)
                    if (u.Port != port)
                        continue;

                    if (!u.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase) &&
                        !u.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                        continue;

                    // Prefer the tokenized entry URL when dsh web prints `?token=...`
                    if (found.Contains("token=", StringComparison.OrdinalIgnoreCase))
                    {
                        CurrentUrl = found;
                        urlTcs.TrySetResult(found);
                        break;
                    }
                    else if (Volatile.Read(ref untokenizedUrl) is null)
                    {
                        Volatile.Write(ref untokenizedUrl, found);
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

            // Wait up to 55s for plugins/MCP servers to finish initializing and for `dsh web`
            // to print its tokenized entry URL (`http://127.0.0.1:<port>/?token=...`).
            var deadline = DateTime.UtcNow.AddSeconds(55);
            bool sawAuthRequired = false;
            while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
            {
                if (urlTcs.Task.IsCompleted)
                {
                    var resolved = urlTcs.Task.Result;
                    if (!string.IsNullOrEmpty(resolved))
                        CurrentUrl = resolved;
                    break;
                }

                var probe = await ProbePortAsync(port, ct);
                if (probe.Alive)
                {
                    if (probe.RequiresAuth)
                    {
                        // HTTP 401 means the server requires `?token=...` authentication.
                        // NEVER fall back to bare `http://127.0.0.1:{port}/` — keep waiting for urlTcs.Task!
                        sawAuthRequired = true;
                    }
                    else
                    {
                        // Server responded without auth requirement (e.g. HTTP 200).
                        // Still allow up to 1500ms for a tokenized URL line to arrive before falling back.
                        await Task.WhenAny(urlTcs.Task, Task.Delay(1500, ct));
                        if (proc.HasExited)
                            break;
                        if (urlTcs.Task.IsCompleted && !string.IsNullOrEmpty(urlTcs.Task.Result))
                            CurrentUrl = urlTcs.Task.Result;
                        else
                            CurrentUrl ??= Volatile.Read(ref untokenizedUrl) ?? $"http://127.0.0.1:{port}/";
                        break;
                    }
                }

                await Task.WhenAny(urlTcs.Task, Task.Delay(350, ct));
            }

            if (ct.IsCancellationRequested)
            {
                StopProcessUnlocked();
                ct.ThrowIfCancellationRequested();
            }

            if (proc.HasExited)
            {
                string reason = string.IsNullOrWhiteSpace(lastErrorLine)
                    ? $"Exited with code {proc.ExitCode}."
                    : lastErrorLine;
                StopProcessUnlocked();
                return new OperationResult(false, $"Embedded DeepSeek Harness exited during startup: {reason}");
            }

            bool hasToken = !string.IsNullOrEmpty(CurrentUrl) &&
                            CurrentUrl.Contains("token=", StringComparison.OrdinalIgnoreCase);
            if (!hasToken)
            {
                var finalProbe = await ProbePortAsync(port, ct);
                if (sawAuthRequired || finalProbe.RequiresAuth)
                {
                    StopProcessUnlocked();
                    return new OperationResult(
                        false,
                        "Embedded DeepSeek Harness requires token authentication (HTTP 401), but timed out after 55s before printing its tokenized session URL (?token=...). Check Activity Log for slow or failing plugins.");
                }
            }

            if (string.IsNullOrEmpty(CurrentUrl))
            {
                StopProcessUnlocked();
                return new OperationResult(false, "Timed out waiting for embedded DeepSeek Harness server to start.");
            }

            onLog?.Invoke($"[DSH Host] Embedded DeepSeek Harness ready at {RedactToken(CurrentUrl)}");
            return new OperationResult(true, "Embedded DeepSeek Harness is ready inside LIME Harness.");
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

    /// <summary>
    /// Reads the active default provider and model from the DSH profile's cordis.patch.yml
    /// (checking the embedded runtime profile first when newer than the source profile).
    /// Defaults to ("strata", "lime-active-model").
    /// </summary>
    public static (string Provider, string Model) ReadActiveDefaultProviderModel(string profile = "desktop")
    {
        try
        {
            string srcProfile = string.IsNullOrWhiteSpace(profile) ? "desktop" : profile.Trim();
            string runtimeProfile = ResolveRuntimeProfileName(srcProfile);
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string profilesRoot = Path.Combine(userProfile, ".dsh", "profiles");

            string srcPatch = Path.Combine(profilesRoot, srcProfile, "cordis.patch.yml");
            string rtPatch = Path.Combine(profilesRoot, runtimeProfile, "cordis.patch.yml");

            bool srcExists = File.Exists(srcPatch);
            bool rtExists = File.Exists(rtPatch);

            string? firstPath = null;
            string? secondPath = null;

            if (rtExists && srcExists)
            {
                if (File.GetLastWriteTimeUtc(rtPatch) > File.GetLastWriteTimeUtc(srcPatch))
                {
                    firstPath = rtPatch;
                    secondPath = srcPatch;
                }
                else
                {
                    firstPath = srcPatch;
                    secondPath = rtPatch;
                }
            }
            else if (rtExists)
            {
                firstPath = rtPatch;
            }
            else if (srcExists)
            {
                firstPath = srcPatch;
            }

            if (firstPath is not null && TryReadAgentDefaultModelFromFile(firstPath, out var p1, out var m1))
                return (p1, m1);

            if (secondPath is not null && TryReadAgentDefaultModelFromFile(secondPath, out var p2, out var m2))
                return (p2, m2);
        }
        catch { /* Fallback to default */ }

        return ("strata", "lime-active-model");
    }

    /// <summary>
    /// Switches the active `agent-default-model` provider and model in both the source profile and
    /// the embedded runtime profile so DSH live patch reload picks up the change immediately.
    /// </summary>
    public OperationResult SwitchActiveProviderModel(string sourceProfile, string provider, string model)
    {
        if (string.IsNullOrWhiteSpace(provider))
            return new OperationResult(false, "Provider name cannot be empty.");
        if (string.IsNullOrWhiteSpace(model))
            return new OperationResult(false, "Model name cannot be empty.");

        string cleanProvider = provider.Trim();
        string cleanModel = model.Trim();
        string srcProfile = string.IsNullOrWhiteSpace(sourceProfile)
            ? (string.IsNullOrWhiteSpace(ActiveProfile) ? "desktop" : ActiveProfile)
            : sourceProfile.Trim();
        string runtimeProfile = ResolveRuntimeProfileName(srcProfile);

        try
        {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string profilesRoot = Path.Combine(userProfile, ".dsh", "profiles");
            string srcDir = Path.Combine(profilesRoot, srcProfile);
            string rtDir = Path.Combine(profilesRoot, runtimeProfile);
            Directory.CreateDirectory(srcDir);
            Directory.CreateDirectory(rtDir);

            string srcPatch = Path.Combine(srcDir, "cordis.patch.yml");
            string rtPatch = Path.Combine(rtDir, "cordis.patch.yml");
            string markerPath = Path.Combine(rtDir, ".lime-sync-utc.txt");

            lock (PatchFileLock)
            {
                // Preserve any recent embedded Web UI edits back to source before mutating
                if (File.Exists(srcPatch) && File.Exists(rtPatch) &&
                    !srcPatch.Equals(rtPatch, StringComparison.OrdinalIgnoreCase))
                {
                    SyncCordisPatchUnlocked(srcDir, rtDir);
                }

                UpsertAgentDefaultModelFile(srcPatch, cleanProvider, cleanModel);
                AppInstallerService.EnsureLocalNoLoginDefaults(srcPatch);

                if (!srcPatch.Equals(rtPatch, StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(rtPatch))
                    {
                        UpsertAgentDefaultModelFile(rtPatch, cleanProvider, cleanModel);
                        AppInstallerService.EnsureLocalNoLoginDefaults(rtPatch);
                    }
                    else
                    {
                        File.Copy(srcPatch, rtPatch, overwrite: true);
                    }

                    try
                    {
                        var syncedAt = File.Exists(rtPatch) ? File.GetLastWriteTimeUtc(rtPatch) : DateTime.UtcNow;
                        File.WriteAllText(markerPath, syncedAt.ToString("O", CultureInfo.InvariantCulture), new UTF8Encoding(false));
                    }
                    catch { /* Best-effort */ }
                }
            }

            return new OperationResult(true, $"Switched active chat model to {cleanProvider}/{cleanModel}.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Could not switch active provider/model: {ex.Message}");
        }
    }

    private static readonly Regex ReasoningEffortReplaceRegex = new(
        @"(?m)^([ \t]+)reasoningEffort:[ \t]*[^\r\n]*",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex LimeSyncHeaderRegex = new(
        @"(?m)^-\s+id:\s*['""]?lime-strata-sync['""]?[ \t]*(?:#[^\r\n]*)?(?:\r?\n|$)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Persists LIME Chat's Effort mode, Sampling preset, Auto-Verify, Local Project Memory, and Log Pruner
    /// settings into both the source DSH profile and the embedded runtime profile (`patchReload: live`).
    /// </summary>
    public OperationResult ApplyChatQualitySettings(
        string sourceProfile,
        string effortMode,
        string samplingPreset,
        bool autoVerifyOnEdit,
        bool projectMemoryEnabled,
        bool toolOutputPrunerEnabled)
    {
        string rawEffort = (effortMode ?? "auto").Trim().ToLowerInvariant();
        string normEffort = rawEffort is "off" or "low" or "medium" or "high" ? rawEffort : "auto";
        string rawSampling = (samplingPreset ?? "balanced").Trim().ToLowerInvariant();
        string normSampling = rawSampling is "code" or "creative" ? rawSampling : "balanced";
        string agentEffort = normEffort == "auto" ? "medium" : normEffort;

        string srcProfile = string.IsNullOrWhiteSpace(sourceProfile)
            ? (string.IsNullOrWhiteSpace(ActiveProfile) ? "desktop" : ActiveProfile)
            : sourceProfile.Trim();
        string runtimeProfile = ResolveRuntimeProfileName(srcProfile);

        try
        {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string profilesRoot = Path.Combine(userProfile, ".dsh", "profiles");
            string srcDir = Path.Combine(profilesRoot, srcProfile);
            string rtDir = Path.Combine(profilesRoot, runtimeProfile);
            Directory.CreateDirectory(srcDir);
            Directory.CreateDirectory(rtDir);

            string srcPatch = Path.Combine(srcDir, "cordis.patch.yml");
            string rtPatch = Path.Combine(rtDir, "cordis.patch.yml");
            string markerPath = Path.Combine(rtDir, ".lime-sync-utc.txt");

            lock (PatchFileLock)
            {
                if (File.Exists(srcPatch) && File.Exists(rtPatch) &&
                    !srcPatch.Equals(rtPatch, StringComparison.OrdinalIgnoreCase))
                {
                    SyncCordisPatchUnlocked(srcDir, rtDir);
                }

                ApplyQualityToPatchFile(srcPatch, agentEffort, normEffort, normSampling, autoVerifyOnEdit, projectMemoryEnabled, toolOutputPrunerEnabled);
                if (!srcPatch.Equals(rtPatch, StringComparison.OrdinalIgnoreCase) && File.Exists(rtPatch))
                {
                    ApplyQualityToPatchFile(rtPatch, agentEffort, normEffort, normSampling, autoVerifyOnEdit, projectMemoryEnabled, toolOutputPrunerEnabled);
                    try
                    {
                        var syncedAt = File.GetLastWriteTimeUtc(rtPatch);
                        File.WriteAllText(markerPath, syncedAt.ToString("O", CultureInfo.InvariantCulture), new UTF8Encoding(false));
                    }
                    catch { /* Best-effort */ }
                }
            }

            return new OperationResult(true, $"Applied Chat Quality settings (Effort: {normEffort}, Sampling: {normSampling}).");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Could not apply Chat Quality settings: {ex.Message}");
        }
    }

    private static void ApplyQualityToPatchFile(
        string patchPath,
        string agentEffort,
        string effortMode,
        string samplingPreset,
        bool autoVerifyOnEdit,
        bool projectMemoryEnabled,
        bool toolOutputPrunerEnabled)
    {
        if (!File.Exists(patchPath)) return;
        string yaml = File.ReadAllText(patchPath, Encoding.UTF8);
        string nl = yaml.Contains("\r\n") ? "\r\n" : "\n";
        string updated = yaml;

        // 1. Update reasoningEffort inside agent-default-model block
        var dmMatch = AgentDefaultModelHeaderRegex.Match(updated);
        if (dmMatch.Success)
        {
            int blockStart = dmMatch.Index;
            int searchFrom = dmMatch.Index + dmMatch.Length;
            var nextMatch = searchFrom < updated.Length ? NextTopLevelItemRegex.Match(updated, searchFrom) : Match.Empty;
            int blockEnd = nextMatch.Success ? nextMatch.Index : updated.Length;
            string block = updated[blockStart..blockEnd];

            if (ReasoningEffortReplaceRegex.IsMatch(block))
            {
                block = ReasoningEffortReplaceRegex.Replace(block, m => $"{m.Groups[1].Value}reasoningEffort: {agentEffort}", 1);
            }
            else
            {
                var cfgMatch = ConfigHeaderRegex.Match(block);
                if (cfgMatch.Success)
                {
                    string indent = cfgMatch.Groups[1].Value + "  ";
                    int insertAt = cfgMatch.Index + cfgMatch.Length;
                    string prefix = block[..insertAt];
                    if (!prefix.EndsWith('\n')) prefix += nl;
                    block = prefix + $"{indent}reasoningEffort: {agentEffort}{nl}" + block[insertAt..];
                }
            }

            updated = updated[..blockStart] + block + updated[blockEnd..];
        }

        // 2. Update lime-strata-sync plugin config keys if entry exists
        var syncMatch = LimeSyncHeaderRegex.Match(updated);
        if (syncMatch.Success)
        {
            int blockStart = syncMatch.Index;
            int searchFrom = syncMatch.Index + syncMatch.Length;
            var nextMatch = searchFrom < updated.Length ? NextTopLevelItemRegex.Match(updated, searchFrom) : Match.Empty;
            int blockEnd = nextMatch.Success ? nextMatch.Index : updated.Length;
            string block = updated[blockStart..blockEnd];

            var cfgMatch = ConfigHeaderRegex.Match(block);
            if (cfgMatch.Success)
            {
                string indent = cfgMatch.Groups[1].Value + "  ";
                block = UpsertBlockYamlKey(block, cfgMatch, indent, "effortMode", FormatYamlScalar(effortMode), nl);
                cfgMatch = ConfigHeaderRegex.Match(block);
                block = UpsertBlockYamlKey(block, cfgMatch, indent, "samplingPreset", FormatYamlScalar(samplingPreset), nl);
                cfgMatch = ConfigHeaderRegex.Match(block);
                block = UpsertBlockYamlKey(block, cfgMatch, indent, "autoVerifyOnEdit", autoVerifyOnEdit ? "true" : "false", nl);
                cfgMatch = ConfigHeaderRegex.Match(block);
                block = UpsertBlockYamlKey(block, cfgMatch, indent, "projectMemoryEnabled", projectMemoryEnabled ? "true" : "false", nl);
                cfgMatch = ConfigHeaderRegex.Match(block);
                block = UpsertBlockYamlKey(block, cfgMatch, indent, "toolOutputPrunerEnabled", toolOutputPrunerEnabled ? "true" : "false", nl);
                updated = updated[..blockStart] + block + updated[blockEnd..];
            }
        }

        if (!string.Equals(updated, yaml, StringComparison.Ordinal))
        {
            File.WriteAllText(patchPath, updated, new UTF8Encoding(false));
        }
    }

    private static string UpsertBlockYamlKey(string block, Match cfgMatch, string indent, string key, string formattedValue, string nl)
    {
        var rx = new Regex($@"(?m)^([ \t]+){Regex.Escape(key)}:[ \t]*[^\r\n]*", RegexOptions.IgnoreCase);
        if (rx.IsMatch(block))
            return rx.Replace(block, m => $"{m.Groups[1].Value}{key}: {formattedValue}", 1);

        int insertAt = cfgMatch.Index + cfgMatch.Length;
        string prefix = block[..insertAt];
        if (!prefix.EndsWith('\n')) prefix += nl;
        return prefix + $"{indent}{key}: {formattedValue}{nl}" + block[insertAt..];
    }

    private static readonly System.Net.Http.HttpClient ModelCatalogClient = new(
        new System.Net.Http.HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        { Timeout = TimeSpan.FromSeconds(2), MaxResponseContentBufferSize = 1024 * 1024 };

    public static async Task<string[]> GetInstalledUnslothModelsAsync(string profile)
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh", "profiles");
        var files = new[] { profile, ResolveRuntimeProfileName(profile) }
            .Select(p => Path.Combine(root, p, "cordis.patch.yml"))
            .Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc);
        foreach (var file in files)
        {
            string[] lines;
            try { lines = File.ReadAllLines(file); }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
            int providerIndent = -1;
            int modelsIndent = -1;
            Uri? endpoint = null;
            var configured = new HashSet<string>(StringComparer.Ordinal);
            foreach (var line in lines)
            {
                string value = line.Trim();
                if (value.Length == 0 || value.StartsWith('#')) continue;
                int indent = line.Length - line.TrimStart().Length;
                if (providerIndent >= 0 && indent <= providerIndent)
                {
                    providerIndent = -1;
                    modelsIndent = -1;
                }
                if (providerIndent < 0)
                {
                    if (value.Equals("unsloth:", StringComparison.OrdinalIgnoreCase))
                        providerIndent = indent;
                    continue;
                }
                if (modelsIndent >= 0 && indent <= modelsIndent && !value.StartsWith("- ", StringComparison.Ordinal))
                    modelsIndent = -1;
                if (modelsIndent < 0)
                {
                    if (value.Equals("models:", StringComparison.OrdinalIgnoreCase))
                        modelsIndent = indent;
                    else if (value.StartsWith("baseURL:", StringComparison.OrdinalIgnoreCase))
                        Uri.TryCreate(value[8..].Trim().Trim('"', '\'').TrimEnd('/') + "/models", UriKind.Absolute, out endpoint);
                }
                else if (value.StartsWith("- id:", StringComparison.OrdinalIgnoreCase) || value.StartsWith("id:", StringComparison.OrdinalIgnoreCase))
                {
                    int colon = value.IndexOf(':');
                    var id = value[(colon + 1)..].Split(" #")[0].Trim().Trim('"', '\'');
                    if (id != "lime-active-model" && Regex.IsMatch(id, @"^[\w./:+-]+$")) configured.Add(id);
                }
            }
            if (endpoint == null || !endpoint.IsLoopback || endpoint.Scheme is not ("http" or "https") ||
                endpoint.UserInfo.Length != 0 || configured.Count == 0) break;
            try
            {
                using var data = System.Text.Json.JsonDocument.Parse(await ModelCatalogClient.GetStringAsync(endpoint));
                if (!data.RootElement.TryGetProperty("data", out var list) || list.ValueKind != JsonValueKind.Array)
                    break;
                var found = new List<string>();
                foreach (var item in list.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object &&
                        item.TryGetProperty("id", out var idProp) &&
                        idProp.ValueKind == JsonValueKind.String &&
                        idProp.GetString() is { } id &&
                        configured.Contains(id))
                    {
                        found.Add(id);
                    }
                }
                return found.Distinct(StringComparer.Ordinal).ToArray();
            }
            catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException
                or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException) { break; }
        }
        return [];
    }

    private static bool TryReadAgentDefaultModelFromFile(string patchPath, out string provider, out string model)
    {
        provider = "";
        model = "";
        try
        {
            if (!File.Exists(patchPath)) return false;
            string yaml = File.ReadAllText(patchPath, Encoding.UTF8);
            var headerMatch = AgentDefaultModelHeaderRegex.Match(yaml);
            if (!headerMatch.Success) return false;

            int blockStart = headerMatch.Index;
            int searchFrom = headerMatch.Index + headerMatch.Length;
            var nextMatch = searchFrom < yaml.Length ? NextTopLevelItemRegex.Match(yaml, searchFrom) : Match.Empty;
            int blockEnd = nextMatch.Success ? nextMatch.Index : yaml.Length;
            string block = yaml[blockStart..blockEnd];

            var pm = ProviderReadRegex.Match(block);
            var mm = ModelReadRegex.Match(block);

            string p = ExtractRegexScalar(pm);
            string m = ExtractRegexScalar(mm);

            if (string.IsNullOrWhiteSpace(p))
                return false;

            provider = p;
            model = !string.IsNullOrWhiteSpace(m)
                ? m
                : (p.Equals("strata", StringComparison.OrdinalIgnoreCase) ? "lime-active-model" : "deepseek-chat");
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string ExtractRegexScalar(Match m)
    {
        if (!m.Success) return "";
        for (int i = 1; i < m.Groups.Count; i++)
        {
            if (m.Groups[i].Success)
                return m.Groups[i].Value.Trim();
        }
        return "";
    }

    private static void UpsertAgentDefaultModelFile(string patchPath, string provider, string model)
    {
        string existing = File.Exists(patchPath) ? File.ReadAllText(patchPath, Encoding.UTF8) : "";
        string nl = existing.Contains("\r\n") ? "\r\n" : "\n";
        string fmtProvider = FormatYamlScalar(provider);
        string fmtModel = FormatYamlScalar(model);

        var headerMatch = AgentDefaultModelHeaderRegex.Match(existing);
        if (headerMatch.Success)
        {
            int blockStart = headerMatch.Index;
            int searchFrom = headerMatch.Index + headerMatch.Length;
            var nextMatch = searchFrom < existing.Length ? NextTopLevelItemRegex.Match(existing, searchFrom) : Match.Empty;
            int blockEnd = nextMatch.Success ? nextMatch.Index : existing.Length;
            string block = existing[blockStart..blockEnd];

            bool hasProvider = ProviderReplaceRegex.IsMatch(block);
            bool hasModel = ModelReplaceRegex.IsMatch(block);

            if (hasProvider)
                block = ProviderReplaceRegex.Replace(block, m => $"{m.Groups[1].Value}provider: {fmtProvider}", 1);
            if (hasModel)
                block = ModelReplaceRegex.Replace(block, m => $"{m.Groups[1].Value}model: {fmtModel}", 1);

            if (!hasProvider || !hasModel)
            {
                var cfgMatch = ConfigHeaderRegex.Match(block);
                if (cfgMatch.Success)
                {
                    string indent = cfgMatch.Groups[1].Value + "  ";
                    var insertSb = new StringBuilder();
                    if (!hasProvider) insertSb.Append($"{indent}provider: {fmtProvider}{nl}");
                    if (!hasModel) insertSb.Append($"{indent}model: {fmtModel}{nl}");

                    int insertAt = cfgMatch.Index + cfgMatch.Length;
                    string prefix = block[..insertAt];
                    if (!prefix.EndsWith('\n')) prefix += nl;
                    block = prefix + insertSb + block[insertAt..];
                }
                else
                {
                    int headerLen = headerMatch.Length;
                    string prefix = block[..headerLen];
                    if (!prefix.EndsWith('\n')) prefix += nl;
                    string cfgBlock = $"  config:{nl}    provider: {fmtProvider}{nl}    model: {fmtModel}{nl}";
                    block = prefix + cfgBlock + block[headerLen..];
                }
            }

            string updated = existing[..blockStart] + block + existing[blockEnd..];
            File.WriteAllText(patchPath, updated, new UTF8Encoding(false));
            return;
        }

        string cleaned = AppInstallerService.StripEmptyYamlArray(existing);
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(cleaned))
        {
            sb.Append(cleaned.TrimEnd());
            sb.Append(nl);
        }

        sb.Append("- id: agent-default-model").Append(nl);
        sb.Append("  name: \"@deepseek-ai/dsh-agent-default-model\"").Append(nl);
        sb.Append("  config:").Append(nl);
        sb.Append($"    provider: {fmtProvider}").Append(nl);
        sb.Append($"    model: {fmtModel}").Append(nl);
        sb.Append("    reasoningEffort: high").Append(nl);

        File.WriteAllText(patchPath, sb.ToString(), new UTF8Encoding(false));
    }

    private static string FormatYamlScalar(string value)
    {
        if (string.IsNullOrEmpty(value))
            return "\"\"";

        bool needsQuotes = value.StartsWith('-') || value.StartsWith('?') ||
                           value.IndexOfAny([' ', '\t', '\r', '\n', ':', '#', '\'', '"', '[', ']', '{', '}', ',', '&', '*', '!', '|', '>', '%', '@', '`']) >= 0;
        if (!needsQuotes)
            return value;

        return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }

    private static async Task<(bool Alive, bool RequiresAuth)> ProbePortAsync(int port, CancellationToken ct)
    {
        try
        {
            using var resp = await ProbeHttp.GetAsync($"http://127.0.0.1:{port}/", ct);
            bool alive = (int)resp.StatusCode is >= 200 and < 500;
            bool requiresAuth = resp.StatusCode == HttpStatusCode.Unauthorized;
            return (alive, requiresAuth);
        }
        catch
        {
            return (false, false);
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

        // 2. Smart two-way cordis.patch.yml sync so Web UI edits persist AND LIME Harness edits always win when newer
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
        lock (PatchFileLock)
        {
            SyncCordisPatchUnlocked(sourceDir, runtimeDir);
        }
    }

    private static void SyncCordisPatchUnlocked(string sourceDir, string runtimeDir)
    {
        string srcPatch = Path.Combine(sourceDir, "cordis.patch.yml");
        string dstPatch = Path.Combine(runtimeDir, "cordis.patch.yml");
        string markerPath = Path.Combine(runtimeDir, ".lime-sync-utc.txt");

        if (srcPatch.Equals(dstPatch, StringComparison.OrdinalIgnoreCase))
        {
            if (!File.Exists(dstPatch))
                File.WriteAllText(dstPatch, "[]\n", new UTF8Encoding(false));
            AppInstallerService.EnsureLocalNoLoginDefaults(dstPatch);
            return;
        }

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

        // Ensure non-blocking local onboarding defaults without overwriting any existing user DeepSeek config
        if (File.Exists(srcPatch))
        {
            AppInstallerService.EnsureLocalNoLoginDefaults(srcPatch);
            File.Copy(srcPatch, dstPatch, overwrite: true);
        }
        else if (!dstExists)
        {
            File.WriteAllText(dstPatch, "[]\n", new UTF8Encoding(false));
        }

        AppInstallerService.EnsureLocalNoLoginDefaults(dstPatch);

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

    private string? _contextPipe;

    public async Task<bool> StageContextAsync(string request)
    {
        var name = _contextPipe;
        if (name is null || request.Length > 510000) return false;
        using var timeout = new CancellationTokenSource(1800);
        var token = timeout.Token;
        try
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut,
                PipeOptions.Asynchronous, System.Security.Principal.TokenImpersonationLevel.Identification);
            await pipe.ConnectAsync(token).ConfigureAwait(false);
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(request + "\n"), token).ConfigureAwait(false);
            using var reader = new StreamReader(pipe, Encoding.UTF8);
            return await reader.ReadLineAsync(token).ConfigureAwait(false) == "ok" && name == _contextPipe;
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or UnauthorizedAccessException or TimeoutException)
        {
            return false;
        }
    }

    private void StopProcessUnlocked()
    {
        _contextPipe = null;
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
