// Built with the Windows .NET Framework 4.x compiler (csc.exe). No .NET SDK required on the user's machine.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("LIME Harness Setup")]
[assembly: AssemblyDescription("LIME Harness Windows Web Installer")]
[assembly: AssemblyProduct("LIME Harness")]
[assembly: AssemblyVersion("4.4.0.0")]
[assembly: AssemblyFileVersion("4.4.0.0")]

internal sealed class Setup : Form
{
    const string Repository = "synklein/LIME-Hub";
    const string App = "LIME Harness.exe";
    const string Api = "https://api.github.com/repos/" + Repository + "/releases/latest";
    const string UserAgent = "LimeHarnessSetup/4.4.0";
    const int MaxDownloadRetries = 8;
    const int MaxApiRetries = 3;
    const int MaxRedirects = 10;

    internal static int HeaderTimeoutMs = 45000;
    internal static int ReadIdleTimeoutMs = 45000;
    internal static int[] RetryDelaysMs = { 1500, 3000, 5000, 8000, 12000, 15000, 20000, 25000 };

    static readonly Color BgDark = Color.FromArgb(22, 24, 29);
    static readonly Color TextPrimary = Color.FromArgb(232, 236, 242);
    static readonly Color TextSecondary = Color.FromArgb(184, 194, 208);
    static readonly Color TextMuted = Color.FromArgb(138, 148, 164);
    static readonly Color AccentGreen = Color.FromArgb(40, 211, 111);

    readonly string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LimeHarness");
    readonly Button install = new Button
    {
        Text = "Install",
        Width = 136,
        Height = 39,
        Left = 352,
        Top = 258,
        FlatStyle = FlatStyle.Flat,
        BackColor = AccentGreen,
        ForeColor = Color.Black,
        Cursor = Cursors.Hand
    };
    readonly CheckBox desktop = new CheckBox
    {
        Text = "Create a desktop shortcut",
        Left = 28,
        Top = 260,
        Width = 260,
        Height = 35,
        Checked = true,
        BackColor = BgDark,
        ForeColor = TextPrimary,
        FlatStyle = FlatStyle.Standard,
        UseCompatibleTextRendering = true
    };
    readonly ProgressBar progress = new ProgressBar { Left = 28, Top = 223, Width = 460, Height = 8, Minimum = 0, Maximum = 100 };
    readonly Label status = new Label
    {
        Left = 26,
        Top = 152,
        Width = 466,
        Height = 65,
        AutoEllipsis = true,
        BackColor = BgDark,
        ForeColor = TextSecondary
    };

    CancellationTokenSource active;
    string installed;

