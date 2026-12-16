using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalAIStarterPack.Services;

public sealed record StrataNativeCatalogSize
{
    public string FamilyId { get; set; } = "";
    public string FamilyName { get; set; } = "";
    public string ModelId { get; set; } = "";
    public string Label { get; set; } = "";
    public string Summary { get; set; } = "";
    public double? DownloadGb { get; set; }
    public double? DiskGb { get; set; }
    public bool SupportsVision { get; set; }
    public bool IsInstalled { get; set; }
    public bool IsReady { get; set; }
    public bool IsLoaded { get; set; }
    public string? LoadedInstanceId { get; set; }
    public string? LoadedStatus { get; set; }
}

public sealed record StrataNativeInstanceInfo
{
    public string Id { get; set; } = "";
    public string Model { get; set; } = "";
    public string ApiModelId { get; set; } = "";
    public string Label { get; set; } = "";
    public string Status { get; set; } = "";
    public int Port { get; set; }
    public bool Vision { get; set; }
    public bool IsDefault { get; set; }
    public string? Error { get; set; }
}

public sealed record StrataNativeJobInfo
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "";
    public string State { get; set; } = "";
    public string? Model { get; set; }
    public string? Family { get; set; }
    public string Summary { get; set; } = "";
    public string? Error { get; set; }
    public double? ProgressPct { get; set; }
}

public sealed class StrataNativeStateSnapshot
{
    public bool HostReachable { get; set; }
    public bool Available { get; set; }
    public bool Checking { get; set; }
    public string? Error { get; set; }
    public string? EngineVersion { get; set; }
    public string? EngineBackend { get; set; }
    public string? DownloadDirectory { get; set; }
    public long? DownloadFreeBytes { get; set; }
    public string? DefaultInstanceId { get; set; }
    public bool? AutoLoadEnabled { get; set; }
    public double? RamReserveGib { get; set; }
    public string? DownloadSource { get; set; }
    public bool? PromptCacheSpreadEnabled { get; set; }
    public List<StrataNativeCatalogSize> Catalog { get; } = [];
    public List<StrataNativeInstanceInfo> Instances { get; } = [];
    public List<StrataNativeJobInfo> Jobs { get; } = [];

    public StrataNativeInstanceInfo? ActiveReadyInstance =>
        Instances.FirstOrDefault(i => i.IsDefault && i.Status.Equals("ready", StringComparison.OrdinalIgnoreCase))
        ?? Instances.FirstOrDefault(i => i.Status.Equals("ready", StringComparison.OrdinalIgnoreCase));

    public StrataNativeInstanceInfo? ActiveOrLoadingInstance =>
        ActiveReadyInstance
        ?? Instances.FirstOrDefault(i => i.IsDefault && i.Status.Equals("loading", StringComparison.OrdinalIgnoreCase))
        ?? Instances.FirstOrDefault(i => i.Status.Equals("loading", StringComparison.OrdinalIgnoreCase));

    public bool SameLibraryLayoutAs(StrataNativeStateSnapshot other) =>
        HostReachable == other.HostReachable && Checking == other.Checking &&
        EngineVersion == other.EngineVersion && EngineBackend == other.EngineBackend &&
        AutoLoadEnabled == other.AutoLoadEnabled && PromptCacheSpreadEnabled == other.PromptCacheSpreadEnabled &&
        DownloadDirectory == other.DownloadDirectory && DownloadSource == other.DownloadSource &&
        RamReserveGib == other.RamReserveGib && ActiveJob?.Id == other.ActiveJob?.Id &&
        Instances.SequenceEqual(other.Instances) && Catalog.SequenceEqual(other.Catalog);

