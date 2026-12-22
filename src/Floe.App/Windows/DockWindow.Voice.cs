using System.IO;
using Floe.App.Services;
using Floe.App.Services.Voice;
using Floe.Core.Interop;

namespace Floe.App.Windows;

// Voice commands: the shortcut opens the microphone, the sentence is read on this PC and the setting it names is changed.
// A card over the dock (the AI messages' own) says what is going on. The shortcut again ends the sentence early.
public partial class DockWindow
{
    private const int HotkeyIdVoice = 2;
    private AiMessageCard? _voiceCard;
    private VoiceReader? _voiceReader;
    private VoiceRecorder? _voiceRecorder;
    private Action? _voiceUndo;
    private bool _voiceBusy;

    private void WatchVoice()
    {
        if (!ReserveScreenSpace) return; // a preview render is not a running dock
        VoiceSettings.Load();
        ApplyVoice();
        VoiceSettings.Changed += ApplyVoice;
        Closed += (_, _) =>
        {
            VoiceSettings.Changed -= ApplyVoice;
            DesktopController.UnregisterHotKey(_hwnd, HotkeyIdVoice);
            _voiceRecorder?.Stop();
            _voiceReader?.Dispose();
            _voiceCard?.Close();
        };
    }

    private void ApplyVoice()
    {
        DesktopController.UnregisterHotKey(_hwnd, HotkeyIdVoice);
        if (!VoiceSettings.Current.On) return;
        const uint noRepeat = 0x4000;
        if (!VoiceSettings.TryParseHotkey(VoiceSettings.Current.Hotkey, out var modifiers, out var key)
            || !DesktopController.RegisterHotKey(_hwnd, HotkeyIdVoice, modifiers | noRepeat, key))
        {
            Log($"voice: the shortcut {VoiceSettings.Current.Hotkey} is not free");
            // shown once the dock stands, so the card has something to stand on
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                () => SayVoice(Loc.T("Kısayol alınamadı"), string.Format(Loc.T("{0} başka bir programda; voice.json'da değiştirilebilir."), VoiceSettings.Current.Hotkey), 7));
        }
    }

    private async void OnVoiceHotkey()
    {
        if (_voiceRecorder is { } listening)
        {
            listening.Stop();
            return;
        }

        if (_voiceBusy) return;
        _voiceBusy = true;
        try
        {
            await HearCommand();
        }
        catch (Exception ex)
        {
            Log($"voice: {ex}");
            SayVoice(Loc.T("Sesli komut çalışmadı"), ex.Message, 6);
        }
        finally
        {
            _voiceRecorder = null;
            _voiceBusy = false;
        }
    }

    private async Task HearCommand()
    {
        var model = VoiceSettings.Current.ModelPath;
        if (!File.Exists(model))
        {
            SayVoice(Loc.T("Ses modeli bulunamadı"), model, 7);
            return;
        }

        _voiceReader ??= new VoiceReader();
        var warm = _voiceReader.WarmAsync(model);
        _voiceRecorder = new VoiceRecorder();
        SayVoice(Loc.T("Dinliyorum…"), Loc.T("Örnek: “yağmuru aç”, “dock'u sola al”, “geri al”"), 12);
        float[]? sound;
        try
        {
            sound = await _voiceRecorder.RecordAsync();
        }
        catch (InvalidOperationException ex)
        {
            Log($"voice: {ex.Message}");
            SayVoice(Loc.T("Mikrofon açılamadı"), Loc.T("Windows'un varsayılan mikrofonuna bakın."), 6);
            _ = warm.ContinueWith(t => t.Exception, TaskScheduler.Default);
            return;
        }

        _voiceRecorder = null;
        if (sound is null)
        {
            SayVoice(Loc.T("Ses duymadım"), "", 2.5);
            await warm;
            return;
        }

        SayVoice(Loc.T("Anlıyorum…"), "", 20);
        await warm;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var text = await _voiceReader.ReadAsync(model, sound);
        Log($"voice: {sound.Length / (double)VoiceRecorder.Rate:F1}s of sound read in {clock.ElapsedMilliseconds}ms");
        ObeyVoice(text);
    }

    private void ObeyVoice(string text)
    {
        var undo = _voiceUndo;
        var settings = VoiceCatalog.Build().ToList();
        settings.Add(new VoiceSetting(Loc.T("Geri alındı"), "geri al") { Run = () => { _voiceUndo = null; undo?.Invoke(); } });
        settings.Add(new VoiceSetting(Loc.T("Ayarlar"), "ayarları aç", "ayarları göster") { Run = () => OpenSettings() });

        var quote = text.Length > 0 ? $"“{text}”" : "";
        var match = VoiceGrammar.Find(text, settings);
        if (match is null)
        {
            SayVoice(Loc.T("Anlamadım"), quote, 4.5);
            return;
        }

        if (match.Setting is not { } setting || match.Apply is null)
        {
            SayVoice(Loc.T("Hangisi?"), $"{match.Text}\n{quote}", 6);
            return;
        }

        if (setting.Label == Loc.T("Geri alındı") && undo is null)
        {
            SayVoice(Loc.T("Geri alacak bir şey yok"), quote, 3.5);
            return;
        }

        // an open settings window would go on showing the old value, and a click on it would do nothing
        _settings?.Close();
        var back = setting.Snapshot?.Invoke();
        match.Apply();
        if (back is not null) _voiceUndo = back;
        var said = match.Text.Length > 0 ? match.Text : $"{setting.Label}: %{setting.Level!():0}";
        SayVoice(said, quote, 3.5);
    }

    private void SayVoice(string title, string body, double seconds)
    {
        _voiceCard ??= new AiMessageCard(AiCardAnchor);
        _voiceCard.Say(new AiMessage(Loc.T("Sesli komut"), title, body, null) { Heading = Loc.T("FLOE") }, seconds);
    }
}
