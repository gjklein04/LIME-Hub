using System.Text.Json;
using LocalAIStarterPack.Services;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    private SwarmRouter? _swarmRouter;
    private string? _swarmRun;
    private readonly HashSet<string> _swarmApproved = new();
    private CancellationTokenSource? _swarmSwitch;

    private bool LocalSwarmRoute()
    {
        var route = DshHostService.ReadActiveDefaultProviderModel(_prefs.PreferredDshProfile);
        return !_chatManualProviderOverride && route.Provider == "strata" && route.Model == "lime-active-model";
    }

    private void ClearSwarm()
    {
        _swarmSwitch?.Cancel();
        _swarmRun = null;
        _swarmApproved.Clear();
        _swarmRouter = null;
    }

    private async Task PrepareBeeAsync(JsonElement request)
    {
        var run = request.GetProperty("run").GetString();
        var ticket = request.GetProperty("ticket").GetInt32();
        var target = request.GetProperty("model").GetString() ?? "";
        var closing = request.GetProperty("closing").GetBoolean();
        bool locked = false, markedBusy = false;
        try
        {
            if (string.IsNullOrWhiteSpace(run) || _swarmSwitch != null || _isBusy || _enhancing!=null || _chatGenerating ||
                _chatStarting || _mediaActive || _sendingMedia)
                throw new InvalidOperationException("Finish the current model, Chat or media operation first.");
            if (!LocalSwarmRoute()) throw new InvalidOperationException("Choose the running Strata model in Chat to use Swarm.");
            if (request.GetProperty("first").GetBoolean())
            {
                ClearSwarm();
                _swarmRun = run;
                _swarmRouter = new SwarmRouter(ct => _strataHost.GetNativeStateAsync(false, ct),
                    _strataHost.UnloadInstanceAsync, (id, ct) => _strataHost.LoadModelAsync(id, false, ct));
            }
            if (_swarmRun != run || _swarmRouter is not {} router)
                throw new InvalidOperationException("Swarm has ended. Start a new run.");

            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
            _swarmSwitch = timeout;
            locked = true;
            bool changing = target.Length > 0 || router.Current != router.Original;
            if (changing && CountTotalPendingChanges() > 0)
                throw new InvalidOperationException("Save pending model edits before switching bees.");
            if (changing) { markedBusy = true; SetBusy(true, "Preparing the next Swarm model…", indeterminate:true); }
            var ready = await router.PrepareAsync(closing ? "" : target, id =>
            {
                if (_swarmApproved.Contains(id)) return true;
                if (MessageBox.Show(ChatDialogOwner,
                    $"Allow this Swarm to temporarily switch from {router.Original} to {id}? Only one model will run at a time. LIME will switch back for unassigned bees and after the final answer.",
                    "Swarm model", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return false;
                _swarmApproved.Add(id);
                return true;
            }, timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            if (!LocalSwarmRoute() || _enhancing!=null || _chatGenerating || _swarmRun != run)
                throw new InvalidOperationException("Chat changed while preparing this bee.");
            _strataNativeState = ready;
            if (changing) UpdateChatActiveModelHeader();
            SendMedia(new { type="lime-swarm-ready", run, ticket, ok=true, original=router.Original, current=router.Current,
                models=ready.Catalog.Where(m=>m.IsReady && m.IsInstalled).Select(m=>new { id=m.ModelId, label=m.Label }) });
        }
        catch (Exception ex)
        {
            var error = ex is OperationCanceledException ? "Model change cancelled or timed out. Check Models." : ex.Message;
            SendMedia(new { type="lime-swarm-ready", run, ticket, ok=false, error });
        }
        finally
        {
            if (locked)
            {
                _swarmSwitch = null;
                if (markedBusy && !IsDisposed) SetBusy(false);
            }
            if (closing && run == _swarmRun) ClearSwarm();
        }
    }
}
