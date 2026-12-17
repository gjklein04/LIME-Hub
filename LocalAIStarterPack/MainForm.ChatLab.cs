using System.Text.Json;
using LocalAIStarterPack.Services;
using Microsoft.Web.WebView2.Core;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    private ProjectReview? _review;
    private FileSystemWatcher? _projectWatch;
    private readonly SemaphoreSlim _reviewLock = new(1,1);
    private static string ChatResource(string name)
    {
        using var reader = new StreamReader(typeof(MainForm).Assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }

    private void SetupProjectAssets(CoreWebView2 core)
    {
        core.AddWebResourceRequestedFilter("https://*.lime.invalid/*", CoreWebView2WebResourceContext.All,
            CoreWebView2WebResourceRequestSourceKinds.All);
        core.WebResourceRequested += async (_,e) =>
        {
            var deferral=e.GetDeferral();
            try
            {
                var uri=new Uri(e.Request.Uri);
                var root=_review;
                var file=Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
                if (root==null || uri.Host!=root.Host || e.Request.Method!="GET" ||
                    e.ResourceContext==CoreWebView2WebResourceContext.Document || ProjectReview.Mime(file) is not {} type)
                    throw new IOException();
                var data=await Task.Run(()=>root.Asset(file));
                e.Response=core.Environment.CreateWebResourceResponse(new MemoryStream(data),200,"OK",
                    $"Content-Type: {type}\r\nAccess-Control-Allow-Origin: *\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff");
            }
            catch { if (!IsDisposed) e.Response=core.Environment.CreateWebResourceResponse(null,404,"Not Found",""); }
            finally { deferral.Complete(); }
        };
        FormClosed+=(_,_)=>_projectWatch?.Dispose();
    }

    private void WatchProject(ProjectReview review)
    {
        _projectWatch?.Dispose();
        _projectWatch=new FileSystemWatcher(review.Root) { IncludeSubdirectories=true,
            NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.DirectoryName };
        void Changed(object sender, FileSystemEventArgs e)
        {
            if (IsDisposed || !IsHandleCreated || _review!=review ||
                (ProjectReview.Mime(e.Name??"")==null && Path.GetExtension(e.Name)?.ToLowerInvariant() is not (".htm" or ".html"))) return;
            try { BeginInvoke(()=>{ if (_review==review) SendMedia(new { type="lime-project-changed",host=review.Host }); }); }
            catch(InvalidOperationException) { }
        }
        _projectWatch.Changed+=Changed;
        _projectWatch.Created+=Changed;
        _projectWatch.Deleted+=Changed;
        _projectWatch.Renamed+=Changed;
        _projectWatch.EnableRaisingEvents=true;
    }

    private async Task ProjectRequestAsync(JsonElement msg)
    {
        var ticket=msg.GetProperty("ticket").GetInt32();
        var op=msg.GetProperty("op").GetString();
        await _reviewLock.WaitAsync();
        try
        {
            string Value(string key)=>msg.TryGetProperty(key,out var value)?value.GetString()??"":"";
            var file=Value("file");
            if (op=="link")
            {
                if (_swarmRun!=null || _chatGenerating) throw new InvalidOperationException("Link a folder before starting work.");
                if (_review?.List().Length>0 && MessageBox.Show(ChatDialogOwner,"Changing folders clears the current comparisons. Keep the files as they are and continue?",
                    "Project testing",MessageBoxButtons.OKCancel)!=DialogResult.OK) throw new OperationCanceledException();
                using var picker=new FolderBrowserDialog { Description="Choose the DSH project folder for local previews and file comparisons",UseDescriptionForTitle=true };
                if (picker.ShowDialog(ChatDialogOwner)!=DialogResult.OK) throw new OperationCanceledException();
                _review=new ProjectReview(picker.SelectedPath);
                WatchProject(_review);
            }
            if (_review is not {} review || (op!="link" && review.Host!=Value("host")))
                throw new InvalidOperationException("Link the project folder in Chat tools.");
            object? data=null;
            switch(op)
            {
                case "link": case "list": break;
                case "before":
                    if (_swarmRun!=Value("run")) throw new InvalidOperationException("This Swarm has ended.");
                    await Task.Run(()=>review.Begin(Value("bee"),Value("run")));
                    break;
                case "after": await Task.Run(review.Finish); break;
                case "approve-reviewed":
                    if (_swarmRun!=Value("run")) throw new InvalidOperationException("This Swarm has ended.");
                    data=await Task.Run(()=>review.ApproveReviewed(Value("run")));
                    break;
                case "html": data=await Task.Run(()=>review.Html(file)); break;
                case "compare": data=review.Compare(file); break;
                case "approve": case "undo":
                    if (_swarmRun!=null || _chatGenerating) throw new InvalidOperationException("Stop Swarm or wait for it to finish first.");
                    if (op=="undo" && MessageBox.Show(ChatDialogOwner,
                        $"Undo the recorded changes to {file}? If this file was created by the bee, it will be removed.",
                        "Undo one file",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.OK)
                        throw new OperationCanceledException();
                    review.Decide(file,Value("version"),op=="undo");
                    break;
                default: throw new ArgumentException("Unknown project action.");
            }
            var entries=op is "link" or "list" or "after" or "undo"?await Task.Run(review.Entries):null;
            SendMedia(new {type="lime-lab-result",ticket,host=review.Host,folder=review.Root,entries,changes=review.List(),excluded=review.Excluded,data});
        }
        catch(Exception ex) { SendMedia(new {type="lime-lab-result",ticket,error=ex is OperationCanceledException?"Cancelled.":ex.Message}); }
        finally { _reviewLock.Release(); }
    }
}