    // Only use a catalog ID accepted by /api/native/load. Never substitute a
    // different quantization when a previous installation has been removed.
    public StrataNativeCatalogSize? StartupModel(UserPreferences preferences)
    {
        if (!preferences.AutoLoadLastStrataModel || !HostReachable || Checking ||
            Instances.Count != 0 || ActiveJob is not null) return null;
        var installed = Catalog.Where(m => m.IsInstalled && m.IsReady && !m.IsLoaded);
        if (!string.IsNullOrWhiteSpace(preferences.LastReadyStrataModelId))
            return installed.FirstOrDefault(m => string.Equals(m.ModelId,
                preferences.LastReadyStrataModelId, StringComparison.OrdinalIgnoreCase));
        var candidates = installed.Take(2).ToArray();
        return candidates.Length == 1 ? candidates[0] : null;
    }

    public StrataNativeJobInfo? ActiveJob =>
        Jobs.LastOrDefault(j => j.State.Equals("running", StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Supervises Strata's Node App Host headlessly inside LIME Harness (without opening Strata Desktop's Tauri window)
/// and provides a typed loopback HTTP client for all /api/native/* model download, load, unload, and settings APIs.
/// </summary>
public sealed class StrataHostService : IDisposable
{
    public const int DefaultPort = 47831;
    public const string BaseUrl = "http://127.0.0.1:47831";

    private static readonly HttpClient ApiHttp = new()
    {
        Timeout = TimeSpan.FromSeconds(15),
    };

    private static readonly HttpClient FastHttp = new()
    {
        Timeout = TimeSpan.FromMilliseconds(1800),
    };

    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private Process? _hostProcess;
    public bool ExitedUnexpectedly => _hostProcess is { HasExited: true };
    private StreamWriter? _hostStdin;
    private string _shutdownToken = "";
    private bool _disposed;

    public bool IsOwnedByLimeHub => _hostProcess is { HasExited: false };

    public event Action<string>? LogReceived;

    public async Task<bool> IsHostReachableAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await FastHttp.GetAsync($"{BaseUrl}/api/native", ct);
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Ensures Strata's headless Node App Host is running on 127.0.0.1:47831.
    /// Reuses an existing healthy host if already running; otherwise spawns bundled/installed host/server/index.mjs headlessly.
    /// </summary>
    public async Task<OperationResult> EnsureStartedAsync(Action<string>? onLog = null, CancellationToken ct = default)
    {
        await _lifecycleLock.WaitAsync(ct);
        try
        {
            if (await IsHostReachableAsync(ct))
            {
                return new OperationResult(true, "Strata headless host is already online at http://127.0.0.1:47831.");
            }

            if (!IsOwnedByLimeHub && System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties()
                .GetActiveTcpListeners().Any(ep => ep.Port == DefaultPort && (System.Net.IPAddress.IsLoopback(ep.Address)
                    || ep.Address.Equals(System.Net.IPAddress.Any) || ep.Address.Equals(System.Net.IPAddress.IPv6Any))))
                return new(false, $"Port {DefaultPort} is occupied but Strata is not responding. Close the conflicting service or restart Strata.");
            var rt = BundledRuntimeService.ResolveStrataRuntime();
            if (!rt.IsAvailable)
            {
                return new OperationResult(false, "Strata runtime was not found. Bundle runtimes or run Auto-Setup first.");
            }

            if (string.IsNullOrEmpty(rt.HostEntryPath) || string.IsNullOrEmpty(rt.NodeExePath))
            {
                return new OperationResult(false, "Strata headless runtime (host/server/index.mjs + node.exe) was not found. Reinstall Strata from Setup or use the Unified build.");
            }

            StopOwnedProcessUnlocked();

            _shutdownToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            string hostDir = Path.GetDirectoryName(Path.GetDirectoryName(rt.HostEntryPath)) ?? rt.RootDir!;

            var psi = new ProcessStartInfo
            {
                FileName = rt.NodeExePath,
                Arguments = $"\"{rt.HostEntryPath}\"",
                WorkingDirectory = hostDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

            psi.Environment["STRATA_PORT"] = DefaultPort.ToString();
            psi.Environment["STRATA_BIND"] = "127.0.0.1";
            psi.Environment["STRATA_PACKAGED"] = "1";
            psi.Environment["STRATA_REAL_ENGINE"] = "1";
            psi.Environment["STRATA_NO_ACQUIRE"] = "1";
            psi.Environment["STRATA_EXIT_WITH_PARENT"] = "1";
            psi.Environment["STRATA_EXIT_WITH_STDIN"] = "1";
            psi.Environment["STRATA_SHUTDOWN_TOKEN"] = _shutdownToken;
            psi.Environment["STRATA_UI_MODE"] = "headless";
            psi.Environment["PYTHONNOUSERSITE"] = "1";
            psi.Environment["PYTHONDONTWRITEBYTECODE"] = "1";

            if (!string.IsNullOrWhiteSpace(rt.HostDistDir))
                psi.Environment["STRATA_DIST"] = rt.HostDistDir;
            if (!string.IsNullOrWhiteSpace(rt.ControlDir))
                psi.Environment["STRATA_CONTROL_DIR"] = rt.ControlDir;

            onLog?.Invoke($"[Strata Host] Starting headless Strata ({rt.SourceLabel}) on 127.0.0.1:{DefaultPort}...");

            var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            proc.OutputDataReceived += (_, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data)) return;
                string line = $"[Strata] {e.Data}";
                onLog?.Invoke(line);
                LogReceived?.Invoke(line);
            };
            proc.ErrorDataReceived += (_, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data)) return;
                string line = $"[Strata] {e.Data}";
                onLog?.Invoke(line);
                LogReceived?.Invoke(line);
            };

            if (!proc.Start())
                return new OperationResult(false, "Failed to spawn headless Strata Node host.");

            ProcessJobGuard.Instance.TryAssign(proc);
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            _hostProcess = proc;
            _hostStdin = proc.StandardInput;

            bool ready = await WaitUntilReachableAsync(TimeSpan.FromSeconds(25), ct);
            if (!ready)
            {
                bool exited = proc.HasExited;
                string detail = exited ? $"Process exited with code {proc.ExitCode}." : "Timed out waiting for 127.0.0.1:47831.";
                return new OperationResult(false, $"Strata headless host did not become ready. {detail}");
            }

            onLog?.Invoke("[Strata Host] Headless Strata engine host ready at http://127.0.0.1:47831.");
            return new OperationResult(true, "Strata headless host is running inside LIME Harness.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Could not start headless Strata host: {ex.Message}");
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public async Task<OperationResult> RestartAsync(Action<string>? onLog = null, CancellationToken ct = default)
    {
        await StopAsync(onLog, ct);
        await Task.Delay(400, ct);
        return await EnsureStartedAsync(onLog, ct);
    }

    public async Task StopAsync(Action<string>? onLog = null, CancellationToken ct = default)
    {
        await _lifecycleLock.WaitAsync(ct);
        try
        {
            if (!string.IsNullOrEmpty(_shutdownToken) && await IsHostReachableAsync(ct))
            {
                try
                {
                    using var req = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/api/control/shutdown");
                    req.Headers.TryAddWithoutValidation("x-strata-shutdown", _shutdownToken);
                    req.Content = new StringContent("{}", Encoding.UTF8, "application/json");
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    cts.CancelAfter(TimeSpan.FromSeconds(4));
                    await FastHttp.SendAsync(req, cts.Token);
                    onLog?.Invoke("[Strata Host] Sent graceful shutdown signal.");
                }
                catch { /* Fall through to stdin close / process kill */ }
            }

            StopOwnedProcessUnlocked();
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public async Task<StrataNativeStateSnapshot> GetNativeStateAsync(bool refresh = false, CancellationToken ct = default)
    {
        var snap = new StrataNativeStateSnapshot();
        try
        {
            string url = refresh ? $"{BaseUrl}/api/native?refresh=1" : $"{BaseUrl}/api/native";
            using var resp = await ApiHttp.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode)
                return snap;

            snap.HostReachable = true;
            var json = await resp.Content.ReadAsStringAsync(ct);
            var root = JsonNode.Parse(json)?.AsObject();
            if (root is null) return snap;

            snap.Available = root["available"]?.GetValue<bool>() ?? false;
            snap.Checking = root["checking"]?.GetValue<bool>() ?? false;
            snap.Error = root["error"]?.GetValue<string>();
            snap.DownloadDirectory = root["downloadDirectory"]?.GetValue<string>()
                ?? root["installed"]?["data_folder"]?.GetValue<string>();
            snap.DownloadFreeBytes = TryReadLong(root["downloadFreeBytes"]);
            snap.DefaultInstanceId = root["defaultId"]?.GetValue<string>();
            snap.EngineVersion = root["engine"]?["version"]?.GetValue<string>()
                ?? root["installed"]?["engine"]?["version"]?.GetValue<string>();
            snap.EngineBackend = root["engine"]?["backend"]?.GetValue<string>()
                ?? root["installed"]?["engine"]?["backend"]?.GetValue<string>();

            // Parse running instances
            var loadedByModel = new Dictionary<string, StrataNativeInstanceInfo>(StringComparer.OrdinalIgnoreCase);
            if (root["instances"] is JsonArray instArr)
            {
                foreach (var n in instArr)
                {
                    if (n is not JsonObject obj) continue;
                    string id = obj["id"]?.GetValue<string>() ?? "";
                    var info = new StrataNativeInstanceInfo
                    {
                        Id = id,
                        Model = obj["model"]?.GetValue<string>() ?? "",
                        ApiModelId = obj["apiModelId"]?.GetValue<string>() ?? obj["model"]?.GetValue<string>() ?? "",
                        Label = obj["label"]?.GetValue<string>() ?? obj["apiModelId"]?.GetValue<string>() ?? obj["model"]?.GetValue<string>() ?? "",
                        Status = obj["status"]?.GetValue<string>() ?? "",
                        Port = TryReadInt(obj["port"]) ?? 0,
                        Vision = obj["vision"]?.GetValue<bool>() ?? false,
                        IsDefault = !string.IsNullOrEmpty(snap.DefaultInstanceId) && id.Equals(snap.DefaultInstanceId, StringComparison.OrdinalIgnoreCase),
                        Error = obj["error"]?.GetValue<string>(),
                    };
                    snap.Instances.Add(info);
                    if (!string.IsNullOrEmpty(info.Model))
                        loadedByModel[info.Model] = info;
                }
            }

            // Parse installed models lookup
            var installedMap = new Dictionary<string, JsonObject>(StringComparer.OrdinalIgnoreCase);
            if (root["installed"]?["models"] is JsonArray installedArr)
            {
                foreach (var n in installedArr)
                {
                    if (n is not JsonObject obj) continue;
                    string mId = obj["model"]?.GetValue<string>() ?? "";
                    if (!string.IsNullOrEmpty(mId))
                        installedMap[mId] = obj;
                }
            }

            // Parse catalog families + sizes
            var seenModels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (root["catalog"]?["families"] is JsonArray famArr)
            {
                foreach (var fn in famArr)
                {
                    if (fn is not JsonObject fObj) continue;
                    string famId = fObj["id"]?.GetValue<string>() ?? "";
                    string famName = fObj["label"]?.GetValue<string>() ?? fObj["name"]?.GetValue<string>() ?? famId;
                    if (fObj["sizes"] is not JsonArray sizesArr) continue;

                    foreach (var sn in sizesArr)
                    {
                        if (sn is not JsonObject sObj) continue;
                        string mId = sObj["id"]?.GetValue<string>() ?? "";
                        if (string.IsNullOrEmpty(mId)) continue;
                        seenModels.Add(mId);

                        installedMap.TryGetValue(mId, out var instEntry);
                        loadedByModel.TryGetValue(mId, out var liveInst);

                        snap.Catalog.Add(new StrataNativeCatalogSize
                        {
                            FamilyId = famId,
                            FamilyName = famName,
                            ModelId = mId,
                            Label = sObj["label"]?.GetValue<string>() ?? sObj["name"]?.GetValue<string>() ?? mId,
                            Summary = sObj["summary"]?.GetValue<string>() ?? sObj["note"]?.GetValue<string>() ?? sObj["fit"]?.GetValue<string>() ?? "",
                            DownloadGb = TryReadDouble(sObj["download_gb"]) ?? TryReadDouble(sObj["downloadGb"]) ?? TryReadDouble(sObj["size_gb"]),
                            DiskGb = TryReadDouble(instEntry?["diskGb"]) ?? TryReadDouble(sObj["disk_gb"]) ?? TryReadDouble(sObj["experts_gb"]),
                            SupportsVision = (sObj["images"]?.GetValue<bool>() ?? false) || (instEntry?["visionPrepared"]?.GetValue<bool>() ?? false),
                            IsInstalled = instEntry is not null,
                            IsReady = instEntry?["ready"]?.GetValue<bool>() ?? false,
                            IsLoaded = liveInst is not null && !liveInst.Status.Equals("error", StringComparison.OrdinalIgnoreCase),
                            LoadedInstanceId = liveInst?.Id,
                            LoadedStatus = liveInst?.Status,
                        });
                    }
                }
            }

            // Also include any custom/local installed models that aren't in catalog.families
            foreach (var (mId, instEntry) in installedMap)
            {
                if (seenModels.Contains(mId)) continue;
                loadedByModel.TryGetValue(mId, out var liveInst);
                snap.Catalog.Add(new StrataNativeCatalogSize
                {
                    FamilyId = instEntry["family"]?.GetValue<string>() ?? "local",
                    FamilyName = instEntry["family"]?.GetValue<string>() ?? "Local Model",
                    ModelId = mId,
                    Label = instEntry["display_name"]?.GetValue<string>() ?? mId,
                    Summary = "Installed local model",
                    DiskGb = TryReadDouble(instEntry["diskGb"]),
                    SupportsVision = instEntry["visionPrepared"]?.GetValue<bool>() ?? false,
                    IsInstalled = true,
                    IsReady = instEntry["ready"]?.GetValue<bool>() ?? false,
                    IsLoaded = liveInst is not null && !liveInst.Status.Equals("error", StringComparison.OrdinalIgnoreCase),
                    LoadedInstanceId = liveInst?.Id,
                    LoadedStatus = liveInst?.Status,
                });
            }

            // Parse active/recent jobs
            if (root["jobs"] is JsonArray jobsArr)
            {
                foreach (var jn in jobsArr)
                {
                    if (jn is not JsonObject jObj) continue;
                    snap.Jobs.Add(new StrataNativeJobInfo
                    {
                        Id = jObj["id"]?.GetValue<string>() ?? "",
                        Kind = jObj["kind"]?.GetValue<string>() ?? "",
                        State = jObj["state"]?.GetValue<string>() ?? "",
                        Model = jObj["model"]?.GetValue<string>(),
                        Family = jObj["family"]?.GetValue<string>(),
                        Summary = jObj["summary"]?.GetValue<string>() ?? "",
                        Error = jObj["error"]?.GetValue<string>(),
                        ProgressPct = TryReadDouble(jObj["progress"]) ?? TryReadDouble(jObj["percent"]),
                    });
                }
            }

            // Read global Strata settings in parallel (best-effort)
            await PopulateGlobalSettingsAsync(snap, ct);
        }
        catch (Exception ex)
        {
            snap.Error = ex.Message;
        }

        return snap;
    }

    private static async Task PopulateGlobalSettingsAsync(StrataNativeStateSnapshot snap, CancellationToken ct)
    {
        try
        {
            var tAuto = TryGetJsonAsync($"{BaseUrl}/api/native/auto-load", ct);
            var tRam = TryGetJsonAsync($"{BaseUrl}/api/native/ram-reserve", ct);
            var tSrc = TryGetJsonAsync($"{BaseUrl}/api/native/download-source", ct);
            var tSpread = TryGetJsonAsync($"{BaseUrl}/api/native/prompt-cache-spread", ct);
            await Task.WhenAll(tAuto, tRam, tSrc, tSpread);

            snap.AutoLoadEnabled = tAuto.Result?["enabled"]?.GetValue<bool>();
            snap.RamReserveGib = TryReadDouble(tRam.Result?["gib"]);
            snap.DownloadSource = tSrc.Result?["source"]?.GetValue<string>();
            snap.PromptCacheSpreadEnabled = tSpread.Result?["enabled"]?.GetValue<bool>();
        }
        catch { /* Best-effort */ }
    }

    public Task<OperationResult> StartDownloadModelAsync(string familyId, string modelId, CancellationToken ct = default)
    {
        var args = new JsonObject
        {
            ["family"] = familyId,
            ["model"] = modelId,
        };
        return PostOperationAsync("install", args, $"Started downloading {modelId} via Strata.", ct);
    }

    public async Task<OperationResult> LoadModelAsync(string modelId, bool unloadOthersFirst = true, CancellationToken ct = default)
    {
        if (unloadOthersFirst)
        {
            var current = await GetNativeStateAsync(refresh: false, ct);
            foreach (var inst in current.Instances)
            {
                if (!inst.Model.Equals(modelId, StringComparison.OrdinalIgnoreCase) &&
                    !inst.Status.Equals("error", StringComparison.OrdinalIgnoreCase))
                {
                    await UnloadInstanceAsync(inst.Id, ct);
                }
            }
        }

        var args = new JsonObject { ["model"] = modelId };
        return await PostOperationAsync("load", args, $"Loading {modelId} into Strata engine…", ct);
    }

    public async Task<OperationResult> UnloadInstanceAsync(string instanceId, CancellationToken ct = default)
    {
        try
        {
            using var resp = await ApiHttp.PostAsync(
                $"{BaseUrl}/api/native/instances/{Uri.EscapeDataString(instanceId)}/unload",
                new StringContent("{}", Encoding.UTF8, "application/json"),
                ct);
            if (resp.IsSuccessStatusCode)
                return new OperationResult(true, "Model unloaded and VRAM freed.");
            return new OperationResult(false, await ReadErrorMessageAsync(resp, "Could not unload model.", ct));
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Unload failed: {ex.Message}");
        }
    }

    public async Task<OperationResult> SetDefaultInstanceAsync(string instanceId, CancellationToken ct = default)
    {
        try
        {
            using var resp = await ApiHttp.PostAsync(
                $"{BaseUrl}/api/native/instances/{Uri.EscapeDataString(instanceId)}/default",
                new StringContent("{}", Encoding.UTF8, "application/json"),
                ct);
            if (resp.IsSuccessStatusCode)
                return new OperationResult(true, "Switched active default Strata model.");
            return new OperationResult(false, await ReadErrorMessageAsync(resp, "Could not set default model.", ct));
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Set default failed: {ex.Message}");
        }
    }

    public Task<OperationResult> RemoveModelAsync(string modelId, CancellationToken ct = default) =>
        PostOperationAsync("remove", new JsonObject { ["model"] = modelId }, $"Removing {modelId}…", ct);

    public Task<OperationResult> UpdateEngineAsync(CancellationToken ct = default) =>
        PostOperationAsync("update-engine", new JsonObject { ["stopModel"] = true }, "Updating Strata inference engine…", ct);

    public async Task<OperationResult> CancelJobAsync(string jobId, CancellationToken ct = default)
    {
        try
        {
            using var resp = await ApiHttp.PostAsync(
                $"{BaseUrl}/api/native/operations/{Uri.EscapeDataString(jobId)}/cancel",
                new StringContent("{}", Encoding.UTF8, "application/json"),
                ct);
            return resp.IsSuccessStatusCode
                ? new OperationResult(true, "Cancelled Strata operation.")
                : new OperationResult(false, await ReadErrorMessageAsync(resp, "Could not cancel operation.", ct));
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Cancel failed: {ex.Message}");
        }
    }

    public Task<OperationResult> SaveAutoLoadAsync(bool enabled, CancellationToken ct = default) =>
        PostSimpleAsync("/api/native/auto-load", new JsonObject { ["enabled"] = enabled }, $"Auto-load {(enabled ? "enabled" : "disabled")}.", ct);

    public Task<OperationResult> SavePromptCacheSpreadAsync(bool enabled, CancellationToken ct = default) =>
        PostSimpleAsync("/api/native/prompt-cache-spread", new JsonObject { ["enabled"] = enabled }, $"Prompt cache spread {(enabled ? "enabled" : "disabled")}.", ct);

    public Task<OperationResult> SaveDownloadSourceAsync(string source, CancellationToken ct = default) =>
        PostSimpleAsync("/api/native/download-source", new JsonObject { ["source"] = source }, $"Download source set to {source}.", ct);

    public Task<OperationResult> SaveRamReserveAsync(double? gib, CancellationToken ct = default) =>
        PostSimpleAsync("/api/native/ram-reserve", new JsonObject { ["gib"] = gib }, "Updated Strata RAM reserve.", ct);

    private static async Task<OperationResult> PostOperationAsync(string kind, JsonObject args, string okMessage, CancellationToken ct)
    {
        var payload = new JsonObject
        {
            ["kind"] = kind,
            ["args"] = args,
        };
        return await PostSimpleAsync("/api/native/operations", payload, okMessage, ct);
    }

    private static async Task<OperationResult> PostSimpleAsync(string path, JsonObject payload, string okMessage, CancellationToken ct)
    {
        try
        {
            using var content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
            using var resp = await ApiHttp.PostAsync($"{BaseUrl}{path}", content, ct);
            if (resp.IsSuccessStatusCode)
                return new OperationResult(true, okMessage);
            return new OperationResult(false, await ReadErrorMessageAsync(resp, $"Strata API returned {(int)resp.StatusCode}.", ct));
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Strata API request failed: {ex.Message}");
        }
    }

    private static async Task<JsonObject?> TryGetJsonAsync(string url, CancellationToken ct)
    {
        try
        {
            using var resp = await FastHttp.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return null;
            return JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct))?.AsObject();
        }
        catch
        {
            return null;
        }
    }

