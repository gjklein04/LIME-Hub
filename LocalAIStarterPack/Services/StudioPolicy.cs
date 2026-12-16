namespace LocalAIStarterPack.Services;

public static class StudioPolicy
{
    public static string? SingleReadyModel(StrataNativeStateSnapshot state)
    {
        if (!state.HostReachable || state.Checking || state.ActiveJob != null || state.Instances.Count != 1 ||
            state.ActiveReadyInstance is not { Id.Length: > 0 } ready) return null;
        return state.Catalog.FirstOrDefault(c => c.LoadedInstanceId == ready.Id && c.IsReady)?.ModelId;
    }

    public static bool NeedsMemory(string operation, LiveTelemetrySnapshot metrics)
    {
        double estimate = operation switch { "edit" => 18, "t2v" => 10, "i2v" => 24, _ => 0 };
        return estimate > 0 && (!metrics.HasGpuMetrics || metrics.VramTotalGb - metrics.VramUsedGb < estimate);
    }

    public static int RecommendedContext(double gpuGb, double ramGb, double weightsGb)
    {
        double spare = gpuGb - weightsGb;
        if (ramGb < 16 || gpuGb < 8 || spare < 1) return 8192;
        if (spare < 4 || ramGb < 32) return 16384;
        return spare >= 10 && ramGb >= 48 ? 65536 : 32768;
    }

    public static IEnumerable<BenchmarkRunRecord> Compare(IEnumerable<BenchmarkRunRecord> runs) =>
        runs.Where(r => r.GeneratedTokens > 0 && r.TokensPerSec > 0 && double.IsFinite(r.TokensPerSec))
            .GroupBy(r => (r.ModelName, r.PresetName, r.GpuLabel))
            .Select(g => g.OrderBy(r => r.TokensPerSec).ElementAt((g.Count()-1)/2))
            .OrderByDescending(r => r.TokensPerSec);
}
