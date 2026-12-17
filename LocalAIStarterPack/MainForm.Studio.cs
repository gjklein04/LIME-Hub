using System.Diagnostics;
using System.Text.Json;
using LocalAIStarterPack.Controls;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    private readonly Stack<int> _navigation = new();
    private bool _goingBack;
    private bool _showAutomation;
    private string? _requestedTool;
    private string? _galleryImage;

    private ContextMenuStrip? _extensionsMenu;

    private void OpenExtensions()
    {
        // Closed fires within ToolStrip's click dispatch. Keep the menu alive
        // for the lifetime of the form, including the rest of that dispatch.
        _extensionsMenu ??= BuildExtensionsMenu();
        _extensionsMenu.Show(Cursor.Position);
    }

    private ContextMenuStrip BuildExtensionsMenu()
    {
        var menu = new ContextMenuStrip { Renderer = new AppleMenuRenderer(), ShowImageMargin = false };
        foreach (var (label, tab) in new[] { ("Plugins",1), ("Skills",2), ("MCP servers",3) })
            menu.Items.Add(label, null, (_, _) => _mainTabs.SelectedIndex = tab);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Search installed extensions…", null, (_, _) => OpenCommandPalette());
        return menu;
    }

    private AppleButton StudioButton(Control host, string text, int x, int y, int width, Action? run = null, bool primary = false)
    {
        var button = new AppleButton
        {
            Text = text, Bounds = new(x,y,width,34), CornerRadius = 9, FontSizePt = 8.3f,
            Variant = primary ? AppleButtonVariant.Primary : AppleButtonVariant.Secondary, Enabled = !_isBusy,
        };
        if (run != null) button.Click += (_, _) => run();
        host.Controls.Add(button);
        return button;
    }

    private int AppendStudioSettings(ScrollableContentPanel scroll, int w, int y)
    {
        int cell = (w - 30) / 4;
        StudioButton(scroll,"Setup",0,y,cell,() => _mainTabs.SelectedIndex = 0);
        StudioButton(scroll,"Find settings",cell+10,y,cell,OpenCommandPalette);
        StudioButton(scroll,"Check & repair",2*(cell+10),y,cell,async () => await RepairAsync());
        StudioButton(scroll,"Export diagnostics",3*(cell+10),y,cell,async () => await DiagnosticsAsync());
        y += 50;
        var section = CreateCollapsibleSectionToggle("Performance & recovery",
            $"GPU memory · {_prefs.MemoryMode}     /     Idle unload · {(_prefs.IdleMinutes == 0 ? "Off" : _prefs.IdleMinutes + " min")}     /     Text & chat size",
            _showAutomation,w,() => { _showAutomation = !_showAutomation; RebuildActiveMainTab(); });
        section.Location = new(0,y);
        scroll.Controls.Add(section);
        y = section.Bottom + 14;
        if (!_showAutomation) return y;
        var card = new AppleCardPanel { Bounds = new(0,y,w,6*58+8), DrawRowDividers = true };
        int top = 4;
        void Toggle(string title, string subtitle, bool value, Action<bool> set)
        {
            var toggle = new AppleCheckBox { Bounds = new(4,top,w-8,58), Title=title, Subtitle=subtitle };
            toggle.SetCheckedSilent(value);
            toggle.CheckedChanged += (_,_) => { set(toggle.Checked); UserPrefsService.Save(_prefs); };
            card.Controls.Add(toggle);
            top += 58;
        }
        void Choose(string title, string hint, string value, string[] choices, Action<string> set)
        {
            var row = new DoubleBufferedPanel { Bounds = new(0,top,w,58), BackColor = Color.Transparent };
            var pill = new AppleOptionPill { Options = choices.Select(c => (c,c)).ToArray(), SelectedValue = value };
            pill.Location = new(w-pill.Width-16,16);
            pill.ValueSelected += (_,v) => { set(v); UserPrefsService.Save(_prefs); RebuildActiveMainTab(); };
            row.Controls.Add(pill);
            row.Paint += (_,e) => PaintSettingsRow(e.Graphics,title,hint,pill.Left-28);
            card.Controls.Add(row);
            top += 58;
        }
        Choose("GPU memory for local media","Auto checks free VRAM. Performance keeps Strata loaded. Manual asks each time.",
            _prefs.MemoryMode,["Auto","Performance","Manual"], v => _prefs.MemoryMode = v);
        Choose("Unload an idle model","Only when the PC and embedded chat are idle. Applies to LIME-managed Strata.",
            _prefs.IdleMinutes == 0 ? "Off" : $"{_prefs.IdleMinutes} min",["Off","5 min","15 min","30 min","60 min"],
            v => _prefs.IdleMinutes = v == "Off" ? 0 : int.Parse(v.Split(' ')[0]));
        Toggle("Restart crashed services","Recover LIME-managed services up to twice in ten minutes.",
            _prefs.RecoverHosts, v => _prefs.RecoverHosts = v);
        Toggle("Stay awake during generation","Prevent automatic sleep while Chat or a local media job is active.",
            _prefs.KeepAwake, v => _prefs.KeepAwake = v);
        Choose("Interface text","Adjust the desktop controls independently of Chat.",_prefs.TextScale + "%",
            ["90%","100%","105%","110%","115%"],v => { _prefs.TextScale = int.Parse(v[..^1]); AppleTheme.TextScale = _prefs.TextScale/100f; Invalidate(true); });
        Choose("Chat zoom","Scale messages, tools and composer.",_prefs.ChatScale + "%",
            ["75%","90%","100%","110%","125%","150%"],v => { _prefs.ChatScale = int.Parse(v[..^1]); if (_chatWebViewInitialized) _chatWebView!.ZoomFactor = _prefs.ChatScale/100d; });
        scroll.Controls.Add(card);
        var versions = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LimeHarness");
        if (!Directory.Exists(versions)) return card.Bottom + 16;
        StudioButton(scroll,"Previous installations",0,card.Bottom+10,196,() =>
        {
            MessageBox.Show(this,"Close LIME and run LIME Harness.exe inside an earlier version folder to go back. Your current installation and shortcuts stay in place. A copy of preferences from before an in-app update is stored as prefs.json.before-update in the config folder.","Previous installations");
            OpenFolderSafe(versions);
        });
        return card.Bottom + 58;
    }

    private async Task RepairAsync()
    {
        if (_isBusy) return;
        _mainTabs.SelectedIndex = 0;
        await RunDoctorCheckAsync();
        var fixes = (_doctorResults ?? []).Where(r => r.Severity != DoctorSeverity.Ok &&
            r.FixActionId is "install_strata" or "launch_strata" or "fix_bridge" or "install_runtimes")
            .DistinctBy(r => r.FixActionId).ToArray();
        if (fixes.Length == 0 || MessageBox.Show(this, string.Join("\n",fixes.Select(r => "• " + r.FixButtonLabel)) +
            "\n\nRun these repairs? This can download components or restart a local service.", "Repair LIME",
            MessageBoxButtons.OKCancel) != DialogResult.OK) return;
        foreach (var fix in fixes) await ExecuteDoctorFixAsync(fix.FixActionId!);
        await RunDoctorCheckAsync();
    }

    private async Task DiagnosticsAsync()
    {
        using var save = new SaveFileDialog { FileName = "LIME-diagnostics.json", Filter = "JSON|*.json" };
        if (save.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var checks = await LimeDoctorService.RunDiagnosticsAsync(_appsSnap,_dshSnap,_mcpSnap,_strataSnap);
            // Only export the fixed identifiers, never free-form logs, paths, prompts or credentials.
            var report = new { version = AppUpdateService.CurrentVersion, gpu = _hardware.PrimaryGpu.Vendor.ToString(),
                _hardware.PrimaryGpu.VramGb, _hardware.TotalRamGb, models = _strataSnap.Models.Count,
                checks = checks.Select(c => new { c.Id, status = c.Severity.ToString() }) };
            await File.WriteAllTextAsync(save.FileName, JsonSerializer.Serialize(report,new JsonSerializerOptions { WriteIndented = true }));
            _statusBanner.ShowMessage("Diagnostics saved without logs or account details.", AppleBadgeTone.Green);
        }
        catch (Exception ex) { MessageBox.Show(this,ex.Message,"Diagnostics"); }
    }

    private void AddStudioCommands(List<CommandPaletteEntry> entries)
    {
        void Add(string title, string hint, Action run) => entries.Add(new(title,hint,"Settings",VectorIconKind.Sliders,run));
        Add("Create images and video","ComfyUI gallery",() => _mainTabs.SelectedIndex = 6);
        Add("Repair LIME","Check services, model bridge and runtimes",async () => await RepairAsync());
        Add("Export diagnostics","Hardware and service checks without logs",async () => await DiagnosticsAsync());
        Add("Performance & recovery","Idle unload, GPU memory, crash restart, stay awake, text size, chat zoom",() =>
        {
            _showAutomation = true;
            if (_mainTabs.SelectedIndex == 7) RebuildActiveMainTab(); else _mainTabs.SelectedIndex = 7;
            var scroll = _contentHost.Controls.OfType<ScrollableContentPanel>().FirstOrDefault();
            if (scroll != null) scroll.AutoScrollPosition = Point.Empty;
        });
        Add("Compare models","Benchmarks, VRAM and compatibility",ShowComparison);
        Add("Projects and memory","Chat workspaces, notes, pinned messages and drafts",() => OpenStudioChat("projects"));
        foreach (var f in StrataService.AllFeatures)
            Add(f.Title,f.Subtitle,() =>
            {
                var index = f.Tab == FeatureTab.Speed ? 0 : f.Tab == FeatureTab.Hidden ? 2 : 1;
                OpenModelSection(index, keepTarget: _expandedSettingsPath != null);
                if (_visibleStrataCheckBoxes.TryGetValue(f.Id,out var check) && !check.IsDisposed)
                    _strataTabScroll?.ScrollControlIntoView(check);
                else if (index != 1) _statusBanner.ShowMessage("This option is unavailable for this model.",AppleBadgeTone.Orange);
            });
    }

    private string OutputFolder => ComfyUiHostService.ResolveRuntime().BaseDir is string root
        ? Path.Combine(root,"output") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),"LIME");

    private void OpenStudioChat(string tool, string? image = null)
    {
        _requestedTool = tool;
        _galleryImage = image;
        _mainTabs.SelectedIndex = 8;
        _workflowPanel?.Hide();
        if (_libraryLoaded && _chatWebViewInitialized && !_chatStarting) DeliverStudioRequest();
    }

    private void DeliverStudioRequest()
    {
        if (_requestedTool == null) return;
        SendMedia(new { type = "lime-open", tool = _requestedTool });
        if (_galleryImage != null) SelectMediaImages([_galleryImage]);
        _requestedTool = _galleryImage = null;
    }

    private void BuildCreateTab()
    {
        var scroll = CreateScrollHost(_contentHost.Height);
        int w = InnerWidthFor(scroll, int.MaxValue);
        scroll.Controls.Add(new StudioPageHeaderControl { Title = "Create", Subtitle = "Choose a local workflow or ask Chat to guide you.", Bounds = new(0,0,w,56) });
        var flows = new[] { ("Ask ComfyUI","guided"), ("Edit image","edit"), ("Upscale","upscale"),
            ("Text to video","t2v"), ("Image to video","i2v"), ("Slideshow","slides"),
            ("Remove solid background","cutout"), ("Rotate","rotate"), ("Mirror","mirror") };
        int col = (w-24)/3;
        for (int i=0; i<flows.Length; i++)
        {
            var flow = flows[i];
            StudioButton(scroll,flow.Item1,i%3*(col+12),72+i/3*46,col,() => OpenStudioChat(flow.Item2), i==0);
        }
        var label = CreateSectionLabel("RECENT OUTPUTS",w);
        label.Location = new(4,222);
        scroll.Controls.Add(label);
        string[] files = [];
        if (OutputFolder is string dir && Directory.Exists(dir))
        {
            try
            {
                files = new DirectoryInfo(dir).EnumerateFiles("*",new EnumerationOptions { RecurseSubdirectories=true,
                    IgnoreInaccessible=true, AttributesToSkip=FileAttributes.ReparsePoint, MaxRecursionDepth=5 })
                    .Where(f => f.Extension.ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".webp" or ".mp4" or ".webm")
                    .OrderByDescending(f=>f.LastWriteTimeUtc).Take(18).Select(f=>f.FullName).ToArray();
            }
            catch (IOException) { }
        }
        if (files.Length == 0)
        {
            var empty = new AppleCardPanel { Bounds = new(0,252,w,152) };
            empty.Controls.Add(new Label { Text="Your local images and videos will appear here.", Font=AppleTheme.MakeFont(10),
                TextAlign=ContentAlignment.MiddleCenter, ForeColor=AppleTheme.Current.TextPrimary, BackColor=Color.Transparent, Bounds=new(10,24,w-20,42) });
            StudioButton(empty,"Set up ComfyUI",(w-180)/2,82,180,async () => await SetupMediaAsync("upscale"));
            scroll.Controls.Add(empty);
        }
        for (int i=0; i<files.Length; i++)
        {
            var path = files[i];
            bool video = Path.GetExtension(path).ToLowerInvariant() is ".mp4" or ".webm";
            var tile = new AppleCardPanel { Bounds = new(i%3*(col+12),252+i/3*200,col,186) };
            var preview = new PictureBox { Bounds=new(8,6,col-16,104), SizeMode=PictureBoxSizeMode.Zoom, BackColor=AppleTheme.Current.CardBackground };
            tile.Controls.Add(preview);
            tile.Controls.Add(new Label { Text=Path.GetFileName(path), AutoEllipsis=true, UseMnemonic=false, Bounds=new(12,114,col-24,20),
                BackColor=Color.Transparent, ForeColor=AppleTheme.Current.TextSecondary });
            StudioButton(tile,"Show file",10,140,(col-30)/2,() => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute=true }));
            if (!video) StudioButton(tile,"Edit",col/2+4,140,(col-30)/2,() => OpenStudioChat("edit",path));
            scroll.Controls.Add(tile);
            if (!video) _ = LoadThumbnailAsync(preview,path);
        }
        _contentHost.Controls.Add(scroll);
    }

    private readonly SemaphoreSlim _thumbnails = new(2);
    private async Task LoadThumbnailAsync(PictureBox preview, string path)
    {
        await _thumbnails.WaitAsync();
        try
        {
            if (preview.IsDisposed) return;
            var bitmap = await Task.Run(() =>
            {
                using var img = Image.FromFile(path);
                return new Bitmap(img, new Size(Math.Clamp(img.Width*120/img.Height,1,1000),120));
            });
            if (preview.IsDisposed) bitmap.Dispose();
            else { preview.Image = bitmap; preview.Disposed += (_,_) => bitmap.Dispose(); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException) { }
        finally { _thumbnails.Release(); }
    }
}
