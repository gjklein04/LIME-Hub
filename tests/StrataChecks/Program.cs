using LocalAIStarterPack.Services;
using System.Text.Json.Nodes;

// Build the app first. These checks run without WebView2, a GPU or a model.
var dir = Directory.CreateTempSubdirectory();
try
{
    var engine = new StrataService();
    var snap = new StrataEnvironmentSnapshot();
    foreach (var family in new[] { StrataModelFamily.Qwen4Strata, StrataModelFamily.Qwen4Gguf, StrataModelFamily.Qwen38FlashNext })
    {
        var file = Path.Combine(dir.FullName, $"strata-{family}.json");
        var model = new StrataModelConfig { FilePath = file, Family = family };
        const string original = """
            {"args":["--model","test.gguf","--kv","int8","--max-context","8192","--loop-adapter","a"],
             "user_args":["--pool-workers","4"],"args_written":[],"env":{"KEEP":"ok","STRATA_ADAPT_FETCH":"2"},
             "vision":{"threads":4,"path":"vision.gguf"},"thinking":"on","effort":"high","vram_reserve_mib":123}
            """;
        File.WriteAllText(file, original);
        var fast = engine.BuildMaxSpeedState(model, new ModelTweakState());
        Check(fast.GetFlag("reasoning_loop_recovery") && fast.GetFlag("reasoning_close_retry"), "Max Speed recovery");
        var result = engine.ApplyTweakState(model, fast, snap, directAnswers: true);
        Check(result.Success, result.Message);
        var direct = JsonNode.Parse(File.ReadAllText(file));
        Check(direct["thinking"].ToString() == "off" && direct["effort"].ToString() == "off", "direct answers");
        Check(direct["reasoning_loop_recovery"].GetValue<bool>() && direct["reasoning_close_retry"].GetValue<bool>(), "saved recovery");
        Check(File.ReadAllText(file + ".bak") == original, "backup");
        result = engine.ApplyTweakState(model, engine.BuildStockState(model), snap, resetOverrides: true);
        Check(result.Success, result.Message);
        var stock = JsonNode.Parse(File.ReadAllText(file));
        foreach (var key in new[] { "thinking", "effort", "reasoning_loop_recovery", "reasoning_close_retry", "vram_reserve_mib", "user_args" })
            Check(stock[key] == null, key);
        Check(JsonNode.DeepEquals(stock["args"], JsonNode.Parse("""["--model","test.gguf"]""")), "args");
        Check(JsonNode.DeepEquals(stock["args_written"], stock["args"]), "mirror");
        Check(stock["env"]["KEEP"].ToString() == "ok" && stock["env"]["STRATA_ADAPT_FETCH"] == null, "env");
        Check(stock["vision"]["threads"] == null && stock["vision"]["path"].ToString() == "vision.gguf", "vision");
        Console.WriteLine($"{family} passed");
    }
}
finally { dir.Delete(true); }

static void Check(bool pass, string message)
{
    if (!pass) throw new InvalidOperationException(message);
}
