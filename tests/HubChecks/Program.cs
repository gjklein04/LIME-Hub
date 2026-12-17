using System.Reflection;
using LocalAIStarterPack;
using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;
using Microsoft.Web.WebView2.WinForms;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        ApplicationConfiguration.Initialize();
        NetworkGuard.Initialize(true);
        AppleTheme.SetDarkMode(true);
        using var main = new MainForm(8);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        FieldInfo Field(string name) => typeof(MainForm).GetField(name, flags)!;
        T Get<T>(string name) => (T)Field(name).GetValue(main)!;
        object? Invoke(string name, params object[] args) => typeof(MainForm).GetMethod(name, flags)!.Invoke(main, args);
        Get<UserPreferences>("_prefs").AutoStartStackOnLaunch = false;
        int exitCode = 1;
        main.Shown += async (_, _) =>
        {
            try
            {
                var window = Get<Form>("_harnessWindow");
                var view = Get<WebView2>("_chatWebView");
                if (view.FindForm() != window || main.Contains(view) || window.Visible)
                    throw new Exception("DSH must have a separate, initially hidden host.");
                Field("_showWhenReady").SetValue(main, true);
                // A local blank document exercises WebView2 startup without a model or credentials.
                if (!await (Task<bool>)Invoke("NavigateChatWebViewAsync", "about:blank")!)
                    throw new Exception(Get<Label>("_chatSplashStatus").Text);
                for (int i=0; i<100 && !window.Visible; i++) await Task.Delay(100);
                if (!window.Visible) throw new Exception("Navigation failed to reveal the DSH window.");
                window.Close();
                if (window.IsDisposed || window.Visible || !main.Visible) throw new Exception("Close did not return to Hub.");
                Invoke("ShowHarnessWindow");
                if (!window.Visible || view.IsDisposed || view != Get<WebView2>("_chatWebView"))
                    throw new Exception("Reopen did not reuse the same surface.");
                window.Close();

                // Fixture telemetry makes long model names and startup notes reproducible.
                var state = new StrataNativeStateSnapshot { HostReachable = true, Available = true };
                state.Instances.Add(new() { Model = "qwen4-35b-a3b", Label = "Qwen4-35B-A3B · UD-Q4_K_XL", Status = "ready" });
                Field("_strataNativeState").SetValue(main,state);
                Field("_liveTelemetry").SetValue(main,new LiveTelemetrySnapshot { CpuUtilPct=21, RamUsedGb=13.4, RamTotalGb=32, HasGpuMetrics=true, GpuUtilPct=43, GpuTempC=64, VramUsedGb=19.7, VramTotalGb=24 });
                Get<CoreAppsSnapshot>("_appsSnap").DshInstalled = true;
                Get<DshEnvironmentSnapshot>("_dshSnap").Plugins.Add(new() { PackageName="dsh-free-search", IsEnabled=true, IsInstalled=true });
                Invoke("UpdateChatActiveModelHeader");
                Invoke("SetChatSplashStatus","Open DeepSeek Harness in its own window. Keep LIME running to manage your model and plugins.",true);
                Invoke("UpdateBottomBar");
                Directory.CreateDirectory("hub-checks");
                foreach (var width in new[] {900, 1000})
                {
                    main.Size = new Size(width, width == 900 ? 680 : 740);
                    Invoke("LayoutChrome");
                    Invoke("LayoutChatContainer");
                    var card = Get<Control>("_hubCard");
                    var panel = Get<Panel>("_chatSplashPanel");
                    if (panel.HorizontalScroll.Visible || panel.VerticalScroll.Visible || !panel.ClientRectangle.Contains(card.Bounds))
                        throw new Exception("Hub should fit without scrolling.");
                    var button = Get<Control>("_chatSplashStartBtn");
                    if (!card.Visible || !card.ClientRectangle.Contains(button.Bounds)) throw new Exception("Hub action unavailable.");
                    if (!main.ClientRectangle.Contains(main.RectangleToClient(card.RectangleToScreen(card.ClientRectangle))))
                        throw new Exception("Hub card extends outside the window.");
                    // Draw the custom chrome directly. WM_PRINT on the form paints a second
                    // Windows caption over the controls on runners without desktop composition.
                    using var image = new Bitmap(main.ClientSize.Width,main.ClientSize.Height);
                    foreach (Control child in main.Controls.Cast<Control>().Reverse())
                        if (child.Visible && child.Width > 0 && child.Height > 0)
                            child.DrawToBitmap(image, child.Bounds);
                    image.Save($"hub-checks/hub-{width}.png",System.Drawing.Imaging.ImageFormat.Png);
                }
                Console.WriteLine("Hub layout, WebView2 launch, close and reuse passed.");
                exitCode = 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); }
            finally { main.Close(); }
        };
        Application.Run(main);
        return exitCode;
    }
}
