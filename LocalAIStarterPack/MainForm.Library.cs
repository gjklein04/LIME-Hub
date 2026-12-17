using System.Text;
using System.Text.Json;
using LocalAIStarterPack.Services;

namespace LocalAIStarterPack;

public sealed partial class MainForm
{
    private static readonly string StudioFile = Path.Combine(Path.GetDirectoryName(UserPrefsService.PrefsFilePath)!, "studio.json");
    private readonly SemaphoreSlim _libraryLock = new(1, 1);
    private bool _libraryLoaded;
    private bool _listening;

    private async Task LibraryAsync(string? data = null)
    {
        await _libraryLock.WaitAsync();
        try
        {
            if (data is null)
            {
                _libraryLoaded = false;
                var json = File.Exists(StudioFile) ? await File.ReadAllTextAsync(StudioFile) : "{}";
                using var library = JsonDocument.Parse(json);
                if (library.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException();
                SendMedia(new { type = "lime-library", library = library.RootElement, local = !_chatManualProviderOverride && string.Equals(_lastObservedChatRoute?.Provider, "strata", StringComparison.OrdinalIgnoreCase) });
                _libraryLoaded = true;
                DeliverStudioRequest();
                return;
            }
            if (!_libraryLoaded || data.Length > 4_000_000)
            {
                SendMedia(new { type = "lime-notice", message = "Library not saved. Remove old pins to free space." });
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(StudioFile)!);
            await File.WriteAllTextAsync(StudioFile + ".tmp", data);
            File.Move(StudioFile + ".tmp", StudioFile, true);
        }
        catch (Exception)
        {
            SendMedia(new { type = "lime-notice", message = "Can't read or save studio.json. Check your LIME settings folder." });
            if (data == null) DeliverStudioRequest();
        }
        finally { _libraryLock.Release(); }
    }

    private void ExportStudioText(string text, bool markdown)
    {
        if (text.Length is 0 or > 2_000_000) return;
        using var dialog = new SaveFileDialog
        {
            Title = "Save a local copy", FileName = markdown ? "conversation.md" : "code.txt",
            Filter = markdown ? "Markdown|*.md" : "Text|*.txt", OverwritePrompt = true
        };
        if (dialog.ShowDialog(ChatDialogOwner) != DialogResult.OK) return;
        try { File.WriteAllText(dialog.FileName, text, Encoding.UTF8); }
        catch (Exception ex) { MessageBox.Show(ChatDialogOwner, ex.Message, "Save failed"); }
    }

    private async Task DictateAsync(string session)
    {
        if (_listening) return;
        _listening = true;
        try
        {
            if (MessageBox.Show(ChatDialogOwner,"Listen once with Windows offline speech recognition? The transcript goes into your draft for review.",
                "Local dictation", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            const string script = """
                $ErrorActionPreference='Stop'
                [Console]::OutputEncoding=[Text.Encoding]::UTF8
                Add-Type -AssemblyName System.Speech
                $engine=New-Object System.Speech.Recognition.SpeechRecognitionEngine
                try {
                    $engine.LoadGrammar((New-Object System.Speech.Recognition.DictationGrammar))
                    $engine.SetInputToDefaultAudioDevice()
                    $result=$engine.Recognize([TimeSpan]::FromSeconds(8))
                    if ($result) { [Console]::Write($result.Text) }
                } finally { $engine.Dispose() }
                """;
            using var process = new System.Diagnostics.Process();
            process.StartInfo = new(Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe"))
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8, ArgumentList = { "-NoProfile","-NonInteractive","-Command",script }
            };
            process.Start();
            SendMedia(new { type = "lime-notice", message = "Listening on this PC…" });
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try
            {
                var transcript = await process.StandardOutput.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                if (string.IsNullOrWhiteSpace(transcript)) throw new InvalidOperationException();
                SendMedia(new { type = "lime-dictation", session, text = transcript });
            }
            finally { if (!process.HasExited) process.Kill(); }
        }
        catch (Exception)
        {
            SendMedia(new { type = "lime-notice", message = "No speech detected. Check the microphone and installed Windows speech language." });
        }
        finally { _listening = false; }
    }
}
