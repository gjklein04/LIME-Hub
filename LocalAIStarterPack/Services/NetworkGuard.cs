namespace LocalAIStarterPack.Services;

/// <summary>
/// Global switch for Offline Mode. When offline mode is ON, LIME Harness must not make any
/// internet request. Every networked feature checks this guard before it opens a connection.
/// </summary>
public static class NetworkGuard
{
    public static bool OfflineMode { get; private set; }

    public static event EventHandler? ModeChanged;

    public static bool IsOnline => !OfflineMode;

    public static void Initialize(bool offlineMode) => OfflineMode = offlineMode;

    public static void SetOfflineMode(bool offlineMode)
    {
        if (OfflineMode == offlineMode) return;
        OfflineMode = offlineMode;
        ModeChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>True when the feature may use the internet. False puts a clear reason in <paramref name="reason"/>.</summary>
    public static bool AllowNetwork(string featureName, out string reason)
    {
        if (!OfflineMode)
        {
            reason = "";
            return true;
        }

        reason = $"{featureName} is disabled in Offline Mode. Turn Offline Mode off on the Setup tab to use the internet.";
        return false;
    }

    public static string OfflineMessage => "Offline Mode is ON — no internet requests are made and network plugins are disabled.";
}
