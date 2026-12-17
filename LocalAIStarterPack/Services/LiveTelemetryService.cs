using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace LocalAIStarterPack.Services;

public sealed class LiveTelemetrySnapshot
{
    public int? CpuUtilPct { get; set; }
    public bool HasGpuMetrics { get; set; }
    public double VramUsedGb { get; set; }
    public double VramTotalGb { get; set; }
    public int GpuTempC { get; set; }
    public int GpuUtilPct { get; set; }

    public double RamUsedGb { get; set; }
    public double RamTotalGb { get; set; }

    public bool StrataApiOnline { get; set; }
    public int StrataApiLatencyMs { get; set; }
    public string? StrataApiModelId { get; set; }

    public bool ComfyUiOnline { get; set; }
    public string? ComfyUiUrl { get; set; }

    public DateTime CapturedAt { get; set; } = DateTime.Now;
}

public sealed class VramFitEstimate
{
    public double ModelWeightsGb { get; set; }
    public double KvCacheGb { get; set; }
    public double ReserveGb { get; set; }
    public double TotalNeededGb => ModelWeightsGb + KvCacheGb + ReserveGb;
    public double GpuVramGb { get; set; }
    public double FitFraction => TotalNeededGb <= 0.01 ? 1.0 : Math.Min(1.0, GpuVramGb / TotalNeededGb);
    public bool FitsFullyInVram => TotalNeededGb <= GpuVramGb;
    public string VerdictText { get; set; } = "";
}

/// <summary>
/// Lightweight background telemetry service polling live GPU VRAM/Temp/Utilization (via nvidia-smi),
/// Windows RAM usage, and Strata Desktop local OpenAI API health (127.0.0.1:47831).
/// Never makes external internet calls (100% loopback / local hardware).
/// </summary>
public sealed class LiveTelemetryService
{
    private static readonly HttpClient LocalHttp = new() { Timeout = TimeSpan.FromMilliseconds(900) };
    private static readonly HttpClient ComfyProbeHttp = new() { Timeout = TimeSpan.FromMilliseconds(600) };

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    private (long Idle, long Total)? _lastCpu;

    private int? SampleCpu()
    {
        if (!OperatingSystem.IsWindows() || !GetSystemTimes(out long idle, out long kernel, out long user)) return null;
        long total = kernel + user; // Kernel time includes idle time.
        var previous = _lastCpu;
        _lastCpu = (idle, total);
        if (previous is not { } before || total <= before.Total) return null;
        double usage = 1 - (double)(idle - before.Idle) / (total - before.Total);
        return (int)Math.Round(100 * Math.Clamp(usage, 0, 1));
    }

