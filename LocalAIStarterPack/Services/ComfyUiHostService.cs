using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LocalAIStarterPack.Services;

public sealed record ResolvedComfyUiRuntime(
    bool IsAvailable,
    bool SupportsHeadless,
    string SourceLabel,
    string? BaseDir,
    string? PythonExePath,
    string? MainPyPath,
    string? ExtraModelPathsConfig,
    string? FrontEndRootDir,
    string? DesktopExePath);

/// <summary>
/// Supervises ComfyUI headlessly inside LIME Harness (`python.exe main.py --listen 127.0.0.1 --port 8000`)
/// so image &amp; 3D generation workflows stay available in the background with zero separate Electron window.
/// </summary>
public sealed class ComfyUiHostService : IDisposable
{
    public const int DefaultPort = 8000;
    public const string BaseUrl = "http://127.0.0.1:8000";
    private const string FallbackBaseUrl = "http://127.0.0.1:8188";

    private static readonly HttpClient ProbeHttp = new()
    {
        Timeout = TimeSpan.FromMilliseconds(1200),
    };

    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private Process? _process;
    public bool ExitedUnexpectedly => _process is { HasExited: true };
    private bool _externalReachable;
    private bool _disposed;

    public string? CurrentUrl { get; private set; }
    public bool IsOwnedByLimeHub => _process is { HasExited: false };
    public bool IsStarting { get; private set; }
    public bool IsRunning => !string.IsNullOrEmpty(CurrentUrl) && (_process is { HasExited: false } || _externalReachable);
    public string StatusText { get; private set; } = "Stopped";

    public event Action<string>? LogReceived;
    public event Action? StateChanged;

    public static ResolvedComfyUiRuntime ResolveRuntime()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        // 1. Resolve baseDir from %APPDATA%\ComfyUI\config.json ("basePath"), fallback to Documents\ComfyUI
        string baseDir = Path.Combine(documents, "ComfyUI");
        try
        {
            string cfgPath = Path.Combine(appData, "ComfyUI", "config.json");
            if (File.Exists(cfgPath))
            {
                var node = JsonNode.Parse(File.ReadAllText(cfgPath, Encoding.UTF8))?.AsObject();
                string? bp = node?["basePath"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(bp))
                    baseDir = bp.Trim();
            }
        }
        catch { /* Fallback to Documents\ComfyUI */ }

        // 2. Find ComfyUI Desktop executable in standard %LOCALAPPDATA%\Programs locations
        string[] programDirs =
        [
            Path.Combine(localAppData, "Programs", "ComfyUI"),
            Path.Combine(localAppData, "Programs", "@comfyorgcomfyui-electron"),
            Path.Combine(localAppData, "Programs", "comfyui-desktop"),
        ];

        string? desktopExe = FirstExisting(
            Path.Combine(programDirs[0], "ComfyUI.exe"),
            Path.Combine(programDirs[1], "ComfyUI.exe"),
            Path.Combine(programDirs[2], "ComfyUI.exe"));

        string? comfyProgramDir = !string.IsNullOrEmpty(desktopExe)
            ? Path.GetDirectoryName(desktopExe)
            : programDirs.FirstOrDefault(Directory.Exists);

        // 3. Find Python interpreter
        var pythonCandidates = new List<string>
        {
            Path.Combine(baseDir, ".venv", "Scripts", "python.exe"),
            Path.Combine(localAppData, "Comfy-Desktop", "ComfyUI-Installs", "ComfyUI", "standalone-env", "python.exe"),
        };
        if (!string.IsNullOrEmpty(comfyProgramDir))
            pythonCandidates.Add(Path.Combine(comfyProgramDir, "resources", "python", "python.exe"));
        foreach (var dir in programDirs)
            pythonCandidates.Add(Path.Combine(dir, "resources", "python", "python.exe"));

        string? pythonExe = FirstExisting(pythonCandidates);

        // 4. Find ComfyUI main.py
        string? mainPy = FirstExisting(
            Path.Combine(localAppData, "Programs", "ComfyUI", "resources", "ComfyUI", "main.py"),
            Path.Combine(localAppData, "Programs", "@comfyorgcomfyui-electron", "resources", "ComfyUI", "main.py"),
            Path.Combine(localAppData, "Programs", "comfyui-desktop", "resources", "ComfyUI", "main.py"),
            Path.Combine(localAppData, "Comfy-Desktop", "ComfyUI-Installs", "ComfyUI", "ComfyUI", "main.py"),
            Path.Combine(baseDir, "ComfyUI", "main.py"),
            Path.Combine(baseDir, "main.py"));

