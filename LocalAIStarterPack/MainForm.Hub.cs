using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    // The top-level window owns the DSH surface for its entire lifetime.
    // Showing the Hub, minimizing it or changing tabs never reparents WebView2.
    private Form? _harnessWindow;
    private AppleCardPanel? _hubCard;
    private AppleButton? _hubProjects, _hubHardware;
    private (string? ModelId, string? Label, bool Loading, int? Context) _hubModel;
    private bool _harnessReady, _showWhenReady;
    private Form ChatDialogOwner => _harnessWindow is { Visible: true, IsDisposed: false } window ? window : this;

    private void CreateHarnessWindow()
    {
        var area = Screen.FromControl(this).WorkingArea;
        var window = new Form
        {
            Text = "DeepSeek Harness · LIME",
            Icon = Icon,
            StartPosition = FormStartPosition.CenterScreen,
            Size = new Size(Math.Min(1180, area.Width), Math.Min(860, area.Height)),
            MinimumSize = new Size(640, 480),
            BackColor = AppleTheme.Current.CanvasBackground,
            AutoScaleMode = AutoScaleMode.None,
        };
        window.FormClosing += (_, e) =>
        {
            if (e.CloseReason != CloseReason.UserClosing || Disposing || IsDisposed) return;
            e.Cancel = true;
            _showWhenReady = false;
            window.Hide();
            RestoreFromTray();
            _mainTabs.SelectedIndex = 8;
            _hubCard?.Invalidate();
        };
        _harnessWindow = window;
        window.Controls.Add(_chatWebView!);
    }

    private void ShowHarnessWindow()
    {
        if (_harnessWindow is not { IsDisposed: false } window || !_harnessReady) return;
        _showWhenReady = false;
        window.Show();
        if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
        window.Activate();
        if (_workflowPanel?.Visible != true) _chatWebView?.Focus();
        _hubCard?.Invalidate();
    }

    private async Task OpenHarnessAsync()
    {
        if (!_appsSnap.DshInstalled) { _mainTabs.SelectedIndex = 0; return; }
        if (_chatStarting) { _showWhenReady = true; return; }
        if (_dshHost.IsRunning && _harnessReady && !_chatNeedsAuthRecovery)
        {
            ShowHarnessWindow();
            return;
        }
        _mainTabs.SelectedIndex = 8;
        _showWhenReady = true;
        if (_chatNeedsAuthRecovery || _dshHost.IsRunning)
            await RestartEmbeddedDshAndReloadChatAsync();
        else
            await StartEmbeddedStackAndOpenChatAsync(autoSwitchToChat: true);
    }

    private void HarnessNavigationFailed(string message)
    {
        _harnessReady = false;
        _showWhenReady = false;
        _chatNeedsAuthRecovery = true;
        _harnessWindow?.Hide();
        _mainTabs.SelectedIndex = 8;
        RestoreFromTray();
        SetChatSplashStatus(message, startBtnEnabled: true);
    }

    private void PaintHubCard(object? sender, PaintEventArgs e)
    {
        if (_hubCard == null) return;
        var p = AppleTheme.Current;
        var g = e.Graphics;
        var (_, model, loading, context) = _hubModel;
        bool connected = _liveTelemetry.StrataApiOnline || _strataNativeState?.HostReachable == true || !string.IsNullOrWhiteSpace(model);
        bool ready = _dshHost.IsRunning && _harnessReady;
        int w = _hubCard.ClientSize.Width;
        using var heading = AppleTheme.MakeFont(15f, FontStyle.Bold);
        using var label = AppleTheme.MakeFont(9.5f, FontStyle.Bold);
        using var body = AppleTheme.MakeFont(9.5f, FontStyle.Regular);
        using var divider = new Pen(p.CardDivider);
        void Line(string text, Font font, Color color, int x, int y, int width, int height = 26) =>
            TextRenderer.DrawText(g, text, font, new Rectangle(x,y,width,height), color,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        void Row(int y, VectorIconKind icon, string title, string value, bool active)
        {
            VectorIcons.Draw(g, icon, new RectangleF(24,y+5,16,16), active ? p.Green : p.TextTertiary);
            Line(title, label, p.TextPrimary, 50,y,164);
            Line(value, body, p.TextSecondary, 218,y,w-240);
        }
        void Meter(int index, string name, string value, double? used)
        {
            int column = (w-36)/4, x = 24 + index * column;
            Line(name,label,p.TextSecondary,x,116,column-12,22);
            Line(value,body,p.TextPrimary,x,139,column-12);
            using var track = new SolidBrush(p.CardDivider);
            g.FillRectangle(track,x,172,column-16,4);
            if (used is not double ratio) return;
            using var fill = new SolidBrush(ratio >= .9 ? p.Orange : p.Green);
            g.FillRectangle(fill,x,172,(float)((column-16)*Math.Clamp(ratio,0,1)),4);
        }

        Line(loading ? "STRATA  /  LOADING" : model == null ? "STRATA" : "STRATA  /  ACTIVE MODEL",
            label, model == null ? p.TextSecondary : p.Green, 22,12,w-210);
        Line(model ?? (connected ? "No model loaded" : "Waiting for Strata"), heading, p.TextPrimary, 21,39,w-204,34);
        string detail = model == null ? "Choose a local model or open Models to download one."
            : context is > 0 ? $"{context:N0} token context" : loading ? "Loading into memory…" : "Loaded in Strata";
        Line(detail,body,p.TextSecondary,22,73,w-44);
        g.DrawLine(divider,22,106,w-22,106);

        var pc = _liveTelemetry;
        Meter(0,"CPU",pc.CpuUtilPct is int cpu ? $"{cpu}%" : "Sampling…", pc.CpuUtilPct / 100d);
        Meter(1,"Memory",pc.RamTotalGb > 0 ? $"{pc.RamUsedGb:0.#} / {pc.RamTotalGb:0.#} GB" : "Unavailable",
            pc.RamTotalGb > 0 ? pc.RamUsedGb / pc.RamTotalGb : null);
        string temp = pc.GpuTempC > 0 ? $"  ·  {pc.GpuTempC}°C" : "";
        Meter(2,"GPU",pc.HasGpuMetrics ? $"{pc.GpuUtilPct}%{temp}" : "Unavailable", pc.HasGpuMetrics ? pc.GpuUtilPct / 100d : null);
        Meter(3,"VRAM",pc.VramTotalGb > 0 ? $"{pc.VramUsedGb:0.#} / {pc.VramTotalGb:0.#} GB" : "Unavailable",
            pc.VramTotalGb > 0 ? pc.VramUsedGb / pc.VramTotalGb : null);
        Line("Startup notes",label,p.TextPrimary,22,194,w-44);
        Row(229,VectorIconKind.Zap,"Strata", connected ? "Connected" : _chatStarting ? "Starting…" : "Not connected",connected);
        int enabled = _dshSnap.Plugins.Count(x => x.IsInstalled && x.IsEnabled);
        Row(265,VectorIconKind.Blocks,"Plugins",$"{enabled} enabled   ·   {_dshSnap.ActiveProfile}",enabled > 0);
        Row(301,VectorIconKind.MessageSquare,"DeepSeek Harness",ready
            ? (_harnessWindow?.Visible == true ? "Running   ·   Window open" : "Running   ·   Ready to open")
            : _chatNeedsAuthRecovery ? "Reconnect required" : _chatStarting || _dshHost.IsRunning ? "Starting…" : "Not running",ready);
        g.DrawLine(divider,22,344,w-22,344);
    }
}