    internal static void ConfigureNetwork()
    {
        try
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
        }
        catch
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        }
        ServicePointManager.Expect100Continue = false;
        ServicePointManager.DefaultConnectionLimit = 8;
    }

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        ConfigureNetwork();
        Application.Run(new Setup());
    }

    Setup()
    {
        Font = new Font("Segoe UI", 10);
        Text = "LIME Harness Setup";
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = BgDark;
        ForeColor = TextPrimary;
        ClientSize = new Size(516, 324);

        install.FlatAppearance.BorderSize = 0;
        desktop.Paint += delegate(object sender, PaintEventArgs e)
        {
            if (desktop.Enabled)
                return;
            using (var bg = new SolidBrush(BgDark))
                e.Graphics.FillRectangle(bg, desktop.ClientRectangle);

            var state = desktop.Checked
                ? System.Windows.Forms.VisualStyles.CheckBoxState.CheckedDisabled
                : System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedDisabled;
            Size glyph = CheckBoxRenderer.GetGlyphSize(e.Graphics, state);
            int glyphY = Math.Max(0, (desktop.Height - glyph.Height) / 2);
            CheckBoxRenderer.DrawCheckBox(e.Graphics, new Point(0, glyphY), state);

            var textRect = new Rectangle(glyph.Width + 5, 0, Math.Max(0, desktop.Width - glyph.Width - 5), desktop.Height);
            TextRenderer.DrawText(
                e.Graphics,
                desktop.Text,
                desktop.Font,
                textRect,
                TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        };

        Controls.Add(new Label
        {
            Text = "LIME Harness",
            Font = new Font("Segoe UI", 22, FontStyle.Bold),
            BackColor = BgDark,
            ForeColor = AccentGreen,
            Left = 24,
            Top = 21,
            AutoSize = true
        });
        Controls.Add(new Label
        {
            Text = "Downloads and verifies the latest Windows x64 release from GitHub for this user.\nIncludes .NET, Strata, and DeepSeek Harness when the Unified package is published. Choose models and optional ComfyUI tools after installation.",
            BackColor = BgDark,
            ForeColor = TextPrimary,
            Left = 26,
            Top = 74,
            Width = 465,
            Height = 74
        });
        Controls.AddRange(new Control[] { desktop, progress, status, install });
        status.Text = "Allow ~3 GB of free space for the full Unified installation.\n" + root;

        install.Click += async delegate
        {
            if (active != null)
            {
                active.Cancel();
                install.Enabled = false;
                status.Text = "Cancelling installation...";
                return;
            }
            if (installed != null)
            {
                Launch();
                return;
            }

            active = new CancellationTokenSource();
            desktop.Enabled = false;
            install.Text = "Cancel";
            progress.Value = 0;

            try
            {
                status.Text = "Checking the latest GitHub release...";
                var ui = new Progress<Tuple<int, string>>(x =>
                {
                    if (active != null)
                    {
                        progress.Value = Math.Max(0, Math.Min(100, x.Item1));
                        status.Text = x.Item2;
                    }
                });

                string folder = await Task.Run(() => DownloadAndInstall(root, ui, active.Token));
                var target = Path.Combine(folder, App);
                Shortcut(Environment.SpecialFolder.Programs, target);
                if (desktop.Checked)
                    Shortcut(Environment.SpecialFolder.DesktopDirectory, target);

                installed = target;
                progress.Value = 100;
                status.Text = "Installation complete. Opening LIME Harness Setup...";
            }
            catch (OperationCanceledException)
            {
                progress.Value = 0;
                status.Text = (active != null && active.IsCancellationRequested)
                    ? "Installation cancelled."
                    : "GitHub timed out. Check your connection and retry.";
            }
            catch (Exception ex)
            {
                if (active != null && active.IsCancellationRequested)
                {
                    progress.Value = 0;
                    status.Text = "Installation cancelled.";
                }
                else
                {
                    progress.Value = 0;
                    status.Text = "Installation failed. Click Retry to try again.";
                    MessageBox.Show(this, FormatError(ex), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            finally
            {
                if (active != null)
                {
                    active.Dispose();
                    active = null;
                }
                install.Enabled = true;
                desktop.Enabled = installed == null;
                install.Text = installed == null ? "Retry" : "Open Setup";
            }

            if (installed != null)
                Launch();
        };

        FormClosing += delegate(object sender, FormClosingEventArgs e)
        {
            if (active != null)
            {
                active.Cancel();
                e.Cancel = true;
            }
        };
    }

    void Launch()
    {
        try
        {
            Process.Start(new ProcessStartInfo(installed, "--tab=setup")
            {
                WorkingDirectory = Path.GetDirectoryName(installed),
                UseShellExecute = true
            });
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, FormatError(ex), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    static string FormatError(Exception ex)
    {
        if (ex == null) return "Unknown error.";
        var agg = ex as AggregateException;
        if (agg != null && agg.InnerExceptions.Count > 0)
            return FormatError(agg.Flatten().InnerExceptions[0]);
        if (ex is HttpRequestException && ex.InnerException != null)
            return ex.Message + " (" + ex.InnerException.Message + ")";
        return ex.Message;
    }

    static void Shortcut(Environment.SpecialFolder location, string target)
    {
        var folder = Environment.GetFolderPath(location);
        Directory.CreateDirectory(folder);
        var shellType = Type.GetTypeFromProgID("WScript.Shell", true);
        object shell = null;
        object link = null;
        try
        {
            shell = Activator.CreateInstance(shellType);
            var linkPath = Path.Combine(folder, "LIME Harness.lnk");
            link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { linkPath });
            var linkType = link.GetType();
            linkType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { target });
            linkType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Path.GetDirectoryName(target) });
            linkType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { target + ",0" });
            linkType.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { "LIME Harness - Local AI Suite" });
            linkType.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }
        finally
        {
            if (link != null && Marshal.IsComObject(link)) Marshal.ReleaseComObject(link);
            if (shell != null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell);
        }
    }

    internal enum PackageKind
    {
        UnifiedZip,
        UnifiedSplitZip,
        PortableZip,
        PortableExe
    }

    internal sealed class Release
    {
        public string tag_name { get; set; }
        public Asset[] assets { get; set; }
    }

    internal sealed class Asset
    {
        public string name { get; set; }
        public string digest { get; set; }
        public long size { get; set; }
        public string state { get; set; }
    }

    internal sealed class ReleasePlan
    {
        public string Tag { get; set; }
        public PackageKind Kind { get; set; }
        public List<Asset> Assets { get; set; }
        public long TotalSize { get; set; }
        public string InstallSignature { get; set; }
        public string DisplayLabel { get; set; }
    }

    static bool IsVerifiedAsset(Asset a)
    {
        return a != null
            && !string.IsNullOrEmpty(a.name)
            && !a.name.Contains("/")
            && !a.name.Contains("\\")
            && string.Equals(a.state, "uploaded", StringComparison.OrdinalIgnoreCase)
            && a.size > 0
            && Regex.IsMatch(a.digest ?? "", "^sha256:[a-fA-F0-9]{64}$");
    }

    internal static ReleasePlan SelectPlan(Release release)
    {
        if (release == null)
            throw new InvalidDataException("Empty response from GitHub Releases API.");

        string tag = release.tag_name ?? "";
        if (!Regex.IsMatch(tag, @"^v[0-9]+\.[0-9]+\.[0-9]+([.-][0-9A-Za-z.-]+)?$") || tag.Contains(".."))
            throw new InvalidDataException("Unexpected GitHub release version: " + tag);

        var assets = (release.assets ?? new Asset[0]).Where(IsVerifiedAsset).ToList();

        string unifiedName = "LIME-Harness-" + tag + "-Unified-win-x64.zip";
        var unified = assets.FirstOrDefault(a => string.Equals(a.name, unifiedName, StringComparison.OrdinalIgnoreCase));
        if (unified != null)
        {
            return new ReleasePlan
            {
                Tag = tag,
                Kind = PackageKind.UnifiedZip,
                Assets = new List<Asset> { unified },
                TotalSize = unified.size,
                InstallSignature = "UnifiedZip:" + unified.digest.ToLowerInvariant(),
                DisplayLabel = "Unified Bundle"
            };
        }

        string splitPattern = "^" + Regex.Escape(unifiedName) + @"\.([0-9]{3,})$";
        bool hasPendingSplitPart = (release.assets ?? new Asset[0]).Any(a =>
            a != null && !string.IsNullOrEmpty(a.name)
            && Regex.IsMatch(a.name, splitPattern, RegexOptions.IgnoreCase)
            && !IsVerifiedAsset(a));
        var splitMatches = assets
            .Select(a => new { Asset = a, Match = Regex.Match(a.name, splitPattern, RegexOptions.IgnoreCase) })
            .Where(x => x.Match.Success)
            .Select(x => new { x.Asset, Part = int.Parse(x.Match.Groups[1].Value, CultureInfo.InvariantCulture) })
            .OrderBy(x => x.Part)
            .ToList();

        if (!hasPendingSplitPart && splitMatches.Count >= 2)
        {
            bool contiguous = true;
            for (int idx = 0; idx < splitMatches.Count; idx++)
            {
                if (splitMatches[idx].Part != idx + 1)
                {
                    contiguous = false;
                    break;
                }
            }
            if (contiguous)
            {
                var parts = splitMatches.Select(x => x.Asset).ToList();
                return new ReleasePlan
                {
                    Tag = tag,
                    Kind = PackageKind.UnifiedSplitZip,
                    Assets = parts,
                    TotalSize = parts.Sum(p => p.size),
                    InstallSignature = "UnifiedSplitZip:" + string.Join(",", parts.Select(p => p.digest.ToLowerInvariant())),
                    DisplayLabel = "Unified Bundle (" + parts.Count + " parts)"
                };
            }
        }

        string portableZipName = "LIME-Harness-" + tag + "-win-x64-Portable.zip";
        var portableZip = assets.FirstOrDefault(a => string.Equals(a.name, portableZipName, StringComparison.OrdinalIgnoreCase));
        if (portableZip != null)
        {
            return new ReleasePlan
            {
                Tag = tag,
                Kind = PackageKind.PortableZip,
                Assets = new List<Asset> { portableZip },
                TotalSize = portableZip.size,
                InstallSignature = "PortableZip:" + portableZip.digest.ToLowerInvariant(),
                DisplayLabel = "Portable ZIP"
            };
        }

        string portableExeName = "LIME-Harness-" + tag + "-Portable.exe";
        var portableExe = assets.FirstOrDefault(a => string.Equals(a.name, portableExeName, StringComparison.OrdinalIgnoreCase));
        if (portableExe != null)
        {
            return new ReleasePlan
            {
                Tag = tag,
                Kind = PackageKind.PortableExe,
                Assets = new List<Asset> { portableExe },
                TotalSize = portableExe.size,
                InstallSignature = "PortableExe:" + portableExe.digest.ToLowerInvariant(),
                DisplayLabel = "Portable App"
            };
        }

        throw new InvalidDataException("No verified Windows x64 release package is available yet for " + tag + ". Retry after GitHub finishes publishing.");
    }

    static string BuildDownloadUrl(string tag, string assetName)
    {
        return "https://github.com/" + Repository + "/releases/download/"
            + Uri.EscapeDataString(tag) + "/"
            + Uri.EscapeDataString(assetName);
    }

    static bool IsRedirect(HttpStatusCode status)
    {
        int code = (int)status;
        return code == 301 || code == 302 || code == 303 || code == 307 || code == 308;
    }

    static bool IsTransientStatusCode(HttpStatusCode status)
    {
        int code = (int)status;
        return code == 408 || code == 429 || code == 500 || code == 502 || code == 503 || code == 504;
    }

    static bool IsDiskFull(IOException ex)
    {
        int hr = ex.HResult & 0xFFFF;
        return hr == 0x27 || hr == 0x70;
    }

    static bool IsTransientError(Exception ex, CancellationToken ct)
    {
        if (ex == null || ct.IsCancellationRequested)
            return false;

        var io = ex as IOException;
        if (io != null)
            return !IsDiskFull(io);

        if (ex is HttpRequestException || ex is WebException || ex is TaskCanceledException || ex is OperationCanceledException || ex is ObjectDisposedException)
            return true;

        var agg = ex as AggregateException;
        if (agg != null)
            return agg.Flatten().InnerExceptions.Any(inner => IsTransientError(inner, ct));

        return ex.InnerException != null && IsTransientError(ex.InnerException, ct);
    }

    static void DeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch { }
    }

    static async Task<HttpResponseMessage> SendRangeRequestAsync(HttpClient http, string url, long rangeStart, CancellationToken ct)
    {
        Uri currentUri = new Uri(url, UriKind.Absolute);
        for (int redirect = 0; redirect <= MaxRedirects; redirect++)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Get, currentUri))
            {
                request.Headers.UserAgent.ParseAdd(UserAgent);
                if (rangeStart > 0)
                    request.Headers.Range = new RangeHeaderValue(rangeStart, null);

                using (var headerCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    headerCts.CancelAfter(HeaderTimeoutMs);
                    var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, headerCts.Token);
                    if (IsRedirect(response.StatusCode) && response.Headers.Location != null)
                    {
                        Uri nextUri = response.Headers.Location.IsAbsoluteUri
                            ? response.Headers.Location
                            : new Uri(currentUri, response.Headers.Location);
                        response.Dispose();

                        if (string.Equals(currentUri.Scheme, "https", StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(nextUri.Scheme, "https", StringComparison.OrdinalIgnoreCase))
                        {
                            throw new InvalidDataException("Refused insecure redirect from HTTPS to " + nextUri.Scheme + ".");
                        }

                        currentUri = nextUri;
                        continue;
                    }
                    return response;
                }
            }
        }
        throw new IOException("Too many HTTP redirects while downloading release.");
    }

    internal static async Task<Release> FetchLatestRelease(HttpClient http, string apiUrl, IProgress<Tuple<int, string>> ui, CancellationToken ct)
    {
        int attempt = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            Exception transientError = null;
            try
            {
                using (var apiRequest = new HttpRequestMessage(HttpMethod.Get, apiUrl))
                {
                    apiRequest.Headers.UserAgent.ParseAdd(UserAgent);
                    apiRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
                    apiRequest.Headers.Add("X-GitHub-Api-Version", "2022-11-28");

                    using (var reqCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        reqCts.CancelAfter(HeaderTimeoutMs);
                        using (var response = await http.SendAsync(apiRequest, HttpCompletionOption.ResponseHeadersRead, reqCts.Token))
                        {
                            if (IsTransientStatusCode(response.StatusCode))
                                throw new IOException("GitHub API returned HTTP " + (int)response.StatusCode + " (" + response.ReasonPhrase + ").");

                            if (!response.IsSuccessStatusCode)
                                throw new InvalidOperationException("GitHub API returned HTTP " + (int)response.StatusCode + " (" + response.ReasonPhrase + ").");

                            using (reqCts.Token.Register(() => { try { response.Dispose(); } catch { } }))
                            {
                                var json = await response.Content.ReadAsStringAsync();
                                var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                                return serializer.Deserialize<Release>(json);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested)
                    ct.ThrowIfCancellationRequested();

                if (!IsTransientError(ex, ct) || attempt >= MaxApiRetries)
                    throw;

                transientError = ex;
            }

            if (transientError != null)
            {
                attempt++;
                if (ui != null)
                    ui.Report(Tuple.Create(0, "Connection interrupted — retrying GitHub release lookup (" + attempt + "/" + MaxApiRetries + ")..."));

                int delayMs = RetryDelaysMs[Math.Min(attempt - 1, RetryDelaysMs.Length - 1)];
                await Task.Delay(delayMs, ct);
            }
        }
    }

    internal static async Task DownloadFileVerified(
        HttpClient http,
        string url,
        string destinationPath,
        long expectedSize,
        string expectedDigest,
        long completedBeforeThisFile,
        long totalPlanSize,
        int maxDownloadPercent,
        string label,
        IProgress<Tuple<int, string>> ui,
        CancellationToken ct)
    {
        int attempt = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();

            long existing = File.Exists(destinationPath) ? new FileInfo(destinationPath).Length : 0;
            if (expectedSize > 0 && existing > expectedSize)
            {
                DeleteQuietly(destinationPath);
                existing = 0;
            }
            if (expectedSize > 0 && existing == expectedSize)
                break;

            bool completed = false;
            Exception transientError = null;
            try
            {
                using (var response = await SendRangeRequestAsync(http, url, existing, ct))
                {
                    if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
                    {
                        var contentRange = response.Content.Headers.ContentRange;
                        if ((expectedSize > 0 && existing == expectedSize)
                            || (contentRange != null && contentRange.Length.HasValue && existing == contentRange.Length.Value))
                        {
                            completed = true;
                        }
                        else
                        {
                            DeleteQuietly(destinationPath);
                            throw new IOException("Server rejected byte range (HTTP 416); restarting download.");
                        }
                    }
                    else if (response.StatusCode == HttpStatusCode.PartialContent || response.StatusCode == HttpStatusCode.OK)
                    {
                        bool isPartial = response.StatusCode == HttpStatusCode.PartialContent;
                        if (isPartial && existing > 0)
                        {
                            var contentRange = response.Content.Headers.ContentRange;
                            if (contentRange != null && contentRange.From.HasValue && contentRange.From.Value != existing)
                            {
                                DeleteQuietly(destinationPath);
                                throw new IOException("Server returned unexpected byte range offset; restarting download.");
                            }
                        }

                        FileMode fileMode = (isPartial && existing > 0) ? FileMode.Append : FileMode.Create;
                        long received = (isPartial && existing > 0) ? existing : 0;
                        long expectedResponseBytes = response.Content.Headers.ContentLength.HasValue
                            ? response.Content.Headers.ContentLength.Value
                            : -1;
                        long bytesThisResponse = 0;

                        using (var src = await response.Content.ReadAsStreamAsync())
                        using (var dst = new FileStream(destinationPath, fileMode, FileAccess.Write, FileShare.None, 131072, true))
                        {
                            int chunkTimedOut = 0;
                            using (var idleTimer = new System.Threading.Timer(_ =>
                            {
                                Interlocked.Exchange(ref chunkTimedOut, 1);
                                try { src.Dispose(); } catch { }
                            }, null, Timeout.Infinite, Timeout.Infinite))
                            using (ct.Register(() => { try { src.Dispose(); } catch { } }))
                            {
                                byte[] buffer = new byte[131072];
                                int lastPct = -1;
                                try
                                {
                                    while (true)
                                    {
                                        idleTimer.Change(ReadIdleTimeoutMs, Timeout.Infinite);
                                        int count = await src.ReadAsync(buffer, 0, buffer.Length, ct);
                                        idleTimer.Change(Timeout.Infinite, Timeout.Infinite);
                                        if (count <= 0)
                                            break;

                                        bytesThisResponse += count;
                                        received += count;
                                        if (expectedSize > 0 && received > expectedSize)
                                            throw new InvalidDataException("Downloaded file exceeded the expected release size.");

                                        await dst.WriteAsync(buffer, 0, count, ct);

                                        long aggregate = completedBeforeThisFile + received;
                                        int pct = totalPlanSize > 0
                                            ? Math.Max(0, Math.Min(maxDownloadPercent, (int)(aggregate * maxDownloadPercent / totalPlanSize)))
                                            : 0;
                                        if (pct != lastPct && ui != null)
                                        {
                                            lastPct = pct;
                                            ui.Report(Tuple.Create(
                                                pct,
                                                label + "\n" + FormatMegabytes(aggregate) + " / " + FormatMegabytes(totalPlanSize)));
                                        }
                                    }

                                    await dst.FlushAsync(ct);
                                }
                                catch (Exception)
                                {
                                    idleTimer.Change(Timeout.Infinite, Timeout.Infinite);
                                    if (ct.IsCancellationRequested)
                                        ct.ThrowIfCancellationRequested();
                                    if (Interlocked.CompareExchange(ref chunkTimedOut, 0, 0) == 1)
                                        throw new IOException("Connection stalled waiting for data.");
                                    throw;
                                }
                            }
                        }

                        if (expectedSize > 0 && received < expectedSize)
                        {
                            throw new IOException(
                                "Connection closed prematurely at " + FormatMegabytes(received)
                                + " of " + FormatMegabytes(expectedSize) + ".");
                        }
                        if (expectedSize <= 0 && expectedResponseBytes >= 0 && bytesThisResponse < expectedResponseBytes)
                        {
                            throw new IOException("Connection closed before the full response body was received.");
                        }

                        completed = true;
                    }
                    else if (IsTransientStatusCode(response.StatusCode))
                    {
                        throw new IOException("Server returned HTTP " + (int)response.StatusCode + " (" + response.ReasonPhrase + ").");
                    }
                    else
                    {
                        throw new InvalidOperationException("Download failed with HTTP " + (int)response.StatusCode + " (" + response.ReasonPhrase + ").");
                    }
                }

                if (completed)
                    break;
            }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested)
                    ct.ThrowIfCancellationRequested();

                if (!IsTransientError(ex, ct) || attempt >= MaxDownloadRetries)
                    throw;

                transientError = ex;
            }

            if (transientError != null)
            {
                attempt++;
                long resumeBytes = File.Exists(destinationPath) ? new FileInfo(destinationPath).Length : 0;
                long aggregate = completedBeforeThisFile + resumeBytes;
                int pct = totalPlanSize > 0
                    ? Math.Max(0, Math.Min(maxDownloadPercent, (int)(aggregate * maxDownloadPercent / totalPlanSize)))
                    : 0;
                if (ui != null)
                {
                    ui.Report(Tuple.Create(
                        pct,
                        "Connection interrupted — resuming from " + FormatMegabytes(aggregate) + " (retry " + attempt + "/" + MaxDownloadRetries + ")..."));
                }

                int delayMs = RetryDelaysMs[Math.Min(attempt - 1, RetryDelaysMs.Length - 1)];
                await Task.Delay(delayMs, ct);
            }
        }

        ct.ThrowIfCancellationRequested();
        Verify(destinationPath, expectedDigest);
    }

    static string FormatMegabytes(long bytes)
    {
        return (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
    }

    internal static async Task<string> DownloadAndInstall(string root, IProgress<Tuple<int, string>> ui, CancellationToken ct)
    {
        ConfigureNetwork();
        Directory.CreateDirectory(root);
        using (var apiHandler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        })
        using (var apiHttp = new HttpClient(apiHandler) { Timeout = Timeout.InfiniteTimeSpan })
        using (var downloadHandler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.None,
            AllowAutoRedirect = false
        })
        using (var http = new HttpClient(downloadHandler) { Timeout = Timeout.InfiniteTimeSpan })
        {
            Release release = await FetchLatestRelease(apiHttp, Api, ui, ct);

            var plan = SelectPlan(release);
            var folder = Path.Combine(root, plan.Tag);
            var markerPath = Path.Combine(folder, ".installed");
            if (File.Exists(markerPath)
                && string.Equals(File.ReadAllText(markerPath).Trim(), plan.InstallSignature, StringComparison.OrdinalIgnoreCase)
                && Complete(folder, plan.Kind))
            {
                ui.Report(Tuple.Create(98, "Latest " + plan.Tag + " (" + plan.DisplayLabel + ") is already installed."));
                return folder;
            }

            if (Directory.Exists(folder))
                folder += "-" + Guid.NewGuid().ToString("N").Substring(0, 6);

            bool isUnified = plan.Kind == PackageKind.UnifiedZip || plan.Kind == PackageKind.UnifiedSplitZip;
            long requiredSpace = isUnified
                ? plan.TotalSize + 2200000000L
                : (plan.TotalSize * 2) + 200000000L;
            if (new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace < requiredSpace)
            {
                string neededGb = (requiredSpace / 1073741824.0).ToString("0.0", CultureInfo.InvariantCulture);
                throw new IOException("Free at least " + neededGb + " GB on the install drive and retry.");
            }

            var temp = Path.Combine(root, "tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(temp);
            var staging = Path.Combine(temp, "app");

            try
            {
                string label = "Downloading " + plan.Tag + " " + plan.DisplayLabel + " from GitHub";

                if (plan.Kind == PackageKind.PortableExe)
                {
                    var asset = plan.Assets[0];
                    string exeTemp = Path.Combine(temp, "release.exe");
                    await DownloadFileVerified(
                        http,
                        BuildDownloadUrl(plan.Tag, asset.name),
                        exeTemp,
                        asset.size,
                        asset.digest,
                        0,
                        plan.TotalSize,
                        88,
                        label,
                        ui,
                        ct);

                    ui.Report(Tuple.Create(92, "Installing LIME Harness..."));
                    Directory.CreateDirectory(staging);
                    File.Move(exeTemp, Path.Combine(staging, App));
                    if (!Complete(staging, plan.Kind))
                        throw new InvalidDataException("The installed application binary is missing.");
                }
                else
                {
                    string archive = Path.Combine(temp, "release.zip");
                    if (plan.Kind == PackageKind.UnifiedSplitZip)
                    {
                        long completed = 0;
                        using (var combined = File.Create(archive))
                        {
                            for (int i = 0; i < plan.Assets.Count; i++)
                            {
                                var part = plan.Assets[i];
                                string partFile = Path.Combine(temp, "part-" + (i + 1) + ".bin");
                                string partLabel = label + " (part " + (i + 1) + "/" + plan.Assets.Count + ")";
                                await DownloadFileVerified(
                                    http,
                                    BuildDownloadUrl(plan.Tag, part.name),
                                    partFile,
                                    part.size,
                                    part.digest,
                                    completed,
                                    plan.TotalSize,
                                    65,
                                    partLabel,
                                    ui,
                                    ct);

                                using (var partStream = File.OpenRead(partFile))
                                    await partStream.CopyToAsync(combined, 131072, ct);

                                File.Delete(partFile);
                                completed += part.size;
                            }
                        }
                    }
                    else
                    {
                        var asset = plan.Assets[0];
                        await DownloadFileVerified(
                            http,
                            BuildDownloadUrl(plan.Tag, asset.name),
                            archive,
                            asset.size,
                            asset.digest,
                            0,
                            plan.TotalSize,
                            65,
                            label,
                            ui,
                            ct);
                    }

                    ui.Report(Tuple.Create(66, "Verified SHA-256. Extracting files..."));
                    Extract(archive, staging, plan.Kind, ui, ct);
                }

                ct.ThrowIfCancellationRequested();
                File.WriteAllText(Path.Combine(staging, ".installed"), plan.InstallSignature);
                Directory.Move(staging, folder);
                return folder;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(temp))
                        Directory.Delete(temp, true);
                }
                catch { }
            }
        }
    }

    internal static void Verify(string archive, string expected)
    {
        using (var hash = SHA256.Create())
        using (var file = File.OpenRead(archive))
        {
            var actual = "sha256:" + BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "");
            if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("SHA-256 checksum mismatch. No files were installed.");
        }
    }

    static bool Complete(string folder, PackageKind kind)
    {
        if (kind == PackageKind.UnifiedZip || kind == PackageKind.UnifiedSplitZip)
        {
            return new[]
            {
                App,
                @"runtimes\strata\node\node.exe",
                @"runtimes\strata\host\server\index.mjs",
                @"runtimes\dsh\DeepSeek Harness.exe",
                @"runtimes\dsh\resources\app.asar",
                @"runtimes\dsh\resources\runtime\cli\bin\dsh.cmd"
            }.All(f => File.Exists(Path.Combine(folder, f)));
        }
        return File.Exists(Path.Combine(folder, App));
    }

    internal static void Extract(string archive, string staging, PackageKind kind, IProgress<Tuple<int, string>> ui, CancellationToken ct)
    {
        Directory.CreateDirectory(staging);
        var prefix = Path.GetFullPath(staging).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        string statusMsg = (kind == PackageKind.UnifiedZip || kind == PackageKind.UnifiedSplitZip)
            ? "Installing LIME Harness and local runtimes..."
            : "Installing LIME Harness...";

        using (var zip = ZipFile.OpenRead(archive))
        {
            int total = zip.Entries.Count;
            int i = 0;
            int lastPct = -1;
            foreach (var file in zip.Entries)
            {
                ct.ThrowIfCancellationRequested();
                string path = Path.GetFullPath(Path.Combine(prefix, file.FullName));
                if (file.FullName.Contains(":") || !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Unexpected archive path: " + file.FullName);

                if (file.Name.Length == 0 || file.FullName.EndsWith("/") || file.FullName.EndsWith("\\"))
                {
                    Directory.CreateDirectory(path);
                }
                else
                {
                    var dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir))
                        Directory.CreateDirectory(dir);
                    file.ExtractToFile(path, true);
                }

                i++;
                if (total > 0)
                {
                    int pct = Math.Min(99, 67 + (32 * i / total));
                    if (pct != lastPct)
                    {
                        lastPct = pct;
                        ui.Report(Tuple.Create(pct, statusMsg));
                    }
                }
            }
        }

        if (!Complete(staging, kind))
            throw new InvalidDataException("The application or a required runtime is missing from this release archive.");
    }
}
