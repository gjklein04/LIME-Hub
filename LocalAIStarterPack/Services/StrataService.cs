using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalAIStarterPack.Services;

public enum StrataModelFamily
{
    Qwen38FlashNext,
    Qwen38Swift,
    Qwen4Strata,
    Qwen4Gguf,
    Qwen36OrOrnith,
    Hy4Flash,
    Inkling2Mini,
    Ling32Air,
    Other,
}

public enum FeatureTab
{
    Speed,
    EspLoop,
    Hidden,
}

public enum FeatureScope
{
    AllModels,
    ControlVectorCapable,   // strata.exe-backed models (Qwen3.8, Swift, Qwen4 GGUF, Qwen4 main-route, Qwen3.6/Ornith)
    StrataExeWithPle,       // strata.exe with PLE n-gram table (Qwen3.8, Swift, Qwen4 GGUF / main-route)
    StrataExeEngine,        // strata.exe full engine (Qwen3.8, Swift, Qwen4 GGUF / main-route, Qwen3.6/Ornith)
    Qwen38NoArch,           // Qwen3.8-Flash-Next shape (512 experts, no arch): KVA, Route Prior
    QwenTailSkip,           // strata.exe CUDA/HIP tail skip (Qwen3.8, Swift, Qwen3.6/Ornith)
    Qwen4Only,              // Qwen4-35B-A3B (.strata & GGUF)
    Qwen4StrataOnly,        // Qwen4-35B-A3B .strata tiers (Compact / Balanced / Ultra)
    LoopCapable,            // Qwen4 (.strata & GGUF) + Qwen3.8 / Swift (.safetensors loop adapter)
    LoopCdCapable,          // strata.exe loop-cd flags (Qwen4 GGUF / main-route + Qwen3.8 / Swift)
    InklingOnly,            // Inkling-2-Mini
    Ling32Only,             // Ling-3.2-Air
    Hy4Only,                // Tencent HY-4 Flash
}

public enum FeatureSpeedVerdict
{
    Faster,
    SlowerHigherQuality,
    DependsOnVram,
    ReliabilityNeutral,
}

public sealed record StrataFeatureDefinition(
    string Id,
    string Title,
    string Subtitle,
    string CategoryTag,
    FeatureTab Tab,
    FeatureScope Scope,
    bool IncludedInMaxSpeed = false,
    string DetailedInfo = "",
    string SpeedImpact = "",
    string VramImpact = "",
    string BestFor = "",
    FeatureSpeedVerdict SpeedVerdict = FeatureSpeedVerdict.Faster,
    string QualityImpact = "");

public sealed record ControlVectorInfo(
    string FilePath,
    bool IsValidControlVector,
    int EmbeddingDim,
    int MinLayer,
    int MaxLayer,
    int TensorCount,
    string? ModelHint,
    string? ErrorMessage);

public sealed record LoadedModelInfo(
    string ModelId,
    string State,
    int Pid,
    string? ApiUrl,
    string? SourceConfigPath);

public sealed record StrataCatalogEntry(
    string CatalogKey,
    string DisplayName,
    string QuantSummary,
    string FamilyBadge,
    StrataModelFamily Family,
    string EngineLabel,
    string CapabilitiesSummary,
    string Description);

public sealed class StrataModelConfig
{
    public string FilePath { get; set; } = "";
    public string FileName => IsVirtualCatalogProfile ? $"{CatalogKey} (Preset)" : Path.GetFileName(FilePath);
    public string ModelName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string QuantTag { get; set; } = "";
    public string FamilyBadge { get; set; } = "";
    public string Arch { get; set; } = "";
    public string ExeRef { get; set; } = "";
    public string Backend { get; set; } = "cuda";
    public bool IsCustomBuild { get; set; }
    public bool IsVirtualCatalogProfile { get; set; }
    public string CatalogKey { get; set; } = "";
    public bool IsCurrentlyLoaded { get; set; }
    public string? LoadedState { get; set; }
    public string? VersionNote { get; set; }
    public bool UsesMainEngineRoute { get; set; }
    public List<string> Aliases { get; } = [];
    public DateTime LastWriteUtc { get; set; }
    public StrataModelFamily Family { get; set; }

    public bool RunsOnMainStrataExe =>
        Family is StrataModelFamily.Qwen38FlashNext
            or StrataModelFamily.Qwen38Swift
            or StrataModelFamily.Qwen4Gguf
            or StrataModelFamily.Qwen36OrOrnith
        || (Family == StrataModelFamily.Qwen4Strata && UsesMainEngineRoute);

    public bool UsesShippedEspVector => Family == StrataModelFamily.Qwen38FlashNext;
    public bool SupportsControlVector => RunsOnMainStrataExe && !Backend.Equals("metal", StringComparison.OrdinalIgnoreCase);
    public bool CanRouteVectorToMain => Family == StrataModelFamily.Qwen4Strata &&
        Backend.ToLowerInvariant() is "cuda" or "hip" or "sycl";
    public bool CanApplyVector(ModelTweakState draft) =>
        Family == StrataModelFamily.Qwen4Strata
            ? CanRouteVectorToMain && (draft.GetFlag("speed_qwen4_on_main") ||
                (UsesMainEngineRoute && !CurrentState.GetFlag("speed_qwen4_on_main")))
            : SupportsControlVector;
    public bool SupportsStrataExeFlags => RunsOnMainStrataExe;
    public bool SupportsPleIoRam =>
        Family is StrataModelFamily.Qwen38FlashNext
            or StrataModelFamily.Qwen38Swift
            or StrataModelFamily.Qwen4Gguf
        || (Family == StrataModelFamily.Qwen4Strata && UsesMainEngineRoute);

    public bool IsQwen4 => Family is StrataModelFamily.Qwen4Strata or StrataModelFamily.Qwen4Gguf;

    public bool SupportsLoop => Family switch
    {
        StrataModelFamily.Qwen4Strata => Backend.ToLowerInvariant() is "cuda" or "hip" or "metal" or "sycl",
        StrataModelFamily.Qwen4Gguf => Backend.ToLowerInvariant() is "cuda" or "metal",
        StrataModelFamily.Qwen38FlashNext or StrataModelFamily.Qwen38Swift => true,
        _ => false,
    };

    public bool SupportsLoopCd => Family is StrataModelFamily.Qwen38FlashNext or StrataModelFamily.Qwen38Swift;

    public bool IsCompactQwen4Strata =>
        Family == StrataModelFamily.Qwen4Strata &&
        (ModelName.Contains("compact", StringComparison.OrdinalIgnoreCase) ||
         QuantTag.Equals("Compact", StringComparison.OrdinalIgnoreCase));

    public int? ExpectedVectorDim => Family switch
    {
        StrataModelFamily.Qwen38FlashNext or StrataModelFamily.Qwen38Swift => 2560,
        StrataModelFamily.Qwen4Gguf or StrataModelFamily.Qwen4Strata or StrataModelFamily.Qwen36OrOrnith => 2048,
        _ => null,
    };

    public (string Start, string End) DefaultControlVectorLayerRange => Family switch
    {
        StrataModelFamily.Qwen4Gguf or StrataModelFamily.Qwen4Strata => ("12", "29"),
        StrataModelFamily.Qwen36OrOrnith => ("1", "39"),
        _ => ("4", "44"),
    };

    public string? ActiveControlVectorPath { get; set; }
    public string? ActiveLoopAdapterPath { get; set; }
    public bool HasBackup => !IsVirtualCatalogProfile && !string.IsNullOrEmpty(FilePath) && File.Exists(FilePath + ".bak");
    public string? ControlDir { get; set; }
    public string? ModelDirectory { get; set; }
    public ModelTweakState CurrentState { get; set; } = new();
}

// Compare the files discovered on disk, not the subset that parsed successfully.
// A partially written config should trigger one scan and another when it is completed.
public sealed class StrataConfigIndex
{
    private readonly Dictionary<string, (long Size, DateTime Written)> _files = new(StringComparer.OrdinalIgnoreCase);
    public IEnumerable<string> Paths => _files.Keys;

    public StrataConfigIndex(IEnumerable<string> directories)
    {
        foreach (var directory in directories)
        {
            try
            {
                foreach (var file in new DirectoryInfo(directory).EnumerateFiles("strata-*.json"))
                {
                    if (file.Name.Length <= "strata-.json".Length ||
                        file.Name.EndsWith(".shared-settings.json", StringComparison.OrdinalIgnoreCase)) continue;
                    _files[file.FullName] = (file.Length, file.LastWriteTimeUtc);
                }
            }
            catch (IOException) { /* Directory unavailable during a download or uninstall. */ }
            catch (UnauthorizedAccessException) { /* Skip inaccessible install directories. */ }
        }
    }

    public bool Matches(StrataConfigIndex other) =>
        _files.Count == other._files.Count &&
        _files.All(pair => other._files.TryGetValue(pair.Key, out var version) && version == pair.Value);
}

public sealed class StrataEnvironmentSnapshot
{
    public List<string> InstallDirectories { get; } = [];
    public StrataConfigIndex ConfigFiles { get; internal set; } = new([]);
    public List<StrataModelConfig> Models { get; } = [];
    public List<string> DownloadingModels { get; } = [];
    public string? ShippedEspVectorPath { get; set; }
    public long ShippedEspVectorBytes { get; set; }
    public bool ShippedEspVectorExists => !string.IsNullOrEmpty(ShippedEspVectorPath) && File.Exists(ShippedEspVectorPath);
    public List<ControlVectorInfo> DiscoveredVectors { get; } = [];
    public List<string> DiscoveredLoopAdapters { get; } = [];
    public string? StrataDesktopExePath { get; set; }
    public string? StrataDesktopVersion { get; set; }
    public string? ControlVersion { get; set; }
    public string? ControlDir { get; set; }
    public string? DataDir { get; set; }
    public bool IsDesktopRunning { get; set; }
    public bool IsEngineLoaded { get; set; }
    public string? LoadedEngineName { get; set; }
    public LoadedModelInfo? LoadedModel { get; set; }
    public string? LoadedModelConfigPath { get; set; }
}

public sealed class StrataModelEngineSettings
{
    /// <summary>Context length in tokens ("8192", "16384", "32768", "65536", "131072", "262144", "524288", "1048576", or "" for Auto).</summary>
    public string MaxContext { get; set; } = "";
    /// <summary>Detected maximum context ceiling from GGUF metadata or model config (null if unknown).</summary>
    public int? DetectedMaxContext { get; set; }
    /// <summary>KV cache quantization ("int8", "fp16", "q4", or "" for Auto).</summary>
    public string KvQuant { get; set; } = "";
    /// <summary>GPU-resident KV token window ("8192", "16384", "32768", "65536", "131072", "262144", "524288", "1048576", or "" for Auto).</summary>
    public string KvResident { get; set; } = "";
    /// <summary>VRAM reserve in MiB ("256", "512", "768", "1024", "2048", "4096", or "" for Auto).</summary>
    public string VramReserveMib { get; set; } = "";
    /// <summary>Resource profile ("auto", "performance", "balanced", "conservative").</summary>
    public string ResourceProfile { get; set; } = "auto";
    /// <summary>Prefill chunk size ("1024", "2048", "4096", "8192", or "" for Auto).</summary>
    public string PrefillChunk { get; set; } = "";
    /// <summary>CPU pool worker threads ("4", "8", "12", "14", "16", "24", "32", or "" for Auto).</summary>
    public string PoolWorkers { get; set; } = "";
    /// <summary>Thinking mode ("on", "off", or "" for Auto).</summary>
    public string Thinking { get; set; } = "";
    /// <summary>Reasoning effort ("off", "low", "medium", "high", or "" for Auto).</summary>
    public string Effort { get; set; } = "";
    /// <summary>Speculative drafting backend ("off", "mtp", "dflash2", or "" for Auto).</summary>
    public string Drafting { get; set; } = "";
    /// <summary>Speculative draft tokens ("2", "3", "4", or "" for Auto).</summary>
    public string SpecTokens { get; set; } = "";
    /// <summary>Vision sidecar mode ("cpu", "gpu", "off", or "" for Auto).</summary>
    public string VisionMode { get; set; } = "";
    /// <summary>Whether the model JSON exposes vision configuration or flags.</summary>
    public bool SupportsVisionConfig { get; set; }

    public StrataModelEngineSettings Clone() => (StrataModelEngineSettings)MemberwiseClone();
}

public sealed record OperationResult(bool Success, string Message);

public sealed class StrataService
{
    public const string Qwen4VectorFileName = "Qwen4-35B-A3B-experimental-speed-projection.gguf";
    public static string Qwen4VectorPath => Path.Combine(AppContext.BaseDirectory, "Adapters", Qwen4VectorFileName);
    public const string DefaultVectorFileName = "Qwen3.8-Flash-Next-experimental-speed-projection.gguf";
    public const string Qwen4LoopFileName = "Qwen4-35B-A3B-Loop.safetensors";
    public const string DefaultScale = "1.0";
    public const string DefaultMode = "project";
    public const string DefaultDir = "per-layer";

    public static readonly string[] EngineProcessNames =
    [
        "strata",
        "strata-q4-lite",
        "strata-hy4",
        "strata-inkling",
        "strata-ling32",
        "strata-dsv41",
    ];

    /// <summary>
    /// Full catalog of ALL Strata v0.2.30+ model families (including models not yet installed or updated).
    /// </summary>
    public static IReadOnlyList<StrataCatalogEntry> AllStrataModelCatalog { get; } =
    [
        new(
            CatalogKey: "qwen3.8-flash-next",
            DisplayName: "Qwen3.8-Flash-Next",
            QuantSummary: "Q2_0 / IQ2_XS / IQ3_XXS / IQ3_S / Coder / Unsloth / Gyro / NVFP4",
            FamilyBadge: "Qwen3.8",
            Family: StrataModelFamily.Qwen38FlashNext,
            EngineLabel: "strata.exe (CUDA / HIP / Metal / SYCL)",
            CapabilitiesSummary: "Shipped ESP • Max Speed (KVA + Tail Skip + KV Grow + PLE RAM) • Loop Adapter",
            Description: "Flagship 48-layer 512-expert MoE family with shipped ESP vector, KVA, MTP/DFlash2 drafting, and full speed switches."),
        new(
            CatalogKey: "swift-1.5",
            DisplayName: "Swift 1.5",
            QuantSummary: "IQ2_XS / IQ3_XXS / IQ3_S",
            FamilyBadge: "Swift 1.5",
            Family: StrataModelFamily.Qwen38Swift,
            EngineLabel: "strata.exe (Qwen3.8 Flash-Next engine)",
            CapabilitiesSummary: "Custom ESP (.gguf) • Max Speed (KVA + Tail Skip + KV Grow + PLE RAM) • Loop Adapter",
            Description: "Fine-tuned Qwen3.8-Flash-Next architecture supporting custom 2560-dim control vectors and all Flash-Next speed flags."),
        new(
            CatalogKey: "qwen4-35b-a3b-gguf",
            DisplayName: "Qwen4-35B-A3B (GGUF)",
            QuantSummary: "UD-Q4_K_XL / UD-IQ4_XS / UD-Q5..Q8_K_XL / GSQ-RCO IQ2..IQ3",
            FamilyBadge: "Qwen4 GGUF",
            Family: StrataModelFamily.Qwen4Gguf,
            EngineLabel: "strata.exe (q4_lite geometry)",
            CapabilitiesSummary: "ESP Control Vector (2048-dim) • 2–3 Step Loop + LoopCD • Max Speed Flags",
            Description: "Unsloth & ISTA-DASLab GGUF builds on strata.exe with full control vector, Loop adapter, LoopCD-Hidden, and VRAM tuning."),
        new(
            CatalogKey: "qwen4-35b-a3b-strata",
            DisplayName: "Qwen4-35B-A3B (.strata)",
            QuantSummary: "Compact / Balanced / Ultra (v3 & legacy v2)",
            FamilyBadge: "Qwen4 .strata",
            Family: StrataModelFamily.Qwen4Strata,
            EngineLabel: "strata-q4-lite or Main strata.exe (v0.2.30)",
            CapabilitiesSummary: "Main Engine Boost (2–3× Spill Speed) • 2–3 Step Loop • ESP on Main Route",
            Description: "Strata's native .strata quantization tiers. Enable STRATA_QWEN4_ON_MAIN=1 for 2–3× faster spill & main-engine features."),
        new(
            CatalogKey: "inkling-2-mini",
            DisplayName: "Inkling-2-Mini",
            QuantSummary: "SQ-10 / SQ-15 / SQv2-20 / GSQ-RCO-IQ3_S / GGUF",
            FamilyBadge: "Inkling-2",
            Family: StrataModelFamily.Inkling2Mini,
            EngineLabel: "strata-inkling (native shape engine)",
            CapabilitiesSummary: "Turbo / Turbo-Max Expert Skip • Prealloc KV • DFlash 2 • Uncap Thinking",
            Description: "Looped MoE architecture with native Turbo (3% skip) and Turbo-Max (16% skip) speed presets plus DFlash 2 drafting."),
        new(
            CatalogKey: "qwen3.6-35b-a3b",
            DisplayName: "Qwen3.6-35B-A3B",
            QuantSummary: "All qwen35moe GGUF builds",
            FamilyBadge: "Qwen3.6",
            Family: StrataModelFamily.Qwen36OrOrnith,
            EngineLabel: "strata.exe (qwen35moe)",
            CapabilitiesSummary: "Custom ESP (2048-dim) • Tail Skip • Async Swaps • KV Grow • Coupled Draft",
            Description: "40-layer qwen35moe GGUF family running on main strata.exe with control vectors and full CUDA/HIP speed tuning."),
        new(
            CatalogKey: "ornith-1.5-35b-a3b",
            DisplayName: "Ornith-1.5-35B-A3B",
            QuantSummary: "All Ornith-1.5 qwen35moe GGUF builds",
            FamilyBadge: "Ornith 1.5",
            Family: StrataModelFamily.Qwen36OrOrnith,
            EngineLabel: "strata.exe (qwen35moe)",
            CapabilitiesSummary: "Custom ESP (2048-dim) • Tail Skip • Async Swaps • KV Grow • Coupled Draft",
            Description: "Ornith-1.5 35B-A3B fine-tune on the qwen35moe strata.exe path with control vectors and full speed optimizations."),
        new(
            CatalogKey: "ling-3.2-air",
            DisplayName: "inclusionAI Ling-3.2-Air",
            QuantSummary: "SQ-96 (104B-A7.4B native .strata)",
            FamilyBadge: "Ling-3.2",
            Family: StrataModelFamily.Ling32Air,
            EngineLabel: "strata-ling32 (Tier A/B/C engine)",
            CapabilitiesSummary: "Expert Skip (--skip-tau 0.05) • MTP Sidecar • Hidden Server Tweaks",
            Description: "104B-A7.4B hybrid KDA/MLA model with native --skip-tau 0.05 expert-skip speed boost and adaptive MTP sidecar."),
        new(
            CatalogKey: "hy4-flash",
            DisplayName: "HY-4 Flash",
            QuantSummary: "SQ-64 / SQ-96 / SQ-128 (.strata) & GGUF",
            FamilyBadge: "HY-4 Flash",
            Family: StrataModelFamily.Hy4Flash,
            EngineLabel: "strata-hy4 / HY-4 GGUF engine",
            CapabilitiesSummary: "DFly2 Speculative Drafting • Hidden Server & Recovery Tweaks",
            Description: "HY-4 Flash with built-in DFly2 drafter, vision support, and all Strata hidden server reliability tweaks."),
    ];

