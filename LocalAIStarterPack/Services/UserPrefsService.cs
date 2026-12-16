using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace LocalAIStarterPack.Services;

/// <summary>
/// Persisted user preferences &amp; saved tweak presets for Strata Desktop &amp; DeepSeek Harness.
/// Reads/writes %LOCALAPPDATA%\StrataDesktopTweaks\prefs.json so all existing Strata Tweaks settings carry over seamlessly.
/// </summary>
public sealed class UserPreferences
{
    public string DevWatermarkName { get; set; } = "";
    public bool? PreferDarkTheme { get; set; }
    public bool AutoLoadLastStrataModel { get; set; } = true;
    public string? LastReadyStrataModelId { get; set; }
    public bool RecoverHosts { get; set; } = true;
    public bool KeepAwake { get; set; }
    public bool AdvancedNav { get; set; }
    public bool ShowExtraSettings { get; set; }
    public int IdleMinutes { get; set; }
    public int TextScale { get; set; } = 100;
    public int ChatScale { get; set; } = 100;
    public string MemoryMode { get; set; } = "Auto";
    public Dictionary<string,string> AppliedProfiles { get; set; } = new();
    public List<string> FavoriteModels { get; set; } = [];
    public List<string> RecentModels { get; set; } = [];
    public Dictionary<string,ModelTweakState> CustomTuning { get; set; } = new();
    public bool AutoSave { get; set; } = false;
    public bool AutoRestart { get; set; } = true;
    public string PreferredDshProfile { get; set; } = "desktop";
    public string ActiveSetupProfile { get; set; } = "default"; // "default" | "max-speed"
    public string PreferredLanguage { get; set; } = LocalizationService.SystemCode;
    public string PluginInstallSource { get; set; } = "smart"; // "smart" | "local" | "npm"
    public bool OfflineMode { get; set; }
    public bool MinimizeToTray { get; set; }
    public bool AutoStartStackOnLaunch { get; set; } = true;
    public bool AutoStartComfyUi { get; set; } = false;
    public string ChatEffortMode { get; set; } = "auto"; // "auto" | "off" | "low" | "medium" | "high"
    public string ChatSamplingPreset { get; set; } = "balanced"; // "code" | "balanced" | "creative"
    public bool ChatDirectReplies { get; set; }
    public bool ChatAutoVerifyOnEdit { get; set; } = true;
    public bool ChatProjectMemoryEnabled { get; set; } = true;
    public bool ChatToolOutputPrunerEnabled { get; set; } = true;
    public Dictionary<string, AppProfileSettings> AppProfiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, ModelTweakState> SavedCatalogPresets { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, McpServerConfig> SavedMcpServers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class AppProfileSettings
{
    public Dictionary<string, string> StrataModelConfigs { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, ModelTweakState> SavedCatalogPresets { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> EnabledPluginPackages { get; set; } = [];
    public string DshAgentPreset { get; set; } = "standard"; // "standard" | "minimal"

    public AppProfileSettings Clone()
    {
        var copy = new AppProfileSettings
        {
            DshAgentPreset = DshAgentPreset,
            EnabledPluginPackages = EnabledPluginPackages.ToList(),
        };
        foreach (var kv in StrataModelConfigs)
            copy.StrataModelConfigs[kv.Key] = kv.Value;
        foreach (var kv in SavedCatalogPresets)
            copy.SavedCatalogPresets[kv.Key] = kv.Value.Clone();
        return copy;
    }
}

public sealed class ModelTweakState
{
    public Dictionary<string, bool> Flags { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string EspScale { get; set; } = "1.0";
    public string EspMode { get; set; } = "project";
    public string EspLayerStart { get; set; } = "";
    public string EspLayerEnd { get; set; } = "";
    public string? CustomVectorPath { get; set; }
    public string TailSkipRank { get; set; } = "7";
    public string InklingTurboMode { get; set; } = "turbo";
    public int ThinkingBudget { get; set; }
    public string LoopPasses { get; set; } = "2";
    public string LoopCoda { get; set; } = "auto";
    public string LoopCdOmega { get; set; } = "0.0";
    public string? CustomLoopAdapterPath { get; set; }

    public ModelTweakState Clone()
    {
        var copy = new ModelTweakState
        {
            EspScale = EspScale,
            EspMode = EspMode,
            EspLayerStart = EspLayerStart,
            EspLayerEnd = EspLayerEnd,
            CustomVectorPath = CustomVectorPath,
            TailSkipRank = TailSkipRank,
            InklingTurboMode = InklingTurboMode,
            ThinkingBudget = ThinkingBudget,
            LoopPasses = LoopPasses,
            LoopCoda = LoopCoda,
            LoopCdOmega = LoopCdOmega,
            CustomLoopAdapterPath = CustomLoopAdapterPath,
        };
        foreach (var kv in Flags)
            copy.Flags[kv.Key] = kv.Value;
        return copy;
    }

    public bool GetFlag(string id) => Flags.TryGetValue(id, out bool v) && v;

    public bool ValueEquals(ModelTweakState other)
    {
        if (ThinkingBudget != other.ThinkingBudget ||
            !string.Equals(EspScale, other.EspScale, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(EspMode, other.EspMode, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(EspLayerStart, other.EspLayerStart, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(EspLayerEnd, other.EspLayerEnd, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(CustomVectorPath ?? "", other.CustomVectorPath ?? "", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(TailSkipRank, other.TailSkipRank, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(InklingTurboMode, other.InklingTurboMode, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(LoopPasses, other.LoopPasses, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(LoopCoda, other.LoopCoda, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(LoopCdOmega, other.LoopCdOmega, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(CustomLoopAdapterPath ?? "", other.CustomLoopAdapterPath ?? "", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var keys = new HashSet<string>(Flags.Keys, StringComparer.OrdinalIgnoreCase);
        keys.UnionWith(other.Flags.Keys);
        foreach (var k in keys)
        {
            if (GetFlag(k) != other.GetFlag(k))
                return false;
        }
        return true;
    }
}

public static class UserPrefsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string PrefsFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "StrataDesktopTweaks",
        "prefs.json");

    public static UserPreferences Load()
    {
        try
        {
            var path = PrefsFilePath;
            var loaded = ReadPreferences(path) ?? ReadPreferences(path + ".bak") ?? new UserPreferences();
            loaded.AppliedProfiles ??= new();
            loaded.FavoriteModels ??= [];
            loaded.RecentModels ??= [];
            loaded.CustomTuning ??= new();
            loaded.TextScale = Math.Clamp(loaded.TextScale, 90, 115);
            loaded.ChatScale = Math.Clamp(loaded.ChatScale, 75, 150);
            if (loaded.MemoryMode is not ("Auto" or "Manual" or "Performance")) loaded.MemoryMode = "Auto";

            loaded.SavedCatalogPresets ??= new Dictionary<string, ModelTweakState>(StringComparer.OrdinalIgnoreCase);
            loaded.SavedMcpServers ??= new Dictionary<string, McpServerConfig>(StringComparer.OrdinalIgnoreCase);
            loaded.AppProfiles ??= new Dictionary<string, AppProfileSettings>(StringComparer.OrdinalIgnoreCase);
            loaded.AppProfiles = new Dictionary<string, AppProfileSettings>(loaded.AppProfiles, StringComparer.OrdinalIgnoreCase);
            foreach (var profile in loaded.AppProfiles.Values)
            {
                profile.StrataModelConfigs ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                profile.StrataModelConfigs = new Dictionary<string, string>(profile.StrataModelConfigs, StringComparer.OrdinalIgnoreCase);
                profile.SavedCatalogPresets ??= new Dictionary<string, ModelTweakState>(StringComparer.OrdinalIgnoreCase);
                profile.SavedCatalogPresets = new Dictionary<string, ModelTweakState>(profile.SavedCatalogPresets, StringComparer.OrdinalIgnoreCase);
                profile.EnabledPluginPackages ??= [];
                if (string.IsNullOrWhiteSpace(profile.DshAgentPreset) || profile.DshAgentPreset.Equals("qwen38", StringComparison.OrdinalIgnoreCase))
                    profile.DshAgentPreset = "standard";
            }
            // Ship with Default & Max Speed built-in profiles (+ any custom profiles user creates on Setup).
            loaded.PreferredDshProfile = "desktop";
            if (string.IsNullOrWhiteSpace(loaded.ActiveSetupProfile))
                loaded.ActiveSetupProfile = "default";
            loaded.PreferredLanguage = LocalizationService.NormalizeCode(loaded.PreferredLanguage);
            if (string.IsNullOrWhiteSpace(loaded.PluginInstallSource))
                loaded.PluginInstallSource = "smart";
            return loaded;
        }
        catch
        {
            return new UserPreferences();
        }
    }

    public static UserPreferences? ReadPreferences(string file)
    {
        try { return JsonSerializer.Deserialize<UserPreferences>(File.ReadAllText(file), JsonOptions); }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    public static void Save(UserPreferences prefs)
    {
        try
        {
            var path = PrefsFilePath;
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var json = JsonSerializer.Serialize(prefs, JsonOptions) + Environment.NewLine;
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            if (ReadPreferences(path) != null)
                File.Replace(tmp, path, path + ".bak");
            else
                File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            // Best-effort persistence
        }
    }
}
