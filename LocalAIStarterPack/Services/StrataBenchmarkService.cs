using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalAIStarterPack.Services;

public sealed class BenchmarkRunRecord
{
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string PresetName { get; set; } = "";
    public string ModelName { get; set; } = "";
    public int TtftMs { get; set; }
    public double TokensPerSec { get; set; }
    public int GeneratedTokens { get; set; }
    public double TotalSeconds { get; set; }
    public string GpuLabel { get; set; } = "";
}

/// <summary>
/// Built-in local speed benchmark runner that sends a standardized streaming prompt directly to
/// Strata Desktop's loopback OpenAI endpoint (http://127.0.0.1:47831/v1/chat/completions),
/// measuring Time-to-First-Token (TTFT) and real decode tok/s with zero external network traffic.
/// </summary>
public sealed class StrataBenchmarkService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(90) };
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static string HistoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LimeHub",
        "benchmark-history.json");

    public List<BenchmarkRunRecord> LoadHistory()
    {
        try
        {
            if (File.Exists(HistoryPath))
                return JsonSerializer.Deserialize<List<BenchmarkRunRecord>>(File.ReadAllText(HistoryPath, Encoding.UTF8)) ?? [];
        }
        catch { }
        return [];
    }

    public void SaveHistory(List<BenchmarkRunRecord> records)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(HistoryPath)!);
            File.WriteAllText(HistoryPath, JsonSerializer.Serialize(records.Take(20).ToList(), JsonOpts), Encoding.UTF8);
        }
        catch { }
    }

    public async Task<(bool Success, BenchmarkRunRecord? Record, string Message)> RunSpeedTestAsync(
        string presetLabel,
        string gpuLabel,
        Action<string>? onProgress = null,
        CancellationToken ct = default)
    {
        // 1. Query loopback /v1/models to discover active loaded model ID
        string? modelId = null;
        try
        {
            using var mResp = await Http.GetAsync($"{AppInstallerService.StrataLocalBaseUrl}/models", ct);
            if (!mResp.IsSuccessStatusCode)
                return (false, null, "Strata Desktop API (127.0.0.1:47831) is not responding. Launch Strata and load a model first.");

            var mJson = await mResp.Content.ReadAsStringAsync(ct);
            var root = JsonNode.Parse(mJson);
            if (root?["data"] is JsonArray arr && arr.Count > 0)
                modelId = arr[0]?["id"]?.GetValue<string>();
        }
        catch (Exception ex)
        {
            return (false, null, $"Cannot reach Strata Desktop at 127.0.0.1:47831 ({ex.Message}). Start Strata and load a model first.");
        }

        if (string.IsNullOrWhiteSpace(modelId))
            return (false, null, "Strata Desktop is running, but no model is loaded yet. Load a model in Strata first.");

        onProgress?.Invoke($"Benchmarking '{modelId}' ({presetLabel}) — measuring TTFT & decode tok/s…");

        var payload = new JsonObject
        {
            ["model"] = modelId,
            ["stream"] = true,
            ["max_tokens"] = 180,
            ["temperature"] = 0.2,
            ["messages"] = new JsonArray
            {
                new JsonObject
                {
                    ["role"] = "user",
                    ["content"] = "Write a concise, clean C# static helper class that implements a ring buffer with Push, TryPop, and Count. Include brief comments and no extra chatter.",
                },
            },
        };

        var swTotal = Stopwatch.StartNew();
        Stopwatch? swDecode = null;
        int ttftMs = 0;
        int chunkCount = 0;
        int usageCompletionTokens = 0;

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{AppInstallerService.StrataLocalBaseUrl}/chat/completions")
            {
                Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode)
                return (false, null, $"Strata returned HTTP {(int)resp.StatusCode} during speed test.");

            using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            while (await reader.ReadLineAsync(ct) is { } line)
            {
                if (ct.IsCancellationRequested) break;
                if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.Ordinal))
                    continue;
                var data = line[5..].Trim();
                if (data == "[DONE]") break;

                try
                {
                    var node = JsonNode.Parse(data);
                    var delta = node?["choices"]?[0]?["delta"];
                    string? content = delta?["content"]?.GetValue<string>() ?? delta?["reasoning_content"]?.GetValue<string>();
                    if (!string.IsNullOrEmpty(content))
                    {
                        if (swDecode is null)
                        {
                            ttftMs = (int)swTotal.ElapsedMilliseconds;
                            swDecode = Stopwatch.StartNew();
                        }
                        chunkCount++;
                    }
                    int? comp = node?["usage"]?["completion_tokens"]?.GetValue<int>();
                    if (comp is > 0) usageCompletionTokens = comp.Value;
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            return (false, null, $"Speed test interrupted: {ex.Message}");
        }

        swTotal.Stop();
        swDecode?.Stop();

        int tokens = usageCompletionTokens > 0 ? usageCompletionTokens : chunkCount;
        double decodeSec = Math.Max(0.05, (swDecode?.Elapsed.TotalSeconds ?? swTotal.Elapsed.TotalSeconds));
        double tokPerSec = tokens / decodeSec;

        if (tokens < 5)
            return (false, null, "Model returned fewer than 5 tokens — ensure the model is fully loaded in Strata and retry.");

        var rec = new BenchmarkRunRecord
        {
            Timestamp = DateTime.Now,
            PresetName = presetLabel,
            ModelName = modelId,
            TtftMs = ttftMs,
            TokensPerSec = Math.Round(tokPerSec, 1),
            GeneratedTokens = tokens,
            TotalSeconds = Math.Round(swTotal.Elapsed.TotalSeconds, 2),
            GpuLabel = gpuLabel,
        };

        var history = LoadHistory();
        history.Insert(0, rec);
        SaveHistory(history);

        return (true, rec, $"Speed Test: {rec.TokensPerSec:0.0} tok/s  •  TTFT {rec.TtftMs} ms  •  {rec.GeneratedTokens} tok in {rec.TotalSeconds:0.0}s ({modelId})");
    }

    public static string ExportHistoryMarkdown(IReadOnlyList<BenchmarkRunRecord> records)
    {
        var sb = new StringBuilder();
        sb.AppendLine("## LIME Harness Speed Benchmark Results");
        sb.AppendLine();
        sb.AppendLine("| Time | Preset | Model | GPU | TTFT | Decode Speed | Tokens |");
        sb.AppendLine("| --- | --- | --- | --- | :---: | :---: | :---: |");
        foreach (var r in records)
        {
            sb.AppendLine($"| {r.Timestamp:MM-dd HH:mm} | **{r.PresetName}** | `{r.ModelName}` | {r.GpuLabel} | {r.TtftMs} ms | **{r.TokensPerSec:0.0} tok/s** | {r.GeneratedTokens} |");
        }
        return sb.ToString();
    }
}
