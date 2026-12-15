using System.Security.Cryptography;
using System.Text.Json;

namespace LocalAIStarterPack.Services;

public static class StrataLoopAdapter
{
    // Niko1221/Strata a88dd18, terminal/strata_control/qwen4_family.py FILES
    // and terminal/data/qwen4-sources.json. This is the sidecar, never the weights.
    public const long Bytes = 147_355_424;
    private const string Digest = "072faae7c344eaa807fa19c0e6c2a1d87bec7503452f5403be75d05e2210b7f2";
    private const string Source = "https://huggingface.co/strata-engine/Qwen4-35B-A3B-Strata/resolve/7075570aadec5c33168c9295521d032bc2b83c48/";
    public static string BundledPath => Path.Combine(AppContext.BaseDirectory, "Adapters", StrataService.Qwen4LoopFileName);
    public static string CachePath => Path.Combine(Path.GetDirectoryName(UserPrefsService.PrefsFilePath)!,
        "Adapters", Digest[..12], StrataService.Qwen4LoopFileName);

    public static bool Matches(StrataModelConfig model, string? path)
    {
        if (!model.SupportsLoop || string.IsNullOrWhiteSpace(path) ||
            !path.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            using var stream = File.OpenRead(path);
            if (model.IsQwen4 && stream.Length != Bytes) return false;
            using var reader = new BinaryReader(stream);
            long length = reader.ReadInt64();
            if (length is < 2 or > 4_194_304 || length + 8 >= stream.Length) return false;
            using var doc = JsonDocument.Parse(reader.ReadBytes((int)length));
            var root = doc.RootElement;
            if (model.IsQwen4)
                return root.GetProperty("__metadata__").GetProperty("format").GetString() == "strata_dual_coda_loop_v1";
            // Older gated-workspace adapters use a different mixer and hidden width.
            return root.GetProperty("core_steps.0.mixer.norm.weight").GetProperty("shape")[0].GetInt32() == model.ExpectedVectorDim;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or
            KeyNotFoundException or InvalidOperationException or ArgumentException or IndexOutOfRangeException or FormatException)
        {
            return false;
        }
    }

    public static async Task<bool> VerifyAsync(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        return stream.Length == Bytes && Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct)) == Digest;
    }

    public static async Task<string> InstallAsync(Action<float, string> progress, CancellationToken ct)
    {
        string target = CachePath;
        if (File.Exists(target) && await VerifyAsync(target, ct)) return target;
        if (!NetworkGuard.IsOnline) throw new InvalidOperationException("Offline mode is on. Choose a local file or go to Settings.");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string temp = target + "." + Guid.NewGuid().ToString("N");
        try
        {
            var result = await AppInstallerService.DownloadFileAsync(Source + StrataService.Qwen4LoopFileName,
                temp, "Qwen4 Loop", progress, null, ct);
            ct.ThrowIfCancellationRequested();
            if (!result.Success) throw new IOException(result.Message);
            progress(95, "Checking the adapter against Strata’s SHA-256…");
            if (!await VerifyAsync(temp, ct)) throw new InvalidDataException("Incomplete or unexpected adapter. Try downloading again.");
            File.Move(temp, target, overwrite: true);
            return target;
        }
        finally { File.Delete(temp); }
    }
}
