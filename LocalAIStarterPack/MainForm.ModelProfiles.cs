using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    private void ShowComparison()
    {
        var palette = AppleTheme.Current;
        using var dialog = new Form
        {
            Text = "Model comparison", BackColor = palette.CanvasBackground, ForeColor = palette.TextPrimary,
            Font = AppleTheme.MakeFont(9), StartPosition = FormStartPosition.CenterParent,
            ClientSize = new(820,510), MinimumSize = new(650,425), ShowInTaskbar = false
        };
        ListView Table(int y, int h, params (string title, int w)[] columns)
        {
            var list = new ListView { Bounds = new(20,y,780,h), View=View.Details, FullRowSelect=true,
                BorderStyle=BorderStyle.None, BackColor=palette.CardBackground, ForeColor=palette.TextPrimary,
                Anchor=AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
            foreach (var (title,width) in columns) list.Columns.Add(title,width);
            dialog.Controls.Add(list);
            return list;
        }
        void Heading(int y,string text) => dialog.Controls.Add(new Label { Text=text, Bounds=new(20,y,780,26), AutoEllipsis=true });
        Heading(16,$"{_hardware.PrimaryGpu.Name}   ·   {_hardware.PrimaryGpu.VramGb:0.#} GB VRAM   ·   {_hardware.TotalRamGb:0.#} GB RAM   ·   Estimated fit");
        var models = Table(46,165,("Installed model",264),("Weights",95),("Total VRAM",110),("Context target",112),("Placement",165));
        foreach (var cfg in _strataSnap.Models)
        {
            var fit = LiveTelemetryService.EstimateVramFit(cfg,_hardware,cfg.CurrentState);
            var context = StudioPolicy.RecommendedContext(fit.GpuVramGb,_hardware.TotalRamGb,fit.ModelWeightsGb);
            models.Items.Add(new ListViewItem(new[] { EditingLabel(cfg),$"{fit.ModelWeightsGb:0.#} GB",$"{fit.TotalNeededGb:0.#} GB",
                $"{context:N0}",fit.FitsFullyInVram ? "GPU" : "May offload to RAM" }));
        }
        Heading(232,"Saved speed tests   ·   Ranked by median decode speed per model, preset and GPU");
        var runs = Table(262,162,("Model",226),("Preset",132),("Tokens / s",100),("First token",100),("GPU",200));
        runs.Anchor |= AnchorStyles.Bottom;
        foreach (var r in StudioPolicy.Compare(_benchmarkHistory))
            runs.Items.Add(new ListViewItem(new[] { r.ModelName,r.PresetName,$"{r.TokensPerSec:0.0}",$"{r.TtftMs} ms",r.GpuLabel }));
        if (runs.Items.Count == 0) runs.Items.Add("Run Speed Test to add a result.");
        StudioButton(dialog,"Test running model",20,448,180,() => dialog.DialogResult=DialogResult.Yes,true).Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        StudioButton(dialog,"Done",686,448,114,dialog.Close).Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        if (dialog.ShowDialog(this) == DialogResult.Yes) _ = RunStrataSpeedTestAsync();
    }

    private void ShowProfiles(Control anchor, StrataModelConfig model)
    {
        string key = model.IsVirtualCatalogProfile ? model.CatalogKey : model.FilePath;
        var menu = new ContextMenuStrip { Renderer=new AppleMenuRenderer(), ShowImageMargin=false };
        menu.Items.Add("Auto-tune for this PC",null,async (_,_) => await ApplyHardwareBestToActiveModelAsync());
        menu.Items.Add("Fast · lossless",null,async (_,_) => await ApplyLosslessFastToActiveModelAsync());
        menu.Items.Add("Low VRAM",null,async (_,_) => await ApplyHardwareBestToActiveModelAsync(true));
        menu.Items.Add(new ToolStripSeparator());
        foreach (var (name, budget) in new[] { ("Balanced",4096),("Quality",16384),("Coding",8192),("Creative",2048) })
        {
            menu.Items.Add($"{name}  ·  {budget:N0} thinking tokens",null,async (_,_) =>
            {
                if (_activeModel != model || _isBusy) return;
                _pendingStrataHwProfile = null;
                _pendingStrataPresetName = name;
                _workingState = HardwareAdvisorService.BuildLosslessFastTweakState(_strataService,model,_hardware,model.CurrentState);
                _workingState.ThinkingBudget = budget;
                _workingState.Flags["reasoning_loop_recovery"] = true;
                _workingState.Flags["reasoning_close_retry"] = true;
                _workingState.Flags["stop_on_loop"] = false;
                await CommitStrataWorkingStateAsync(name + " staged");
            });
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Save current tweaks as Custom",null,(_,_) =>
        {
            _prefs.CustomTuning[key] = _workingState.Clone();
            UserPrefsService.Save(_prefs);
            _statusBanner.ShowMessage($"Custom tweaks saved for {EditingLabel(model)}.",AppleBadgeTone.Green);
        });
        menu.Items.Add("Load custom tweaks",null,async (_,_) =>
        {
            if (!_prefs.CustomTuning.TryGetValue(key,out var saved)) return;
            _pendingStrataHwProfile = null;
            _pendingStrataPresetName = "Custom";
            _workingState = saved.Clone();
            await CommitStrataWorkingStateAsync("Custom tweaks staged");
        }).Enabled = _prefs.CustomTuning.ContainsKey(key);
        menu.Items.Add("Discard staged tuning",null,async (_,_) =>
        {
            _pendingStrataHwProfile = null;
            _pendingStrataPresetName = null;
            _workingState = model.CurrentState.Clone();
            await CommitStrataWorkingStateAsync("Discarded");
        });
        menu.Closed += (_,_) => { if (!IsDisposed && IsHandleCreated) BeginInvoke(menu.Dispose); };
        menu.Show(anchor,0,anchor.Height);
    }
}
