using System.Net.Http;
using System.Text.Json;
using Microsoft.Web.WebView2.WinForms;
using LocalAIStarterPack.Services;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    private void PickChatFolder()
    {
        string? path = null;
        try
        {
            using var picker = new FolderBrowserDialog
            {
                Description = "Select or create a project folder",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = true
            };
            if (picker.ShowDialog(ChatDialogOwner) == DialogResult.OK)
                path = picker.SelectedPath;
        }
        finally
        {
            if (!IsDisposed) SendMedia(new { type = "lime-folder-result", path });
        }
    }
    private Panel? _workflowPanel;
    private WebView2? _workflowView;
    private bool _openingWorkflow, _readingQueue;
    private bool _sendingMedia;
    private string[] _mediaFiles = [];
    private string? _mediaJob;
    private async Task SetupMediaAsync(string mode)
    {
        if (_isBusy || _sendingMedia) return;
        try
        {
            var runtime = ComfyUiHostService.ResolveRuntime();
            if (!runtime.IsAvailable)
            {
                if (MessageBox.Show(ChatDialogOwner, "Download and run the ComfyUI Desktop installer? Complete its first-time setup, then return here to install models.",
                    "Set up ComfyUI", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                if (_appsSnap.ComfyUiLatest == null) await RefreshOnlineReleasesAsync(silent: true);
                await InstallOrUpdateComfyUiAsync();
                return;
            }
            if (!runtime.SupportsHeadless || string.IsNullOrWhiteSpace(runtime.BaseDir))
            {
                MessageBox.Show(ChatDialogOwner, "Open ComfyUI Desktop to finish Python and GPU setup, then try again.", "ComfyUI");
                return;
            }
            var files = ComfyMedia.Models(mode).Select(m => (m.Url, m.Gb,
                Path: Path.Combine(runtime.BaseDir, "models", m.Folder, m.Name))).Where(m => !File.Exists(m.Path)).ToArray();
            if (files.Length == 0)
            {
                MessageBox.Show(ChatDialogOwner, "ComfyUI is installed. No additional model files are needed for this preset. Run workflow checks the server's available nodes and models.", "ComfyUI");
                return;
            }
            var gb = files.Sum(m => m.Gb);
            var list = string.Join(Environment.NewLine, files.Select(m => Path.GetFileName(m.Path)));
            if (MessageBox.Show(ChatDialogOwner, $"Download these files from Comfy-Org on Hugging Face? Allow about {gb} GB of disk space. GPU requirements vary.\n\n{list}\n\n{runtime.BaseDir}",
                "Install workflow models", MessageBoxButtons.YesNo) != DialogResult.Yes || !RequireOnline("Workflow models")) return;
            SetBusy(true, "Downloading workflow models…", progressPct: 0);
            try
            {
                var drive = new DriveInfo(Path.GetPathRoot(files[0].Path)!);
                if (drive.AvailableFreeSpace < gb * 1_000_000_000L) throw new IOException($"Allow {gb} GB of free space first.");
                foreach (var file in files)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file.Path)!);
                    var staging = file.Path + ".download";
                    var result = await AppInstallerService.DownloadFileAsync(file.Url, staging, Path.GetFileName(file.Path),
                        UpdateProgressSafe, AppendLog, CancellationToken.None);
                    if (!result.Success) throw new IOException(result.Message);
                    await ComfyMedia.ValidateWeightsAsync(staging);
                    File.Move(staging, file.Path);
                }
                MessageBox.Show(ChatDialogOwner, "Models installed. Refresh ComfyUI or restart it if the new models aren't listed.", "ComfyUI");
            }
            finally { SetBusy(false); }
        }
        catch (Exception ex) { if (!IsDisposed) MessageBox.Show(ChatDialogOwner, ex.Message, "Workflow setup"); }
    }
    private Dictionary<string,string> _recentImages = new();

    private void SendMedia(object payload)
    {
        if (IsDisposed || _chatWebView is not { IsDisposed: false }) return;
        var core = _chatWebView.CoreWebView2;
        if (core != null && Uri.TryCreate(_chatNavigatedUrl, UriKind.Absolute, out var chat) &&
            Uri.TryCreate(core.Source, UriKind.Absolute, out var source) &&
            chat.GetLeftPart(UriPartial.Authority) == source.GetLeftPart(UriPartial.Authority))
            core.PostWebMessageAsJson(JsonSerializer.Serialize(payload));
    }

    private void PickMediaImages()
    {
        if (_sendingMedia) return;
        using var chooser = new OpenFileDialog
        {
            Title = "Choose a ComfyUI output or another image",
            InitialDirectory = Path.Combine(ComfyUiHostService.ResolveRuntime().BaseDir ?? "", "output"),
            Filter = "Images|*.png;*.jpg;*.jpeg;*.webp;*.bmp",
            Multiselect = true
        };
        if (chooser.ShowDialog(ChatDialogOwner) != DialogResult.OK) return;
        SelectMediaImages(chooser.FileNames);
    }

    private void SelectMediaImages(string[] files)
    {
        if (_sendingMedia) return;
        try
        {
            if (files.Length > 12 || files.Any(f => new FileInfo(f).Length > 64 * 1024 * 1024 ||
                !new[] { ".png", ".jpg", ".jpeg", ".webp", ".bmp" }.Contains(Path.GetExtension(f).ToLowerInvariant())))
                throw new IOException("Select up to 12 images, each 64 MB or smaller.");
            string? preview = null;
            try
            {
                using var image = Image.FromFile(files[0]);
                double scale = Math.Min(1, 320d / Math.Max(image.Width,image.Height));
                using var thumb = new Bitmap(image, Math.Max(1,(int)(scale*image.Width)), Math.Max(1,(int)(scale*image.Height)));
                using var stream = new MemoryStream();
                thumb.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                preview = "data:image/png;base64," + Convert.ToBase64String(stream.ToArray());
            }
            catch (Exception ex) when (ex is ArgumentException or OutOfMemoryException) { /* WebP may lack a Windows decoder. */ }
            _mediaFiles = files;
            SendMedia(new { type = "lime-media-files", files = files.Select(f => Path.GetFileName(f)), preview });
        }
        catch (Exception ex) { MessageBox.Show(ChatDialogOwner, ex.Message, "Image selection"); }
    }

    private static void SaveCutout(string input, string output)
    {
        using var original = Image.FromFile(input);
        if ((long)original.Width*original.Height > 20000000)
            throw new InvalidOperationException("Use an image under 20 megapixels.");
        using var image = new Bitmap(original.Width, original.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(image)) g.DrawImageUnscaled(original, 0, 0);
        var data = image.LockBits(new Rectangle(0,0,image.Width,image.Height),
            System.Drawing.Imaging.ImageLockMode.ReadWrite, image.PixelFormat);
        try
        {
            var pixels = new int[image.Width*image.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            FlatBackground.Clear(pixels, image.Width, image.Height, 28);
            System.Runtime.InteropServices.Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        }
        finally { image.UnlockBits(data); }
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        using var file = new FileStream(output,FileMode.CreateNew, FileAccess.Write);
        image.Save(file,System.Drawing.Imaging.ImageFormat.Png);
    }

    private async Task RunMediaAsync(JsonElement request)
    {
        if (_sendingMedia || _mediaActive) { SendMedia(new { type="lime-media-result", message="Wait for the active workflow to finish." }); return; }
        if (_chatGenerating || _enhancing!=null || _swarmRun!=null || _isBusy)
        {
            SendMedia(new {type="lime-media-result",message="GPU already in use. Retry after the current task."});
            SendMedia(new {type="lime-gpu-media",busy=false});
            return;
        }
        _mediaRestoreError = null;
        _sendingMedia = true;
        SendMedia(new {type="lime-gpu-media",busy=true});
        try
        {
            var mode = request.GetProperty("mode").GetString()!;
            if (mode == "cutout")
            {
                if (_mediaFiles.Length != 1) throw new InvalidOperationException("Choose one image first.");
                string input = _mediaFiles[0];
                string output = Path.Combine(OutputFolder, $"LIME-cutout-{Guid.NewGuid():N}.png");
                if (MessageBox.Show(ChatDialogOwner,$"Remove the solid background matching the top-left pixel? The original stays intact.\n\n{input}\n\nSave a PNG in {OutputFolder}?",
                    "Remove background",MessageBoxButtons.OKCancel) != DialogResult.OK)
                {
                    SendMedia(new { type="lime-media-result", message="Cancelled." });
                    return;
                }
                await Task.Run(() => SaveCutout(input, output));
                SendMedia(new { type="lime-media-result", message="PNG saved. Find the result in Create." });
                return;
            }
            string operation = mode switch
            {
                "edit" => "FLUX image-to-image edit", "upscale" => "2× Lanczos resize",
                "rotate" => "Rotate 90° clockwise", "mirror" => "Mirror horizontally",
                "i2v" => "Wan image to video", "t2v" => "Wan text to video",
                "slides" => "Image sequence to video", _ => throw new ArgumentException("Unknown operation.")
            };
            var prompt = request.GetProperty("prompt").GetString() ?? "";
            var strength = request.GetProperty("strength").GetDouble();
            int frames = request.GetProperty("frames").GetInt32();
            string[] files = mode == "t2v" ? [] : _mediaFiles;
            if (prompt.Length > 4000) throw new ArgumentException("Use a shorter prompt.");
            if (MessageBox.Show(ChatDialogOwner, $"{operation}\n{string.Join("\n", files)}\n{prompt}\n\nQueue on local ComfyUI? GPU memory mode: {_prefs.MemoryMode}. Auto may temporarily unload the current model.",
                "Run workflow", MessageBoxButtons.OKCancel) != DialogResult.OK)
            {
                SendMedia(new { type = "lime-media-result", message = "Cancelled." });
                return;
            }
            if (!await PauseForMediaAsync(mode)) { SendMedia(new { type="lime-media-result", message="Cancelled." }); return; }
            var ready = await _comfyHost.EnsureStartedAsync(AppendLog);
            if (!ready.Success) throw new InvalidOperationException(ready.Message);
            _mediaJob = await ComfyMedia.QueueAsync(ComfyOrigin, mode, prompt, files, strength, frames);
            _ = FollowMediaJobAsync(ComfyOrigin, _mediaJob);
            SendMedia(new { type = "lime-media-result", message = "Queued · " + _mediaJob });
            await ReportComfyQueueAsync();
        }
        catch (Exception ex) { SendMedia(new { type = "lime-media-result", message = ex.Message }); }
        finally
        {
            if (!_mediaActive) await ResumeAfterMediaAsync(ComfyOrigin);
            _sendingMedia = false;
            if (!_mediaActive) SendMedia(new {type="lime-gpu-media",busy=false,error=_mediaRestoreError});
        }
    }
    private static readonly HttpClient ComfyStatus = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false
    }) { Timeout = TimeSpan.FromSeconds(4), MaxResponseContentBufferSize = 8_388_608 };

    private string ComfyOrigin => (_comfyHost.CurrentUrl ?? _liveTelemetry.ComfyUiUrl)?.TrimEnd('/') ==
        "http://127.0.0.1:8188" ? "http://127.0.0.1:8188" : "http://127.0.0.1:8000";

    private async Task ReportComfyQueueAsync()
    {
        if (_readingQueue) return;
        _readingQueue = true;
        var origin = ComfyOrigin;
        var page = _chatNavigatedUrl;
        object report = new { online = false };
        try
        {
            using var queue = JsonDocument.Parse(await ComfyStatus.GetStringAsync(origin + "/queue"));
            int running = queue.RootElement.GetProperty("queue_running").GetArrayLength();
            int waiting = queue.RootElement.GetProperty("queue_pending").GetArrayLength();
            report = new { online = true, running, waiting };
            using var history = JsonDocument.Parse(await ComfyStatus.GetStringAsync(origin + "/history?max_items=3"));
            var recent = new List<string>();
            var images = new Dictionary<string,string>();
            var baseDir = ComfyUiHostService.ResolveRuntime().BaseDir;
            foreach (var job in history.RootElement.EnumerateObject().TakeLast(3).Reverse())
            {
                if (!job.Value.TryGetProperty("outputs", out var outputs)) continue;
                foreach (var node in outputs.EnumerateObject())
                foreach (var group in node.Value.EnumerateObject())
                {
                    if (group.Value.ValueKind != JsonValueKind.Array) continue;
                    foreach (var item in group.Value.EnumerateArray())
                        if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("filename", out var name)
                            && name.ValueKind == JsonValueKind.String && name.GetString() is { } file)
                        {
                            if (Path.GetFileName(file) != file || file.Contains(':')) continue;
                            var folder = item.TryGetProperty("subfolder", out var sub) ? sub.GetString() ?? "" : "";
                            if (Path.IsPathRooted(folder) || folder.Contains(':') || folder.Split('/','\\').Contains("..")) continue;
                            var key = Path.Combine(folder,file);
                            recent.Add(key);
                            if (baseDir != null && Path.GetExtension(file).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".webp" or ".bmp")
                            {
                                var path = Path.Combine(baseDir,"output",key);
                                if (File.Exists(path)) images[key] = path;
                            }
                        }
                }
            }
            string? jobStatus = null;
            if (_mediaJob != null && history.RootElement.TryGetProperty(_mediaJob, out var jobInfo) &&
                jobInfo.TryGetProperty("status", out var status) && status.TryGetProperty("status_str", out var state))
                jobStatus = state.GetString();
            _recentImages = images;
            report = new { online = true, running, waiting, recent = recent.Take(4), images = images.Keys.Take(4), jobStatus };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException
            or InvalidOperationException or KeyNotFoundException) { /* Queue works independently of history. */ }
        finally { _readingQueue = false; }
        if (IsDisposed || page != _chatNavigatedUrl || _chatWebView is not { IsDisposed: false }) return;
        try
        {
            SendMedia(new { type = "lime-comfy-queue", report });
        }
        catch (InvalidOperationException) { /* WebView closed during a refresh. */ }
    }

    private async Task OpenComfyEditorAsync()
    {
        if (_openingWorkflow || _harnessWindow == null) return;
        _openingWorkflow = true;
        try
        {
            var result = await _comfyHost.EnsureStartedAsync(AppendLog);
            if (IsDisposed) return;
            if (!result.Success) { MessageBox.Show(ChatDialogOwner, result.Message, "ComfyUI"); return; }
            if (_workflowPanel == null || _workflowView == null)
            {
                var panel = new Panel { Dock = DockStyle.Fill, Visible = false };
                var tools = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 42, Padding = new Padding(3) };
                var back = new Button { Text = "← Back to chat", AutoSize = true, UseVisualStyleBackColor = true };
                var refresh = new Button { Text = "Reload editor", AutoSize = true, UseVisualStyleBackColor = true };
                var view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(24,24,24) };
                back.Click += (_, _) => { panel.Hide(); _chatWebView?.Focus(); };
                refresh.Click += (_, _) => view.Reload();
                tools.Controls.AddRange([back, refresh]);
                panel.Controls.Add(view);
                panel.Controls.Add(tools);
                _harnessWindow.Controls.Add(panel);
                _workflowPanel = panel;
                _workflowView = view;
                await view.EnsureCoreWebView2Async(_chatWebView?.CoreWebView2?.Environment);
                view.KeyDown += (_, e) =>
                {
                    if (e.KeyData != (Keys.Control | Keys.K)) return;
                    e.Handled = e.SuppressKeyPress = true;
                    BeginInvoke(OpenCommandPalette);
                };
                view.CoreWebView2.NavigationStarting += (_, e) =>
                {
                    if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) ||
                        uri.GetLeftPart(UriPartial.Authority) != ComfyOrigin) e.Cancel = true;
                };
            }
            if (_workflowView.Source?.GetLeftPart(UriPartial.Authority) != ComfyOrigin)
                _workflowView.Source = new Uri(ComfyOrigin + "/");
            _workflowPanel.Show();
            _workflowPanel.BringToFront();
            _workflowView.Focus();
        }
        catch (Exception ex)
        {
            _workflowPanel?.Dispose();
            _workflowPanel = null;
            _workflowView = null;
            if (!IsDisposed) MessageBox.Show(ChatDialogOwner, ex.Message, "ComfyUI");
        }
        finally { _openingWorkflow = false; }
    }
}
