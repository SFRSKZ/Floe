using System.IO;
using Floe.App.Services;
using Floe.App.Services.Voice;

namespace Floe.App.Windows;

public partial class SettingsWindow
{
    private void BuildVoiceControls()
    {
        VoiceToggle.IsChecked = VoiceSettings.Current.On;
        VoiceToggle.Checked += (_, _) => { VoiceSettings.SetOn(true); ShowVoiceStatus(); };
        VoiceToggle.Unchecked += (_, _) => { VoiceSettings.SetOn(false); ShowVoiceStatus(); };
        ShowVoiceStatus();
    }

    private void ShowVoiceStatus()
    {
        var voice = VoiceSettings.Current;
        VoiceStatus.Text = File.Exists(voice.ModelPath)
            ? string.Format(Loc.T("Kısayol: {0}. Bitince kendisi anlar; hemen bitirmek için kısayola yeniden basın."), voice.Hotkey)
            : string.Format(Loc.T("Ses modeli bulunamadı: {0}"), voice.ModelPath);
    }
}