    public async Task<LiveTelemetrySnapshot> PollAsync(CancellationToken ct = default)
    {
        var snap = new LiveTelemetrySnapshot { CpuUtilPct = SampleCpu() };

        // 1. System RAM via GlobalMemoryStatusEx (0ms native call)
        try
        {
            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref mem) && mem.ullTotalPhys > 0)
            {
                snap.RamTotalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                snap.RamUsedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0);
            }
        }
        catch { }

        // 2. GPU VRAM / Temp / Utilization via nvidia-smi (runs off UI thread)
        var gpuTask = Task.Run(() => TryReadNvidiaMetrics(snap), ct);

        // 3. Loopback Strata API check (127.0.0.1:47831/v1/models — purely local!)
        var apiTask = ProbeStrataApiAsync(snap, ct);

        // 4. Loopback ComfyUI check (127.0.0.1:8000 then 8188 /system_stats — purely local!)
        var comfyTask = ProbeComfyUiAsync(snap, ct);

        await Task.WhenAll(gpuTask, apiTask, comfyTask);
        snap.CapturedAt = DateTime.Now;
        return snap;
    }

    private static void TryReadNvidiaMetrics(LiveTelemetrySnapshot snap)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "nvidia-smi",
                Arguments = "--query-gpu=memory.used,memory.total,temperature.gpu,utilization.gpu --format=csv,noheader,nounits",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (proc is null) return;
            string line = proc.StandardOutput.ReadLine() ?? "";
            proc.WaitForExit(1200);
            if (proc.ExitCode != 0 || string.IsNullOrWhiteSpace(line)) return;

            var parts = line.Split(',');
            if (parts.Length >= 4 &&
                double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double usedMib) &&
                double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double totalMib))
            {
                snap.HasGpuMetrics = true;
                snap.VramUsedGb = usedMib / 1024.0;
                snap.VramTotalGb = totalMib / 1024.0;
                if (int.TryParse(parts[2].Trim(), out int temp)) snap.GpuTempC = temp;
                if (int.TryParse(parts[3].Trim(), out int util)) snap.GpuUtilPct = util;
            }
        }
        catch { /* Non-NVIDIA GPU or nvidia-smi unavailable */ }
    }

    private static async Task ProbeStrataApiAsync(LiveTelemetrySnapshot snap, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var resp = await LocalHttp.GetAsync($"{AppInstallerService.StrataLocalBaseUrl}/models", ct);
            sw.Stop();
            if (!resp.IsSuccessStatusCode) return;

            snap.StrataApiOnline = true;
            snap.StrataApiLatencyMs = (int)sw.ElapsedMilliseconds;
            var json = await resp.Content.ReadAsStringAsync(ct);
            var root = JsonNode.Parse(json);
            if (root?["data"] is JsonArray arr && arr.Count > 0)
            {
                snap.StrataApiModelId = arr[0]?["id"]?.GetValue<string>();
            }
        }
        catch { /* Strata API closed */ }
    }

    private static async Task ProbeComfyUiAsync(LiveTelemetrySnapshot snap, CancellationToken ct)
    {
        string[] bases = [ComfyUiHostService.BaseUrl, "http://127.0.0.1:8188"];
        foreach (var baseUrl in bases)
        {
            try
            {
                using var resp = await ComfyProbeHttp.GetAsync($"{baseUrl}/system_stats", ct);
                if (resp.IsSuccessStatusCode)
                {
                    snap.ComfyUiOnline = true;
                    snap.ComfyUiUrl = baseUrl;
                    return;
                }
            }
            catch { /* ComfyUI port not listening */ }
        }
    }

    /// <summary>
    /// Estimates VRAM footprint (Model Weights + Resident KV Cache + Reserve) vs. GPU VRAM
    /// so users immediately see whether a model quant fits in VRAM or spills over PCIe.
    /// </summary>
    public static VramFitEstimate EstimateVramFit(StrataModelConfig? model, HardwareProfile hw, ModelTweakState state)
    {
        double gpuVram = Math.Max(4.0, hw.PrimaryGpu.VramGb);
        double reserveGb = Math.Max(0.5, hw.RecommendedVramReserveMib / 1024.0);

        // Estimate model weight footprint from family & quant tag
        double weightsGb = 14.0;
        if (model is not null)
        {
            string tag = $"{model.DisplayName} {model.QuantTag} {model.FileName}".ToLowerInvariant();
            if (tag.Contains("inkling") && tag.Contains("sq-10")) weightsGb = 6.2;
            else if (tag.Contains("inkling") && tag.Contains("sq-15")) weightsGb = 9.5;
            else if (tag.Contains("inkling")) weightsGb = 12.0;
            else if (tag.Contains("compact") || tag.Contains("iq2") || tag.Contains("q2_")) weightsGb = 7.4;
            else if (tag.Contains("iq3_xxs") || tag.Contains("iq3_xs")) weightsGb = 11.2;
            else if (tag.Contains("iq3_s") || tag.Contains("iq3")) weightsGb = 14.8;
            else if (tag.Contains("iq4_xs") || tag.Contains("q4_k_m")) weightsGb = 18.6;
            else if (tag.Contains("q4_k_xl") || tag.Contains("ultra")) weightsGb = 20.5;
            else if (tag.Contains("q6") || tag.Contains("q8")) weightsGb = 26.0;
        }

        // Estimate KV cache footprint from resident tokens & kv-grow / mtp-q4
        double kvGb = hw.RecommendedKvResident switch
        {
            <= 8192 => 0.8,
            <= 16384 => 1.5,
            <= 24576 => 2.2,
            _ => 2.9,
        };
        if (state.GetFlag("kv_grow")) kvGb *= 0.65;
        if (state.GetFlag("mtp_q4_proj")) weightsGb = Math.Max(2.0, weightsGb - 0.6);

        var est = new VramFitEstimate
        {
            ModelWeightsGb = Math.Round(weightsGb, 1),
            KvCacheGb = Math.Round(kvGb, 1),
            ReserveGb = Math.Round(reserveGb, 1),
            GpuVramGb = Math.Round(gpuVram, 1),
        };

        if (est.FitsFullyInVram)
        {
            double headroom = Math.Max(0, est.GpuVramGb - est.TotalNeededGb);
            est.VerdictText = $"Fits 100% in VRAM (~{headroom:0.#} GB headroom) — ideal for Lossless Fast or Best for My PC!";
        }
        else
        {
            int spillPct = Math.Clamp((int)Math.Round((1.0 - est.FitFraction) * 100.0), 5, 85);
            est.VerdictText = $"~{spillPct}% MoE CPU/PCIe spill expected — try the Small Cards preset or a smaller model.";
        }

        return est;
    }
}
