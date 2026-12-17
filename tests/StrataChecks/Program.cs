using LocalAIStarterPack.Services;
using System.Text.Json.Nodes;

// Build the app first. These checks run without WebView2, a GPU or a model.
var dir = Directory.CreateTempSubdirectory();
try
{
    var assembly=typeof(PromptStream).Assembly;
    foreach (var id in new[]{"visual","interface","game","research","engineering"})
    {
        using var guide = new StreamReader(assembly.GetManifestResourceStream($"lime-{id}.md")!);
        var text=guide.ReadToEnd();
        Check(text.Contains($"name: lime-{id}") && text.Contains("## ") && text.Length>800, $"guide {id}");
    }
    Console.WriteLine("Five embedded knowledge guides passed");
    var counts=new List<int>();
    using var stream=new StringContent("""
        data: {"choices":[{"delta":{"reasoning_content":"ignore"}}]}

        data: {"choices":[{"delta":{"content":"First "}}]}

        data: {"choices":[{"delta":{"content":"question"}}]}

        data: [DONE]
        """,System.Text.Encoding.UTF8,"text/event-stream");
    Check(await PromptStream.ReadAsync(stream,counts.Add,default)=="First question" && counts.Last()==14,"stream progress");
    using var fallback=new StringContent("""{"choices":[{"message":{"content":"Answer"}}]}""");
    Check(await PromptStream.ReadAsync(fallback,counts.Add,default)=="Answer","non-streaming response");
    using var partialStream=new StringContent("""data: {"choices":[{"delta":{"content":"incomplete"}}]}""",System.Text.Encoding.UTF8,"text/event-stream");
    try { await PromptStream.ReadAsync(partialStream,counts.Add,default); throw new Exception("accepted partial answer"); }
    catch(InvalidDataException) {}
    Console.WriteLine("Enhance progress and interrupted streams passed");
    var folder=Path.Combine(dir.FullName,"project");
    Directory.CreateDirectory(folder);
    var page=Path.Combine(folder,"index.html");
    var js=Path.Combine(folder,"code.js");
    var css=Path.Combine(folder,"layout.css");
    File.WriteAllText(page,"before");
    File.WriteAllText(js,"let i=0;");
    File.WriteAllText(Path.Combine(folder,".env"),"ignored");
    var review=new ProjectReview(folder);
    review.Begin("UI Editor");
    File.WriteAllText(page,"after");
    File.WriteAllText(css,"body{}");
    File.Delete(js);
    review.Finish();
    Check(review.List().Length==3 && review.Html("index.html")=="after","capture added, deleted and modified source");
    try {review.Html("../index.html");throw new Exception("escaped project");}catch(IOException){}
    review.Decide("code.js",review.Version("code.js"),true);
    review.Decide("layout.css",review.Version("layout.css"),true);
    Check(File.ReadAllText(js)=="let i=0;" && !File.Exists(css),"restore deleted file and undo created file");
    File.WriteAllText(page,"manual change");
    try {review.Decide("index.html",review.Version("index.html"),true);throw new Exception("overwrote manual edit");}catch(IOException){}
    Check(File.ReadAllText(page)=="manual change","protect newer edits");
    review.Begin("Renderer");
    File.WriteAllText(page,"updated");
    review.Finish();
    review.Decide("index.html",review.Version("index.html"),false);
    Check(review.List().Length==0 && File.ReadAllText(page)=="updated","approve edited file");
    review.Begin("Pending","old");
    File.WriteAllText(page,"earlier edit");
    review.Finish();
    review.Begin("UI","new");
    File.WriteAllText(page,"combined edit");
    File.WriteAllText(css,"new file");
    File.WriteAllText(js,"changed");
    review.Finish();
    File.WriteAllText(js,"manual");
    Check(review.ApproveReviewed("other")==0 && review.ApproveReviewed("new")==1,
        "only unchanged files in this run auto-approve");
    Check(review.ApproveReviewed("new")==0,"automatic review is idempotent");
    review.Decide("layout.css",review.Version("layout.css"),true);
    Check(!File.Exists(css) && File.ReadAllText(js)=="manual","auto-approved file can still be undone");
    review.Begin("Navigation","third");
    File.WriteAllText(css,"approved state");
    review.Finish();
    Check(review.ApproveReviewed("third")==1,"approve fresh revision");
    review.Begin("Design","fourth");
    File.WriteAllText(css,"next edit");
    review.Finish();
    review.Decide("layout.css",review.Version("layout.css"),true);
    Check(File.ReadAllText(css)=="approved state","undo only the last run after approval");
    Console.WriteLine("Project review, automatic approval and undo passed");
    // Real switching logic, with a deterministic in-memory Strata host.
    var actions = new List<string>();
    string running = "A";
    bool warming = false;
    var route = new SwarmRouter(_ =>
    {
        var state = new StrataNativeStateSnapshot { HostReachable=true };
        foreach (string id in new[]{"A","B"})
            state.Catalog.Add(new() { ModelId=id, IsReady=true, IsInstalled=true, LoadedInstanceId=id==running?id:null });
        if (running!="") state.Instances.Add(new(){Id=running, Model=running, Status=warming?"loading":"ready"});
        warming=false;
        return Task.FromResult(state);
    }, (id,_) =>
    {
        Check(running==id, "only release the known active instance");
        actions.Add("release "+id);
        running="";
        return Task.FromResult(new OperationResult(true,""));
    }, (id,_) =>
    {
        Check(running=="", "no parallel model loads");
        actions.Add("load "+id);
        warming=true;
        running=id;
        return Task.FromResult(new OperationResult(true,""));
    });
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    await route.PrepareAsync("", _=>false,timeout.Token);
    await route.PrepareAsync("A", _=>false,timeout.Token);
    Check(actions.Count==0 && route.Original=="A","use the loaded model without reloading");
    try { await route.PrepareAsync("missing", _=>true,timeout.Token); throw new Exception("unexpected fallback"); }
    catch(InvalidOperationException) { Check(actions.Count==0,"missing bee model must not unload"); }
    try { await route.PrepareAsync("B", _=>false,timeout.Token); throw new Exception("unexpected switch"); }
    catch(OperationCanceledException) { Check(actions.Count==0,"respect user cancellation"); }
    var readyBee = await route.PrepareAsync("B", _=>true, timeout.Token);
    Check(readyBee.ActiveReadyInstance?.Model=="B" && route.Original=="A","wait out loading");
    await route.PrepareAsync("B", _=>false,timeout.Token);
    await route.PrepareAsync("", _=>false,timeout.Token);
    Check(actions.SequenceEqual(["release A","load B","release B","load A"]),"bee model restoration");
    running="B";
    try { await route.PrepareAsync("", _=>true,timeout.Token); throw new Exception("manual switch ignored"); }
    catch(InvalidOperationException) { Check(actions.Count==4,"do not undo a manual model switch"); }
    Console.WriteLine("Swarm single-model routing, cancellation and restoration passed");

    var unfinished = Path.Combine(dir.FullName, "strata-unfinished.json");
    File.WriteAllText(unfinished, "{");
    File.WriteAllText(Path.Combine(dir.FullName, "strata-.json"), "{}");
    File.WriteAllText(Path.Combine(dir.FullName, "strata-a.shared-settings.json"), "{}");
    StrataConfigIndex Poll() => new([dir.FullName]);
    var files = Poll();
    Check(files.Paths.Single() == unfinished && files.Matches(Poll()), "ignore unchanged incomplete configs and sidecars");
    File.WriteAllText(unfinished, "{}");
    Check(!files.Matches(Poll()), "detect completion of a partially written config");
    files = Poll();
    File.Move(unfinished, Path.Combine(dir.FullName, "strata-renamed.json"));
    Check(!files.Matches(Poll()), "detect replacement at the same file count");
    Console.WriteLine("Config polling and partial downloads passed");

    var pixels = new[] { -1,-1,-1,-1,-1, -1,1,1,1,-1, -1,1,-1,1,-1, -1,1,1,1,-1, -1,-1,-1,-1,-1 };
    FlatBackground.Clear(pixels,5,5,28);
    Check(pixels.Count(px=>px==0)==16 && pixels[12]==-1, "cutout preserves enclosed areas");
    var prefs = new UserPreferences();
    Check(prefs.AutoLoadLastStrataModel, "restore enabled by default");
    Check(prefs.MemoryMode == "Auto" && prefs.RecoverHosts && prefs.IdleMinutes == 0, "studio defaults");
    Check(StudioPolicy.RecommendedContext(8,16,8) == 8192 && StudioPolicy.RecommendedContext(32,64,12) == 65536, "context tiers");
    var metrics = new LiveTelemetrySnapshot { HasGpuMetrics = true, VramTotalGb = 24, VramUsedGb = 10 };
    Check(StudioPolicy.NeedsMemory("edit",metrics) && !StudioPolicy.NeedsMemory("upscale",metrics)
        && !StudioPolicy.NeedsMemory("t2v",metrics), "GPU handoff policy");
    var runs = new[]{9d,14d,1000d, double.NaN}.Select(t=>new BenchmarkRunRecord { TokensPerSec=t, GeneratedTokens=40 });
    Check(StudioPolicy.Compare(runs).Single().TokensPerSec == 14, "ignore invalid and outlier runs");
    var nativeState = new StrataNativeStateSnapshot { HostReachable = true };
    nativeState.Catalog.Add(new() { ModelId = "Qwen3.8", IsReady = true, IsInstalled = true });
    Check(nativeState.StartupModel(prefs)?.ModelId == "Qwen3.8", "single installed model on first use");
    nativeState.Catalog.Add(new() { ModelId = "35B", IsReady = true, IsInstalled = true });
    Check(nativeState.StartupModel(prefs) is null, "do not guess between installed models");
    prefs.LastReadyStrataModelId = "35B";
    Check(nativeState.StartupModel(prefs)?.ModelId == "35B", "restore last used instead of first");
    prefs.AutoLoadLastStrataModel = false;
    Check(nativeState.StartupModel(prefs) is null, "respect opt-out");
    prefs.AutoLoadLastStrataModel = true;
    nativeState.Catalog[1].IsReady = false;
    Check(nativeState.StartupModel(prefs) is null, "do not substitute another model");
    nativeState.Catalog[1].IsReady = true;
    var next = new StrataNativeStateSnapshot { HostReachable = true };
    next.Catalog.AddRange(nativeState.Catalog.Select(c => c with { }));
    Check(nativeState.SameLibraryLayoutAs(next), "no redraw on identical poll");
    next.Jobs.Add(new() { Id = "a", State = "running", ProgressPct = 1 });
    Check(!nativeState.SameLibraryLayoutAs(next), "show new job");
    nativeState.Jobs.Add(next.ActiveJob with { ProgressPct = 2, Summary = "Downloading" });
    Check(nativeState.SameLibraryLayoutAs(next), "progress updates only the job card");
    next.Jobs.Clear();
    nativeState.Jobs.Clear();
    nativeState.Instances.Add(new() { Status = "loading", Model = "Qwen3.8" });
    Check(!nativeState.SameLibraryLayoutAs(next) && nativeState.StartupModel(prefs) is null, "preserve ongoing load");
    nativeState.Instances[0].Status = "ready";
    nativeState.Instances.Add(new() { Status = "ready", IsDefault = true, Model = "35B" });
    Check(nativeState.StartupModel(prefs) is null && nativeState.ActiveReadyInstance?.Model == "35B", "prefer running default");
    Check(StudioPolicy.SingleReadyModel(nativeState)==null, "never auto-unload multiple instances");
    nativeState.Instances.RemoveAt(0);
    nativeState.Instances[0].Id="active";
    nativeState.Catalog[1].LoadedInstanceId="active";
    Check(StudioPolicy.SingleReadyModel(nativeState)=="35B", "release only the matching instance");
    nativeState.Catalog[1].LoadedInstanceId=null;
    Check(StudioPolicy.SingleReadyModel(nativeState)==null, "skip unknown instance");
    StrataModelConfig[] configs = [
        new() { ModelName = "qwen3.8-balanced", FilePath = "strata-qwen3.8-balanced.json" },
        new() { ModelName = "qwen4-35b-balanced", FilePath = "strata-qwen4-35b-balanced.json" }
    ];
    Check(StrataService.MatchCatalogId(configs, "balanced") is null, "ambiguous suffix cannot select a file");
    Check(StrataService.MatchCatalogId(configs, "Qwen4-35B-balanced") == configs[1], "exact running model");
    Check(StrataService.MatchCatalogId(configs, "qwen4_35b_balanced") == configs[1], "normalized catalog ID");
    var installer = new AppInstallerService();
    var patch = Path.Combine(dir.FullName, "cordis.patch.yml");
    const string unsloth = "      unsloth:\n        models:\n          - id: manual";
    File.WriteAllText(patch, "- id: agent-default-model\n  config:\n    provider: strata\n    model: lime-active-model\n" +
        "- id: llm-pi-ai\n  config:\n    providers:\n      strata:\n        baseURL: http://127.0.0.1:47831/v1\n" +
        "        models:\n          - id: old\n" + unsloth + "\n");
    for (int pass = 0; pass < 2; pass++)
        Check(installer.EnsureStrataDshBridge(dir.FullName, []).Success, "upgrade DSH profile");
    var repaired = File.ReadAllText(patch).ReplaceLineEndings("\n");
    Check(repaired.Contains(unsloth) && repaired.Split("- id: lime-active-model").Length == 2,
        "register active alias exactly once and preserve Unsloth");
    var engine = new StrataService();
    var snap = new StrataEnvironmentSnapshot();
    var cv = StrataService.InspectControlVectorGguf(StrataService.Qwen4VectorPath);
    Check(cv.IsValidControlVector && cv.ModelHint == "qwen4exp" && cv.EmbeddingDim == 2048 &&
        cv.MinLayer == 1 && cv.MaxLayer == 39 && cv.TensorCount == 39, "Qwen4 GGUF format");
    var partial = Path.Combine(dir.FullName, "partial.gguf");
    File.WriteAllBytes(partial, File.ReadAllBytes(cv.FilePath)[..^1000]);
    Check(!StrataService.InspectControlVectorGguf(partial).IsValidControlVector, "truncated vector");
    var light = new StrataModelConfig { Family = StrataModelFamily.Qwen4Strata, Backend = "cuda",
        FilePath = Path.Combine(dir.FullName, "test-vector.json") };
    File.WriteAllText(light.FilePath, """{"args":["--model","Qwen4.strata"]}""");
    Check(engine.ResolveEffectiveVectorPath(light, snap) == cv.FilePath, "included Qwen4 projection");
    Check(engine.ResolveEffectiveVectorPath(light, snap, Path.Combine(dir.FullName, "missing-custom.gguf")) == null,
        "never substitute a refusal projection for a missing custom file");
    var steering = new ModelTweakState();
    steering.Flags["esp"] = true;
    Check(!engine.ApplyTweakState(light, steering, snap).Success, "no vector on standalone Qwen4 engine");
    steering.Flags["speed_qwen4_on_main"] = true;
    Check(engine.ApplyTweakState(light, steering, snap).Success, "stage Qwen4 engine and vector together");
    var projected = JsonNode.Parse(File.ReadAllText(light.FilePath));
    Check(projected["env"]["STRATA_QWEN4_ON_MAIN"].ToString() == "1" &&
        projected["user_args"].ToJsonString().Contains("\"12\",\"29\"") &&
        projected["args"].ToJsonString().Contains("project"), "projection range and main engine");
    light.CurrentState.Flags["esp"] = true;
    Check(engine.ApplyTweakState(light, new ModelTweakState(), snap).Success &&
        !File.ReadAllText(light.FilePath).Contains("--control-vector"), "remove vector");
    light.Backend = "metal";
    Check(!light.CanApplyVector(steering), "Metal has no projection implementation");
    snap.DiscoveredVectors.Add(cv);
    foreach (var family in Enum.GetValues<StrataModelFamily>())
    {
        var model = new StrataModelConfig { Family = family };
        if (!model.IsQwen4)
            Check(engine.ResolveEffectiveVectorPath(model, snap) == null && StrataService.VectorIssue(model, cv) != null,
                $"no Qwen4 vector reused on {family}");
    }
    Console.WriteLine("Qwen4 projection, engine selection, removal and model isolation passed");
    var invalid = Path.Combine(dir.FullName, StrataService.Qwen4LoopFileName);
    File.WriteAllText(invalid, "incomplete download");
    var q4 = new StrataModelConfig { Family = StrataModelFamily.Qwen4Gguf, ModelDirectory = dir.FullName };
    Check(!StrataLoopAdapter.Matches(q4, invalid), "invalid file");
    Check(!await StrataLoopAdapter.VerifyAsync(invalid, default), "size check");
    var hip = new StrataModelConfig { Family = StrataModelFamily.Qwen4Gguf, Backend = "hip" };
    Check(!hip.SupportsLoop, "unsupported GGUF backend");
    if (args.Length == 1)
    {
        var path = Path.GetFullPath(args[0]);
        Check(await StrataLoopAdapter.VerifyAsync(path, default), "official SHA-256");
        Check(StrataLoopAdapter.Matches(q4, path), "Qwen4 header");
        Check(!StrataLoopAdapter.Matches(new StrataModelConfig { Family = StrataModelFamily.Qwen38Swift }, path), "wrong family");
        snap.DiscoveredLoopAdapters.Add(path);
        Check(engine.ResolveEffectiveLoopAdapterPath(q4, snap) == path, "discover verified adapter after invalid sibling");
        q4.FilePath = Path.Combine(dir.FullName, "strata-gguf.json");
        File.WriteAllText(q4.FilePath, """{"args":["--model","Qwen4.gguf","--loop","3","--loop-file","stale"]}""");
        var state = new ModelTweakState();
        state.Flags["loop_enabled"] = true;
        state.Flags["loop_direct_t1"] = true;
        Check(engine.ApplyTweakState(q4, state, snap).Success, "enable Loop");
        var enabled = JsonNode.Parse(File.ReadAllText(q4.FilePath));
        Check(enabled["qwen4_loop"].ToString() == path && enabled["loop_direct_t1"].GetValue<bool>(), "native settings");
        Check(enabled["args"].ToJsonString().Contains("--loop-coda") && !enabled["args"].ToJsonString().Contains("stale"), "loop args");
        state.Flags["loop_enabled"] = false;
        Check(engine.ApplyTweakState(q4, state, snap).Success && !File.ReadAllText(q4.FilePath).Contains("loop"), "disable Loop");
        Console.WriteLine("Official adapter verified, enabled and removed");
    }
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
        var result = engine.ApplyTweakState(model, fast, snap, directAnswers: true, hardware: new HardwareProfile());
        Check(result.Success && File.ReadAllText(file).Contains("ui_resource_profile"),"single-save hardware tuning");
        Check(result.Success, result.Message);
        var direct = JsonNode.Parse(File.ReadAllText(file));
        Check(direct["thinking"].ToString() == "off" && direct["effort"].ToString() == "off", "direct answers");
        Check(direct["reasoning_loop_recovery"].GetValue<bool>() && direct["reasoning_close_retry"].GetValue<bool>(), "saved recovery");
        Check(File.ReadAllText(file + ".bak") == original, "backup");
        fast.ThinkingBudget = 4096;
        fast.Flags["stop_on_loop"] = true;
        Check(fast.ValueEquals(fast.Clone()), "budget clone");
        Check(engine.ApplyTweakState(model, fast, snap).Success, "save budget");
        var limited = JsonNode.Parse(File.ReadAllText(file));
        Check(limited["reasoning_budget_tokens"].GetValue<int>() == 4096 && limited["reasoning_loop_recovery"].ToString() == "stop", "stop and budget");
        result = engine.ApplyTweakState(model, engine.BuildStockState(model), snap, resetOverrides: true);
        Check(result.Success, result.Message);
        var stock = JsonNode.Parse(File.ReadAllText(file));
        foreach (var key in new[] { "thinking", "effort", "reasoning_loop_recovery", "reasoning_close_retry", "reasoning_budget_tokens", "vram_reserve_mib", "user_args" })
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
