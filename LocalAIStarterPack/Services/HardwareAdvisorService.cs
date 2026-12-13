using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LocalAIStarterPack.Services;

public enum GpuVendor
{
    Unknown,
    Nvidia,
    Amd,
    Intel,
}

public sealed class GpuInfo
{
    public string Name { get; set; } = "Unknown GPU";
    public GpuVendor Vendor { get; set; } = GpuVendor.Unknown;
    public double VramGb { get; set; }
    public string DriverVersion { get; set; } = "";
    public bool IsRadeonR9700 => Name.Contains("R9700", StringComparison.OrdinalIgnoreCase);
}

public sealed class HardwareProfile
{
    public List<GpuInfo> Gpus { get; } = [];
    public GpuInfo PrimaryGpu => Gpus.FirstOrDefault() ?? new GpuInfo { Name = "CPU Only (No Dedicated GPU)", Vendor = GpuVendor.Unknown, VramGb = 0 };
    public double TotalDedicatedVramGb => Gpus.Where(g => g.VramGb >= 2.0).Sum(g => g.VramGb);
    public string CpuName { get; set; } = "Unknown CPU";
    public int LogicalThreads { get; set; } = Environment.ProcessorCount;
    public int EstimatedPhysicalCores { get; set; } = Math.Max(2, Environment.ProcessorCount / 2);
    public double TotalRamGb { get; set; }
    public double AvailableRamGb { get; set; }
    public string DataDrive { get; set; } = "C:\\";
    public double FreeDiskGb { get; set; }

    public string TierLabel { get; set; } = "";
    public string TierBadge { get; set; } = "";
    public string RecommendedModelsSummary { get; set; } = "";
    public int RecommendedVramReserveMib { get; set; } = 1024;
    public int RecommendedPoolWorkers { get; set; } = 8;
    public int RecommendedMaxContext { get; set; } = 131072;
    public int RecommendedKvResident { get; set; } = 32768;
    public string RecommendedResourceProfile { get; set; } = "performance";
    public string RecommendedTailSkipRank { get; set; } = "7";
    public bool RecommendPleIoRam { get; set; }
    public bool RecommendRoutePrior { get; set; }
    public bool IsLowVramProfile { get; set; }
    public string RecommendedInklingMode { get; set; } = "turbo";
    public List<string> Rationale { get; } = [];
    public List<string> LowVramTips { get; } = [];
}

public static class HardwareAdvisorService
{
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

