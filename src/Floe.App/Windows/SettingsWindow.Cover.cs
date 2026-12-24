using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Floe.App.Effects.Cover;
using Floe.App.Services;

namespace Floe.App.Windows;

/// <summary>The "Albüm kapağı" row of the settings, put in under the song intro's.</summary>
public partial class SettingsWindow
{
    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        BuildCoverRow();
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