    /// <summary>
    /// Complete curated registry of verified Strata v0.2.30 speed, ESP, looping, and hidden server features.
    /// </summary>
    public static IReadOnlyList<StrataFeatureDefinition> AllFeatures { get; } =
    [
        // === SPEED TAB ===
        new(
            Id: "speed_qwen4_on_main",
            Title: "Use Main Strata Engine (2–3× Spill Speed)",
            Subtitle: "Routes Qwen4 .strata tiers through main strata.exe (STRATA_QWEN4_ON_MAIN=1)",
            CategoryTag: "v0.2.30",
            Tab: FeatureTab.Speed,
            Scope: FeatureScope.Qwen4StrataOnly,
            IncludedInMaxSpeed: true,
            DetailedInfo: "Routes Qwen4 .strata tiers through Strata's flagship strata.exe engine instead of the legacy lite binary. Unlocks async expert prefetch, Dynamic KV Grow, 4-bit MTP, Control Vectors, and much faster CPU/RAM spillover.",
            SpeedImpact: "FASTER: +100% to +200% tok/s when experts spill to RAM",
            VramImpact: "Neutral / better VRAM packing with KV Grow + 4-bit MTP",
            BestFor: "All Qwen4-35B-A3B .strata users — essential on 8–12 GB GPUs",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Zero quality loss — identical math, faster engine"),
        new(
            Id: "speed_kva",
            Title: "Faster Long Prompts (KVA)",
            Subtitle: "Accelerates very long prompt prefill on Qwen3.8-Flash-Next (STRATA_KVA=1)",
            CategoryTag: "PREFILL",
            Tab: FeatureTab.Speed,
            Scope: FeatureScope.Qwen38NoArch,
            IncludedInMaxSpeed: true,
            DetailedInfo: "Enables Key-Value Attention acceleration kernels during long-context prompt ingestion (prefill). Cuts wait time before the first token appears when pasting large codebases, docs, or multi-turn agent histories.",
            SpeedImpact: "FASTER: +15% to +35% faster Time-to-First-Token on long prompts",
            VramImpact: "Minimal (<50 MiB)",
            BestFor: "Coding agents & long multi-file conversations",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Zero quality loss"),
        new(
            Id: "speed_tail_skip",
            Title: "Skip Rarely Used Experts (Tail Skip)",
            Subtitle: "Skips low-weight non-GPU experts for faster decode (STRATA_ROUTE_TAIL_SKIP)",
            CategoryTag: "SPEED",
            Tab: FeatureTab.Speed,
            Scope: FeatureScope.QwenTailSkip,
            IncludedInMaxSpeed: true,
            DetailedInfo: "In MoE models, the lowest-ranked active experts contribute very little to the next token yet often sit in slower system RAM on 8–12 GB GPUs. Tail Skip drops spilled tail experts above the chosen rank (Rank 7 = balanced, Rank 5–6 = big boost on 8 GB GPUs).",
            SpeedImpact: "FASTER: +20% to +55% faster decode (huge win at Rank 5–6 on 8 GB)",
            VramImpact: "0 MiB extra VRAM (cuts slow CPU/PCIe round-trips)",
            BestFor: "Spilled MoE setups — Rank 5 on 8 GB GPUs, Rank 7 on 16–24 GB GPUs",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Negligible at Rank 7; very tiny tradeoff at Rank 5 for much faster speed"),
        new(
            Id: "speed_adapt_async",
            Title: "Async Adaptive VRAM Expert Swaps",
            Subtitle: "Overlaps adaptive expert transfers between verify windows (STRATA_ADAPT_ASYNC=1)",
            CategoryTag: "GPU",
            Tab: FeatureTab.Speed,
            Scope: FeatureScope.StrataExeEngine,
            IncludedInMaxSpeed: true,
            DetailedInfo: "Uses a dedicated asynchronous GPU copy stream so hot MoE experts swap into VRAM in the background while the GPU finishes math instead of stalling between speculative verify windows.",
            SpeedImpact: "FASTER: +8% to +25% smoother decode & fewer PCIe hitches",
            VramImpact: "Neutral (reuses existing adaptive VRAM pool)",
            BestFor: "All GPUs with ≥6 GB VRAM running spilled MoE models",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Zero quality loss"),
        new(
            Id: "speed_adapt_fetch",
            Title: "Adaptive Expert Prefetching",
            Subtitle: "Prefetches predicted hot experts into VRAM (+4–43% decode, STRATA_ADAPT_FETCH=2)",
            CategoryTag: "GPU",
            Tab: FeatureTab.Speed,
            Scope: FeatureScope.StrataExeEngine,
            IncludedInMaxSpeed: true,
            DetailedInfo: "Predicts which experts upcoming layers will activate and prefetches them across PCIe before the layer needs them. Pairs with Async VRAM Swaps to hide RAM-to-GPU transfer latency on 8–16 GB cards.",
            SpeedImpact: "FASTER: +4% to +43% faster decode on spilled models",
            VramImpact: "Small temporary staging buffer in VRAM",
            BestFor: "All 8 GB–24 GB GPUs whenever model size exceeds VRAM",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Zero quality loss"),
        new(
            Id: "kv_grow",
            Title: "Dynamic KV Cache Growth",
            Subtitle: "Grows KV VRAM on demand so more experts stay resident on GPU (--kv-grow)",
            CategoryTag: "VRAM",
            Tab: FeatureTab.Speed,
            Scope: FeatureScope.StrataExeEngine,
            IncludedInMaxSpeed: true,
            DetailedInfo: "Instead of reserving a giant empty KV cache block at startup, Strata allocates KV memory incrementally as the conversation grows — freeing gigabytes of VRAM up front so more MoE experts live permanently on the GPU.",
            SpeedImpact: "FASTER: +15% to +40% faster decode due to higher GPU residency",
            VramImpact: "Saves 1–4 GB VRAM at startup (huge win on 8 GB GPUs)",
            BestFor: "Mandatory on 8–12 GB GPUs; strongly recommended on all GPUs",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Zero quality loss"),
        new(
            Id: "ple_io_ram",
            Title: "Lock N-Gram PLE Table in RAM",
            Subtitle: "Zero SSD I/O during prompt and token decode (--ple-io ram)",
            CategoryTag: "RAM",
            Tab: FeatureTab.Speed,
            Scope: FeatureScope.StrataExeWithPle,
            IncludedInMaxSpeed: true,
            DetailedInfo: "Loads the Per-Layer Embedding (PLE) n-gram lookup table directly into system RAM instead of reading from disk. Completely eliminates random SSD read stutters during generation.",
            SpeedImpact: "FASTER: +10% to +30% smoother decode (eliminates SSD stalls)",
            VramImpact: "0 MiB VRAM — uses ~3–6 GB system RAM (keep OFF on 16 GB PCs)",
            BestFor: "PCs with 32 GB+ System RAM",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Zero quality loss"),
        new(
            Id: "coupled_draft",
            Title: "Coupled Draft Sampling",
            Subtitle: "Higher speculative MTP acceptance under sampling (--coupled-draft)",
            CategoryTag: "DRAFT",
            Tab: FeatureTab.Speed,
            Scope: FeatureScope.StrataExeEngine,
            IncludedInMaxSpeed: true,
            DetailedInfo: "Couples the Multi-Token Prediction (MTP) drafter's probability distribution with the target model during non-zero temperature sampling, increasing accepted tokens per pass without changing output distribution.",
            SpeedImpact: "FASTER: +10% to +25% faster generation at temperature > 0",
            VramImpact: "0 MiB extra VRAM",
            BestFor: "All models using MTP speculative decoding",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Mathematically lossless — zero quality loss"),
        new(
            Id: "mtp_q4_proj",
            Title: "4-Bit Compressed MTP Projections",
            Subtitle: "Cuts MTP draft VRAM usage so extra experts fit on GPU (--mtp-q4 proj)",
            CategoryTag: "VRAM",
            Tab: FeatureTab.Speed,
            Scope: FeatureScope.StrataExeEngine,
            IncludedInMaxSpeed: true,
            DetailedInfo: "Quantizes the Multi-Token Prediction (MTP) drafter's projection matrices to 4-bit on GPU, shrinking drafter VRAM footprint and handing that freed VRAM straight back to resident MoE experts.",
            SpeedImpact: "FASTER: +5% to +15% faster on tight VRAM cards (more GPU experts)",
            VramImpact: "Saves ~300–600 MiB VRAM",
            BestFor: "Essential on 8–16 GB GPUs; free VRAM savings on 24 GB+ GPUs too",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Zero output quality loss (draft tokens are always verified by main model)"),
        new(
            Id: "prompt_cache_tail",
            Title: "Prompt Cache Tail Checkpoint",
            Subtitle: "Adds an extra prompt cache checkpoint near prompt end (--prompt-cache-tail)",
            CategoryTag: "CACHE",
            Tab: FeatureTab.Speed,
            Scope: FeatureScope.StrataExeEngine,
            IncludedInMaxSpeed: true,
            DetailedInfo: "Places a KV prompt-cache snapshot near the end of your prompt so follow-up agent tool calls and chat edits reuse almost the entire KV cache instead of re-prefilling thousands of tokens from scratch.",
            SpeedImpact: "FASTER: 2× to 8× faster follow-up turn prefill in coding agents",
            VramImpact: "Negligible",
            BestFor: "Multi-turn coding agents & iterative editing",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Zero quality loss"),
        new(
            Id: "speed_route_prior",
            Title: "Residency-Biased Routing (8–12 GB Cards)",
            Subtitle: "Strongly prefers GPU-resident experts — big speed boost on 8–12 GB GPUs (STRATA_ROUTE_PRIOR=1.5)",
            CategoryTag: "8-12GB",
            Tab: FeatureTab.Speed,
            Scope: FeatureScope.Qwen38NoArch,
            IncludedInMaxSpeed: false,
            DetailedInfo: "Adds a routing bias (+1.5) toward MoE experts already sitting in GPU VRAM when scores are close, dramatically cutting expensive CPU/PCIe expert trips on 8–12 GB cards.",
            SpeedImpact: "FASTER: +25% to +65% faster decode on 8 GB & 12 GB GPUs",
            VramImpact: "0 MiB extra VRAM (boosts GPU cache hit rate)",
            BestFor: "Highly recommended on 8 GB & 12 GB GPUs; leave OFF on 24 GB+ GPUs",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Slight routing shift when scores tie — minor tradeoff for huge 8 GB speed win"),

        // Inkling-2-Mini Speed Boosters
        new(
            Id: "inkling_turbo",
            Title: "Inkling Turbo Expert Skip",
            Subtitle: "Skips lowest-impact experts on Inkling-2-Mini (STRATA_INK_TAIL_SKIP=turbo / turbo-max)",
            CategoryTag: "TURBO",
            Tab: FeatureTab.Speed,
            Scope: FeatureScope.InklingOnly,
            IncludedInMaxSpeed: true,
            DetailedInfo: "Native Inkling-2-Mini speed preset that skips low-contribution routed experts. 'Turbo' (3% skip) is virtually lossless; 'Turbo-Max' (16% skip) delivers major tok/s gains on 8 GB GPUs.",
            SpeedImpact: "FASTER: +12% (Turbo) to +38% (Turbo-Max) faster decode",
            VramImpact: "0 MiB extra VRAM",
            BestFor: "Turbo on 16–24 GB GPUs; Turbo-Max on 8–12 GB GPUs",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Virtually lossless on Turbo; minor tradeoff on Turbo-Max"),
        new(
            Id: "inkling_kv_prealloc",
            Title: "Pre-Allocate Full KV Cache (12 GB+ GPUs)",
            Subtitle: "Maps full context KV up front on 12 GB+ GPUs (STRATA_INK_KV_PREALLOC=1)",
            CategoryTag: "12GB+",
            Tab: FeatureTab.Speed,
            Scope: FeatureScope.InklingOnly,
            IncludedInMaxSpeed: true,
            DetailedInfo: "Allocates the entire Inkling KV cache buffer at model load so the GPU never pauses to reallocate mid-conversation. WARNING: On 8 GB GPUs, turning this ON starves model weights and makes generation SLOWER!",
            SpeedImpact: "FASTER on 12–24 GB GPUs; CAN SLOW DOWN 8 GB GPUs if enabled",
            VramImpact: "Reserves full context KV up front — keep OFF on 8 GB GPUs",
            BestFor: "12 GB–24 GB+ GPUs only (disable on 8 GB cards)",
            SpeedVerdict: FeatureSpeedVerdict.DependsOnVram,
            QualityImpact: "Zero quality loss"),
        new(
            Id: "inkling_dflash2",
            Title: "Force DFlash 2 Speculative Drafter",
            Subtitle: "Always runs DFlash 2 drafter when dflash2.safetensors is present (drafting: dflash2)",
            CategoryTag: "DRAFT",
            Tab: FeatureTab.Speed,
            Scope: FeatureScope.InklingOnly,
            IncludedInMaxSpeed: true,
            DetailedInfo: "Forces Inkling-2-Mini's ultra-lightweight DFlash 2 speculative decoding drafter to predict multiple tokens per forward pass with identical output quality.",
            SpeedImpact: "FASTER: +35% to +80% faster generation speed",
            VramImpact: "Very small (~150–300 MiB)",
            BestFor: "All Inkling-2-Mini users on every GPU tier",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Lossless — identical output tokens"),
        new(
            Id: "inkling_fast_kernels",
            Title: "Fast GPU Kernel Set (Supported HIP GPUs)",
            Subtitle: "Enables GPU fast kernel pack (STRATA_INK_FAST_KERNELS=1; no-op on other GPUs)",
            CategoryTag: "HIP",
            Tab: FeatureTab.Speed,
            Scope: FeatureScope.InklingOnly,
            IncludedInMaxSpeed: false,
            DetailedInfo: "Activates specialized fused HIP matmul kernels compiled for supported workstation GPUs. Safely ignored on other GPUs.",
            SpeedImpact: "FASTER: +15% to +30% on supported HIP workstation GPUs",
            VramImpact: "0 MiB extra VRAM",
            BestFor: "Supported HIP workstation GPUs only",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Zero quality loss"),

        // Ling-3.2-Air Speed Boosters
        new(
            Id: "ling_skip_medium",
            Title: "Expert Skip — Medium Speed Boost",
            Subtitle: "Skips least-significant routed experts per token (--skip-tau 0.05)",
            CategoryTag: "SPEED",
            Tab: FeatureTab.Speed,
            Scope: FeatureScope.Ling32Only,
            IncludedInMaxSpeed: true,
            DetailedInfo: "Sets Ling-3.2-Air's dynamic routing threshold (--skip-tau 0.05) to prune near-zero probability experts per token, accelerating the 104B-A7.4B hybrid engine.",
            SpeedImpact: "FASTER: +18% to +35% faster decode",
            VramImpact: "0 MiB extra VRAM",
            BestFor: "All Ling-3.2-Air configurations",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Minimal impact — only skips near-zero weight experts"),

        // HY-4 Flash Speed Boosters
        new(
            Id: "hy4_dfly2",
            Title: "DFly2 Native Speculative Drafter",
            Subtitle: "Uses HY-4 Flash's built-in DFly2 drafter (drafting: dfly2)",
            CategoryTag: "DRAFT",
            Tab: FeatureTab.Speed,
            Scope: FeatureScope.Hy4Only,
            IncludedInMaxSpeed: true,
            DetailedInfo: "Runs HY-4 Flash's native DFly2 speculative decoder to verify multiple tokens in parallel per step with identical output quality.",
            SpeedImpact: "FASTER: +40% to +90% faster decode",
            VramImpact: "Small (~200 MiB)",
            BestFor: "All HY-4 Flash users (recommended always ON)",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Lossless — identical output tokens"),

        // === ESP & LOOP TAB ===
        new(
            Id: "esp",
            Title: "Control Vector / Speed Projection (ESP)",
            Subtitle: "Applies a residual-stream .gguf control vector (--control-vector-scaled)",
            CategoryTag: "CVEC",
            Tab: FeatureTab.EspLoop,
            Scope: FeatureScope.ControlVectorCapable,
            DetailedInfo: "A control vector changes how the model responds. The supplied projection vectors can reduce refusals and change ordinary answers. Use only a vector made for this model. Switch it off and apply to restore the normal behavior.",
            SpeedImpact: "Depends on the model and reply length",
            VramImpact: "Small",
            BestFor: "Testing a model-specific GGUF control vector",
            SpeedVerdict: FeatureSpeedVerdict.ReliabilityNeutral,
            QualityImpact: "May reduce accuracy or increase unsafe responses."),
        new(
            Id: "loop_enabled",
            Title: "Loop (2 steps)",
            Subtitle: "Loops over hidden states for higher reasoning quality with shorter thinking",
            CategoryTag: "LOOP",
            Tab: FeatureTab.EspLoop,
            Scope: FeatureScope.LoopCapable,
            DetailedInfo: "Runs core transformer layers 2–3 recurrent passes per token via a tiny .safetensors adapter, boosting math & coding reasoning depth. Trades raw per-token speed for much smarter reasoning.",
            SpeedImpact: "SLOWER PER TOKEN: -25% to -45% tok/s (sometimes offset by shorter thinking)",
            VramImpact: "Small (~100–250 MiB)",
            BestFor: "Hard coding / math on 12–24 GB GPUs (keep OFF on 8 GB if prioritizing speed)",
            SpeedVerdict: FeatureSpeedVerdict.SlowerHigherQuality,
            QualityImpact: "IMPROVES reasoning, math & coding accuracy"),
        new(
            Id: "loop_direct_t1",
            Title: "Bypass Loop When Effort Is Off",
            Subtitle: "Runs single-pass speed when Effort is Off even with Loop enabled (loop_direct_t1)",
            CategoryTag: "QWEN4",
            Tab: FeatureTab.EspLoop,
            Scope: FeatureScope.Qwen4Only,
            DetailedInfo: "Lets you keep the Qwen4 Loop adapter installed while automatically skipping extra loop passes whenever reasoning Effort is Off — restoring full single-pass speed for quick replies.",
            SpeedImpact: "FASTER: Restores full 1× speed when Effort is Off",
            VramImpact: "0 MiB extra VRAM",
            BestFor: "All Qwen4 users with a Loop adapter",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Zero impact when Effort is On; fast normal replies when Effort is Off"),
        new(
            Id: "loop_cd_thinking",
            Title: "Gate LoopCD-Hidden to Thinking Only",
            Subtitle: "Applies LoopCD-Hidden contrast only inside <think>...</think> spans (--loop-cd-thinking)",
            CategoryTag: "LOOPCD",
            Tab: FeatureTab.EspLoop,
            Scope: FeatureScope.LoopCdCapable,
            DetailedInfo: "Restricts Loop Contrastive Decoding (LoopCD) to internal <think> reasoning tokens so the final user-facing answer stays fast and natural.",
            SpeedImpact: "FASTER final answer emission when LoopCD ω > 0",
            VramImpact: "0 MiB extra VRAM",
            BestFor: "Users tuning LoopCD ω (0.25–0.75) for stronger reasoning",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Keeps final response prose clean while boosting thinking depth"),

        // === HIDDEN SERVER TAB ===
        new(
            Id: "reasoning_loop_recovery",
            Title: "Reasoning Loop Recovery",
            Subtitle: "Detect repeated thinking and recover or stop. No adapter required.",
            CategoryTag: "ALL",
            Tab: FeatureTab.Hidden,
            Scope: FeatureScope.AllModels,
            DetailedInfo: "Monitors <think> output for repetitive circular reasoning loops. When detected, Strata cleanly breaks the loop and prompts the model to emit the final answer instead of wasting minutes.",
            SpeedImpact: "NO COST (prevents multi-minute wasted generations on stuck prompts)",
            VramImpact: "0 MiB extra VRAM",
            BestFor: "All models & coding agents (recommended always ON)",
            SpeedVerdict: FeatureSpeedVerdict.ReliabilityNeutral,
            QualityImpact: "Recovers stuck answers cleanly without degrading normal replies"),
        new(
            Id: "reasoning_close_retry",
            Title: "Auto-Close Stuck Thinking",
            Subtitle: "If a reply stops inside <think>, closes thinking once and finishes the reply",
            CategoryTag: "ALL",
            Tab: FeatureTab.Hidden,
            Scope: FeatureScope.AllModels,
            DetailedInfo: "If a model runs out of thinking budget or hits stop prematurely inside a <think> block, Strata automatically injects </think> and finishes generating the actual response or tool call.",
            SpeedImpact: "NO COST (avoids having to re-run entire failed turns)",
            VramImpact: "0 MiB extra VRAM",
            BestFor: "All reasoning models used with DeepSeek Harness",
            SpeedVerdict: FeatureSpeedVerdict.ReliabilityNeutral,
            QualityImpact: "Prevents blank / cut-off replies"),
        new(
            Id: "prevent_sleep",
            Title: "Prevent PC Sleep While Generating",
            Subtitle: "Keeps Windows awake during long Strata responses (prevent_sleep)",
            CategoryTag: "ALL",
            Tab: FeatureTab.Hidden,
            Scope: FeatureScope.AllModels,
            DetailedInfo: "Holds a Windows wake lock only while Strata is actively generating tokens, preventing your PC from sleeping mid-task during long autonomous sessions.",
            SpeedImpact: "NO COST (prevents interrupted runs)",
            VramImpact: "0 MiB extra VRAM",
            BestFor: "Multi-step autonomous agent sessions",
            SpeedVerdict: FeatureSpeedVerdict.ReliabilityNeutral,
            QualityImpact: "None — system sleep resumes automatically when idle"),
        new(
            Id: "codex_compaction_cache",
            Title: "Coding Agent Compaction Cache",
            Subtitle: "Keeps prompt cache warm across coding-agent context compactions",
            CategoryTag: "ALL",
            Tab: FeatureTab.Hidden,
            Scope: FeatureScope.AllModels,
            DetailedInfo: "Preserves reusable prefix KV cache entries across agent conversation compactions/summaries so coding agents don't stall re-reading the entire system prompt & tool list.",
            SpeedImpact: "FASTER: Cuts post-compaction pause from 30s+ down to 1–3s",
            VramImpact: "Minimal",
            BestFor: "Essential for DeepSeek Harness & coding agents (especially on 8 GB GPUs)",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Zero quality loss"),
        new(
            Id: "codex_thread_titles",
            Title: "Instant Agent Thread Titles",
            Subtitle: "Answers background thread-title requests without stalling the GPU engine",
            CategoryTag: "ALL",
            Tab: FeatureTab.Hidden,
            Scope: FeatureScope.AllModels,
            DetailedInfo: "Intercepts tiny background 'generate a short chat title' requests so they don't evict your main conversation's KV prompt cache or stall active GPU generation.",
            SpeedImpact: "FASTER: Prevents sudden 10–30s prompt-cache eviction stalls",
            VramImpact: "0 MiB extra VRAM",
            BestFor: "All coding agent & multi-thread chat users",
            SpeedVerdict: FeatureSpeedVerdict.Faster,
            QualityImpact: "Zero impact on main chat quality"),
        new(
            Id: "inkling_budget_cap_off",
            Title: "Uncap Agent Thinking Budgets",
            Subtitle: "Honors AI agent thinking budgets without capping (inkling_budget_cap: false)",
            CategoryTag: "INK",
            Tab: FeatureTab.Hidden,
            Scope: FeatureScope.InklingOnly,
            DetailedInfo: "Disables Strata's default thinking-token ceiling on Inkling-2-Mini so coding agents can request full deep reasoning budgets on complex tasks.",
            SpeedImpact: "CAN TAKE LONGER when agents request very deep thinking budgets",
            VramImpact: "0 MiB extra VRAM",
            BestFor: "Inkling-2-Mini complex coding & reasoning sessions",
            SpeedVerdict: FeatureSpeedVerdict.SlowerHigherQuality,
            QualityImpact: "Allows deeper multi-step reasoning when requested"),
    ];

    private static readonly HashSet<string> CvecFlags = new(StringComparer.OrdinalIgnoreCase)
    {
        "--control-vector",
        "--control-vector-scaled",
        "--control-vector-layer-range",
        "--cvec-mode",
        "--cvec-dir",
    };

    private static readonly HashSet<string> AllLoopFlags = new(StringComparer.OrdinalIgnoreCase)
    {
        "--loop-adapter",
        "--loop-passes",
        "--loop-coda",
        "--loop-direct-t1",
        "--loop",
        "--loop-file",
    };

    private static readonly HashSet<string> LoopCdFlags = new(StringComparer.OrdinalIgnoreCase)
    {
        "--loop-cd-omega",
        "--loop-cd-thinking",
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public bool IsFeatureVisibleForModel(StrataFeatureDefinition feature, StrataModelConfig model) =>
        feature.Scope switch
        {
            FeatureScope.AllModels => true,
            FeatureScope.ControlVectorCapable => true, // Always visible in ESP tab (shows clear N/A or Main-Engine tip on standalone engines)
            FeatureScope.LoopCapable => true,          // Always visible in ESP & Loop tab (shows clear N/A on models without loop adapters)
            FeatureScope.StrataExeEngine => model.SupportsStrataExeFlags,
            FeatureScope.StrataExeWithPle => model.SupportsPleIoRam,
            FeatureScope.Qwen38NoArch => model.Family is StrataModelFamily.Qwen38FlashNext or StrataModelFamily.Qwen38Swift,
            FeatureScope.QwenTailSkip => model.Family is StrataModelFamily.Qwen38FlashNext or StrataModelFamily.Qwen38Swift or StrataModelFamily.Qwen36OrOrnith,
            FeatureScope.Qwen4Only => model.Family is StrataModelFamily.Qwen4Strata or StrataModelFamily.Qwen4Gguf,
            FeatureScope.Qwen4StrataOnly => model.Family == StrataModelFamily.Qwen4Strata,
            FeatureScope.LoopCdCapable => model.SupportsLoopCd,
            FeatureScope.InklingOnly => model.Family == StrataModelFamily.Inkling2Mini,
            FeatureScope.Ling32Only => model.Family == StrataModelFamily.Ling32Air,
            FeatureScope.Hy4Only => model.Family == StrataModelFamily.Hy4Flash,
            _ => false,
        };

    public bool IsFeatureSupported(StrataFeatureDefinition feature, StrataModelConfig model) =>
        feature.Scope switch
        {
            FeatureScope.AllModels => true,
            FeatureScope.ControlVectorCapable => model.SupportsControlVector,
            FeatureScope.StrataExeEngine => model.SupportsStrataExeFlags,
            FeatureScope.StrataExeWithPle => model.SupportsPleIoRam,
            FeatureScope.Qwen38NoArch => model.Family is StrataModelFamily.Qwen38FlashNext or StrataModelFamily.Qwen38Swift,
            FeatureScope.QwenTailSkip => model.Family is StrataModelFamily.Qwen38FlashNext or StrataModelFamily.Qwen38Swift or StrataModelFamily.Qwen36OrOrnith,
            FeatureScope.Qwen4Only => model.Family is StrataModelFamily.Qwen4Strata or StrataModelFamily.Qwen4Gguf,
            FeatureScope.Qwen4StrataOnly => model.Family == StrataModelFamily.Qwen4Strata,
            FeatureScope.LoopCapable => model.SupportsLoop,
            FeatureScope.LoopCdCapable => model.SupportsLoopCd,
            FeatureScope.InklingOnly => model.Family == StrataModelFamily.Inkling2Mini,
            FeatureScope.Ling32Only => model.Family == StrataModelFamily.Ling32Air,
            FeatureScope.Hy4Only => model.Family == StrataModelFamily.Hy4Flash,
            _ => false,
        };

    public ModelTweakState BuildMaxSpeedState(StrataModelConfig model, ModelTweakState current)
    {
        var next = current.Clone();
        foreach (var feat in AllFeatures.Where(f => f.Tab == FeatureTab.Speed && IsFeatureSupported(f, model)))
        {
            if (feat.IncludedInMaxSpeed)
                next.Flags[feat.Id] = true;
        }
        if (string.IsNullOrWhiteSpace(next.TailSkipRank) || next.TailSkipRank == "0")
            next.TailSkipRank = "7";
        if (string.IsNullOrWhiteSpace(next.InklingTurboMode))
            next.InklingTurboMode = "turbo";
        next.Flags["reasoning_loop_recovery"] = true;
        next.Flags["reasoning_close_retry"] = true;
        return next;
    }

    public ModelTweakState BuildStockState(StrataModelConfig model)
    {
        var stock = new ModelTweakState();
        if (model.Family == StrataModelFamily.Hy4Flash)
            stock.Flags["hy4_dfly2"] = true;
        return stock;
    }

    public StrataModelConfig CreateVirtualCatalogModel(StrataCatalogEntry entry, ModelTweakState? savedPreset)
    {
        var model = new StrataModelConfig
        {
            IsVirtualCatalogProfile = true,
            CatalogKey = entry.CatalogKey,
            ModelName = entry.CatalogKey,
            DisplayName = entry.DisplayName,
            QuantTag = "Catalog Profile",
            FamilyBadge = entry.FamilyBadge,
            Family = entry.Family,
            Backend = "cuda",
            UsesMainEngineRoute = savedPreset?.GetFlag("speed_qwen4_on_main") ?? false,
            CurrentState = savedPreset?.Clone() ?? new ModelTweakState(),
        };

        var (ds, de) = model.DefaultControlVectorLayerRange;
        if (string.IsNullOrWhiteSpace(model.CurrentState.EspLayerStart)) model.CurrentState.EspLayerStart = ds;
        if (string.IsNullOrWhiteSpace(model.CurrentState.EspLayerEnd)) model.CurrentState.EspLayerEnd = de;

        return model;
    }

    public static string CatalogKeyForFamily(StrataModelConfig model) => model.Family switch
    {
        StrataModelFamily.Qwen38FlashNext => "qwen3.8-flash-next",
        StrataModelFamily.Qwen38Swift => "swift-1.5",
        StrataModelFamily.Qwen4Gguf => "qwen4-35b-a3b-gguf",
        StrataModelFamily.Qwen4Strata => "qwen4-35b-a3b-strata",
        StrataModelFamily.Inkling2Mini => "inkling-2-mini",
        StrataModelFamily.Qwen36OrOrnith => model.ModelName.StartsWith("ornith", StringComparison.OrdinalIgnoreCase)
            ? "ornith-1.5-35b-a3b"
            : "qwen3.6-35b-a3b",
        StrataModelFamily.Ling32Air => "ling-3.2-air",
        StrataModelFamily.Hy4Flash => "hy4-flash",
        _ => model.ModelName,
    };

    public string? ResolveEffectiveVectorPath(StrataModelConfig model, StrataEnvironmentSnapshot snap, string? overrideVectorPath = null)
    {
        // Matching width alone is insufficient (Qwen4, Qwen3.6 and Ornith share 2048).
        // Custom vectors require a deliberate choice for this specific model.
        var chosen = overrideVectorPath ?? model.CurrentState.CustomVectorPath ?? model.ActiveControlVectorPath;
        if (!string.IsNullOrWhiteSpace(chosen))
        {
            if (File.Exists(chosen)) return Path.GetFullPath(chosen);
            // A moved app can rediscover the same bundled file. Never silently
            // replace a missing custom vector with a refusal projection.
            var file = Path.GetFileName(chosen);
            if (!file.Equals(model.IsQwen4 ? Qwen4VectorFileName : DefaultVectorFileName,
                    StringComparison.OrdinalIgnoreCase)) return null;
        }
        if (model.IsQwen4 && File.Exists(Qwen4VectorPath)) return Qwen4VectorPath;
        if (model.UsesShippedEspVector && snap.ShippedEspVectorExists) return snap.ShippedEspVectorPath;
        return null;
    }

    public static string? VectorIssue(StrataModelConfig model, ControlVectorInfo info)
    {
        if (!info.IsValidControlVector) return info.ErrorMessage ?? "Invalid GGUF control vector.";
        if (info.EmbeddingDim != model.ExpectedVectorDim)
            return $"This vector is {info.EmbeddingDim}-dimensional. {model.DisplayName} needs {model.ExpectedVectorDim}.";
        var name = Path.GetFileName(info.FilePath);
        if ((!model.IsQwen4 && name.Equals(Qwen4VectorFileName, StringComparison.OrdinalIgnoreCase)) ||
            (!model.UsesShippedEspVector && name.Equals(DefaultVectorFileName, StringComparison.OrdinalIgnoreCase)))
            return "This projection belongs to a different model family.";
        int last = model.ExpectedVectorDim == 2560 ? 47 : 39;
        if (info.MinLayer < 1 || info.MaxLayer > last)
            return $"This model accepts vector layers 1–{last}.";
        if (info.FilePath.Equals(Qwen4VectorPath, StringComparison.OrdinalIgnoreCase))
        {
            using var stream = File.OpenRead(info.FilePath);
            if (Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(stream)) !=
                "c457b10f1e9996c04fde29cdb7aef5f7d63ab0920785f89b6958f5bb8c0704de")
                return "The bundled Qwen4 vector failed verification. Restore the Adapters folder.";
        }
        return null;
    }

    public string? ResolveEffectiveLoopAdapterPath(StrataModelConfig model, StrataEnvironmentSnapshot snap, string? overrideLoopPath = null)
    {
        if (!model.SupportsLoop) return null;
        foreach (var path in new[] { overrideLoopPath, model.CurrentState.CustomLoopAdapterPath, model.ActiveLoopAdapterPath })
            if (StrataLoopAdapter.Matches(model, path)) return Path.GetFullPath(path!);

        if (model.IsQwen4)
        {
            if (!string.IsNullOrWhiteSpace(model.ModelDirectory))
            {
                var side = Path.Combine(model.ModelDirectory, Qwen4LoopFileName);
                if (StrataLoopAdapter.Matches(model, side)) return side;
            }
            if (StrataLoopAdapter.Matches(model, StrataLoopAdapter.CachePath)) return StrataLoopAdapter.CachePath;
            if (StrataLoopAdapter.Matches(model, StrataLoopAdapter.BundledPath)) return StrataLoopAdapter.BundledPath;
        }
        return snap.DiscoveredLoopAdapters.FirstOrDefault(path =>
            (!model.IsQwen4 || Path.GetFileName(path).Equals(Qwen4LoopFileName, StringComparison.OrdinalIgnoreCase))
            && StrataLoopAdapter.Matches(model, path));
    }

    /// <summary>
    /// Detects the exact model currently loaded (or loading) in Strata Desktop or Terminal
    /// via %LOCALAPPDATA%\Strata\runtime\app-*.json -> child.json -> ready.json with live PID verification.
    /// </summary>
    public LoadedModelInfo? DetectLoadedModel()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var runtimeDir = Path.Combine(localAppData, "Strata", "runtime");

        bool anyEngineAlive = EngineProcessNames.Any(n =>
        {
            var ps = Process.GetProcessesByName(n);
            bool any = ps.Length > 0;
            foreach (var p in ps) p.Dispose();
            return any;
        });

        if (Directory.Exists(runtimeDir))
        {
            // Pass 1: Follow live host profile files (app-*.json -> child.json -> ready.json)
            var candidates = new List<(DateTime Stamp, LoadedModelInfo Info)>();
            try
            {
                foreach (var file in Directory.GetFiles(runtimeDir, "*.json", SearchOption.TopDirectoryOnly))
                {
                    var name = Path.GetFileName(file);
                    if (name.EndsWith(".child.json", StringComparison.OrdinalIgnoreCase) ||
                        name.EndsWith(".ready.json", StringComparison.OrdinalIgnoreCase))
                        continue;

                    try
                    {
                        var hostObj = JsonNode.Parse(File.ReadAllText(file, Encoding.UTF8))?.AsObject();
                        if (hostObj is null) continue;

                        int hostPid = ReadInt(hostObj["host_pid"]);
                        string profile = hostObj["profile"]?.GetValue<string>() ?? Path.GetFileNameWithoutExtension(file);
                        string token = hostObj["token"]?.GetValue<string>() ?? "";

                        if (hostPid <= 0 || !IsPidAlive(hostPid))
                            continue;

                        // Follow child.json
                        string? readyPath = null;
                        int childPid = 0;
                        if (!string.IsNullOrEmpty(token))
                        {
                            var childFile = Path.Combine(runtimeDir, $"{profile}-{token}.child.json");
                            if (File.Exists(childFile))
                            {
                                var childObj = JsonNode.Parse(File.ReadAllText(childFile, Encoding.UTF8))?.AsObject();
                                childPid = ReadInt(childObj?["pid"]);
                                readyPath = childObj?["ready"]?.GetValue<string>();
                            }
                        }

                        if (!string.IsNullOrEmpty(readyPath) && File.Exists(readyPath))
                        {
                            var readyObj = JsonNode.Parse(File.ReadAllText(readyPath, Encoding.UTF8))?.AsObject();
                            int readyPid = ReadInt(readyObj?["pid"]);
                            string? modelId = readyObj?["model_id"]?.GetValue<string>();
                            string modelState = readyObj?["model_state"]?.GetValue<string>() ?? "ready";
                            string? apiUrl = readyObj?["api_url"]?.GetValue<string>();

                            int checkPid = readyPid > 0 ? readyPid : childPid;
                            if (!string.IsNullOrWhiteSpace(modelId) && (checkPid <= 0 || IsPidAlive(checkPid)))
                            {
                                var stamp = File.GetLastWriteTimeUtc(readyPath);
                                candidates.Add((stamp, new LoadedModelInfo(modelId, modelState, checkPid, apiUrl, null)));
                                continue;
                            }
                        }

                        // Loading fallback: host & child/engine alive, read profile source_config -> model_name
                        if (anyEngineAlive || (childPid > 0 && IsPidAlive(childPid)))
                        {
                            var profileFile = Path.Combine(roamingAppData, "Strata", "profiles", $"{profile}.json");
                            if (File.Exists(profileFile))
                            {
                                var pObj = JsonNode.Parse(File.ReadAllText(profileFile, Encoding.UTF8))?.AsObject();
                                var srcCfg = pObj?["source_config"]?.GetValue<string>();
                                if (!string.IsNullOrWhiteSpace(srcCfg) && File.Exists(srcCfg))
                                {
                                    var cfgObj = JsonNode.Parse(File.ReadAllText(srcCfg, Encoding.UTF8))?.AsObject();
                                    var modelName = cfgObj?["model_name"]?.GetValue<string>();
                                    if (!string.IsNullOrWhiteSpace(modelName))
                                    {
                                        var stamp = File.GetLastWriteTimeUtc(profileFile);
                                        candidates.Add((stamp, new LoadedModelInfo(modelName, "loading", childPid > 0 ? childPid : hostPid, null, srcCfg)));
                                    }
                                }
                            }
                        }
                    }
                    catch { /* Skip unreadable runtime file */ }
                }
            }
            catch { /* Best-effort */ }

            if (candidates.Count > 0)
                return candidates.OrderByDescending(c => c.Stamp).First().Info;

            // Pass 2: Direct scan of *.ready.json for Terminal-launched or standalone sessions
            try
            {
                var readyFiles = Directory.GetFiles(runtimeDir, "*.ready.json", SearchOption.TopDirectoryOnly)
                    .OrderByDescending(File.GetLastWriteTimeUtc);

                foreach (var rf in readyFiles)
                {
                    try
                    {
                        var readyObj = JsonNode.Parse(File.ReadAllText(rf, Encoding.UTF8))?.AsObject();
                        if (readyObj is null) continue;
                        int pid = ReadInt(readyObj["pid"]);
                        string? modelId = readyObj["model_id"]?.GetValue<string>();
                        string state = readyObj["model_state"]?.GetValue<string>() ?? "ready";
                        string? apiUrl = readyObj["api_url"]?.GetValue<string>();

                        if (!string.IsNullOrWhiteSpace(modelId) && pid > 0 && IsPidAlive(pid))
                            return new LoadedModelInfo(modelId, state, pid, apiUrl, null);
                    }
                    catch { /* Skip */ }
                }
            }
            catch { /* Best-effort */ }
        }

        return null;
    }

    private static bool IsPidAlive(int pid)
    {
        if (pid <= 0) return false;
        try
        {
            using var proc = Process.GetProcessById(pid);
            return !proc.HasExited;
        }
        catch
        {
            return false;
        }
    }

    private static int ReadInt(JsonNode? node)
    {
        if (node is JsonValue v)
        {
            if (v.TryGetValue<int>(out int i)) return i;
            if (v.TryGetValue<long>(out long l)) return (int)l;
            if (v.TryGetValue<string>(out string? s) && int.TryParse(s, out int parsed)) return parsed;
        }
        return 0;
    }

    public static ControlVectorInfo InspectControlVectorGguf(string filePath)
    {
        try
        {
            var fi = new FileInfo(filePath);
            if (!fi.Exists)
                return new ControlVectorInfo(filePath, false, 0, 0, 0, 0, null, "File does not exist.");
            if (fi.Length < 64)
                return new ControlVectorInfo(filePath, false, 0, 0, 0, 0, null, "File is too small to be a GGUF control vector.");
            if (fi.Length > 64L * 1024 * 1024)
                return new ControlVectorInfo(filePath, false, 0, 0, 0, 0, null, "File is over 64 MB — looks like a model weight file, not a control vector.");

            using var fs = File.OpenRead(filePath);
            using var br = new BinaryReader(fs, Encoding.UTF8, leaveOpen: false);

            var magic = Encoding.ASCII.GetString(br.ReadBytes(4));
            if (magic != "GGUF")
                return new ControlVectorInfo(filePath, false, 0, 0, 0, 0, null, "Not a valid GGUF file (missing GGUF header).");

            uint version = br.ReadUInt32();
            if (version is < 2 or > 3)
                return new ControlVectorInfo(filePath, false, 0, 0, 0, 0, null, $"Unsupported GGUF version {version}.");

            ulong tensorCount = br.ReadUInt64();
            ulong kvCount = br.ReadUInt64();
            if (tensorCount == 0 || tensorCount > 4096 || kvCount > 4096)
                return new ControlVectorInfo(filePath, false, 0, 0, 0, 0, null, "Unexpected GGUF header counts for a control vector.");

            string ReadGgufString()
            {
                ulong len = br.ReadUInt64();
                if (len > 1024 * 1024) throw new InvalidDataException("GGUF string too large.");
                return Encoding.UTF8.GetString(br.ReadBytes((int)len));
            }

            void SkipGgufValue(uint valType)
            {
                switch (valType)
                {
                    case 0 or 1 or 7: br.ReadByte(); break;
                    case 2 or 3: br.ReadUInt16(); break;
                    case 4 or 5 or 6: br.ReadUInt32(); break;
                    case 8: _ = ReadGgufString(); break;
                    case 9:
                        uint elemType = br.ReadUInt32();
                        ulong arrLen = br.ReadUInt64();
                        for (ulong j = 0; j < arrLen; j++) SkipGgufValue(elemType);
                        break;
                    case 10 or 11 or 12: br.ReadUInt64(); break;
                    default: throw new InvalidDataException($"Unknown GGUF value type {valType}.");
                }
            }

            string? modelHint = null;
            string? architecture = null;
            uint alignment = 32;
            for (ulong i = 0; i < kvCount; i++)
            {
                string key = ReadGgufString();
                uint valType = br.ReadUInt32();
                if (valType == 8 && (key == "controlvector.model_hint" || key == "general.architecture" || key == "general.name"))
                {
                    string v = ReadGgufString();
                    if (key == "general.architecture") architecture = v;
                    if (key == "controlvector.model_hint") modelHint = v;
                }
                else
                {
                    if (key == "general.alignment" && valType == 4) alignment = br.ReadUInt32();
                    else SkipGgufValue(valType);
                }
            }

            if (architecture != "controlvector" || alignment == 0 || alignment > 65536)
                throw new InvalidDataException("Expected a controlvector GGUF with valid alignment.");
            ulong endOffset = 0;
            int dim = 0;
            int minLayer = int.MaxValue;
            int maxLayer = -1;
            int dirCount = 0;

            for (ulong i = 0; i < tensorCount; i++)
            {
                string tname = ReadGgufString();
                uint nDims = br.ReadUInt32();
                if (nDims is < 1 or > 4) throw new InvalidDataException("Unexpected tensor shape.");
                ulong firstDim = 0;
                for (uint d = 0; d < nDims; d++)
                {
                    ulong dv = br.ReadUInt64();
                    if (d == 0) firstDim = dv;
                }
                uint type = br.ReadUInt32();
                ulong offset = br.ReadUInt64();

                if (tname.StartsWith("direction.", StringComparison.Ordinal) &&
                    int.TryParse(tname["direction.".Length..], out int layerIdx))
                {
                    if (type != 0 || nDims != 1 || firstDim is 0 or > 65536 || (dim != 0 && firstDim != (ulong)dim))
                        throw new InvalidDataException("Directions must be equal-width float32 vectors.");
                    endOffset = Math.Max(endOffset, checked(offset + firstDim * 4));
                    dirCount++;
                    if (dim == 0 && firstDim > 0 && firstDim <= 65536)
                        dim = (int)firstDim;
                    if (layerIdx < minLayer) minLayer = layerIdx;
                    if (layerIdx > maxLayer) maxLayer = layerIdx;
                }
            }

            ulong dataStart = ((ulong)fs.Position + alignment - 1) / alignment * alignment;
            if (checked(dataStart + endOffset) > (ulong)fs.Length)
                throw new InvalidDataException("Incomplete control vector. Check the download.");
            if (dirCount == 0 || dim == 0)
                return new ControlVectorInfo(filePath, false, 0, 0, 0, 0, modelHint, "No control vector direction.<layer> tensors found in this GGUF.");

            return new ControlVectorInfo(Path.GetFullPath(filePath), true, dim, minLayer, maxLayer, dirCount, modelHint, null);
        }
        catch (Exception ex)
        {
            return new ControlVectorInfo(filePath, false, 0, 0, 0, 0, null, $"Could not read GGUF header: {ex.Message}");
        }
    }

    public StrataEnvironmentSnapshot ScanEnvironment()
    {
        var snap = new StrataEnvironmentSnapshot();
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var seenDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAddInstallDir(string? dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return;
            try
            {
                var full = Path.GetFullPath(dir);
                if (Directory.Exists(full) && seenDirs.Add(full))
                    snap.InstallDirectories.Add(full);
            }
            catch { /* Ignore */ }
        }

        void ReadSettingsFile(string settingsPath, bool preferDataDir)
        {
            if (!File.Exists(settingsPath)) return;
            try
            {
                var root = JsonNode.Parse(File.ReadAllText(settingsPath, Encoding.UTF8))?.AsObject();
                if (root?["installs"] is JsonArray installs)
                {
                    foreach (var item in installs)
                        TryAddInstallDir(item?.GetValue<string>());
                }
                if (preferDataDir && string.IsNullOrEmpty(snap.DataDir))
                {
                    var dd = root?["data_dir"]?.GetValue<string>();
                    if (!string.IsNullOrWhiteSpace(dd) && Directory.Exists(dd))
                        snap.DataDir = Path.GetFullPath(dd);
                }
            }
            catch { /* Ignore */ }
        }

        // 1. Strata Desktop app-settings.json + default app install folder + Terminal settings.json
        ReadSettingsFile(Path.Combine(localAppData, "Strata", "app-settings.json"), preferDataDir: true);
        TryAddInstallDir(Path.Combine(localAppData, "Strata", "install"));
        ReadSettingsFile(Path.Combine(roamingAppData, "Strata", "settings.json"), preferDataDir: false);

        if (string.IsNullOrEmpty(snap.DataDir))
        {
            var docsStrata = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Strata");
            if (Directory.Exists(docsStrata))
                snap.DataDir = docsStrata;
        }

        // 2. Discover strata-*.json run configs
        snap.ConfigFiles = new StrataConfigIndex(snap.InstallDirectories);
        foreach (var file in snap.ConfigFiles.Paths)
        {
            var model = ParseModelConfig(file);
            if (model is null) continue;
            snap.Models.Add(model);
            if (string.IsNullOrEmpty(snap.ControlDir) && !string.IsNullOrEmpty(model.ControlDir) && Directory.Exists(model.ControlDir))
                snap.ControlDir = model.ControlDir;
        }

        // 3. Detect in-progress model downloads
        if (!string.IsNullOrEmpty(snap.DataDir))
        {
            var modelsDir = Path.Combine(snap.DataDir, "Models");
            if (Directory.Exists(modelsDir))
            {
                try
                {
                    foreach (var sub in Directory.GetDirectories(modelsDir))
                    {
                        if (Directory.GetFiles(sub, "*.part", SearchOption.TopDirectoryOnly).Length > 0)
                            snap.DownloadingModels.Add(Path.GetFileName(sub));
                    }
                }
                catch { /* Best-effort */ }
            }
        }

        // 4. Detect running Strata Desktop, running engines, and exact live loaded model
        string? runningDesktopExe = null;
        try
        {
            foreach (var proc in Process.GetProcessesByName("strata-desktop"))
            {
                snap.IsDesktopRunning = true;
                try { runningDesktopExe ??= proc.MainModule?.FileName; }
                catch { /* Ignore */ }
                finally { proc.Dispose(); }
            }

            foreach (var engineName in EngineProcessNames)
            {
                var procs = Process.GetProcessesByName(engineName);
                if (procs.Length > 0 && !snap.IsEngineLoaded)
                {
                    snap.IsEngineLoaded = true;
                    snap.LoadedEngineName = engineName;
                }
                foreach (var p in procs) p.Dispose();
            }
        }
        catch { /* Best-effort */ }

        snap.LoadedModel = DetectLoadedModel();
        if (snap.LoadedModel is not null)
        {
            snap.IsEngineLoaded = true;
            var matched = MatchLoadedModel(snap.Models, snap.LoadedModel);
            if (matched is not null)
            {
                matched.IsCurrentlyLoaded = true;
                matched.LoadedState = snap.LoadedModel.State;
                snap.LoadedModelConfigPath = matched.FilePath;
            }
        }

        // Sort: Currently loaded first, then ControlVector-capable, then alphabetical
        snap.Models.Sort((a, b) =>
        {
            int loadedCmp = b.IsCurrentlyLoaded.CompareTo(a.IsCurrentlyLoaded);
            if (loadedCmp != 0) return loadedCmp;
            int cvCmp = b.SupportsControlVector.CompareTo(a.SupportsControlVector);
            return cvCmp != 0 ? cvCmp : string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
        });

        // 5. Locate Strata runtime (bundled -> running -> installed) & read version
        var bundledStrata = BundledRuntimeService.ResolveStrataRuntime();
        var exeCandidates = new[]
        {
            bundledStrata.DesktopExePath,
            runningDesktopExe,
            Path.Combine(localAppData, "Programs", "Strata", "strata-desktop.exe"),
            snap.ControlDir is not null ? Path.Combine(Directory.GetParent(snap.ControlDir)?.FullName ?? "", "strata-desktop.exe") : null,
        };
        snap.StrataDesktopExePath = exeCandidates.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p));

        if (!string.IsNullOrEmpty(snap.StrataDesktopExePath))
        {
            try
            {
                var vi = FileVersionInfo.GetVersionInfo(snap.StrataDesktopExePath);
                snap.StrataDesktopVersion = string.IsNullOrWhiteSpace(vi.ProductVersion) ? vi.FileVersion : vi.ProductVersion;
            }
            catch { /* Ignore */ }
        }
        else if (!string.IsNullOrWhiteSpace(bundledStrata.Version))
        {
            snap.StrataDesktopVersion = bundledStrata.Version;
        }

        // 6. Locate control dir, control VERSION, and official shipped ESP vector GGUF
        var controlCandidates = new[]
        {
            bundledStrata.ControlDir,
            snap.StrataDesktopExePath is not null ? Path.Combine(Path.GetDirectoryName(snap.StrataDesktopExePath)!, "control") : null,
            Path.Combine(localAppData, "Programs", "Strata", "control"),
            snap.ControlDir,
        };

        foreach (var cdir in controlCandidates)
        {
            if (string.IsNullOrWhiteSpace(cdir) || !Directory.Exists(cdir)) continue;
            snap.ControlDir ??= Path.GetFullPath(cdir);

            var versionFile = Path.Combine(cdir, "VERSION");
            if (string.IsNullOrEmpty(snap.ControlVersion) && File.Exists(versionFile))
            {
                try { snap.ControlVersion = File.ReadAllText(versionFile, Encoding.UTF8).Trim(); }
                catch { /* Ignore */ }
            }

            var vecCandidate = Path.Combine(cdir, "data", "experimental-speed-projection", DefaultVectorFileName);
            if (!snap.ShippedEspVectorExists && File.Exists(vecCandidate))
            {
                snap.ShippedEspVectorPath = Path.GetFullPath(vecCandidate);
                snap.ShippedEspVectorBytes = new FileInfo(vecCandidate).Length;
            }
        }

        // 7. Auto-discover control vectors (.gguf) & loop adapters (.safetensors)
        var scanDirs = new List<string?>
        {
            snap.ControlDir is not null ? Path.Combine(snap.ControlDir, "data", "experimental-speed-projection") : null,
            snap.DataDir is not null ? Path.Combine(snap.DataDir, "Models") : null,
            snap.DataDir,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
        };
        if (snap.DataDir is not null)
        {
            var modelsRoot = Path.Combine(snap.DataDir, "Models");
            if (Directory.Exists(modelsRoot))
            {
                try { scanDirs.AddRange(Directory.GetDirectories(modelsRoot)); }
                catch { /* Best-effort */ }
            }
        }
        scanDirs.AddRange(snap.InstallDirectories);
        scanDirs.AddRange(snap.Models.Select(m => m.ModelDirectory));

        var seenVecs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenLoops = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var dir in scanDirs)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) continue;
            try
            {
                foreach (var gguf in Directory.GetFiles(dir, "*.gguf", SearchOption.TopDirectoryOnly))
                {
                    var full = Path.GetFullPath(gguf);
                    if (!seenVecs.Add(full)) continue;
                    var fi = new FileInfo(full);
                    if (fi.Length is < 64 or > 64L * 1024 * 1024) continue;
                    var info = InspectControlVectorGguf(full);
                    if (info.IsValidControlVector)
                        snap.DiscoveredVectors.Add(info);
                }

                foreach (var sf in Directory.GetFiles(dir, "*loop*.safetensors", SearchOption.TopDirectoryOnly))
                {
                    var full = Path.GetFullPath(sf);
                    if (seenLoops.Add(full))
                        snap.DiscoveredLoopAdapters.Add(full);
                }
            }
            catch { /* Best-effort */ }
        }

        return snap;
    }

    public static StrataModelConfig? MatchLoadedModel(List<StrataModelConfig> models, LoadedModelInfo loaded)
        => MatchCatalogId(models, loaded.ModelId);

    public static StrataModelConfig? MatchCatalogId(IEnumerable<StrataModelConfig> models, string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        string target = id.Trim();
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        static string Normalize(string value) => value.Replace("-", "").Replace("_", "").Replace(".", "");
        var normalized = Normalize(target);

        // Explicit IDs outrank aliases and abbreviated quantization names.
        // A tie at the best rank is ambiguous. Never choose by directory order.
        int best = 0;
        StrataModelConfig? match = null;
        foreach (var model in models)
        {
            if (model.IsVirtualCatalogProfile) continue;
            string stem = Path.GetFileNameWithoutExtension(model.FilePath);
            if (stem.StartsWith("strata-", comparison)) stem = stem[7..];
            int rank = model.ModelName.Equals(target, comparison) || stem.Equals(target, comparison) ? 4
                : model.Aliases.Any(alias => alias.Equals(target, comparison)) ? 3
                : Normalize(model.ModelName).Equals(normalized, comparison) || Normalize(stem).Equals(normalized, comparison) ? 2
                : model.ModelName.EndsWith("-" + target, comparison) || model.ModelName.EndsWith("_" + target, comparison)
                    || (stem.Length > 0 && target.EndsWith("-" + stem, comparison)) ? 1
                : 0;
            if (rank < best) continue;
            match = rank > best ? model : null;
            best = rank;
        }
        return match;
    }

    private static StrataModelConfig? ParseModelConfig(string filePath)
    {
        try
        {
            var text = File.ReadAllText(filePath, Encoding.UTF8);
            var root = JsonNode.Parse(text)?.AsObject();
            if (root is null) return null;

            var modelName = root["model_name"]?.GetValue<string>() ?? Path.GetFileNameWithoutExtension(filePath);
            var arch = root["arch"]?.GetValue<string>() ?? "";
            var exe = root["exe"]?.GetValue<string>() ?? "";
            var backend = root["backend"]?.GetValue<string>() ?? "cuda";
            var cwd = root["cwd"]?.GetValue<string>();
            var isCustom = root["custom"] is JsonValue cv && cv.TryGetValue<bool>(out bool cb) && cb;
            var customDisplayName = root["display_name"]?.GetValue<string>();
            var baseFamily = root["base_family"]?.GetValue<string>() ?? "";
            var baseModel = root["base_model"]?.GetValue<string>() ?? "";

            var args = ReadStringList(root["args"]);
            var userArgs = ReadStringList(root["user_args"]);
            var allArgs = args.Concat(userArgs).ToList();
            var env = ReadStringMap(root["env"]);

            var family = DetectFamily(modelName, arch, exe, baseFamily, Path.GetFileName(filePath), allArgs);
            var (displayName, quantTag, familyBadge) = FormatModelIdentity(
                family, modelName, Path.GetFileName(filePath), isCustom, customDisplayName, baseModel);

            // Detect whether Qwen4 .strata uses the main strata.exe route
            bool onMainEnv = env.TryGetValue("STRATA_QWEN4_ON_MAIN", out var onMainVal) &&
                             !string.IsNullOrWhiteSpace(onMainVal) &&
                             !onMainVal.Equals("0", StringComparison.OrdinalIgnoreCase) &&
                             !onMainVal.Equals("false", StringComparison.OrdinalIgnoreCase) &&
                             !onMainVal.Equals("off", StringComparison.OrdinalIgnoreCase);
            bool mainConverted = family == StrataModelFamily.Qwen4Strata &&
                                 (allArgs.Contains("--pack", StringComparer.OrdinalIgnoreCase) ||
                                  allArgs.Contains("--native-dense-gguf", StringComparer.OrdinalIgnoreCase) ||
                                  exe.Equals("component:strata-q4-lite", StringComparison.OrdinalIgnoreCase));

            // Detect older / non-updated config note (never blocks tweaking!)
            string? versionNote = DetectVersionNote(family, root, allArgs);

            // Extract model file directory for finding sibling adapters (e.g. Qwen4-35B-A3B-Loop.safetensors)
            string? modelFileArg = GetFlagValue(allArgs, "--native") ?? GetFlagValue(allArgs, "--model");
            string baseDir = Path.GetDirectoryName(Path.GetFullPath(filePath))!;
            if (!string.IsNullOrWhiteSpace(cwd)) baseDir = Path.GetFullPath(cwd, baseDir);
            string? modelDir = !string.IsNullOrWhiteSpace(modelFileArg) ? Path.GetDirectoryName(Path.GetFullPath(modelFileArg, baseDir)) : null;

            var (cvecOn, vecPath, scale, cvecMode, rangeStart, rangeEnd) = InspectCvecState(allArgs);
            var (loopOn, loopPath, loopPasses, loopCoda, loopCdOmega, loopCdThinking) = InspectLoopState(root, allArgs, family);

            if (!string.IsNullOrWhiteSpace(loopPath)) loopPath = Path.GetFullPath(loopPath, baseDir);
            var model = new StrataModelConfig
            {
                FilePath = filePath,
                ModelName = modelName,
                DisplayName = displayName,
                QuantTag = quantTag,
                FamilyBadge = familyBadge,
                Arch = arch,
                ExeRef = exe,
                Backend = backend,
                IsCustomBuild = isCustom,
                Family = family,
                ControlDir = cwd,
                ModelDirectory = modelDir,
                UsesMainEngineRoute = mainConverted || onMainEnv,
                VersionNote = versionNote,
                ActiveControlVectorPath = vecPath,
                ActiveLoopAdapterPath = loopPath,
                LastWriteUtc = File.GetLastWriteTimeUtc(filePath),
            };

            if (root["aliases"] is JsonArray aliasArr)
            {
                foreach (var a in aliasArr)
                {
                    var s = a?.GetValue<string>();
                    if (!string.IsNullOrWhiteSpace(s)) model.Aliases.Add(s);
                }
            }

            var (defStart, defEnd) = model.DefaultControlVectorLayerRange;
            var state = model.CurrentState;
            state.CustomVectorPath = vecPath;
            state.EspScale = string.IsNullOrWhiteSpace(scale) ? DefaultScale : scale;
            state.EspMode = string.IsNullOrWhiteSpace(cvecMode) ? DefaultMode : cvecMode;
            state.EspLayerStart = string.IsNullOrWhiteSpace(rangeStart) ? defStart : rangeStart;
            state.EspLayerEnd = string.IsNullOrWhiteSpace(rangeEnd) ? defEnd : rangeEnd;

            state.CustomLoopAdapterPath = loopPath;
            state.LoopPasses = string.IsNullOrWhiteSpace(loopPasses) ? "2" : loopPasses;
            state.LoopCoda = string.IsNullOrWhiteSpace(loopCoda) ? "auto" : loopCoda;
            state.LoopCdOmega = string.IsNullOrWhiteSpace(loopCdOmega) ? "0.0" : loopCdOmega;

            // Speed switches (env & CLI)
            state.Flags["speed_qwen4_on_main"] = onMainEnv;
            state.Flags["speed_kva"] = env.TryGetValue("STRATA_KVA", out var kva) && kva == "1";

            bool tailSkipOn = env.TryGetValue("STRATA_ROUTE_TAIL_SKIP", out var tsVal) &&
                              int.TryParse(tsVal, out int tsNum) && tsNum >= 1 && tsNum <= 9;
            state.Flags["speed_tail_skip"] = tailSkipOn;
            state.TailSkipRank = tailSkipOn ? tsVal! : "7";

            state.Flags["speed_adapt_async"] = (env.TryGetValue("STRATA_ADAPT_ASYNC", out var aa) && aa == "1") ||
                                               HasFlagWithValue(allArgs, "--adapt-async", "1");
            state.Flags["speed_adapt_fetch"] = env.TryGetValue("STRATA_ADAPT_FETCH", out var af) &&
                                               int.TryParse(af, out int afNum) && afNum >= 1;
            state.Flags["speed_route_prior"] = env.TryGetValue("STRATA_ROUTE_PRIOR", out var rp) &&
                                               double.TryParse(rp, NumberStyles.Float, CultureInfo.InvariantCulture, out double rpNum) && rpNum > 0;

            state.Flags["kv_grow"] = HasAnyFlag(allArgs, "--kv-grow");
            state.Flags["ple_io_ram"] = HasFlagWithValue(allArgs, "--ple-io", "ram");
            state.Flags["coupled_draft"] = HasAnyFlag(allArgs, "--coupled-draft");
            state.Flags["mtp_q4_proj"] = HasAnyFlag(allArgs, "--mtp-q4");
            state.Flags["prompt_cache_tail"] = HasAnyFlag(allArgs, "--prompt-cache-tail");

            // Inkling speed
            bool inkTurboOn = env.TryGetValue("STRATA_INK_TAIL_SKIP", out var inkTs) &&
                              (inkTs.Equals("turbo", StringComparison.OrdinalIgnoreCase) ||
                               inkTs.Equals("turbo-max", StringComparison.OrdinalIgnoreCase));
            state.Flags["inkling_turbo"] = inkTurboOn;
            state.InklingTurboMode = inkTurboOn ? inkTs!.ToLowerInvariant() : "turbo";
            state.Flags["inkling_kv_prealloc"] = (env.TryGetValue("STRATA_INK_KV_PREALLOC", out var ikp) && ikp == "1") ||
                                                 HasAnyFlag(allArgs, "--kv-prealloc");
            state.Flags["inkling_fast_kernels"] = (env.TryGetValue("STRATA_INK_FAST_KERNELS", out var ifk) && ifk == "1") ||
                                                  HasAnyFlag(allArgs, "--fast-kernels");
            state.Flags["inkling_dflash2"] = string.Equals(root["drafting"]?.GetValue<string>(), "dflash2", StringComparison.OrdinalIgnoreCase);

            // Ling-3.2 & HY-4 speed
            state.Flags["ling_skip_medium"] = HasAnyFlag(allArgs, "--skip-tau");
            string? hy4Draft = root["drafting"]?.GetValue<string>();
            state.Flags["hy4_dfly2"] = !string.Equals(hy4Draft, "off", StringComparison.OrdinalIgnoreCase);

            // ESP & Loop
            state.Flags["esp"] = cvecOn;
            state.Flags["loop_enabled"] = loopOn;
            state.Flags["loop_direct_t1"] = ReadTruthyConfigKey(root, "loop_direct_t1");
            state.Flags["loop_cd_thinking"] = loopCdThinking;

            // Hidden Server features
            state.Flags["stop_on_loop"] = root["reasoning_loop_recovery"]?.ToString() == "stop";
            if (int.TryParse(root["reasoning_budget_tokens"]?.ToString(), out int budget) && budget > 0)
                state.ThinkingBudget = budget;
            state.Flags["reasoning_loop_recovery"] = ReadTruthyConfigKey(root, "reasoning_loop_recovery");
            state.Flags["reasoning_close_retry"] = ReadTruthyConfigKey(root, "reasoning_close_retry");
            state.Flags["prevent_sleep"] = ReadTruthyConfigKey(root, "prevent_sleep");
            state.Flags["codex_compaction_cache"] = ReadTruthyConfigKey(root, "codex_compaction_cache");
            state.Flags["codex_thread_titles"] = ReadTruthyConfigKey(root, "codex_thread_titles");
            state.Flags["inkling_budget_cap_off"] = ReadExplicitFalseConfigKey(root, "inkling_budget_cap");

            return model;
        }
        catch
        {
            return null;
        }
    }

    private static string? DetectVersionNote(StrataModelFamily family, JsonObject root, List<string> args)
    {
        if (family == StrataModelFamily.Inkling2Mini)
        {
            var nativePath = GetFlagValue(args, "--native") ?? "";
            if (nativePath.EndsWith("Inkling-2-Mini-SQ-20.strata", StringComparison.OrdinalIgnoreCase))
                return "v1 pack (legacy)";
        }
        if (family == StrataModelFamily.Qwen4Strata)
        {
            var modelPath = GetFlagValue(args, "--model") ?? GetFlagValue(args, "--native") ?? "";
            if (!string.IsNullOrEmpty(modelPath) && File.Exists(modelPath))
            {
                try
                {
                    long len = new FileInfo(modelPath).Length;
                    // Qwen4 v3 Compact is ~15.3 GB, Balanced is ~24.9 GB; older v2 Compact was ~11.6 GB, Balanced ~19.7 GB
                    if (modelPath.Contains("Compact", StringComparison.OrdinalIgnoreCase) && len < 13_500_000_000L)
                        return "v2 tier (older)";
                    if (modelPath.Contains("Balanced", StringComparison.OrdinalIgnoreCase) && len < 22_000_000_000L)
                        return "v2 tier (older)";
                }
                catch { /* Ignore */ }
            }
        }
        return null;
    }

    private static StrataModelFamily DetectFamily(
        string modelName,
        string arch,
        string exe,
        string baseFamily,
        string fileName,
        List<string> args)
    {
        var archL = arch.ToLowerInvariant();
        var exeL = exe.ToLowerInvariant();
        var nameL = modelName.ToLowerInvariant();
        var fileL = fileName.ToLowerInvariant();
        var baseL = baseFamily.ToLowerInvariant();

        if (archL == "qwen4exp_q4_lite" || exeL.Contains("strata-q4-lite") || nameL.StartsWith("qwen4-35b-a3b") || baseL == "qwen4-35b-a3b")
        {
            bool explicitStandaloneExe = exeL.EndsWith("/strata-q4-lite") || exeL.EndsWith("strata-q4-lite.exe") || exeL.EndsWith("/strata-q4-lite.exe");
            bool hasGgufModelArg = args.Any(a => a.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) &&
                                                 !a.Contains("PLE", StringComparison.OrdinalIgnoreCase) &&
                                                 !a.Contains("mmproj", StringComparison.OrdinalIgnoreCase) &&
                                                 !a.Contains("cvec", StringComparison.OrdinalIgnoreCase));
            bool hasStrataModelArg = args.Any(a => a.EndsWith(".strata", StringComparison.OrdinalIgnoreCase));
            bool nameIsGguf = nameL.Contains("-ud-") || nameL.Contains("-gsq-");

            if (nameIsGguf || (hasGgufModelArg && !explicitStandaloneExe && !hasStrataModelArg))
                return StrataModelFamily.Qwen4Gguf;
            return StrataModelFamily.Qwen4Strata;
        }

        if (archL == "inkling2_loop" || archL == "inkling2" || exeL.Contains("strata-inkling") || nameL.StartsWith("inkling-2-mini") || baseL == "inkling-2-mini")
            return StrataModelFamily.Inkling2Mini;

        if (archL == "ling32" || exeL.Contains("strata-ling32") || nameL.StartsWith("ling-3.2-air") || baseL == "ling-3.2-air")
            return StrataModelFamily.Ling32Air;

        if (archL is "hy4flash" or "hy4-flash" || exeL.Contains("strata-hy4") || nameL.StartsWith("hy4-flash") || baseL == "hy4-flash")
            return StrataModelFamily.Hy4Flash;

        if (archL == "qwen35moe" || nameL.StartsWith("qwen3.6") || nameL.StartsWith("ornith-") || fileL.StartsWith("strata-qwen36-") || fileL.StartsWith("strata-ornith-") || baseL is "qwen36" or "ornith")
            return StrataModelFamily.Qwen36OrOrnith;

        if (nameL.Contains("swift") || fileL.StartsWith("strata-swift-") || baseL == "swift")
            return StrataModelFamily.Qwen38Swift;

        if (nameL.Contains("qwen3.8") || nameL.Contains("flash-next") || string.IsNullOrEmpty(archL))
            return StrataModelFamily.Qwen38FlashNext;

        return StrataModelFamily.Other;
    }

    private static (string DisplayName, string QuantTag, string FamilyBadge) FormatModelIdentity(
        StrataModelFamily family,
        string modelName,
        string fileName,
        bool isCustom,
        string? customDisplayName,
        string baseModel)
    {
        string badge = family switch
        {
            StrataModelFamily.Qwen38FlashNext => "Qwen3.8",
            StrataModelFamily.Qwen38Swift => "Swift 1.5",
            StrataModelFamily.Qwen4Strata => "Qwen4 .strata",
            StrataModelFamily.Qwen4Gguf => "Qwen4 GGUF",
            StrataModelFamily.Qwen36OrOrnith => modelName.StartsWith("ornith", StringComparison.OrdinalIgnoreCase) ? "Ornith 1.5" : "Qwen3.6",
            StrataModelFamily.Hy4Flash => "HY-4 Flash",
            StrataModelFamily.Inkling2Mini => "Inkling-2",
            StrataModelFamily.Ling32Air => "Ling-3.2",
            _ => "Strata",
        };

        if (isCustom && !string.IsNullOrWhiteSpace(customDisplayName))
        {
            var tag = string.IsNullOrWhiteSpace(baseModel) ? "Custom" : $"Custom • {baseModel}";
            return (customDisplayName.Trim(), tag, badge);
        }

        if (modelName.StartsWith("qwen3.8-flash-next-", StringComparison.OrdinalIgnoreCase))
        {
            var rest = modelName["qwen3.8-flash-next-".Length..];
            if (rest.StartsWith("coder-", StringComparison.OrdinalIgnoreCase))
                return ("Qwen3.8-Flash-Next Coder", rest["coder-".Length..].ToUpperInvariant(), badge);
            if (rest.StartsWith("unsloth-", StringComparison.OrdinalIgnoreCase))
                return ("Qwen3.8-Flash-Next (Unsloth)", rest["unsloth-".Length..].ToUpperInvariant(), badge);
            if (rest.StartsWith("gyro-", StringComparison.OrdinalIgnoreCase))
                return ("Qwen3.8-Flash-Next (Gyro)", rest["gyro-".Length..].ToUpperInvariant(), badge);
            if (rest.StartsWith("nvfp4-", StringComparison.OrdinalIgnoreCase))
                return ("Qwen3.8-Flash-Next (NVFP4)", rest["nvfp4-".Length..].ToUpperInvariant(), badge);
            return ("Qwen3.8-Flash-Next", rest.ToUpperInvariant(), badge);
        }

        if (modelName.StartsWith("qwen4-35b-a3b-", StringComparison.OrdinalIgnoreCase))
        {
            var rest = modelName["qwen4-35b-a3b-".Length..];
            string pretty = rest.ToLowerInvariant() switch
            {
                "compact" => "Compact",
                "balanced" => "Balanced",
                "ultra" => "Ultra",
                _ => rest.ToUpperInvariant(),
            };
            return ("Qwen4-35B-A3B", pretty, badge);
        }

        if (modelName.StartsWith("qwen3.6-35b-a3b-", StringComparison.OrdinalIgnoreCase))
            return ("Qwen3.6-35B-A3B", modelName["qwen3.6-35b-a3b-".Length..].ToUpperInvariant(), badge);

        if (modelName.StartsWith("ornith-1.5-35b-a3b-", StringComparison.OrdinalIgnoreCase))
            return ("Ornith-1.5-35B-A3B", modelName["ornith-1.5-35b-a3b-".Length..].ToUpperInvariant(), badge);

        if (modelName.StartsWith("hy4-flash-", StringComparison.OrdinalIgnoreCase))
            return ("HY-4 Flash", modelName["hy4-flash-".Length..].ToUpperInvariant(), badge);

        if (modelName.StartsWith("inkling-2-mini-", StringComparison.OrdinalIgnoreCase))
            return ("Inkling-2-Mini", modelName["inkling-2-mini-".Length..].ToUpperInvariant(), badge);

        if (modelName.StartsWith("ling-3.2-air-", StringComparison.OrdinalIgnoreCase))
            return ("Ling-3.2-Air", modelName["ling-3.2-air-".Length..].ToUpperInvariant(), badge);

        if (modelName.StartsWith("swift-1.5-", StringComparison.OrdinalIgnoreCase))
            return ("Swift 1.5", modelName["swift-1.5-".Length..].ToUpperInvariant(), badge);

        var stem = Path.GetFileNameWithoutExtension(fileName);
        if (stem.StartsWith("strata-", StringComparison.OrdinalIgnoreCase))
            stem = stem["strata-".Length..];

        return (modelName, stem.ToUpperInvariant(), badge);
    }

    private static (bool Enabled, string? VecPath, string? Scale, string? Mode, string? Start, string? End) InspectCvecState(List<string> args)
    {
        bool enabled = false;
        string? vecPath = null;
        string? scale = null;
        string? mode = null;
        string? start = null;
        string? end = null;

        for (int i = 0; i < args.Count; i++)
        {
            var tok = args[i];
            if (tok.Equals("--control-vector-scaled", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Count)
            {
                enabled = true;
                var val = args[i + 1];
                int lastColon = val.LastIndexOf(':');
                if (lastColon > 2)
                {
                    vecPath = val[..lastColon];
                    scale = val[(lastColon + 1)..];
                }
                else
                {
                    vecPath = val;
                    scale = DefaultScale;
                }
            }
            else if (tok.Equals("--control-vector", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Count)
            {
                enabled = true;
                vecPath = args[i + 1];
                scale = DefaultScale;
            }
            else if (tok.Equals("--control-vector-layer-range", StringComparison.OrdinalIgnoreCase) && i + 2 < args.Count)
            {
                start = args[i + 1];
                end = args[i + 2];
            }
            else if (tok.Equals("--cvec-mode", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Count)
            {
                mode = args[i + 1];
            }
        }

        return (enabled, vecPath, scale, mode, start, end);
    }

    private static (bool Enabled, string? AdapterPath, string? Passes, string? Coda, string? CdOmega, bool CdThinking) InspectLoopState(
        JsonObject root, List<string> args, StrataModelFamily family)
    {
        bool isQwen4 = family is StrataModelFamily.Qwen4Gguf or StrataModelFamily.Qwen4Strata;
        string? q4KeyPath = root["qwen4_loop"]?.GetValue<string>();
        string? argAdapter = GetFlagValue(args, "--loop-adapter") ?? GetFlagValue(args, "--loop-file");
        string? passes = GetFlagValue(args, "--loop-passes") ?? GetFlagValue(args, "--loop");
        string? coda = GetFlagValue(args, "--loop-coda");
        string? omega = GetFlagValue(args, "--loop-cd-omega");
        bool cdThinking = HasAnyFlag(args, "--loop-cd-thinking");

        string? adapterPath = isQwen4 && !string.IsNullOrWhiteSpace(q4KeyPath) ? q4KeyPath : argAdapter;
        bool enabled = !string.IsNullOrWhiteSpace(adapterPath);
        return (enabled, adapterPath, passes, coda, omega, cdThinking);
    }

    private static string? GetFlagValue(List<string> args, string flag)
    {
        for (int i = 0; i < args.Count - 1; i++)
        {
            if (args[i].Equals(flag, StringComparison.OrdinalIgnoreCase) && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                return args[i + 1];
        }
        return null;
    }

    private static Dictionary<string, string> ReadStringMap(JsonNode? node)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (node is JsonObject obj)
        {
            foreach (var kv in obj)
            {
                if (kv.Value is JsonValue v && v.TryGetValue<string>(out var s))
                    map[kv.Key] = s;
            }
        }
        return map;
    }

    private static bool ReadTruthyConfigKey(JsonObject root, string key)
    {
        if (!root.TryGetPropertyValue(key, out var node) || node is null)
            return false;
        if (node is JsonValue val)
        {
            if (val.TryGetValue<bool>(out bool b)) return b;
            if (val.TryGetValue<string>(out string? s))
                return !string.IsNullOrWhiteSpace(s) && !s.Equals("false", StringComparison.OrdinalIgnoreCase) && !s.Equals("off", StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }

    private static bool ReadExplicitFalseConfigKey(JsonObject root, string key)
    {
        if (!root.TryGetPropertyValue(key, out var node) || node is null)
            return false;
        return node is JsonValue val && val.TryGetValue<bool>(out bool b) && !b;
    }

    private static bool HasAnyFlag(List<string> args, params string[] flags) =>
        args.Any(a => flags.Any(f => a.Equals(f, StringComparison.OrdinalIgnoreCase)));

    private static bool HasFlagWithValue(List<string> args, string flag, string expectedValue)
    {
        for (int i = 0; i < args.Count - 1; i++)
        {
            if (args[i].Equals(flag, StringComparison.OrdinalIgnoreCase) &&
                args[i + 1].Equals(expectedValue, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static List<string> ReadStringList(JsonNode? node)
    {
        var list = new List<string>();
        if (node is JsonArray arr)
        {
            foreach (var item in arr)
            {
                if (item is not null)
                    list.Add(item.GetValue<string>());
            }
        }
        return list;
    }

    private static List<string> StripFlags(List<string> args, IReadOnlySet<string> flagsToStrip)
    {
        var groups = new List<List<string>>();
        foreach (var raw in args)
        {
            if (raw.StartsWith("--", StringComparison.Ordinal) || groups.Count == 0)
                groups.Add([raw]);
            else
                groups[^1].Add(raw);
        }

        var result = new List<string>(args.Count);
        foreach (var g in groups)
        {
            if (g.Count > 0 && flagsToStrip.Contains(g[0]))
                continue;
            result.AddRange(g);
        }
        return result;
    }

    private static List<string> BuildControlVectorArgs(string vectorPath, string scale, string mode, string layerStart, string layerEnd)
    {
        string cleanScale = double.TryParse(scale, NumberStyles.Float, CultureInfo.InvariantCulture, out double sc) && sc > 0 && sc <= 5.0
            ? sc.ToString("0.0##", CultureInfo.InvariantCulture)
            : DefaultScale;
        string cleanMode = mode.Equals("add", StringComparison.OrdinalIgnoreCase) ? "add" : DefaultMode;

        return
        [
            "--control-vector-scaled",
            $"{vectorPath}:{cleanScale}",
            "--control-vector-layer-range",
            layerStart,
            layerEnd,
            "--cvec-mode",
            cleanMode,
            "--cvec-dir",
            DefaultDir,
        ];
    }

    /// <summary>
    /// Atomically applies the full ModelTweakState (Speed switches, ESP, Looping, Hidden Server tweaks)
    /// to a real Strata config JSON, stamping user_args + args_written + env per Strata v0.2.30's contract.
    /// </summary>
    public OperationResult ApplyTweakState(
        StrataModelConfig model,
        ModelTweakState desired,
        StrataEnvironmentSnapshot snap,
        bool resetOverrides = false,
        bool directAnswers = false)
    {
        if (model.IsVirtualCatalogProfile)
            return new OperationResult(true, $"Saved catalog preset for {model.DisplayName}.");

        try
        {
            string? effectiveVec = ResolveEffectiveVectorPath(model, snap, desired.CustomVectorPath);
            ControlVectorInfo? vecInfo = null;

            bool wantEsp = desired.GetFlag("esp");
            if (wantEsp)
            {
                if (!model.CanApplyVector(desired))
                    return new OperationResult(false, $"{model.FamilyBadge} engine does not accept --control-vector-scaled.");
                if (string.IsNullOrWhiteSpace(effectiveVec) || !File.Exists(effectiveVec))
                    return new OperationResult(false, "Pick a valid .gguf control vector file first.");

                vecInfo = InspectControlVectorGguf(effectiveVec);
                if (VectorIssue(model, vecInfo) is { } issue) return new OperationResult(false, issue);
            }

            bool wantLoop = desired.GetFlag("loop_enabled");
            string? effectiveLoop = ResolveEffectiveLoopAdapterPath(model, snap, desired.CustomLoopAdapterPath);
            if (wantLoop)
            {
                if (!model.SupportsLoop)
                    return new OperationResult(false, $"{model.FamilyBadge} does not support recurrent loop adapters.");
                if (string.IsNullOrWhiteSpace(effectiveLoop) || !File.Exists(effectiveLoop))
                    return new OperationResult(false, "Pick a valid .safetensors Loop adapter file first.");
            }

            var originalText = File.ReadAllText(model.FilePath, Encoding.UTF8);
            var root = JsonNode.Parse(originalText)?.AsObject()
                       ?? throw new InvalidOperationException("Config file is not a valid JSON object.");

            var nextArgs = ReadStringList(root["args"]);
            var nextUserArgs = ReadStringList(root["user_args"]);
            var nextEnv = ReadStringMap(root["env"]);
            bool hadEnv = root.ContainsKey("env");
            bool hasArgsWritten = root.ContainsKey("args_written");
            bool modifiedCliArgs = false;
            bool modifiedEnv = false;

            void SetCliFeature(HashSet<string> flagsToClear, List<string>? tokensWhenOn, bool enabled)
            {
                modifiedCliArgs = true;
                nextArgs = StripFlags(nextArgs, flagsToClear);
                nextUserArgs = StripFlags(nextUserArgs, flagsToClear);
                if (enabled && tokensWhenOn is { Count: > 0 })
                {
                    nextArgs.AddRange(tokensWhenOn);
                    nextUserArgs.AddRange(tokensWhenOn);
                }
            }

            void SetEnvKey(string key, string? value)
            {
                modifiedEnv = true;
                if (string.IsNullOrEmpty(value)) nextEnv.Remove(key);
                else nextEnv[key] = value;
            }

            void SetBoolKey(string key, bool enabled)
            {
                if (enabled) root[key] = true;
                else root.Remove(key);
            }

            if (resetOverrides)
            {
                // Clear tuning from both sources, including stale main-engine flags
                // when a Qwen model has since switched back to its native route.
                SetCliFeature(new(StringComparer.OrdinalIgnoreCase)
                {
                    "--vram-reserve-mib", "--pool-workers", "--kv", "--kv-resident",
                    "--max-context", "--prefill", "--spec", "--vram-experts-gb",
                    "--kv-grow", "--coupled-draft", "--no-coupled-draft", "--mtp-q4",
                    "--prompt-cache-tail", "--ple-io", "--skip-tau", "--vision-reader"
                }, null, false);
                SetCliFeature(CvecFlags, null, false);
                SetCliFeature(AllLoopFlags, null, false);
                SetCliFeature(LoopCdFlags, null, false);
                foreach (string key in new[] { "vram_reserve_mib", "ui_reserve_applied", "ui_resource_profile",
                    "ui_context_chosen", "thinking", "ui_thinking_written", "effort", "drafting",
                    "qwen4_loop", "loop_direct_t1", "ui_vision_enabled", "ui_vision_chosen" })
                    root.Remove(key);
                if (root["vision"] is JsonObject vision)
                {
                    vision.Remove("threads");
                    vision.Remove("gpu");
                }
                foreach (string key in new[] { "STRATA_ADAPT_ASYNC", "STRATA_ADAPT_FETCH",
                    "STRATA_KVA", "STRATA_ROUTE_PRIOR", "STRATA_ROUTE_TAIL_SKIP" })
                    SetEnvKey(key, null);
            }

            if (directAnswers)
            {
                root["thinking"] = "off";
                root["ui_thinking_written"] = "off";
                root["effort"] = "off";
                SetCliFeature(LoopCdFlags, null, false);
            }

            // === 1. SPEED SWITCHES (ENV & CLI) ===
            if (model.Family == StrataModelFamily.Qwen4Strata)
            {
                SetEnvKey("STRATA_QWEN4_ON_MAIN", desired.GetFlag("speed_qwen4_on_main") ? "1" : null);
            }

            if (model.Family is StrataModelFamily.Qwen38FlashNext or StrataModelFamily.Qwen38Swift)
            {
                SetEnvKey("STRATA_KVA", desired.GetFlag("speed_kva") ? "1" : null);
                SetEnvKey("STRATA_ROUTE_PRIOR", desired.GetFlag("speed_route_prior") ? "1.5" : null);
            }

            if (model.Family is StrataModelFamily.Qwen38FlashNext or StrataModelFamily.Qwen38Swift or StrataModelFamily.Qwen36OrOrnith)
            {
                if (desired.GetFlag("speed_tail_skip"))
                {
                    string rank = int.TryParse(desired.TailSkipRank, out int r) && r >= 1 && r <= 9 ? r.ToString() : "7";
                    SetEnvKey("STRATA_ROUTE_TAIL_SKIP", rank);
                }
                else
                {
                    SetEnvKey("STRATA_ROUTE_TAIL_SKIP", null);
                }
            }

            if (model.SupportsStrataExeFlags)
            {
                SetEnvKey("STRATA_ADAPT_ASYNC", desired.GetFlag("speed_adapt_async") ? "1" : null);
                SetEnvKey("STRATA_ADAPT_FETCH", desired.GetFlag("speed_adapt_fetch") ? "2" : null);

                SetCliFeature(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "--kv-grow" }, ["--kv-grow"], desired.GetFlag("kv_grow"));
                SetCliFeature(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "--coupled-draft", "--no-coupled-draft" }, ["--coupled-draft"], desired.GetFlag("coupled_draft"));
                SetCliFeature(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "--mtp-q4" }, ["--mtp-q4", "proj"], desired.GetFlag("mtp_q4_proj"));
                SetCliFeature(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "--prompt-cache-tail" }, ["--prompt-cache-tail"], desired.GetFlag("prompt_cache_tail"));
            }

            if (model.SupportsPleIoRam)
            {
                SetCliFeature(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "--ple-io" }, ["--ple-io", "ram"], desired.GetFlag("ple_io_ram"));
            }

            if (model.Family == StrataModelFamily.Inkling2Mini)
            {
                string turboVal = desired.InklingTurboMode.Equals("turbo-max", StringComparison.OrdinalIgnoreCase) ? "turbo-max" : "turbo";
                SetEnvKey("STRATA_INK_TAIL_SKIP", desired.GetFlag("inkling_turbo") ? turboVal : null);
                SetEnvKey("STRATA_INK_KV_PREALLOC", desired.GetFlag("inkling_kv_prealloc") ? "1" : null);
                SetEnvKey("STRATA_INK_FAST_KERNELS", desired.GetFlag("inkling_fast_kernels") ? "1" : null);

                if (desired.GetFlag("inkling_dflash2"))
                    root["drafting"] = "dflash2";
                else if (string.Equals(root["drafting"]?.GetValue<string>(), "dflash2", StringComparison.OrdinalIgnoreCase))
                    root["drafting"] = "auto";
            }

            if (model.Family == StrataModelFamily.Ling32Air)
            {
                SetCliFeature(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "--skip-tau" }, ["--skip-tau", "0.05"], desired.GetFlag("ling_skip_medium"));
            }

            if (model.Family == StrataModelFamily.Hy4Flash)
            {
                root["drafting"] = desired.GetFlag("hy4_dfly2") ? "dfly2" : "off";
            }

            // === 2. ESP / CONTROL VECTOR ===
            if (wantEsp || model.CurrentState.GetFlag("esp") || model.SupportsControlVector)
            {
                var (defStart, defEnd) = model.DefaultControlVectorLayerRange;
                string startL = int.TryParse(desired.EspLayerStart, out int sVal) && sVal >= 1 ? sVal.ToString() : defStart;
                string endL = int.TryParse(desired.EspLayerEnd, out int eVal) && eVal >= 1 ? eVal.ToString() : defEnd;

                // Clamp against vector header bounds when non-shipped
                bool included = effectiveVec == Qwen4VectorPath ||
                    string.Equals(Path.GetFileName(effectiveVec), DefaultVectorFileName, StringComparison.OrdinalIgnoreCase);
                if (wantEsp && !included && vecInfo is { IsValidControlVector: true, MinLayer: >= 1, MaxLayer: >= 1 })
                {
                    if (string.IsNullOrWhiteSpace(desired.EspLayerStart)) startL = vecInfo.MinLayer.ToString();
                    if (string.IsNullOrWhiteSpace(desired.EspLayerEnd)) endL = vecInfo.MaxLayer.ToString();
                }
                if (wantEsp && vecInfo != null &&
                    (int.Parse(startL) > int.Parse(endL) || int.Parse(startL) > vecInfo.MaxLayer || int.Parse(endL) < vecInfo.MinLayer))
                    return new OperationResult(false, $"Choose layers within {vecInfo.MinLayer}–{vecInfo.MaxLayer}.");

                SetCliFeature(
                    CvecFlags,
                    wantEsp ? BuildControlVectorArgs(effectiveVec!, desired.EspScale, desired.EspMode, startL, endL) : null,
                    wantEsp);
            }

            // === 3. RECURRENT LOOPING SETTINGS ===
            if (model.IsQwen4)
            {
                SetCliFeature(LoopCdFlags, null, false);
                if (!model.SupportsLoop)
                {
                    root.Remove("qwen4_loop");
                    root.Remove("loop_direct_t1");
                    SetCliFeature(AllLoopFlags, null, false);
                }
            }
            if (model.SupportsLoop)
            {
                bool isQwen4 = model.IsQwen4;
                int maxPass = isQwen4 ? 3 : 8;
                string passes = int.TryParse(desired.LoopPasses, out int lp) && lp >= 2 && lp <= maxPass ? lp.ToString() : "2";

                if (wantLoop)
                {
                    var loopTokens = new List<string>
                    {
                        "--loop-adapter", effectiveLoop!,
                        "--loop-passes", passes,
                    };

                    if (isQwen4)
                    {
                        root["qwen4_loop"] = effectiveLoop!;
                        bool standaloneQ4 = model.Family == StrataModelFamily.Qwen4Strata && !desired.GetFlag("speed_qwen4_on_main");
                        if (!standaloneQ4)
                        {
                            string coda = desired.LoopCoda.ToLowerInvariant() switch
                            {
                                "compact" => "compact",
                                "universal" => "universal",
                                _ => model.IsCompactQwen4Strata ? "compact" : "universal",
                            };
                            loopTokens.Add("--loop-coda");
                            loopTokens.Add(coda);
                        }
                    }

                    SetCliFeature(AllLoopFlags, loopTokens, enabled: true);
                }
                else
                {
                    if (isQwen4)
                        root.Remove("qwen4_loop");
                    SetCliFeature(AllLoopFlags, null, enabled: false);
                }

                if (isQwen4)
                    SetBoolKey("loop_direct_t1", wantLoop && desired.GetFlag("loop_direct_t1"));

                if (model.SupportsLoopCd)
                {
                    bool hasOmega = wantLoop &&
                                    double.TryParse(desired.LoopCdOmega, NumberStyles.Float, CultureInfo.InvariantCulture, out double om) &&
                                    om > 0.001 && om <= 2.0;
                    var cdTokens = new List<string>();
                    if (hasOmega)
                    {
                        cdTokens.Add("--loop-cd-omega");
                        cdTokens.Add(double.Parse(desired.LoopCdOmega, CultureInfo.InvariantCulture).ToString("0.0#", CultureInfo.InvariantCulture));
                    }
                    if (wantLoop && desired.GetFlag("loop_cd_thinking"))
                    {
                        cdTokens.Add("--loop-cd-thinking");
                    }
                    SetCliFeature(LoopCdFlags, cdTokens.Count > 0 ? cdTokens : null, cdTokens.Count > 0);
                }
            }

            // === 4. UNIVERSAL HIDDEN SERVER TWEAKS ===
            if (desired.GetFlag("reasoning_loop_recovery") && desired.GetFlag("stop_on_loop"))
                root["reasoning_loop_recovery"] = "stop";
            else
                SetBoolKey("reasoning_loop_recovery", desired.GetFlag("reasoning_loop_recovery"));
            if (desired.ThinkingBudget > 0) root["reasoning_budget_tokens"] = desired.ThinkingBudget;
            else root.Remove("reasoning_budget_tokens");
            SetBoolKey("reasoning_close_retry", desired.GetFlag("reasoning_close_retry"));
            SetBoolKey("prevent_sleep", desired.GetFlag("prevent_sleep"));
            SetBoolKey("codex_compaction_cache", desired.GetFlag("codex_compaction_cache"));
            SetBoolKey("codex_thread_titles", desired.GetFlag("codex_thread_titles"));

            if (model.Family == StrataModelFamily.Inkling2Mini)
            {
                if (desired.GetFlag("inkling_budget_cap_off")) root["inkling_budget_cap"] = false;
                else root.Remove("inkling_budget_cap");
            }

            // Persist args, user_args, args_written
            if (modifiedCliArgs)
            {
                root["args"] = ToJsonArray(nextArgs);
                if (nextUserArgs.Count > 0) root["user_args"] = ToJsonArray(nextUserArgs);
                else root.Remove("user_args");

                if (hasArgsWritten)
                    root["args_written"] = ToJsonArray(nextArgs);
            }

            // Persist env cleanly
            if (modifiedEnv)
            {
                if (nextEnv.Count > 0)
                {
                    var envObj = new JsonObject();
                    foreach (var kv in nextEnv.OrderBy(k => k.Key, StringComparer.Ordinal))
                        envObj[kv.Key] = kv.Value;
                    root["env"] = envObj;
                }
                else if (hadEnv)
                {
                    root["env"] = new JsonObject();
                }
            }

            var newJson = root.ToJsonString(WriteOptions) + Environment.NewLine;
            _ = JsonNode.Parse(newJson) ?? throw new InvalidOperationException("Validation failed on generated JSON.");

            File.Copy(model.FilePath, model.FilePath + ".bak", overwrite: true);

            var tmpPath = model.FilePath + ".tweaks-tmp";
            File.WriteAllText(tmpPath, newJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tmpPath, model.FilePath, overwrite: true);

            int activeCount = CountActiveSupportedFeatures(model, desired);
            return new OperationResult(true, $"Saved to {model.FileName} ({activeCount} active).");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Failed to save {model.FileName}: {ex.Message}");
        }
    }

    public OperationResult ApplyProfileConfigSnapshot(StrataModelConfig model, string configJson)
    {
        if (model.IsVirtualCatalogProfile)
            return new OperationResult(false, "Cannot apply a Strata config snapshot to a catalog preset.");

        try
        {
            if (JsonNode.Parse(configJson)?.AsObject() is null)
                return new OperationResult(false, $"Profile snapshot for {model.FileName} is not a JSON object.");

            var tmpPath = model.FilePath + ".profile-tmp";
            File.Copy(model.FilePath, model.FilePath + ".bak", overwrite: true);
            File.WriteAllText(tmpPath, configJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tmpPath, model.FilePath, overwrite: true);
            return new OperationResult(true, $"Restored profile settings for {model.FileName}.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Failed to restore profile settings for {model.FileName}: {ex.Message}");
        }
    }

    public int CountActiveSupportedFeatures(StrataModelConfig model, ModelTweakState state) =>
        AllFeatures.Count(f => IsFeatureSupported(f, model) && state.GetFlag(f.Id));

    /// <summary>
    /// Applies hardware-matched optimal Strata settings (speed flags, hidden reliability tweaks, VRAM reserve,
    /// CPU pool workers, KV cache &amp; context sizing, and resource profile) to a real Strata config JSON.
    /// </summary>
    public OperationResult ApplyHardwareOptimalSettings(
        StrataModelConfig model,
        HardwareProfile hw,
        StrataEnvironmentSnapshot snap)
    {
        var optimalState = HardwareAdvisorService.BuildOptimalTweakState(this, model, hw, model.CurrentState);
        if (model.IsVirtualCatalogProfile)
            return new OperationResult(true, $"Computed optimal catalog preset for {model.DisplayName}.");

        // Step 1: Apply all hardware-matched speed + agent reliability tweaks (creates .bak backup)
        var tweakRes = ApplyTweakState(model, optimalState, snap);
        if (!tweakRes.Success)
            return tweakRes;

        // Step 2: Tune hardware-dependent engine args (--vram-reserve-mib, --pool-workers, --kv-resident, --kv int8, ui_resource_profile)
        try
        {
            var text = File.ReadAllText(model.FilePath, Encoding.UTF8);
            var root = JsonNode.Parse(text)?.AsObject();
            if (root is null) return tweakRes;

            var args = ReadStringList(root["args"]);
            var userArgs = ReadStringList(root["user_args"]);
            bool hasArgsWritten = root.ContainsKey("args_written");

            void UpsertFlag(string flag, string value, bool alsoInUserArgs)
            {
                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { flag };
                args = StripFlags(args, set);
                args.Add(flag);
                args.Add(value);

                if (alsoInUserArgs)
                {
                    userArgs = StripFlags(userArgs, set);
                    userArgs.Add(flag);
                    userArgs.Add(value);
                }
            }

            // Apply VRAM reserve, worker threads, int8 KV, and KV resident window to BOTH args and user_args
            // so stale small-card flags (e.g. --kv-resident 8192) never silently override Auto-Optimize on launch!
            bool runsMainOrQ4 = model.RunsOnMainStrataExe || model.Family == StrataModelFamily.Qwen4Strata || optimalState.GetFlag("speed_qwen4_on_main");
            if (runsMainOrQ4)
            {
                UpsertFlag("--vram-reserve-mib", hw.RecommendedVramReserveMib.ToString(), alsoInUserArgs: true);
                root["vram_reserve_mib"] = hw.RecommendedVramReserveMib;
                root["ui_reserve_applied"] = hw.RecommendedVramReserveMib;

                UpsertFlag("--pool-workers", hw.RecommendedPoolWorkers.ToString(), alsoInUserArgs: true);
                UpsertFlag("--kv", "int8", alsoInUserArgs: true);
                UpsertFlag("--kv-resident", hw.RecommendedKvResident.ToString(), alsoInUserArgs: true);

                // Clean any stale --max-context from user_args and apply hardware-appropriate context ceiling
                userArgs = StripFlags(userArgs, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "--max-context" });
                if (HasAnyFlag(args, "--max-context") || hw.IsLowVramProfile)
                {
                    var existingCtxStr = GetFlagValue(args, "--max-context");
                    int targetCtx = hw.RecommendedMaxContext;
                    if (!hw.IsLowVramProfile && int.TryParse(existingCtxStr, out int curCtx) && curCtx > 0 && curCtx < targetCtx)
                        targetCtx = curCtx;
                    UpsertFlag("--max-context", targetCtx.ToString(), alsoInUserArgs: false);
                }
            }
            else if (model.Family == StrataModelFamily.Inkling2Mini)
            {
                root["vram_reserve_mib"] = hw.RecommendedVramReserveMib;
                root["ui_reserve_applied"] = hw.RecommendedVramReserveMib;
                if (HasAnyFlag(args, "--vram-experts-gb"))
                {
                    double expertsGb = Math.Round(Math.Clamp(hw.PrimaryGpu.VramGb - 2.6, 3.5, 20.0), 2);
                    UpsertFlag("--vram-experts-gb", expertsGb.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), alsoInUserArgs: false);
                }
            }

            // Tune vision sidecar threads & GPU offload based on VRAM headroom
            if (root["vision"] is JsonObject visionObj)
            {
                visionObj["threads"] = hw.RecommendedPoolWorkers;
                visionObj["gpu"] = hw.PrimaryGpu.VramGb >= 20.0 && !hw.IsLowVramProfile;
            }

            root["ui_resource_profile"] = hw.RecommendedResourceProfile;
            root["args"] = ToJsonArray(args);
            if (userArgs.Count > 0) root["user_args"] = ToJsonArray(userArgs);
            if (hasArgsWritten) root["args_written"] = ToJsonArray(args);

            var newJson = root.ToJsonString(WriteOptions) + Environment.NewLine;
            _ = JsonNode.Parse(newJson) ?? throw new InvalidOperationException("Validation failed on optimized JSON.");

            var tmpPath = model.FilePath + ".hwopt-tmp";
            File.WriteAllText(tmpPath, newJson, new UTF8Encoding(false));
            File.Move(tmpPath, model.FilePath, overwrite: true);

            int activeCount = CountActiveSupportedFeatures(model, optimalState);
            return new OperationResult(true, $"Auto-optimized {model.DisplayName} ({activeCount} tweaks, {hw.RecommendedPoolWorkers} workers, {hw.RecommendedKvResident:N0} KV, {hw.RecommendedVramReserveMib} MiB reserve).");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Applied tweaks, but hardware tuning hit an error: {ex.Message}");
        }
    }

    public StrataModelEngineSettings ReadModelEngineSettings(StrataModelConfig model)
    {
        var s = new StrataModelEngineSettings();
        if (model.IsVirtualCatalogProfile || string.IsNullOrWhiteSpace(model.FilePath) || !File.Exists(model.FilePath))
            return s;

        try
        {
            var text = File.ReadAllText(model.FilePath, Encoding.UTF8);
            var root = JsonNode.Parse(text)?.AsObject();
            if (root is null) return s;

            var args = ReadStringList(root["args"]);
            var userArgs = ReadStringList(root["user_args"]);

            static string NormalizeAuto(string? v)
            {
                string t = (v ?? "").Trim();
                return t.Equals("auto", StringComparison.OrdinalIgnoreCase) ? "" : t;
            }

            s.MaxContext = NormalizeAuto(GetFlagValue(args, "--max-context"));
            s.DetectedMaxContext = TryDetectModelMaxContext(root, args, model.FilePath);
            s.KvQuant = NormalizeAuto(GetFlagValue(userArgs, "--kv") ?? GetFlagValue(args, "--kv")).ToLowerInvariant();
            s.KvResident = NormalizeAuto(GetFlagValue(userArgs, "--kv-resident") ?? GetFlagValue(args, "--kv-resident"));

            var vramFlag = NormalizeAuto(GetFlagValue(userArgs, "--vram-reserve-mib") ?? GetFlagValue(args, "--vram-reserve-mib"));
            if (!string.IsNullOrEmpty(vramFlag))
            {
                s.VramReserveMib = vramFlag;
            }
            else if (root["vram_reserve_mib"] is JsonValue vVal)
            {
                try
                {
                    int mib = vVal.GetValue<int>();
                    if (mib > 0) s.VramReserveMib = mib.ToString(CultureInfo.InvariantCulture);
                }
                catch { /* Ignore non-int */ }
            }

            string resProf = (root["ui_resource_profile"]?.GetValue<string>() ?? "auto").Trim().ToLowerInvariant();
            s.ResourceProfile = resProf is "performance" or "balanced" or "conservative" ? resProf : "auto";

            s.PrefillChunk = NormalizeAuto(GetFlagValue(args, "--prefill"));
            s.PoolWorkers = NormalizeAuto(GetFlagValue(userArgs, "--pool-workers") ?? GetFlagValue(args, "--pool-workers"));

            string thinking = (root["thinking"]?.GetValue<string>() ?? "").Trim().ToLowerInvariant();
            s.Thinking = thinking is "on" or "off" ? thinking : "";

            string effort = (root["effort"]?.GetValue<string>() ?? "").Trim().ToLowerInvariant();
            s.Effort = effort is "off" or "low" or "medium" or "high" ? effort : "";

            string drafting = (root["drafting"]?.GetValue<string>() ?? "").Trim().ToLowerInvariant();
            s.Drafting = drafting is "off" or "mtp" or "dflash2" ? drafting : "";

            s.SpecTokens = NormalizeAuto(GetFlagValue(args, "--spec"));

            bool hasVisionObj = root["vision"] is JsonObject;
            bool hasVisionArg = HasAnyFlag(args, "--vision");
            bool hasStoredVisionPath = !string.IsNullOrWhiteSpace(root["ui_vision_path"]?.GetValue<string>());
            s.SupportsVisionConfig = hasVisionObj || hasVisionArg || hasStoredVisionPath || root.ContainsKey("ui_vision_enabled");

            bool? uiVisionEnabled = null;
            if (root["ui_vision_enabled"] is JsonValue veVal)
            {
                try { uiVisionEnabled = veVal.GetValue<bool>(); } catch { /* Ignore */ }
            }

            if (uiVisionEnabled == false)
            {
                s.VisionMode = "off";
            }
            else if (root["vision"] is JsonObject vObj)
            {
                if (hasVisionArg || uiVisionEnabled == true)
                {
                    bool gpu = false;
                    if (vObj["gpu"] is JsonValue gVal)
                    {
                        try { gpu = gVal.GetValue<bool>(); } catch { /* Ignore */ }
                    }
                    s.VisionMode = gpu ? "gpu" : "cpu";
                }
            }
            else if (hasVisionArg)
            {
                string reader = (GetFlagValue(args, "--vision-reader") ?? "").Trim().ToLowerInvariant();
                s.VisionMode = reader is "gpu" or "cpu" ? reader : (uiVisionEnabled == true ? "cpu" : "");
            }
        }
        catch { /* Return defaults on malformed JSON */ }

        return s;
    }

    private static int? TryDetectModelMaxContext(JsonObject root, List<string> args, string configFilePath)
    {
        static int? TryReadValidCtx(JsonNode? node)
        {
            if (node is not JsonValue val) return null;
            try
            {
                if (val.TryGetValue<long>(out long l) && l >= 1024 && l <= 16_777_216)
                    return (int)l;
                if (val.TryGetValue<string>(out string? s) &&
                    int.TryParse(s?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) &&
                    parsed >= 1024 && parsed <= 16_777_216)
                    return parsed;
            }
            catch { /* Ignore non-numeric */ }
            return null;
        }

        // 1. Check strata-*.json metadata fields if present
        foreach (string key in new[] { "native_context", "context_length", "max_position_embeddings", "model_max_context" })
        {
            if (TryReadValidCtx(root[key]) is int jsonCtx)
                return jsonCtx;
        }

        string? configDir = Path.GetDirectoryName(configFilePath);

        string? ResolveArgPath(string raw)
        {
            string p = raw.Trim().Trim('"');
            if (string.IsNullOrEmpty(p)) return null;
            if (File.Exists(p)) return p;
            if (!string.IsNullOrEmpty(configDir))
            {
                string combined = Path.Combine(configDir, p);
                if (File.Exists(combined)) return combined;
            }
            return null;
        }

        // 2. Read *.context_length directly from main model .gguf header if referenced in args
        string? ggufPath = null;
        string? modelDir = null;
        foreach (string arg in args)
        {
            if (string.IsNullOrWhiteSpace(arg) || arg.StartsWith('-')) continue;
            if (arg.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) &&
                !arg.Contains("PLE", StringComparison.OrdinalIgnoreCase) &&
                !arg.Contains("mmproj", StringComparison.OrdinalIgnoreCase) &&
                !arg.Contains("cvec", StringComparison.OrdinalIgnoreCase) &&
                !arg.Contains("projection", StringComparison.OrdinalIgnoreCase))
            {
                string? resolved = ResolveArgPath(arg);
                if (resolved is not null)
                {
                    ggufPath = resolved;
                    modelDir ??= Path.GetDirectoryName(resolved);
                    break;
                }
            }
            else if (arg.EndsWith(".strata", StringComparison.OrdinalIgnoreCase))
            {
                string? resolved = ResolveArgPath(arg);
                if (resolved is not null)
                    modelDir ??= Path.GetDirectoryName(resolved);
            }
        }

        if (ggufPath is not null && TryReadGgufContextLength(ggufPath) is int ggufCtx)
            return ggufCtx;

        // 3. Fallback: inspect sibling config.json (e.g. HuggingFace / .strata model directory)
        if (!string.IsNullOrEmpty(modelDir))
        {
            string hfConfig = Path.Combine(modelDir, "config.json");
            if (File.Exists(hfConfig))
            {
                try
                {
                    var hfRoot = JsonNode.Parse(File.ReadAllText(hfConfig, Encoding.UTF8))?.AsObject();
                    if (hfRoot is not null)
                    {
                        foreach (string key in new[] { "max_position_embeddings", "max_sequence_length", "context_length", "n_ctx" })
                        {
                            if (TryReadValidCtx(hfRoot[key]) is int cfgCtx)
                                return cfgCtx;
                        }
                        if (hfRoot["text_config"] is JsonObject textCfg)
                        {
                            foreach (string key in new[] { "max_position_embeddings", "max_sequence_length", "context_length" })
                            {
                                if (TryReadValidCtx(textCfg[key]) is int txtCtx)
                                    return txtCtx;
                            }
                        }
                    }
                }
                catch { /* Ignore unreadable config.json */ }
            }
        }

        return null;
    }

    private static int? TryReadGgufContextLength(string ggufPath)
    {
        try
        {
            using var fs = new FileStream(ggufPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length < 24) return null;
            using var br = new BinaryReader(fs, Encoding.UTF8, leaveOpen: false);

            var magic = Encoding.ASCII.GetString(br.ReadBytes(4));
            if (magic != "GGUF") return null;

            uint version = br.ReadUInt32();
            if (version is < 2 or > 3) return null;

            _ = br.ReadUInt64(); // tensor count
            ulong kvCount = br.ReadUInt64();
            if (kvCount == 0 || kvCount > 65536) return null;

            string ReadGgufString()
            {
                ulong len = br.ReadUInt64();
                if (len > 256 * 1024) throw new InvalidDataException("GGUF key/string too large.");
                return Encoding.UTF8.GetString(br.ReadBytes((int)len));
            }

            void SkipGgufString()
            {
                ulong len = br.ReadUInt64();
                if (len > (ulong)fs.Length) throw new InvalidDataException("Invalid GGUF string length.");
                fs.Seek((long)len, SeekOrigin.Current);
            }

            void SkipGgufValue(uint valType)
            {
                switch (valType)
                {
                    case 0 or 1 or 7: fs.Seek(1, SeekOrigin.Current); break;
                    case 2 or 3: fs.Seek(2, SeekOrigin.Current); break;
                    case 4 or 5 or 6: fs.Seek(4, SeekOrigin.Current); break;
                    case 8: SkipGgufString(); break;
                    case 9:
                        uint elemType = br.ReadUInt32();
                        ulong arrLen = br.ReadUInt64();
                        long fixedElemSize = elemType switch
                        {
                            0 or 1 or 7 => 1,
                            2 or 3 => 2,
                            4 or 5 or 6 => 4,
                            10 or 11 or 12 => 8,
                            _ => -1,
                        };
                        if (fixedElemSize > 0)
                        {
                            fs.Seek((long)(arrLen * (ulong)fixedElemSize), SeekOrigin.Current);
                        }
                        else if (elemType == 8)
                        {
                            for (ulong j = 0; j < arrLen; j++) SkipGgufString();
                        }
                        else
                        {
                            for (ulong j = 0; j < arrLen; j++) SkipGgufValue(elemType);
                        }
                        break;
                    case 10 or 11 or 12: fs.Seek(8, SeekOrigin.Current); break;
                    default: throw new InvalidDataException($"Unknown GGUF value type {valType}.");
                }
            }

            for (ulong i = 0; i < kvCount; i++)
            {
                string key = ReadGgufString();
                uint valType = br.ReadUInt32();
                if (key.EndsWith(".context_length", StringComparison.OrdinalIgnoreCase))
                {
                    long? raw = valType switch
                    {
                        4 => br.ReadUInt32(),
                        5 => br.ReadInt32(),
                        10 => (long)br.ReadUInt64(),
                        11 => br.ReadInt64(),
                        _ => null,
                    };
                    if (raw is >= 1024 and <= 16_777_216)
                        return (int)raw.Value;
                    if (raw is null)
                        SkipGgufValue(valType);
                }
                else
                {
                    SkipGgufValue(valType);
                }
            }
        }
        catch { /* Best-effort metadata inspection */ }

        return null;
    }

    public OperationResult SaveModelEngineSettings(StrataModelConfig model, StrataModelEngineSettings settings)
    {
        if (model.IsVirtualCatalogProfile || string.IsNullOrWhiteSpace(model.FilePath) || !File.Exists(model.FilePath))
            return new OperationResult(false, "Select an installed Strata model on disk to save engine settings.");

        try
        {
            var text = File.ReadAllText(model.FilePath, Encoding.UTF8);
            var root = JsonNode.Parse(text)?.AsObject();
            if (root is null)
                return new OperationResult(false, $"{model.FileName} is not a valid JSON object.");

            var args = ReadStringList(root["args"]);
            bool hadUserArgs = root.ContainsKey("user_args");
            var userArgs = ReadStringList(root["user_args"]);
            bool hasArgsWritten = root.ContainsKey("args_written");

            void SetOrStripFlag(string flag, string? value, bool syncUserArgs)
            {
                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { flag };
                args = StripFlags(args, set);
                if (syncUserArgs)
                    userArgs = StripFlags(userArgs, set);
                else if (HasAnyFlag(userArgs, flag))
                    userArgs = StripFlags(userArgs, set);

                string clean = (value ?? "").Trim();
                if (!string.IsNullOrEmpty(clean) && !clean.Equals("auto", StringComparison.OrdinalIgnoreCase))
                {
                    args.Add(flag);
                    args.Add(clean);
                    if (syncUserArgs)
                    {
                        userArgs.Add(flag);
                        userArgs.Add(clean);
                    }
                }
            }

            // 1. Max Context (--max-context + ui_context_chosen)
            if (!string.IsNullOrWhiteSpace(settings.MaxContext) &&
                int.TryParse(settings.MaxContext.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int ctxVal) &&
                ctxVal > 0)
            {
                SetOrStripFlag("--max-context", ctxVal.ToString(CultureInfo.InvariantCulture), syncUserArgs: false);
                root["ui_context_chosen"] = true;
            }
            else
            {
                SetOrStripFlag("--max-context", null, syncUserArgs: false);
                root.Remove("ui_context_chosen");
            }

            // 2. KV Quant (--kv in args & user_args)
            string kvq = (settings.KvQuant ?? "").Trim().ToLowerInvariant();
            SetOrStripFlag("--kv", kvq is "int8" or "fp16" or "q4" ? kvq : null, syncUserArgs: true);

            // 3. Resident KV (--kv-resident in args & user_args)
            string kvr = (settings.KvResident ?? "").Trim();
            SetOrStripFlag("--kv-resident",
                int.TryParse(kvr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int kvrInt) && kvrInt > 0
                    ? kvrInt.ToString(CultureInfo.InvariantCulture) : null,
                syncUserArgs: true);

            // 4. VRAM Reserve (--vram-reserve-mib in args & user_args + top-level vram_reserve_mib & ui_reserve_applied)
            string vram = (settings.VramReserveMib ?? "").Trim();
            if (int.TryParse(vram, NumberStyles.Integer, CultureInfo.InvariantCulture, out int mibVal) && mibVal > 0)
            {
                SetOrStripFlag("--vram-reserve-mib", mibVal.ToString(CultureInfo.InvariantCulture), syncUserArgs: true);
                root["vram_reserve_mib"] = mibVal;
                root["ui_reserve_applied"] = mibVal;
            }
            else
            {
                SetOrStripFlag("--vram-reserve-mib", null, syncUserArgs: true);
                root.Remove("vram_reserve_mib");
                root.Remove("ui_reserve_applied");
            }

            // 5. Resource Profile (ui_resource_profile)
            string rp = (settings.ResourceProfile ?? "auto").Trim().ToLowerInvariant();
            root["ui_resource_profile"] = rp is "performance" or "balanced" or "conservative" ? rp : "auto";

            // 6. Prefill Chunk (--prefill in args)
            string prefill = (settings.PrefillChunk ?? "").Trim();
            SetOrStripFlag("--prefill",
                int.TryParse(prefill, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pfInt) && pfInt > 0
                    ? pfInt.ToString(CultureInfo.InvariantCulture) : null,
                syncUserArgs: false);

            // 7. CPU Pool Workers (--pool-workers in args & user_args)
            string workers = (settings.PoolWorkers ?? "").Trim();
            SetOrStripFlag("--pool-workers",
                int.TryParse(workers, NumberStyles.Integer, CultureInfo.InvariantCulture, out int wInt) && wInt > 0
                    ? wInt.ToString(CultureInfo.InvariantCulture) : null,
                syncUserArgs: true);

            // 8. Thinking (thinking + ui_thinking_written)
            string thinking = (settings.Thinking ?? "").Trim().ToLowerInvariant();
            if (thinking is "on" or "off")
            {
                root["thinking"] = thinking;
                root["ui_thinking_written"] = thinking;
            }
            else
            {
                root.Remove("thinking");
                root.Remove("ui_thinking_written");
            }

            // 9. Reasoning Effort (effort)
            string effort = (settings.Effort ?? "").Trim().ToLowerInvariant();
            if (effort is "off" or "low" or "medium" or "high")
                root["effort"] = effort;
            else
                root.Remove("effort");

            // 10. Drafting (drafting)
            string drafting = (settings.Drafting ?? "").Trim().ToLowerInvariant();
            if (drafting is "off" or "mtp" or "dflash2")
                root["drafting"] = drafting;
            else
                root["drafting"] = "auto";

            // 11. Spec Tokens (--spec in args)
            string spec = (settings.SpecTokens ?? "").Trim();
            SetOrStripFlag("--spec",
                int.TryParse(spec, NumberStyles.Integer, CultureInfo.InvariantCulture, out int specInt) && specInt > 0
                    ? specInt.ToString(CultureInfo.InvariantCulture) : null,
                syncUserArgs: false);

            // 12. Vision (ui_vision_enabled, --vision, vision.gpu, plus Inkling --vision <path> & --vision-reader preservation)
            string? existingVisionPath = null;
            for (int i = 0; i < args.Count; i++)
            {
                if (args[i].Equals("--vision", StringComparison.OrdinalIgnoreCase) &&
                    i + 1 < args.Count &&
                    !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    existingVisionPath = args[i + 1];
                    break;
                }
            }
            string? savedVisionPath = existingVisionPath ?? root["ui_vision_path"]?.GetValue<string>();
            string visionMode = (settings.VisionMode ?? "").Trim().ToLowerInvariant();

            if (visionMode == "off")
            {
                if (!string.IsNullOrWhiteSpace(existingVisionPath))
                    root["ui_vision_path"] = existingVisionPath;
                root["ui_vision_enabled"] = false;
                root["ui_vision_chosen"] = true;
                var vSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "--vision", "--vision-reader" };
                args = StripFlags(args, vSet);
                userArgs = StripFlags(userArgs, vSet);
                if (root["vision"] is JsonObject vOff)
                    vOff["gpu"] = false;
            }
            else if (visionMode is "cpu" or "gpu")
            {
                root["ui_vision_enabled"] = true;
                root["ui_vision_chosen"] = true;
                if (root["vision"] is JsonObject vOn)
                {
                    vOn["gpu"] = visionMode == "gpu";
                    if (!HasAnyFlag(args, "--vision"))
                        args.Add("--vision");
                }
                else
                {
                    if (!HasAnyFlag(args, "--vision"))
                    {
                        args.Add("--vision");
                        if (!string.IsNullOrWhiteSpace(savedVisionPath))
                            args.Add(savedVisionPath);
                    }
                    if (HasAnyFlag(args, "--vision-reader") || !string.IsNullOrWhiteSpace(savedVisionPath) || model.Family == StrataModelFamily.Inkling2Mini)
                    {
                        SetOrStripFlag("--vision-reader", visionMode, syncUserArgs: false);
                    }
                }
            }
            else
            {
                // Auto: clear explicit user choice while keeping model's native vision assets intact
                root.Remove("ui_vision_chosen");
                if (root["ui_vision_enabled"] is JsonValue ve && ve.TryGetValue<bool>(out bool enabled) && !enabled)
                    root.Remove("ui_vision_enabled");
            }

            root["args"] = ToJsonArray(args);
            if (userArgs.Count > 0 || hadUserArgs)
                root["user_args"] = ToJsonArray(userArgs);
            if (hasArgsWritten)
                root["args_written"] = ToJsonArray(args);

            var newJson = root.ToJsonString(WriteOptions) + Environment.NewLine;
            _ = JsonNode.Parse(newJson) ?? throw new InvalidOperationException("Validation failed on generated JSON.");

            File.Copy(model.FilePath, model.FilePath + ".bak", overwrite: true);
            var tmpPath = model.FilePath + ".engine-tmp";
            File.WriteAllText(tmpPath, newJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tmpPath, model.FilePath, overwrite: true);

            return new OperationResult(true, $"Saved engine settings to {model.FileName}.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Failed to save engine settings for {model.FileName}: {ex.Message}");
        }
    }

    public OperationResult RestoreBackup(StrataModelConfig model)
    {
        var bakPath = model.FilePath + ".bak";
        if (!File.Exists(bakPath))
            return new OperationResult(false, $"No backup found ({model.FileName}.bak).");

        try
        {
            var text = File.ReadAllText(bakPath, Encoding.UTF8);
            var parsed = JsonNode.Parse(text)?.AsObject();
            if (parsed is null)
                return new OperationResult(false, $"{Path.GetFileName(bakPath)} is not valid JSON.");

            var tmpPath = model.FilePath + ".restore-tmp";
            File.WriteAllText(tmpPath, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tmpPath, model.FilePath, overwrite: true);
            return new OperationResult(true, $"Restored backup for {model.FileName}.");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Could not restore backup: {ex.Message}");
        }
    }

    private static JsonArray ToJsonArray(IEnumerable<string> values)
    {
        var arr = new JsonArray();
        foreach (var v in values) arr.Add(v);
        return arr;
    }
}
