using LocalAIStarterPack.Services;
using LocalAIStarterPack.Theme;

namespace LocalAIStarterPack;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\LimeHarness.Show");
        using var instance = new Mutex(true, @"Local\LimeHarness.Desktop", out bool first);
        if (!first)
        {
            show.Set();
            return;
        }
        ApplicationConfiguration.Initialize();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);

        var prefs = UserPrefsService.Load();
        LocalizationService.Initialize(prefs.PreferredLanguage);
        bool offlineArg = args.Any(a => a.Equals("--offline", StringComparison.OrdinalIgnoreCase));
        NetworkGuard.Initialize(offlineArg || prefs.OfflineMode);

        if (args.Any(a => a.Equals("--light", StringComparison.OrdinalIgnoreCase)))
            AppleTheme.SetDarkMode(false);
        else if (args.Any(a => a.Equals("--dark", StringComparison.OrdinalIgnoreCase)))
            AppleTheme.SetDarkMode(true);
        else if (prefs.PreferDarkTheme.HasValue)
            AppleTheme.SetDarkMode(prefs.PreferDarkTheme.Value);

        int mainTabIndex = 0;
        int subTabIndex = 0;

        var tabArg = args.FirstOrDefault(a => a.StartsWith("--tab=", StringComparison.OrdinalIgnoreCase));
        if (tabArg is not null)
        {
            var t = tabArg["--tab=".Length..].Trim().ToLowerInvariant();
            switch (t)
            {
                case "setup" or "install" or "0":
                    mainTabIndex = 0;
                    break;
                case "plugins" or "dsh" or "addons" or "1":
                    mainTabIndex = 1;
                    subTabIndex = 0;
                    break;
                case "hub" or "pluginhub" or "market":
                    mainTabIndex = 1;
                    subTabIndex = 1;
                    break;
                case "skills" or "skillshub" or "2":
                    mainTabIndex = 2;
                    subTabIndex = 0;
                    break;
                case "skills-discover" or "skillssh":
                    mainTabIndex = 2;
                    subTabIndex = 1;
                    break;
                case "mcp" or "mcps" or "servers" or "3":
                    mainTabIndex = 3;
                    subTabIndex = 0;
                    break;
                case "mcp-discover" or "mcphub":
                    mainTabIndex = 3;
                    subTabIndex = 1;
                    break;
                case "strata" or "tweaks" or "speed" or "4":
                    mainTabIndex = 4;
                    subTabIndex = 0;
                    break;
                case "esp" or "loop":
                    mainTabIndex = 4;
                    subTabIndex = 1;
                    break;
                case "recovery" or "hidden":
                    mainTabIndex = 4;
                    subTabIndex = 2;
                    break;
                case "models" or "library":
                    mainTabIndex = 4;
                    subTabIndex = 4;
                    break;
                case "profiles" or "all":
                    mainTabIndex = 4;
                    subTabIndex = 3;
                    break;
                case "hardware" or "logs" or "5":
                    mainTabIndex = 5;
                    break;
                case "create" or "6": mainTabIndex = 6; break;
                case "settings" or "lang" or "language" or "7":
                    mainTabIndex = 7;
                    break;
                case "chat" or "ai" or "8":
                    mainTabIndex = 8;
                    break;
            }
        }
        else if (prefs.AutoStartStackOnLaunch &&
                 BundledRuntimeService.ResolveStrataRuntime().IsAvailable &&
                 BundledRuntimeService.ResolveDshRuntime().IsAvailable)
        {
            mainTabIndex = 8;
        }

        using var main = new MainForm(mainTabIndex, subTabIndex);
        using var wake = new System.Windows.Forms.Timer { Interval = 400 };
        wake.Tick += (_, _) => { if (show.WaitOne(0)) main.RestoreFromTray(); };
        wake.Start();
        Application.Run(main);
    }
}
