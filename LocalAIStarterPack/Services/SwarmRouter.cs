namespace LocalAIStarterPack.Services;

// A Strata "load" response accepts a job. A new turn may start only once the
// requested instance is actually ready, and the previous one is gone.
public sealed class SwarmRouter(
    Func<CancellationToken, Task<StrataNativeStateSnapshot>> read,
    Func<string, CancellationToken, Task<OperationResult>> unload,
    Func<string, CancellationToken, Task<OperationResult>> load)
{
    public string Original { get; private set; } = "";
    public string Current { get; private set; } = "";
    public bool Switching { get; private set; }

    public async Task<StrataNativeStateSnapshot> PrepareAsync(string requested, Func<string, bool> approve, CancellationToken token)
    {
        if (Switching) throw new InvalidOperationException("A bee is already changing models.");
        Switching = true;
        try
        {
            var state = await read(token);
            token.ThrowIfCancellationRequested();
            var active = StudioPolicy.SingleReadyModel(state)
                ?? throw new InvalidOperationException("Load one ready Strata model and finish any active model jobs first.");
            if (Original == "") Original = Current = active;
            if (Current != active) throw new InvalidOperationException("The active model changed outside Swarm. Start a new run.");
            var target = requested == "" ? Original : requested;
            if (active == target) return state;
            if (!state.Catalog.Any(m => m.ModelId == target && m.IsInstalled && m.IsReady))
                throw new InvalidOperationException("The selected model is no longer installed and ready.");
            if (target != Original && !approve(target)) throw new OperationCanceledException("Model switch cancelled.");

            // Do not unload other instances if the user has changed the selection.
            var check = await read(token);
            token.ThrowIfCancellationRequested();
            if (StudioPolicy.SingleReadyModel(check) != active || check.ActiveReadyInstance!.Id != state.ActiveReadyInstance!.Id)
                throw new InvalidOperationException("The running model changed before the switch.");
            var release = await unload(check.ActiveReadyInstance.Id, token);
            if (!release.Success) throw new InvalidOperationException(release.Message);
            await WaitAsync(active, true, token);
            var start = await load(target, token);
            if (!start.Success) throw new InvalidOperationException(start.Message);
            var ready = await WaitAsync(target, false, token);
            Current = target;
            return ready;
        }
        finally { Switching = false; }
    }

    private async Task<StrataNativeStateSnapshot> WaitAsync(string expected, bool releasing, CancellationToken token)
    {
        while (true)
        {
            var state = await read(token);
            token.ThrowIfCancellationRequested();
            if (!state.HostReachable) throw new InvalidOperationException("Strata disconnected during the model switch.");
            if (state.Instances.Count > 1 || state.Instances.Any(i => i.Model != expected))
                throw new InvalidOperationException("Another model appeared during the switch.");
            if (state.Instances.Any(i => i.Status.Equals("error", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Strata reported a model error. Check Models before continuing.");
            if (releasing ? !state.Checking && state.Instances.Count == 0 && state.ActiveJob == null :
                StudioPolicy.SingleReadyModel(state) == expected) return state;
            await Task.Delay(500, token);
        }
    }
}