    private static async Task<string> ReadErrorMessageAsync(HttpResponseMessage resp, string fallback, CancellationToken ct)
    {
        try
        {
            var body = await resp.Content.ReadAsStringAsync(ct);
            var node = JsonNode.Parse(body);
            var msg = node?["error"]?["message"]?.GetValue<string>()
                ?? node?["error"]?.GetValue<string>()
                ?? node?["message"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(msg)) return msg;
        }
        catch { /* Ignore */ }
        return fallback;
    }

    private async Task<bool> WaitUntilReachableAsync(TimeSpan timeout, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            if (_hostProcess is { HasExited: true })
                return false;
            if (await IsHostReachableAsync(ct))
                return true;
            await Task.Delay(350, ct);
        }
        return false;
    }

    private void StopOwnedProcessUnlocked()
    {
        try { _hostStdin?.Dispose(); } catch { /* Ignore */ }
        _hostStdin = null;

        var proc = _hostProcess;
        _hostProcess = null;
        if (proc is null) return;

        try
        {
            if (!proc.HasExited)
            {
                if (!proc.WaitForExit(3500))
                    proc.Kill(entireProcessTree: true);
            }
        }
        catch { /* Best-effort */ }
        finally
        {
            proc.Dispose();
        }
    }

    private static double? TryReadDouble(JsonNode? n)
    {
        if (n is null) return null;
        try { return n.GetValue<double>(); } catch { return null; }
    }

    private static long? TryReadLong(JsonNode? n)
    {
        if (n is null) return null;
        try { return n.GetValue<long>(); } catch { return null; }
    }

    private static int? TryReadInt(JsonNode? n)
    {
        if (n is null) return null;
        try { return n.GetValue<int>(); } catch { return null; }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopOwnedProcessUnlocked();
        _lifecycleLock.Dispose();
    }
}