    public static HardwareProfile Detect(string? strataDataDir = null)
    {
        var hw = new HardwareProfile
        {
            LogicalThreads = Environment.ProcessorCount,
        };

        // 1. RAM via GlobalMemoryStatusEx
        try
        {
            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref mem))
            {
                hw.TotalRamGb = Math.Round(mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0), 1);
                hw.AvailableRamGb = Math.Round(mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0), 1);
            }
        }
        catch { /* Best-effort */ }

        // 2. CPU name from Registry
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            var name = key?.GetValue("ProcessorNameString")?.ToString()?.Trim();
            if (!string.IsNullOrWhiteSpace(name))
                hw.CpuName = string.Join(" ", name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }
        catch { /* Best-effort */ }

        // Estimate physical cores cleanly (accounts for Intel hybrid P+E CPUs like i7-14700F 20c/28t)
        hw.EstimatedPhysicalCores = DetectPhysicalCoresFallback(hw.LogicalThreads);

        // 3. GPUs: nvidia-smi first (most accurate for CUDA VRAM), then Display Class Registry (supports >4GB on AMD/Intel/NVIDIA)
        var nvidiaGpus = QueryNvidiaSmi();
        var regGpus = QueryDisplayRegistryGpus();

        if (nvidiaGpus.Count > 0)
        {
            hw.Gpus.AddRange(nvidiaGpus);
            foreach (var rg in regGpus)
            {
                if (rg.Vendor != GpuVendor.Nvidia && rg.VramGb >= 2.0)
                    hw.Gpus.Add(rg);
            }
        }
        else
        {
            hw.Gpus.AddRange(regGpus);
        }

        // Sort highest VRAM dedicated GPU first
        hw.Gpus.Sort((a, b) => b.VramGb.CompareTo(a.VramGb));

        // 4. Storage free space on Strata data drive
        try
        {
            string probePath = !string.IsNullOrWhiteSpace(strataDataDir) && Directory.Exists(strataDataDir)
                ? strataDataDir
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string root = Path.GetPathRoot(probePath) ?? "C:\\";
            var di = new DriveInfo(root);
            hw.DataDrive = di.Name;
            hw.FreeDiskGb = Math.Round(di.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0), 1);
        }
        catch { /* Best-effort */ }

        // 5. Compute optimal Strata hardware profile & rationale
        ComputeRecommendations(hw);
        return hw;
    }

    private static List<GpuInfo> QueryNvidiaSmi()
    {
        var list = new List<GpuInfo>();
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "nvidia-smi",
                Arguments = "--query-gpu=name,memory.total,driver_version --format=csv,noheader,nounits",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (proc is null) return list;
            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(3000);
            if (proc.ExitCode != 0) return list;

            foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = rawLine.Split(',');
                if (parts.Length < 2) continue;
                string name = parts[0].Trim();
                if (!double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double mib))
                    continue;
                string drv = parts.Length >= 3 ? parts[2].Trim() : "";
                list.Add(new GpuInfo
                {
                    Name = name,
                    Vendor = GpuVendor.Nvidia,
                    VramGb = Math.Round(mib / 1024.0, 1),
                    DriverVersion = drv,
                });
            }
        }
        catch { /* nvidia-smi not installed */ }
        return list;
    }

    private static List<GpuInfo> QueryDisplayRegistryGpus()
    {
        var list = new List<GpuInfo>();
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (root is null) return list;

            foreach (var subName in root.GetSubKeyNames())
            {
                if (subName.Length != 4 || !subName.All(char.IsDigit)) continue;
                try
                {
                    using var sub = root.OpenSubKey(subName);
                    if (sub is null) continue;
                    var desc = sub.GetValue("DriverDesc")?.ToString()?.Trim();
                    if (string.IsNullOrWhiteSpace(desc)) continue;
                    if (desc.Contains("Microsoft Basic", StringComparison.OrdinalIgnoreCase) ||
                        desc.Contains("Parsec", StringComparison.OrdinalIgnoreCase) ||
                        desc.Contains("Virtual", StringComparison.OrdinalIgnoreCase))
                        continue;

                    ulong bytes = 0;
                    var qw = sub.GetValue("HardwareInformation.qwMemorySize");
                    if (qw is long l && l > 0) bytes = (ulong)l;
                    else if (qw is ulong ul && ul > 0) bytes = ul;
                    else if (qw is byte[] b8 && b8.Length >= 8) bytes = BitConverter.ToUInt64(b8, 0);

                    if (bytes == 0)
                    {
                        var mem = sub.GetValue("HardwareInformation.MemorySize");
                        if (mem is int i && i > 0) bytes = (ulong)(uint)i;
                        else if (mem is byte[] b4 && b4.Length >= 4) bytes = BitConverter.ToUInt32(b4, 0);
                    }

                    string drv = sub.GetValue("DriverVersion")?.ToString()?.Trim() ?? "";
                    var vendor = DetectVendor(desc);
                    list.Add(new GpuInfo
                    {
                        Name = desc,
                        Vendor = vendor,
                        VramGb = Math.Round(bytes / (1024.0 * 1024.0 * 1024.0), 1),
                        DriverVersion = drv,
                    });
                }
                catch { /* Skip inaccessible adapter */ }
            }
        }
        catch { /* Best-effort */ }
        return list;
    }

    private static GpuVendor DetectVendor(string name)
    {
        if (name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("GeForce", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("RTX", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("GTX", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Quadro", StringComparison.OrdinalIgnoreCase))
            return GpuVendor.Nvidia;

        if (name.Contains("AMD", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Radeon", StringComparison.OrdinalIgnoreCase))
            return GpuVendor.Amd;

        if (name.Contains("Intel", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Arc", StringComparison.OrdinalIgnoreCase))
            return GpuVendor.Intel;

        return GpuVendor.Unknown;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetLogicalProcessorInformationEx(int relationshipType, IntPtr buffer, ref uint returnLength);

    private static int DetectPhysicalCoresFallback(int logical)
    {
        try
        {
            // RelationProcessorCore = 0: walks exact physical core entries (handles Intel P+E hybrid CPUs accurately with 0 process spawns)
            uint len = 0;
            GetLogicalProcessorInformationEx(0, IntPtr.Zero, ref len);
            if (len > 0)
            {
                IntPtr ptr = Marshal.AllocHGlobal((int)len);
                try
                {
                    if (GetLogicalProcessorInformationEx(0, ptr, ref len))
                    {
                        int count = 0;
                        int offset = 0;
                        while (offset + 8 <= (int)len)
                        {
                            int size = Marshal.ReadInt32(ptr, offset + 4);
                            if (size <= 0) break;
                            count++;
                            offset += size;
                        }
                        if (count > 0) return count;
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(ptr);
                }
            }
        }
        catch { /* Fallback below */ }
        return Math.Max(2, logical / 2);
    }

    private static void ComputeRecommendations(HardwareProfile hw)
    {
        double vram = hw.PrimaryGpu.VramGb;
        double ram = hw.TotalRamGb;
        int cores = hw.EstimatedPhysicalCores;
        var vendor = hw.PrimaryGpu.Vendor;

        // Optimal CPU worker threads for spilled MoE experts (leaves headroom for OS, UI, and DSH)
        hw.RecommendedPoolWorkers = Math.Clamp(cores >= 16 ? Math.Min(14, cores - 4) : Math.Max(4, cores - 2), 4, 16);

        // Lock PLE N-gram table in RAM only if system has >= 32 GB RAM
        hw.RecommendPleIoRam = ram >= 30.0;

        if (vram >= 22.0)
        {
            hw.TierLabel = "Ultra Workstation GPU (24 GB+ VRAM)";
            hw.TierBadge = $"{vram:0.#} GB • Ultra";
            hw.RecommendedModelsSummary = ram >= 48.0
                ? "Qwen4-35B-A3B UD-Q4_K_XL (with Loop + Vision), Qwen3.8-Flash-Next IQ3_S, Inkling-2-Mini SQv2-20"
                : "Qwen4-35B-A3B Balanced/UD-Q4_K_XL, Qwen3.8-Flash-Next IQ3_XXS, Inkling-2-Mini SQ-15";
            hw.RecommendedVramReserveMib = 768;
            hw.RecommendedMaxContext = ram >= 48.0 ? 262144 : 131072;
            hw.RecommendedKvResident = 32768;
            hw.RecommendedResourceProfile = "performance";
            hw.RecommendedTailSkipRank = "7";
            hw.RecommendRoutePrior = false;
        }
        else if (vram >= 15.0)
        {
            hw.TierLabel = "High-End GPU (16 GB VRAM)";
            hw.TierBadge = $"{vram:0.#} GB • High";
            hw.RecommendedModelsSummary = ram >= 32.0
                ? "Qwen4-35B-A3B Compact/UD-IQ4_XS, Qwen3.8-Flash-Next IQ2_XS / IQ3_XXS, Inkling-2-Mini SQ-15"
                : "Qwen4-35B-A3B Compact, Inkling-2-Mini SQ-10";
            hw.RecommendedVramReserveMib = 768;
            hw.RecommendedMaxContext = 131072;
            hw.RecommendedKvResident = 24576;
            hw.RecommendedResourceProfile = "performance";
            hw.RecommendedTailSkipRank = "7";
            hw.RecommendRoutePrior = false;
        }
        else if (vram >= 11.0)
        {
            hw.TierLabel = "Mid-Range GPU (12 GB VRAM)";
            hw.TierBadge = $"{vram:0.#} GB • Mid";
            hw.RecommendedModelsSummary = ram >= 32.0
                ? "Qwen4-35B-A3B Compact (.strata w/ Main Engine), Qwen3.8-Flash-Next Q2_0 / IQ2_XS, Inkling-2-Mini SQ-10"
                : "Qwen4-35B-A3B Compact, Inkling-2-Mini SQ-10";
            hw.RecommendedVramReserveMib = 1024;
            hw.RecommendedMaxContext = 65536;
            hw.RecommendedKvResident = 16384;
            hw.RecommendedResourceProfile = "balanced";
            hw.RecommendedTailSkipRank = "6";
            hw.RecommendRoutePrior = true;
        }
        else if (vram >= 7.5)
        {
            bool has32GbRam = ram >= 30.0;
            hw.IsLowVramProfile = true;
            hw.TierLabel = has32GbRam
                ? "8 GB VRAM + 32 GB RAM Turbo Profile"
                : "Entry GPU (8 GB VRAM)";
            hw.TierBadge = has32GbRam ? $"{vram:0.#} GB • 8GB Turbo" : $"{vram:0.#} GB • Entry";
            hw.RecommendedModelsSummary = has32GbRam
                ? "FASTEST on 8 GB+32 GB: Qwen4-35B-A3B Compact (.strata + Main Engine), Inkling-2-Mini SQ-10 (turbo-max), Qwen3.8 Q2_0 / IQ2_XS — AVOID 20+ GB Ultra/Q4 quants!"
                : "Inkling-2-Mini SQ-10 (turbo-max), Qwen4-35B-A3B Compact (.strata + Main Engine spill)";
            hw.RecommendedVramReserveMib = 640; // Reclaims ~384 MiB VRAM for GPU-resident MoE experts!
            hw.RecommendedMaxContext = has32GbRam ? 65536 : 32768;
            hw.RecommendedKvResident = 8192;
            hw.RecommendedResourceProfile = "performance";
            hw.RecommendedTailSkipRank = "5";
            hw.RecommendRoutePrior = true;
            hw.RecommendedInklingMode = "turbo-max";
        }
        else
        {
            hw.IsLowVramProfile = true;
            hw.TierLabel = "Low VRAM / Hybrid CPU Mode (≤6 GB)";
            hw.TierBadge = vram > 0 ? $"{vram:0.#} GB • Compact" : "CPU Hybrid";
            hw.RecommendedModelsSummary = "Inkling-2-Mini SQ-10 (turbo-max), Qwen4-35B-A3B Compact (.strata + Main Engine)";
            hw.RecommendedVramReserveMib = 640;
            hw.RecommendedMaxContext = 16384;
            hw.RecommendedKvResident = 4096;
            hw.RecommendedResourceProfile = "balanced";
            hw.RecommendedTailSkipRank = "4";
            hw.RecommendRoutePrior = true;
            hw.RecommendedInklingMode = "turbo-max";
        }

        hw.Rationale.Add($"GPU: {hw.PrimaryGpu.Name} ({vram:0.#} GB VRAM) → VRAM Reserve {hw.RecommendedVramReserveMib} MiB, KV Resident {hw.RecommendedKvResident:N0} tok (int8), Max Context {hw.RecommendedMaxContext:N0}.");
        hw.Rationale.Add($"CPU: {hw.CpuName} ({cores} cores / {hw.LogicalThreads} threads) → --pool-workers {hw.RecommendedPoolWorkers} for fast spilled MoE expert math.");
        hw.Rationale.Add(hw.RecommendPleIoRam
            ? $"RAM: {ram:0.#} GB detected (≥32 GB) → Enabling --ple-io ram to pin PLE n-gram tables in fast DDR RAM (eliminates SSD stalls)."
            : $"RAM: {ram:0.#} GB detected (<32 GB) → Keeping --ple-io mmap so Windows never triggers pagefile thrashing.");
        hw.Rationale.Add(hw.IsLowVramProfile
            ? $"Small Cards Auto-Optimize → 640 MiB VRAM reserve + Dynamic KV Grow + 4-bit MTP + Route Prior 1.5 + Tail Skip Rank {hw.RecommendedTailSkipRank} + Async Expert Prefetch + Main Engine Qwen4 (2–3× faster spill)."
            : (hw.RecommendRoutePrior
                ? "VRAM ≤12 GB → Enabling STRATA_ROUTE_PRIOR=1.5 + Tail Skip Rank " + hw.RecommendedTailSkipRank + " to minimize CPU/GPU expert spills."
                : "VRAM ≥16 GB → 100% lossless routing (Tail Skip & Route Prior off for max accuracy) + Async VRAM Swaps + Adaptive Fetch=2 + Dynamic KV Grow + GPU Vision."));
        if (vendor == GpuVendor.Nvidia && !hw.IsLowVramProfile)
            hw.Rationale.Add("CUDA GPU (≥12 GB VRAM) → Enabling Inkling Pre-Alloc KV + 4-bit MTP projections + Coupled Draft Sampling + synced user_args.");
        else if (vendor == GpuVendor.Nvidia)
            hw.Rationale.Add("Small VRAM CUDA GPU → Disabling Inkling Full KV Pre-Alloc (prevents VRAM starvation) and enabling Inkling turbo-max + DFlash 2 + 4-bit MTP.");
        else if (hw.PrimaryGpu.IsRadeonR9700)
            hw.Rationale.Add("Supported HIP workstation GPU detected → Enabling STRATA_INK_FAST_KERNELS=1 fast HIP kernel pack.");
        hw.Rationale.Add("DeepSeek Harness Local AI Ready → Enabling Reasoning Loop Recovery, Auto-Close Stuck Thinking, Prevent Sleep, & Agent Compaction Cache.");

        // Always populate actionable 8 GB VRAM + 32 GB RAM speed-up checklist
        hw.LowVramTips.Add("1. Pick an 8 GB-friendly quant: Qwen4-35B-A3B Compact (.strata), Inkling-2-Mini SQ-10, or Qwen3.8 Q2_0 / IQ2_XS. Oversized 20+ GB quants (Ultra / UD-Q4_K_XL / IQ3_S) spill 70%+ over PCIe and crawl.");
        hw.LowVramTips.Add("2. Keep VRAM Reserve tight (640 MiB) + Dynamic KV Grow (--kv-grow) + 4-bit MTP (--mtp-q4 proj) + int8 KV (8192 resident) so maximum MoE experts fit directly in the 8 GB GPU.");
        hw.LowVramTips.Add("3. Turn ON STRATA_QWEN4_ON_MAIN=1 (2–3× faster spill), STRATA_ROUTE_PRIOR=1.5 (prefers GPU-resident experts), Tail Skip Rank 5 (skips slow CPU-spilled tail experts), and Async Prefetch (STRATA_ADAPT_ASYNC=1 + FETCH=2).");
        hw.LowVramTips.Add("4. With 32 GB System RAM: turn ON --ple-io ram so Strata pins n-gram tables in RAM instead of stalling on SSD reads, and close GPU-heavy browser tabs / games before loading.");
        hw.LowVramTips.Add("5. On Inkling-2-Mini 8 GB: set Turbo-Max (16% skip) + DFlash 2 ON, and keep Pre-Allocate Full KV OFF so KV cache never evicts active experts.");
    }

    /// <summary>
    /// Builds an aggressive 8 GB VRAM + 32 GB RAM Turbo HardwareProfile for 8 GB GPUs.
    /// Preserves the actual machine's CPU core count &amp; RAM while applying tight 8 GB VRAM Turbo settings.
    /// </summary>
    public static HardwareProfile BuildLowVram8GbProfile(HardwareProfile actual)
    {
        var turbo = new HardwareProfile
        {
            CpuName = actual.CpuName,
            LogicalThreads = actual.LogicalThreads,
            EstimatedPhysicalCores = actual.EstimatedPhysicalCores,
            TotalRamGb = actual.TotalRamGb > 0 ? actual.TotalRamGb : 32.0,
            AvailableRamGb = actual.AvailableRamGb,
            DataDrive = actual.DataDrive,
            FreeDiskGb = actual.FreeDiskGb,
        };
        turbo.Gpus.Add(new GpuInfo
        {
            Name = actual.PrimaryGpu.VramGb <= 9.0 ? actual.PrimaryGpu.Name : $"{actual.PrimaryGpu.Name} [Small Cards Profile]",
            Vendor = actual.PrimaryGpu.Vendor == GpuVendor.Unknown ? GpuVendor.Nvidia : actual.PrimaryGpu.Vendor,
            VramGb = 8.0,
            DriverVersion = actual.PrimaryGpu.DriverVersion,
        });
        ComputeRecommendations(turbo);
        return turbo;
    }

    /// <summary>
    /// Builds the ideal ModelTweakState for a given Strata model tailored specifically to the detected HardwareProfile.
    /// </summary>
    public static ModelTweakState BuildOptimalTweakState(StrataService service, StrataModelConfig model, HardwareProfile hw, ModelTweakState existing)
    {
        var next = existing.Clone();

        void SetIfSupported(string id, bool value)
        {
            var feat = StrataService.AllFeatures.FirstOrDefault(f => f.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (feat is not null && service.IsFeatureSupported(feat, model))
                next.Flags[id] = value;
        }

        // Core speed features matched to hardware
        SetIfSupported("speed_qwen4_on_main", true);
        SetIfSupported("speed_kva", true);
        // Only enable lossy tail-skip on small/mid cards (<= 12 GB); high-VRAM GPUs keep 100% exact routing
        SetIfSupported("speed_tail_skip", hw.PrimaryGpu.VramGb <= 12.5);
        next.TailSkipRank = hw.RecommendedTailSkipRank;

        SetIfSupported("speed_adapt_async", hw.PrimaryGpu.VramGb >= 6.0);
        SetIfSupported("speed_adapt_fetch", hw.PrimaryGpu.VramGb >= 6.0);
        SetIfSupported("kv_grow", true);
        SetIfSupported("ple_io_ram", hw.RecommendPleIoRam);
        SetIfSupported("coupled_draft", true);
        SetIfSupported("mtp_q4_proj", true);
        SetIfSupported("prompt_cache_tail", true);
        SetIfSupported("speed_route_prior", hw.RecommendRoutePrior);

        // Inkling-2-Mini hardware-matched features
        SetIfSupported("inkling_turbo", true);
        next.InklingTurboMode = hw.RecommendedInklingMode;
        // CRITICAL for 8 GB cards: only pre-allocate full KV when VRAM >= 11 GB!
        SetIfSupported("inkling_kv_prealloc", hw.PrimaryGpu.Vendor == GpuVendor.Nvidia && hw.PrimaryGpu.VramGb >= 11.0);
        SetIfSupported("inkling_dflash2", true);
        SetIfSupported("inkling_fast_kernels", hw.PrimaryGpu.IsRadeonR9700);
        SetIfSupported("inkling_budget_cap_off", true);

        // Ling & HY-4
        SetIfSupported("ling_skip_medium", true);
        SetIfSupported("hy4_dfly2", true);

        // Qwen4 direct single-pass when effort is off (huge speed win on 8 GB!)
        SetIfSupported("loop_direct_t1", true);

        // Universal Hidden Server & DeepSeek Harness Agent Reliability Tweaks
        SetIfSupported("reasoning_loop_recovery", true);
        SetIfSupported("reasoning_close_retry", true);
        SetIfSupported("prevent_sleep", true);
        SetIfSupported("codex_compaction_cache", true);
        SetIfSupported("codex_thread_titles", true);

        return next;
    }

    /// <summary>
    /// Builds a zero-quality-loss speed preset ("Lossless Fast"): keeps every lossless VRAM, scheduling,
    /// prefetch, RAM-pinning, draft-sampling, and stability speedup ON while explicitly turning OFF all
    /// lossy expert-skipping and routing-approximation flags (Tail Skip, Route Prior, Inkling Turbo, Ling Skip).
    /// </summary>
    public static ModelTweakState BuildLosslessFastTweakState(StrataService service, StrataModelConfig model, HardwareProfile hw, ModelTweakState existing)
    {
        var next = BuildOptimalTweakState(service, model, hw, existing);

        void DisableIfSupported(string id)
        {
            var feat = StrataService.AllFeatures.FirstOrDefault(f => f.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (feat is not null && service.IsFeatureSupported(feat, model))
                next.Flags[id] = false;
        }

        // Disable all lossy routing approximations — 100% exact expert routing!
        DisableIfSupported("speed_tail_skip");
        DisableIfSupported("speed_route_prior");
        DisableIfSupported("inkling_turbo");
        DisableIfSupported("ling_skip_medium");

        return next;
    }
}
