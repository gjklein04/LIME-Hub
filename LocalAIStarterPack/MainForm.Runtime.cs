using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text.Json;
using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    private bool _monitoring, _awake, _chatGenerating;
    private DateTime _lastChatActivity = DateTime.UtcNow, _lastHeartbeat;
    private readonly Queue<DateTime> _recoveryAttempts = new();
    private string? _pausedModel;
    private bool _mediaActive;
    private string? _mediaRestoreError;

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput { public uint Size, Tick; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput last);
    [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);

    private void SetAwake(bool value)
    {
        if (value == _awake) return;
        _awake = value;
        SetThreadExecutionState(value ? 0x80000001u : 0x80000000u);
    }

    private bool ChatIdle => _enhancing == null && _swarmRun == null && !_chatStarting && !_chatGenerating &&
        (!_dshHost.IsRunning || DateTime.UtcNow - _lastHeartbeat < TimeSpan.FromSeconds(12));

    private async Task MonitorRuntimeAsync()
    {
        if (_monitoring || IsDisposed || _updatingSelf) return;
        _monitoring = true;
        try
        {
            var now = DateTime.UtcNow;
            SetAwake(_prefs.KeepAwake && (_mediaActive || (_chatGenerating && now - _lastHeartbeat < TimeSpan.FromSeconds(30))));
            if (_isBusy || _chatStarting || _sendingMedia) return;
            bool strata = _strataHost.ExitedUnexpectedly, dsh = _dshHost.ExitedUnexpectedly;
            bool comfy = _comfyHost.ExitedUnexpectedly && !_comfyHost.IsStarting;
            if (_prefs.RecoverHosts && (strata || dsh || comfy))
            {
                while (_recoveryAttempts.TryPeek(out var time) && now-time >= TimeSpan.FromMinutes(10)) _recoveryAttempts.Dequeue();
                if (_recoveryAttempts.Count >= 2) return;
                _recoveryAttempts.Enqueue(now);
                _statusBanner.ShowMessage("Recovering a stopped service…", AppleBadgeTone.Orange);
                if (strata || dsh)
                {
                    if (strata) _restoredStrataSession = false;
                    if (dsh) _chatGenerating = false;
                    if (dsh) await StartEmbeddedStackAndOpenChatAsync(false);
                    else
                    {
                        var up = await _strataHost.EnsureStartedAsync(AppendLog);
                        if (up.Success) await RestoreStrataSessionAsync();
                        else _statusBanner.ShowMessage(up.Message, AppleBadgeTone.Red);
                    }
                }
                if (comfy && !IsDisposed) await _comfyHost.EnsureStartedAsync(AppendLog);
                return;
            }

            if (_prefs.IdleMinutes < 1 || !ChatIdle || !_strataHost.IsOwnedByLimeHub || _mediaActive ||
                now - _lastChatActivity < TimeSpan.FromMinutes(_prefs.IdleMinutes)) return;
            var last = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
            if (!GetLastInputInfo(ref last) || unchecked((uint)Environment.TickCount-last.Tick) < _prefs.IdleMinutes*60000L) return;
            var state = await _strataHost.GetNativeStateAsync();
            if (_isBusy || !ChatIdle || _sendingMedia || StudioPolicy.SingleReadyModel(state) == null) return;
            _lastChatActivity = now;
            var result = await _strataHost.UnloadInstanceAsync(state.ActiveReadyInstance!.Id);
            if (result.Success)
            {
                await RefreshStrataNativeStateAsync(true);
                _statusBanner.ShowMessage("Released idle model. Choose Load in Models to resume.",AppleBadgeTone.Neutral);
            }
        }
        catch (Exception ex) { AppendLog("[Services] " + ex.Message); }
        finally { _monitoring = false; }
    }

    private async Task<bool> PauseForMediaAsync(string mode)
    {
        if (_prefs.MemoryMode == "Performance" || !_strataHost.IsOwnedByLimeHub) return true;
        if (_prefs.MemoryMode == "Auto" && !StudioPolicy.NeedsMemory(mode, _liveTelemetry)) return true;
        var state = await _strataHost.GetNativeStateAsync();
        if (StudioPolicy.SingleReadyModel(state) is not { } id) return true;
        if (!ChatIdle || _isBusy) throw new InvalidOperationException("Wait for the current chat or model operation to finish.");
        if (_prefs.MemoryMode == "Manual")
        {
            var choice = MessageBox.Show(this, "Temporarily unload " + state.ActiveReadyInstance!.Label + " to free VRAM? Choose No to keep it running.",
                "GPU memory",MessageBoxButtons.YesNoCancel);
            if (choice != DialogResult.Yes) return choice == DialogResult.No;
        }
        var unload = await _strataHost.UnloadInstanceAsync(state.ActiveReadyInstance!.Id);
        if (!unload.Success) throw new InvalidOperationException(unload.Message);
        _pausedModel = id;
        await WaitForMediaModelAsync(null);
        return true;
    }

    private async Task WaitForMediaModelAsync(string? model)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        while (!IsDisposed)
        {
            var state = await _strataHost.GetNativeStateAsync(false,timeout.Token);
            if (state.HostReachable && !state.Checking && state.ActiveJob==null &&
                (model==null ? state.Instances.Count==0 : StudioPolicy.SingleReadyModel(state)==model)) return;
            if (!state.HostReachable || state.Instances.Any(i=>i.Status=="error" || i.Model!=(model??_pausedModel)))
                throw new InvalidOperationException("Strata changed during GPU scheduling. Check Models.");
            await Task.Delay(500,timeout.Token);
        }
    }

    private async Task FollowMediaJobAsync(string origin, string id)
    {
        _mediaActive = true;
        int misses = 0;
        try
        {
            while (!IsDisposed && misses < 10)
            {
                await Task.Delay(3000);
                if (IsDisposed) return;
                try
                {
                    using var history = JsonDocument.Parse(await ComfyStatus.GetStringAsync(origin + "/history/" + Uri.EscapeDataString(id)));
                    if (history.RootElement.TryGetProperty(id,out var result))
                    {
                        bool ok = result.TryGetProperty("status",out var status) && status.TryGetProperty("status_str", out var text) && text.GetString() == "success";
                        SendMedia(new { type="lime-media-result", message=ok ? "Done. Find your output in Create." : "Workflow stopped. Check ComfyUI for details." });
                        await ReportComfyQueueAsync();
                        return;
                    }
                    using var queue = JsonDocument.Parse(await ComfyStatus.GetStringAsync(origin + "/queue"));
                    misses = new[]{"queue_running","queue_pending"}.Any(k => queue.RootElement.GetProperty(k)
                        .EnumerateArray().Any(row => row.GetArrayLength()>1 && row[1].GetString()==id)) ? 0 : misses + 1;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { misses++; }
            }
            if (!IsDisposed) SendMedia(new { type="lime-media-result", message="Lost track of this job. Check the ComfyUI queue." });
        }
        catch (Exception ex) { AppendLog("[Media] " + ex.Message); }
        finally
        {
            if (!IsDisposed) await ResumeAfterMediaAsync(origin);
            _mediaActive = false;
            SendMedia(new {type="lime-gpu-media",busy=false,error=_mediaRestoreError});
        }
    }

    private async Task ResumeAfterMediaAsync(string origin)
    {
        var id = _pausedModel;
        _pausedModel = null;
        if (id == null || IsDisposed || !_strataHost.IsOwnedByLimeHub) return;
        try
        {
            if (_comfyHost.IsRunning)
            {
                using var queue = JsonDocument.Parse(await ComfyStatus.GetStringAsync(origin + "/queue"));
                if (queue.RootElement.GetProperty("queue_running").GetArrayLength() + queue.RootElement.GetProperty("queue_pending").GetArrayLength() != 0)
                    throw new InvalidOperationException("ComfyUI is still busy.");
                if (_comfyHost.IsOwnedByLimeHub)
                {
                    using var free = await ComfyStatus.PostAsJsonAsync(origin + "/free", new { unload_models=true, free_memory=true });
                    free.EnsureSuccessStatusCode();
                    await Task.Delay(1500);
                }
            }
            var state = await _strataHost.GetNativeStateAsync();
            if (StudioPolicy.SingleReadyModel(state)==id) return;
            if (!state.HostReachable || _isBusy || state.ActiveJob != null || state.Instances.Count > 0)
                throw new InvalidOperationException("Strata changed while running the workflow.");
            var result = await _strataHost.LoadModelAsync(id,false);
            if (!result.Success) throw new InvalidOperationException(result.Message);
            await WaitForMediaModelAsync(id);
            await RefreshStrataNativeStateAsync(true);
        }
        catch (Exception ex)
        {
            _mediaRestoreError=$"Load {id} from Models to resume. {ex.Message}";
            _statusBanner.ShowMessage(_mediaRestoreError,AppleBadgeTone.Orange);
        }
    }
}