        // 5. Optional extra_models_config.yaml and desktop_app front-end root
        string extraModelsCandidate = Path.Combine(appData, "ComfyUI", "extra_models_config.yaml");
        string? extraModelPathsConfig = File.Exists(extraModelsCandidate) ? extraModelsCandidate : null;

        string? frontEndRootDir = null;
        if (!string.IsNullOrEmpty(mainPy))
        {
            string? mainDir = Path.GetDirectoryName(mainPy);
            if (!string.IsNullOrEmpty(mainDir))
            {
                string feCandidate = Path.Combine(mainDir, "web_custom_versions", "desktop_app");
                if (Directory.Exists(feCandidate))
                    frontEndRootDir = feCandidate;
            }
        }

        bool supportsHeadless = !string.IsNullOrEmpty(pythonExe) && !string.IsNullOrEmpty(mainPy);
        bool isAvailable = supportsHeadless || !string.IsNullOrEmpty(desktopExe);
        string sourceLabel = supportsHeadless
            ? (!string.IsNullOrEmpty(desktopExe) ? "ComfyUI Desktop (Headless)" : "ComfyUI Standalone (Headless)")
            : (!string.IsNullOrEmpty(desktopExe) ? "ComfyUI Desktop" : "Not installed");

        return new ResolvedComfyUiRuntime(
            IsAvailable: isAvailable,
            SupportsHeadless: supportsHeadless,
            SourceLabel: sourceLabel,
            BaseDir: baseDir,
            PythonExePath: pythonExe,
            MainPyPath: mainPy,
            ExtraModelPathsConfig: extraModelPathsConfig,
            FrontEndRootDir: frontEndRootDir,
            DesktopExePath: desktopExe);
    }

    public async Task<bool> IsHostReachableAsync(CancellationToken ct = default)
    {
        if (await ProbeStatsEndpointAsync(BaseUrl, ct))
        {
            bool changed = CurrentUrl != BaseUrl || (!IsStarting && StatusText != "Ready");
            CurrentUrl = BaseUrl;
            _externalReachable = !IsOwnedByLimeHub;
            if (!IsStarting)
                StatusText = "Ready";
            if (changed)
                RaiseStateChanged();
            return true;
        }

        if (await ProbeStatsEndpointAsync(FallbackBaseUrl, ct))
        {
            bool changed = CurrentUrl != FallbackBaseUrl || (!IsStarting && StatusText != "Ready");
            CurrentUrl = FallbackBaseUrl;
            _externalReachable = !IsOwnedByLimeHub;
            if (!IsStarting)
                StatusText = "Ready";
            if (changed)
                RaiseStateChanged();
            return true;
        }

        bool wasExternal = _externalReachable;
        _externalReachable = false;
        if (!IsOwnedByLimeHub && !IsStarting)
        {
            bool changed = CurrentUrl is not null || wasExternal || StatusText == "Ready";
            CurrentUrl = null;
            if (StatusText == "Ready")
                StatusText = "Stopped";
            if (changed)
                RaiseStateChanged();
        }

        return false;
    }

    public async Task<OperationResult> EnsureStartedAsync(Action<string>? onLog = null, CancellationToken ct = default)
    {
        if (_disposed)
            return new OperationResult(false, "ComfyUI host service has been disposed.");

        await _lifecycleLock.WaitAsync(ct);
        try
        {
            if (_disposed)
                return new OperationResult(false, "ComfyUI host service has been disposed.");

            if (await IsHostReachableAsync(ct))
            {
                IsStarting = false;
                StatusText = "Ready";
                RaiseStateChanged();
                return new OperationResult(true, $"ComfyUI is already running at {CurrentUrl}.");
            }

            var rt = ResolveRuntime();
            if (!rt.IsAvailable)
            {
                IsStarting = false;
                StatusText = "Stopped";
                RaiseStateChanged();
                return new OperationResult(false, "ComfyUI is not installed on this PC.");
            }

            if (!rt.SupportsHeadless || string.IsNullOrEmpty(rt.PythonExePath) || string.IsNullOrEmpty(rt.MainPyPath))
            {
                IsStarting = false;
                StatusText = "Stopped";
                RaiseStateChanged();
                if (!string.IsNullOrEmpty(rt.DesktopExePath) && File.Exists(rt.DesktopExePath))
                {
                    return new OperationResult(
                        false,
                        "ComfyUI Desktop is installed, but its headless Python environment (.venv / main.py) was not found. Launch ComfyUI Desktop once to finish environment setup.");
                }
                return new OperationResult(false, "ComfyUI headless runtime (python.exe / main.py) was not found.");
            }

            StopOwnedProcessUnlocked();

            IsStarting = true;
            StatusText = "Starting…";
            CurrentUrl = null;
            _externalReachable = false;
            RaiseStateChanged();

            string baseDir = !string.IsNullOrWhiteSpace(rt.BaseDir)
                ? rt.BaseDir
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ComfyUI");
            string userDir = Path.Combine(baseDir, "user");
            string inputDir = Path.Combine(baseDir, "input");
            string outputDir = Path.Combine(baseDir, "output");

            try
            {
                Directory.CreateDirectory(baseDir);
                Directory.CreateDirectory(userDir);
                Directory.CreateDirectory(inputDir);
                Directory.CreateDirectory(outputDir);
            }
            catch { /* Best-effort directory creation */ }

            var psi = new ProcessStartInfo
            {
                FileName = rt.PythonExePath,
                WorkingDirectory = Directory.Exists(baseDir)
                    ? baseDir
                    : (Path.GetDirectoryName(rt.MainPyPath) ?? AppContext.BaseDirectory),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

            psi.ArgumentList.Add(rt.MainPyPath);
            psi.ArgumentList.Add("--user-directory");
            psi.ArgumentList.Add(userDir);
            psi.ArgumentList.Add("--input-directory");
            psi.ArgumentList.Add(inputDir);
            psi.ArgumentList.Add("--output-directory");
            psi.ArgumentList.Add(outputDir);
            psi.ArgumentList.Add("--base-directory");
            psi.ArgumentList.Add(baseDir);
            psi.ArgumentList.Add("--log-stdout");
            psi.ArgumentList.Add("--listen");
            psi.ArgumentList.Add("127.0.0.1");
            psi.ArgumentList.Add("--port");
            psi.ArgumentList.Add(DefaultPort.ToString());
            psi.ArgumentList.Add("--enable-manager");

            if (Directory.Exists(userDir))
            {
                string forwardSlashBaseDir = baseDir.Replace('\\', '/').TrimEnd('/');
                psi.ArgumentList.Add("--database-url");
                psi.ArgumentList.Add($"sqlite:///{forwardSlashBaseDir}/user/comfyui.db");
            }

            if (!string.IsNullOrWhiteSpace(rt.ExtraModelPathsConfig) && File.Exists(rt.ExtraModelPathsConfig))
            {
                psi.ArgumentList.Add("--extra-model-paths-config");
                psi.ArgumentList.Add(rt.ExtraModelPathsConfig);
            }

            if (!string.IsNullOrWhiteSpace(rt.FrontEndRootDir) && Directory.Exists(rt.FrontEndRootDir))
            {
                psi.ArgumentList.Add("--front-end-root");
                psi.ArgumentList.Add(rt.FrontEndRootDir);
            }

            psi.Environment["PYTHONUNBUFFERED"] = "1";
            psi.Environment["PYTHONUTF8"] = "1";
            psi.Environment["NO_COLOR"] = "1";

            EmitLog($"[ComfyUI Host] Starting headless ComfyUI ({rt.SourceLabel}) on 127.0.0.1:{DefaultPort}...", onLog);

            var readyTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            string? lastErrorLine = null;

            void InspectLine(string raw)
            {
                string clean = StripAnsi(raw).Trim();
                if (string.IsNullOrEmpty(clean)) return;
                EmitLog($"[ComfyUI] {clean}", onLog);

                if (clean.Contains("error", StringComparison.OrdinalIgnoreCase) ||
                    clean.Contains("exception", StringComparison.OrdinalIgnoreCase) ||
                    clean.Contains("traceback", StringComparison.OrdinalIgnoreCase) ||
                    clean.Contains("failed", StringComparison.OrdinalIgnoreCase))
                {
                    lastErrorLine = clean;
                }

                if (clean.Contains("To see the GUI go to:", StringComparison.OrdinalIgnoreCase))
                {
                    CurrentUrl = BaseUrl;
                    readyTcs.TrySetResult(true);
                }
            }

            var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            proc.OutputDataReceived += (_, e) => { if (e.Data is not null) InspectLine(e.Data); };
            proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) InspectLine(e.Data); };
            proc.Exited += (_, _) =>
            {
                readyTcs.TrySetResult(false);
                if (ReferenceEquals(_process, proc))
                {
                    CurrentUrl = null;
                    if (!IsStarting && StatusText == "Ready")
                    {
                        StatusText = "Stopped";
                        RaiseStateChanged();
                    }
                }
            };

            if (!proc.Start())
            {
                IsStarting = false;
                StatusText = "Error";
                RaiseStateChanged();
                return new OperationResult(false, "Failed to spawn headless ComfyUI Python process.");
            }

            ProcessJobGuard.Instance.TryAssign(proc);
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            _process = proc;

            var deadline = DateTime.UtcNow.AddSeconds(90);
            bool ready = false;
            while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
            {
                if (proc.HasExited)
                    break;

                if (readyTcs.Task.IsCompleted && readyTcs.Task.Result)
                {
                    await ProbeStatsEndpointAsync(BaseUrl, ct);
                    CurrentUrl = BaseUrl;
                    ready = true;
                    break;
                }

                if (await ProbeStatsEndpointAsync(BaseUrl, ct))
                {
                    CurrentUrl = BaseUrl;
                    ready = true;
                    break;
                }

                await Task.WhenAny(readyTcs.Task, Task.Delay(500, ct));
            }

            if (ct.IsCancellationRequested)
            {
                StopOwnedProcessUnlocked();
                IsStarting = false;
                StatusText = "Stopped";
                RaiseStateChanged();
                return new OperationResult(false, "ComfyUI startup was cancelled.");
            }

            if (proc.HasExited)
            {
                CurrentUrl = null;
                IsStarting = false;
                StatusText = "Error";
                RaiseStateChanged();
                string reason = string.IsNullOrWhiteSpace(lastErrorLine)
                    ? $"Exited with code {proc.ExitCode}."
                    : lastErrorLine;
                return new OperationResult(false, $"Headless ComfyUI exited during startup: {reason}");
            }

            if (!ready)
            {
                IsStarting = false;
                StatusText = "Error";
                RaiseStateChanged();
                return new OperationResult(false, "Timed out waiting for headless ComfyUI to respond on http://127.0.0.1:8000.");
            }

            CurrentUrl ??= BaseUrl;
            _externalReachable = false;
            IsStarting = false;
            StatusText = "Ready";
            RaiseStateChanged();
            EmitLog($"[ComfyUI Host] Headless ComfyUI ready at {CurrentUrl}.", onLog);
            return new OperationResult(true, $"Headless ComfyUI is ready at {CurrentUrl}.");
        }
        catch (OperationCanceledException)
        {
            IsStarting = false;
            StatusText = "Stopped";
            RaiseStateChanged();
            return new OperationResult(false, "ComfyUI startup was cancelled.");
        }
        catch (Exception ex)
        {
            IsStarting = false;
            StatusText = "Error";
            RaiseStateChanged();
            return new OperationResult(false, $"Could not start headless ComfyUI: {ex.Message}");
        }
        finally
        {
            try
            {
                if (!_disposed)
                    _lifecycleLock.Release();
            }
            catch (ObjectDisposedException) { /* Shutting down */ }
        }
    }

    public async Task<OperationResult> RestartAsync(Action<string>? onLog = null, CancellationToken ct = default)
    {
        await StopAsync(onLog, ct);
        await Task.Delay(500, ct);
        return await EnsureStartedAsync(onLog, ct);
    }

    public async Task StopAsync(Action<string>? onLog = null, CancellationToken ct = default)
    {
        if (_disposed) return;

        await _lifecycleLock.WaitAsync(ct);
        try
        {
            if (_process is { HasExited: false })
                EmitLog("[ComfyUI Host] Stopping headless ComfyUI server...", onLog);

            StopOwnedProcessUnlocked();
            _externalReachable = false;
            CurrentUrl = null;
            IsStarting = false;
            StatusText = "Stopped";
            RaiseStateChanged();
        }
        finally
        {
            try
            {
                if (!_disposed)
                    _lifecycleLock.Release();
            }
            catch (ObjectDisposedException) { /* Shutting down */ }
        }
    }

    private static async Task<bool> ProbeStatsEndpointAsync(string baseUrl, CancellationToken ct)
    {
        try
        {
            using var resp = await ProbeHttp.GetAsync($"{baseUrl}/system_stats", ct);
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private void EmitLog(string line, Action<string>? onLog)
    {
        try { onLog?.Invoke(line); } catch { /* Best-effort */ }
        try { LogReceived?.Invoke(line); } catch { /* Best-effort */ }
    }

    private void RaiseStateChanged()
    {
        try { StateChanged?.Invoke(); } catch { /* Best-effort */ }
    }

    private static string? FirstExisting(params string[] paths) => FirstExisting((IEnumerable<string>)paths);

    private static string? FirstExisting(IEnumerable<string> paths)
    {
        foreach (var p in paths)
        {
            if (!string.IsNullOrWhiteSpace(p) && File.Exists(p))
                return p;
        }
        return null;
    }

    private static string StripAnsi(string input) =>
        Regex.Replace(input, @"\x1B\[[0-9;]*[A-Za-z]", "");

    private void StopOwnedProcessUnlocked()
    {
        CurrentUrl = null;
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
        StopOwnedProcessUnlocked();
        _externalReachable = false;
        IsStarting = false;
        StatusText = "Stopped";
        _lifecycleLock.Dispose();
    }
}
