using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace LocalAIStarterPack.Services;

/// <summary>
/// Supervises DeepSeek Harness headlessly (`dsh --profile desktop web --no-open --host 127.0.0.1 --port <port>`)
/// so LIME Hub embeds the complete DeepSeek Harness UI + all installed Cordis plugins, skills, and MCP servers
/// directly inside LIME Hub's Chat tab (WebView2) with zero separate Electron window.
/// </summary>
public sealed class DshHostService : IDisposable
{
    private static readonly HttpClient ProbeHttp = new()
    {
        Timeout = TimeSpan.FromMilliseconds(1200),
    };

    private static readonly Regex UrlRegex = new(
        @"https?://(?:127\.0\.0\.1|localhost):\d+[^\s'""<>]*",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private Process? _process;
    private bool _disposed;

    public string? CurrentUrl { get; private set; }
    public int CurrentPort { get; private set; }
    public string ActiveProfile { get; private set; } = "desktop";
    public bool IsRunning => _process is { HasExited: false } && !string.IsNullOrEmpty(CurrentUrl);

    public event Action<string>? LogReceived;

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
            int port = AllocateFreeLoopbackPort();
            CurrentPort = port;
            CurrentUrl = null;

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string profileDir = Path.Combine(userProfile, ".dsh", "profiles", targetProfile);
            Directory.CreateDirectory(profileDir);

            // Launch headless DSH web server using the exact same profile (~/.dsh/profiles/desktop)
            // where all LIME Hub plugins, skills, and MCP servers are installed!
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"\"{rt.CliCmdPath}\" --profile \"{targetProfile}\" web --no-open --host 127.0.0.1 --port {port}\"",
                WorkingDirectory = profileDir,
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

            onLog?.Invoke($"[DSH Host] Starting embedded DeepSeek Harness ({rt.SourceLabel}, profile '{targetProfile}') on 127.0.0.1:{port}...");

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

    private static string StripAnsi(string input) =>
        Regex.Replace(input, @"\x1B\[[0-9;]*[A-Za-z]", "");

    private static string RedactToken(string url) =>
        Regex.Replace(url, @"([?&]token=)[^&\s]+", "$1***", RegexOptions.IgnoreCase);

    private void StopProcessUnlocked()
    {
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
