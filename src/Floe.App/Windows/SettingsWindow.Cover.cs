using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Floe.App.Effects.Cover;
using Floe.App.Services;

namespace Floe.App.Windows;

/// <summary>The "Albüm kapağı" row of the settings, put in under the song intro's, and the intros drawn by SongIntro.hlsl.</summary>
public partial class SettingsWindow
{
    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        BuildSongIntros();
        BuildCoverRow();
    }

    private void BuildSongIntros()
    {
        if (FindName("IntroRow") is not Panel row) return;
        foreach (var (intro, label, tip) in new[]
        {
            (NowPlayingIntro.Beam, "Işık huzmesi", "Yukarıdan inen ışık camı aralar ve kapağı dock'un içine yansıtır"),
            (NowPlayingIntro.Edge, "Kenar akımı", "İki ışık dock'un kenarını dolanıp buluşur, cam kıvılcımla oradan açılır"),
            (NowPlayingIntro.Record, "Yuvarlanan plak", "Cam bir plak dock'un üstünde yuvarlanarak gelir ve kartın içine gömülür"),
        })
        {
            var choice = new RadioButton
            {
                GroupName = "NowPlayingIntro",
                Style = (Style)FindResource("ModeToggle"),
                Content = label,
                ToolTip = tip,
                IsChecked = GlassSettings.Intro == intro,
            };
            choice.Checked += (_, _) => GlassSettings.SetIntro(intro);
            row.Children.Add(choice);
        }
    }

    private void BuildCoverRow()
    {
        if (FindName("IntroRow") is not FrameworkElement { Parent: Panel page } intro) return;

        var choices = new WrapPanel();
        foreach (var (style, label, tip) in new[]
        {
            (CoverStyle.Classic, "Klasik", "Kapak yazının arkasına yayılır, kenarlarda camın içinde erir"),
            (CoverStyle.Crystal, "Kristal blok", "Kapak kalın bir cam bloğun içinde durur, içinden geçen ışık kapağın renkleriyle karta dökülür; yeni şarkıda blok döner"),
            (CoverStyle.Record, "Işık plağı", "Kapak cam bir plağın etiketidir, yivler ışığı renklerine ayırır; yeni şarkıda plak hızlanıp bulanır"),
        })
        {
            var choice = new RadioButton
            {
                GroupName = "CoverStyle",
                Style = (Style)FindResource("ModeToggle"),
                Content = label,
                ToolTip = tip,
                IsChecked = GlassSettings.Cover == style,
            };
            choice.Checked += (_, _) => GlassSettings.SetCover(style);
            choices.Children.Add(choice);
        }

        var row = new StackPanel();
        row.Children.Add(new TextBlock
        {
            Text = "Albüm kapağı",
            Foreground = new SolidColorBrush(Color.FromArgb(0x8A, 0xFF, 0xFF, 0xFF)),
            FontSize = 11.5,
            Margin = new Thickness(2, 12, 0, 6),
        });
        row.Children.Add(choices);
        page.Children.Insert(page.Children.IndexOf(intro) + 1, row);

        // the cyber themes show the cover on a plate of their own
        void Follow() => row.Visibility = GlassSettings.Cyber ? Visibility.Collapsed : Visibility.Visible;
        Follow();
        GlassSettings.Changed += Follow;
        Closed += (_, _) => GlassSettings.Changed -= Follow;
    }
}
