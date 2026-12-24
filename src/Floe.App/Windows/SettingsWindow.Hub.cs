using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Floe.App.Services;
using Floe.Core.Models;
using Floe.Core.Services;

namespace Floe.App.Windows;

/// <summary>
/// The settings as pictures, three deep: the topics, the settings of one topic, the choices of one setting. The controls
/// themselves are the pages' own: <see cref="WalkPage"/> finds each one, puts it away and remembers how to read and set it,
/// so a setting added to a page gets a tile in its topic, is found by the search and goes into the scenes without another
/// line here. <see cref="Topics"/> only says which settings stand together and in what order.
/// </summary>
public partial class SettingsWindow
{
    private const double WideWidth = 900, WideHeight = 560, SmallWidth = 408;

    private enum HubKind
    {
        Toggle,
        Slider,
        Choice,
    }

    private sealed class HubOption
    {
        public required string Key { get; init; }
        public required Func<string> Label { get; init; }
        public required Func<bool> On { get; init; }
        public required Action Pick { get; init; }
        public FrameworkElement? Source { get; init; }
        public Brush? Picture { get; init; }
    }

    private sealed class HubItem
    {
        public required string Id { get; init; }
        public required HubKind Kind { get; init; }
        public required RadioButton Tab { get; set; }
        public required Func<string> Name { get; init; }
        /// <summary>The element whose visibility the profile and the other settings drive.</summary>
        public required FrameworkElement Control { get; init; }
        public required Func<string> Get { get; init; }
        public required Action<string> Set { get; init; }
        /// <summary>The value in words, for the tiles and the change list.</summary>
        public required Func<string, string> Show { get; init; }
        public List<HubOption> Options { get; init; } = new();
        /// <summary>Keeps the page's own control out of sight; where it stands tells which switches it hangs on.</summary>
        public Border Frame { get; } = new() { Visibility = Visibility.Collapsed };
        public StackPanel? Page { get; set; }
        public StackPanel? Gallery { get; set; }
        /// <summary>The page's small print under this setting.</summary>
        public List<TextBlock> Notes { get; } = new();
    }

    // the looks shown as pictures on a page of their own; the switch that has to be on for the pick to show
    private Dictionary<string, CheckBox?> Galleries => new()
    {
        ["VisualizerLook"] = VisualizerToggle, ["DockLight"] = null, ["Prismatic"] = null, ["DesktopScene"] = StrandWallpaperToggle,
    };

    // other words people use for a setting
    private static readonly Dictionary<string, string> HubWords = new()
    {
        ["Theme"] = "cyberpunk profil", ["Surface"] = "cam zemin plaka", ["Rim"] = "çerçeve metal", ["FrostSlider"] = "blur bulanık",
        ["DockLight"] = "lamba neon", ["EdgeSmoke"] = "sis gölge dünya", ["RainSlider"] = "damla su", ["VisualizerToggle"] = "spektrum visualizer",
        ["VisualizerLook"] = "visualizer", ["IdleShow"] = "sessiz", ["KeysToggle"] = "openrgb tuş", ["StrandWallpaperToggle"] = "duvar kağıdı wallpaper",
        ["DesktopScene"] = "duvar kağıdı", ["DockEdge"] = "konum yer taşı", ["TaskbarLayout"] = "taskbar", ["DockScaleSlider"] = "büyüklük",
        ["AutoHideToggle"] = "sakla", ["HideOnFullscreenToggle"] = "film oyun fullscreen", ["HideWindowsTaskbarToggle"] = "taskbar",
        ["AiMessagesToggle"] = "bildirim", ["DerezzToggle"] = "uyku", ["Performance"] = "fps hız", ["VoiceToggle"] = "mikrofon ses", ["CyberActive"] = "ikon",
    };

    // a scene is how the dock looks and behaves: not which profile runs, the language or the microphone
    private static readonly HashSet<string> NotInScenes = new() { "Theme", "Language", "VoiceToggle" };

    // what each setting stood at when the panel first opened in this run of the dock
    private static Dictionary<string, string>? _hubFirst;

    private readonly List<HubItem> _hub = new();
    private readonly List<HubTopic> _topics = new();
    private readonly List<Action> _tileRefresh = new(), _homeRefresh = new(), _hitRefresh = new();
    private readonly RadioButton _tabScenes = new() { GroupName = "Tabs" }, _tabSleep = new() { GroupName = "Tabs" };
    private StackPanel? _walked;
    private HubItem? _lastItem;
    private readonly StackPanel _ownColours = new() { Visibility = Visibility.Collapsed };
    private readonly StackPanel _homeChanges = new();
    private HubSettings _hubState = new();
    private HubItem? _openGallery;
    private object? _shownPlace;
    private Dictionary<string, string>? _toastBack;
    private DispatcherTimer? _toastTimer;
    private bool _hubQueued, _homeEdit, _homeNaming, _hubSaves;

    private static SolidColorBrush Ink(byte alpha)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, 0xFF, 0xFF, 0xFF));
        brush.Freeze();
        return brush;
    }

    /// <summary>One picture on the first page: the settings that belong together, in parts with a heading when there are several.</summary>
    private sealed record HubTopic(RadioButton Tab, string Picture, Func<string> Name, string Note, StackPanel[] Pages, (string Head, string[] Ids)[] Parts)
    {
        public StackPanel Tiles { get; } = new() { Visibility = Visibility.Collapsed };
        public List<(TextBlock? Head, UniformGrid Grid, List<(HubItem Item, FrameworkElement Tile)> Tiles)> Grids { get; } = new();
    }

    private IEnumerable<HubTopic> Topics()
    {
        yield return new(_tabScenes, "TopicScenes", () => Loc.T("Sahneler"), "Bütün görünüm tek tıkla", [HomePage], []);
        yield return new(TabLook, "TopicLook", () => Loc.T(TabLook.Content as string ?? ""), Product.Cp77 ? "Tema, renkler, şekil" : "Tema, yüzey, kenar", [LookPage],
            [("", ["Theme", "Surface", "Rim", "FrostSlider", "FilmGrainToggle", "DockColorToggle"])]);
        yield return new(TabLight, "TopicLight", () => Loc.T("Işık ve hava"), "Dock ışığı, duman, yağmur", [LightPage], [("", ["DockLight", "Prismatic", "NeonTint", "EdgeSmoke", "RainSlider"])]);
        yield return new(TabIcons, "TopicIcons", () => Loc.T("İkonlar ve tıklama"), "Aktif ikon, renk, tıklama", [IconsPage, ClickPage],
        [
            ("İkonlar", ["Effect", "CyberActive", "StudioIcons", "WraithSmoke", "ColorMode", "Palette", "Bulge", "IntensitySlider"]),
            ("Tıklama", ["ClickEffectToggle", "ClickStyle", "ClickPalette", "ClickSpeedSlider", "ClickScreenToggle", "ClickPaintToggle", "ClickSoundToggle"]),
        ]);
        yield return new(TabVisualizer, "TopicMusic", () => Loc.T("Müzik"), "Görselleştirici, şarkı kartı", [VisualizerPage],
        [
            ("Görselleştirici", ["VisualizerToggle", "VisualizerLook", "HologramTint", "DustColors", "CubeSizeSlider", "IdleShow", "AutoCycleToggle", "AutoCycle"]),
            ("Şarkı kartı", ["NowPlayingIntro", "CoverStyle"]),
        ]);
        yield return new(TabKeys, "TopicKeys", () => Loc.T("Klavye"), "Tuş ışıkları, animasyon", [KeysPage], [("", ["KeysToggle", "KeysMode", "KeysAnim", "KeysIdleToggle"])]);
        yield return new(TabDesktop, "TopicDesktop", () => Loc.T("Masaüstü"), "Hareketli sahne, kamera", [DesktopPage], [("", ["StrandWallpaperToggle", "DesktopScene", "StrandAngle", "StrandMotion"])]);
        yield return new(TabDock, "TopicDock", () => Loc.T("Dock'un yeri"), "Kenar, boyut, gizleme", [DockPage],
        [
            ("Yer ve boyut", ["DockEdge", "TaskbarLayout", "DockScaleSlider"]),
            ("Gizleme", ["AutoHideToggle", "ShrinkToggle", "HideOnFullscreenToggle", "HideWindowsTaskbarToggle"]),
        ]);
        yield return new(_tabSleep, "TopicSleep", () => Loc.T("Uyku"), "Boşta kalınca ne olsun", [], [("", ["DerezzToggle", "DerezzStyle", "DerezzSpeedSlider", "DerezzCellSlider"])]);
        yield return new(TabGeneral, "TopicGeneral", () => Loc.T("Genel"), "Dil, performans, hava, ses", [GeneralPage], [("", ["Performance", "Language", "VoiceToggle", "AiMessagesToggle"])]);
    }

    private void BuildHub()
    {
        foreach (var (tab, page) in new[]
        {
            (TabLook, LookPage), (TabLight, LightPage), (TabIcons, IconsPage), (TabIcons, ClickPage), (TabVisualizer, VisualizerPage),
            (TabKeys, KeysPage), (TabDesktop, DesktopPage), (TabDock, DockPage), (TabGeneral, GeneralPage),
        })
        {
            _walked = page;
            _lastItem = null;
            WalkPage(page, tab);
            TidyPage(page);
        }

        // the light, the rain and the smoke belong to the glass dock
        if (Product.Cp77) TabLight.Visibility = Visibility.Collapsed;
        var hidden = (Panel)TabHome.Parent;
        hidden.Children.Add(_tabScenes);
        hidden.Children.Add(_tabSleep);
        foreach (var topic in Topics())
        {
            _topics.Add(topic);
            topic.Tab.Checked += (_, _) => OpenTab();
            BuildTopic(topic);
        }

        foreach (var item in _hub.Where(item => item.Kind == HubKind.Choice && item.Gallery is null)) BuildChoices(item);
        // the colours of one's own are picked right under the choices they belong to
        if (CustomColorPanel.Parent is Border { Parent: Panel at } colours)
        {
            at.Children.Remove(colours);
            PageStack.Children.Add(_ownColours);
            _ownColours.Children.Add(colours);
        }

        TabHome.Checked += (_, _) => OpenTab();
        TabClick.Checked += (_, _) => TabIcons.IsChecked = true;

        _hubFirst ??= Capture();
        _hubState = HubSettings.Load() ?? FirstHub();
        // a still picture of the panel leaves the files alone: only a window that really opened saves
        Loaded += (_, _) => _hubSaves = true;

        SearchBox.TextChanged += (_, _) =>
        {
            SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowHub();
        };
        AutomationProperties.SetName(SearchBox, Loc.T("Ayar ara"));
        BackButton.Click += (_, _) => GoBack();
        GrowPanelButton.Click += (_, _) => SetSmall(!HubSmall);
        ToastUndo.Click += (_, _) =>
        {
            Toast.Visibility = Visibility.Collapsed;
            if (_toastBack is { } back) ApplyValues(back);
        };

        // every control on the pages speaks up here, whichever it is
        AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler((_, _) => QueueHub()));
        AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler((_, _) => QueueHub()));
        AddHandler(RangeBase.ValueChangedEvent, new RoutedPropertyChangedEventHandler<double>((_, _) => QueueHub()));
        AuraSettings.Changed += QueueHub;
        Closed += (_, _) => AuraSettings.Changed -= QueueHub;

        LayHub();
        TabHome.IsChecked = true;
    }

    // a page keeps only what has no tile: the colour fields, the studio, the weather's box, each with its heading and note
    private static void TidyPage(Panel panel)
    {
        var parts = panel.Children.OfType<FrameworkElement>().ToList();
        static bool Stays(FrameworkElement part) => part is Border { Child: not (null or TextBlock) } border && border.Visibility == Visibility.Visible;
        for (var i = 0; i < parts.Count; i++)
        {
            if (parts[i] is StackPanel inner) TidyPage(inner);
            else if (parts[i] is Border { Child: TextBlock })
            {
                var by = (i > 0 && Stays(parts[i - 1])) || (i + 1 < parts.Count && Stays(parts[i + 1]));
                if (!by) parts[i].Visibility = Visibility.Collapsed;
            }
        }
    }

    private bool HubSmall => _hubState.Small;

    // ---- finding the settings on the pages

    private static bool IsRowTitle(UIElement element) =>
        element is TextBlock { FontSize: 11.5, Foreground: SolidColorBrush { Color: { A: 0x8A, R: 0xFF, G: 0xFF, B: 0xFF } } };

    private void WalkPage(Panel panel, RadioButton tab)
    {
        var children = panel.Children.Cast<UIElement>().ToList();
        for (var i = 0; i < children.Count; i++)
        {
            var element = children[i];
            var next = i + 1 < children.Count ? children[i + 1] as FrameworkElement : null;
            switch (element)
            {
                case Border { Child: null } gap:
                    gap.Height = 0; // the rows bring their own space
                    break;
                case CheckBox toggle:
                    AddToggle(panel, toggle, tab);
                    break;
                case TextBlock title when IsRowTitle(title) && next is WrapPanel row && row.Children.OfType<RadioButton>().Any():
                    AddChoice(panel, title, row, tab);
                    i++;
                    break;
                case TextBlock title when IsRowTitle(title) && next is Grid grid && grid.Children.OfType<Slider>().Count() == 1:
                    AddSlider(panel, title, grid, tab);
                    i++;
                    break;
                case TextBlock title when IsRowTitle(title) && next is not null && (next == PaletteList || next == KeysAnimList):
                    AddCards(panel, title, next, tab);
                    i++;
                    break;
                case WrapPanel row when row.Children.OfType<RadioButton>().Any() && row.Children.OfType<RadioButton>().First().GroupName == "ClickStyle":
                    // built in code right under its switch, without a title
                    var name = new TextBlock { Text = Loc.T("Tıklama stili") };
                    panel.Children.Insert(panel.Children.IndexOf(row), name);
                    AddChoice(panel, name, row, tab);
                    break;
                case StackPanel { Orientation: Orientation.Vertical } inner when inner != StudioHost && inner != CustomColorPanel && inner != PluginOptions:
                    inner.Margin = new Thickness(0);
                    WalkPage(inner, tab);
                    break;
                default:
                    if (element is TextBlock { FontSize: 11 } small && _lastItem is not null)
                    {
                        panel.Children.Remove(small);
                        small.Margin = new Thickness(2, 2, 0, 4);
                        _lastItem.Notes.Add(small);
                        break;
                    }

                    _lastItem = null;
                    if (element is TextBlock heading && IsRowTitle(heading))
                    {
                        heading.Foreground = Ink(0xB3);
                        heading.FontSize = 12.5;
                        heading.FontWeight = FontWeights.SemiBold;
                        heading.Margin = new Thickness(0, 14, 0, 2);
                    }

                    var index = panel.Children.IndexOf(element);
                    panel.Children.RemoveAt(index);
                    var loose = new Border { Child = element, Margin = new Thickness(0, 0, 0, element is TextBlock { FontSize: 11 } ? 8 : 0) };
                    panel.Children.Insert(index, loose);
                    break;
            }
        }
    }

    private void AddToggle(Panel panel, CheckBox toggle, RadioButton tab)
    {
        var item = new HubItem
        {
            Id = toggle.Name, Kind = HubKind.Toggle, Tab = tab, Control = toggle,
            Name = () => toggle.Content as string ?? "",
            Get = () => toggle.IsChecked == true ? "1" : "0",
            Set = value => toggle.IsChecked = value == "1",
            Show = value => OnOff(value == "1"),
        };
        var title = new TextBlock();
        title.SetBinding(TextBlock.TextProperty, new Binding(nameof(CheckBox.Content)) { Source = toggle, Mode = BindingMode.OneWay });
        var index = panel.Children.IndexOf(toggle);
        panel.Children.RemoveAt(index);
        PutRow(panel, index, item, title, toggle);
    }

    private void AddSlider(Panel panel, TextBlock title, Grid grid, RadioButton tab)
    {
        var slider = grid.Children.OfType<Slider>().First();
        var value = grid.Children.OfType<TextBlock>().FirstOrDefault();
        HubItem? item = null;
        item = new HubItem
        {
            Id = slider.Name, Kind = HubKind.Slider, Tab = tab, Control = grid,
            Name = () => title.Text,
            Get = () => slider.Value.ToString("0.###", CultureInfo.InvariantCulture),
            Set = text =>
            {
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var to)) slider.Value = to;
            },
            Show = text => text == item!.Get() && value is not null ? Loc.T(value.Text) : SliderWords(slider, text),
        };
        var index = panel.Children.IndexOf(title);
        panel.Children.Remove(title);
        panel.Children.Remove(grid);
        PutRow(panel, index, item, title, grid);
    }

    // a slider's old value, written the way its own label would
    private string SliderWords(Slider slider, string text)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) return text;
        if (slider == RainSlider) return value <= 0 ? Loc.T("kapalı") : $"{value * 100:0}%";
        if (slider == DockScaleSlider) return $"{value * 100:0}%";
        if (slider == DerezzCellSlider || slider == CubeSizeSlider) return $"{value:0} px";
        if (slider == ClickSpeedSlider || slider == DerezzSpeedSlider) return value.ToString("0.0") + "x";
        return value.ToString("0.##");
    }

    // the words "Açık" and "Kapalı" are the weather's in the dictionary (clear, overcast), so a switch says its own
    private static string OnOff(bool on) => Loc.English ? (on ? "On" : "Off") : on ? "Açık" : "Kapalı";

    private static string OptionWords(RadioButton option) => option.Content switch
    {
        string text => text,
        Panel panel => panel.Children.OfType<TextBlock>().FirstOrDefault()?.Text ?? "",
        TextBlock text => text.Text,
        _ => "",
    };

    private void AddChoice(Panel panel, TextBlock title, WrapPanel row, RadioButton tab)
    {
        var buttons = row.Children.OfType<RadioButton>().ToList();
        var id = buttons[0].GroupName;
        var gallery = Galleries.ContainsKey(id);
        var options = buttons.Select((button, k) => new HubOption
        {
            Key = button.Name.Length > 0 ? button.Name : "#" + k,
            Label = () => OptionWords(button), On = () => button.IsChecked == true, Pick = () => button.IsChecked = true,
            Source = button, Picture = Picture(button.Name.Length > 0 ? button.Name : id + k),
        }).ToList();
        var item = ChoiceItem(id, title, tab, row, options);

        var index = panel.Children.IndexOf(title);
        panel.Children.Remove(title);
        panel.Children.Remove(row);
        if (gallery) BuildGallery(item, row, buttons);
        PutRow(panel, index, item, title, row);
    }

    private static HubItem ChoiceItem(string id, TextBlock title, RadioButton tab, FrameworkElement control, List<HubOption> options) => new()
    {
        Id = id, Kind = HubKind.Choice, Tab = tab, Control = control, Options = options,
        Name = () => title.Text,
        Get = () => options.FirstOrDefault(option => option.On())?.Key ?? "",
        Set = key => options.FirstOrDefault(option => option.Key == key)?.Pick(),
        Show = key => options.FirstOrDefault(option => option.Key == key)?.Label() ?? "",
    };

    // the palettes and the keyboard pictures are cards built in code, not radio buttons
    private void AddCards(Panel panel, TextBlock title, FrameworkElement cards, RadioButton tab)
    {
        List<HubOption> options;
        string id;
        if (cards == PaletteList)
        {
            id = "Palette";
            options = AuraSettings.Palettes.Select((palette, k) => new HubOption
            {
                Key = palette.Name, Label = () => palette.Name, Picture = PalettePicture(palette), On = () => AuraSettings.PaletteIndex == k, Pick = () => AuraSettings.SetPalette(k),
            }).ToList();
        }
        else
        {
            id = "KeysAnim";
            options = _keysCards.Select((card, k) => new HubOption
            {
                Key = card.Anim.Length > 0 ? card.Anim : "all", Picture = Picture("KeysAnim" + (card.Anim.Length > 0 ? card.Anim : "all")), Label = () => Loc.T(KeysAnimLabels[k]),
                On = () => string.Equals(_keys.Anim, card.Anim, StringComparison.OrdinalIgnoreCase),
                Pick = () =>
                {
                    SaveKeys(_keys with { Anim = card.Anim });
                    QueueHub();
                },
            }).ToList();
            foreach (var card in _keysCards) card.Row.MouseLeftButtonUp += (_, _) => QueueHub();
        }

        var item = ChoiceItem(id, title, tab, cards, options);
        var index = panel.Children.IndexOf(title);
        panel.Children.Remove(title);
        panel.Children.Remove(cards);
        PutRow(panel, index, item, title, cards);
    }

    /// <summary>Puts the page's own control away in its place; the tile speaks for it.</summary>
    private void PutRow(Panel panel, int index, HubItem item, TextBlock title, FrameworkElement control)
    {
        var inner = new StackPanel();
        inner.Children.Add(title);
        inner.Children.Add(control);
        item.Frame.Child = inner;
        item.Page = _walked;
        if (item.Id.StartsWith("Derezz", StringComparison.Ordinal)) item.Tab = _tabSleep;
        if (item.Id == "AiMessagesToggle") item.Tab = TabGeneral;
        panel.Children.Insert(index, item.Frame);
        _hub.Add(item);
        _lastItem = item;
    }

    // ---- the picture pages

    private static readonly Dictionary<string, Brush?> LookPictures = new();

    /// <summary>The look's own frame, drawn by Floe itself (Assets/SettingsThumbs, by the button's name); null when it has none.</summary>
    private static Brush? LookPicture(string name)
    {
        if (LookPictures.TryGetValue(name, out var known)) return known;
        Brush? brush = null;
        try
        {
            var picture = new BitmapImage(new Uri($"pack://application:,,,/Assets/SettingsThumbs/{name}.jpg"));
            picture.Freeze();
            brush = new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
            brush.Freeze();
        }
        catch (System.IO.IOException)
        {
            // off, the plugins and the newest looks have no picture: the card stays dark
        }

        return LookPictures[name] = brush;
    }

    // the cyber docks look different, so a picture of their own comes first
    private static Brush? Picture(string name) => (Product.Br ? LookPicture(name + "-br") : null) ?? (Product.Cp77 ? LookPicture(name + "-cp") : null) ?? LookPicture(name);

    private static Brush PalettePicture(AuraPalette palette)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0.2), EndPoint = new Point(1, 0.8) };
        var colors = palette.Colors;
        for (var i = 0; i < colors.Length; i++) brush.GradientStops.Add(new GradientStop(colors[i], colors.Length == 1 ? 0 : i / (double)(colors.Length - 1)));
        brush.Freeze();
        return brush;
    }

    private static string Family(string look) =>
        look.StartsWith("VisualizerLookCyberBr", StringComparison.Ordinal) || look == nameof(VisualizerLookCyberAirlock) ? "Blade Runner"
        : look.StartsWith("VisualizerLookCyber", StringComparison.Ordinal) ? "CP77"
        : "Cam";

    private void BuildGallery(HubItem item, WrapPanel row, List<RadioButton> buttons)
    {
        var page = new StackPanel { Visibility = Visibility.Collapsed };
        row.Children.Clear();
        var families = item.Id == "VisualizerLook" ? new[] { "Cam", "CP77", "Blade Runner" } : new[] { "" };
        var parts = new List<(string Family, TextBlock? Head, UniformGrid Cards)>();
        var filter = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        if (families.Length > 1) page.Children.Add(filter);
        foreach (var family in families)
        {
            TextBlock? head = null;
            if (families.Length > 1)
            {
                head = new TextBlock { Text = family, Foreground = Ink(0xB3), FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 6) };
                page.Children.Add(head);
            }

            var cards = new UniformGrid { Margin = new Thickness(0, 0, -10, 4) };
            foreach (var button in buttons.Where(button => family.Length == 0 || Family(button.Name) == family))
            {
                button.Style = (Style)FindResource("LookCard");
                button.Tag = LookPicture(button.Name);
                cards.Children.Add(button);
            }

            page.Children.Add(cards);
            parts.Add((family, head, cards));
        }

        void Show(string only)
        {
            foreach (var (family, head, cards) in parts)
            {
                var any = cards.Children.OfType<RadioButton>().Any(card => card.Visibility == Visibility.Visible);
                cards.Visibility = any && (only.Length == 0 || only == family) ? Visibility.Visible : Visibility.Collapsed;
                if (head is not null) head.Visibility = cards.Visibility;
            }
        }

        if (families.Length > 1)
        {
            foreach (var family in families.Prepend(""))
            {
                if (family.Length > 0 && !buttons.Any(button => button.Visibility == Visibility.Visible && Family(button.Name) == family)) continue;
                var chip = new RadioButton { GroupName = "HubFamily", Style = (Style)FindResource("ModeToggle"), Content = family.Length == 0 ? Loc.T("Hepsi") : family, IsChecked = family.Length == 0 };
                chip.Checked += (_, _) => Show(family);
                filter.Children.Add(chip);
            }
        }

        item.Gallery = page;
        // the bar's shape hides the looks that do not fit it, so the headings are looked at again on every visit
        page.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true) Show(filter.Children.OfType<RadioButton>().FirstOrDefault(chip => chip.IsChecked == true) is { } on && filter.Children.IndexOf(on) > 0 ? (string)on.Content : "");
        };
        PageStack.Children.Add(page);
    }

    /// <summary>The choices of a setting as pictures on a page of their own.</summary>
    private void BuildChoices(HubItem item)
    {
        var page = new StackPanel { Visibility = Visibility.Collapsed };
        var cards = new UniformGrid { Margin = new Thickness(0, 0, -10, 4) };
        foreach (var option in item.Options) cards.Children.Add(OptionCard(item, option, "HubPick", false, _tileRefresh));
        page.Children.Add(cards);
        item.Gallery = page;
        PageStack.Children.Add(page);
    }

    private RadioButton OptionCard(HubItem item, HubOption option, string group, bool named, List<Action> refresh)
    {
        var words = new StackPanel();
        var label = new TextBlock { Text = option.Label(), TextTrimming = TextTrimming.CharacterEllipsis };
        words.Children.Add(label);
        if (named) words.Children.Add(new TextBlock { Text = item.Name(), Foreground = Ink(0x99), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
        var card = new RadioButton { GroupName = group + item.Id, Style = (Style)FindResource("LookCard"), Tag = option.Picture, Content = words, IsChecked = option.On(), ToolTip = option.Source?.ToolTip };
        card.Checked += (_, _) =>
        {
            if (option.On()) return;
            option.Pick();
            if (!named) return;
            if (Galleries.GetValueOrDefault(item.Id) is { } owner) owner.IsChecked = true;
            if (item.Id == "Prismatic") DockLightPrismatic.IsChecked = true;
        };
        refresh.Add(() =>
        {
            label.Text = option.Label();
            AutomationProperties.SetName(card, named ? option.Label() + ", " + item.Name() : option.Label());
            card.Visibility = OptionOffered(option) ? Visibility.Visible : Visibility.Collapsed;
            card.IsEnabled = option.Source?.IsEnabled != false;
            card.IsChecked = option.On();
        });
        return card;
    }

    private void BuildTopic(HubTopic topic)
    {
        PageStack.Children.Insert(PageStack.Children.IndexOf(HomePage), topic.Tiles);
        if (topic.Tab == _tabScenes) return;
        var named = topic.Parts.SelectMany(part => part.Ids).ToHashSet();
        for (var i = 0; i < topic.Parts.Length; i++)
        {
            var (head, ids) = topic.Parts[i];
            var items = ids.Select(id => _hub.FirstOrDefault(item => item.Id == id)).OfType<HubItem>().ToList();
            // a setting nobody named here still gets its tile, at the end of its page's topic
            if (i == topic.Parts.Length - 1) items.AddRange(_hub.Where(item => item.Tab == topic.Tab && !named.Contains(item.Id)));
            TextBlock? title = null;
            if (head.Length > 0)
            {
                title = new TextBlock { Text = Loc.T(head), Foreground = Ink(0xB3), FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(1, i == 0 ? 0 : 6, 0, 7) };
                topic.Tiles.Children.Add(title);
            }

            var grid = new UniformGrid { Margin = new Thickness(0, 0, -10, 0) };
            var tiles = new List<(HubItem, FrameworkElement)>();
            foreach (var item in items)
            {
                item.Tab = topic.Tab;
                var tile = SettingTile(item, _tileRefresh);
                grid.Children.Add(tile);
                tiles.Add((item, tile));
            }

            topic.Tiles.Children.Add(grid);
            topic.Grids.Add((title, grid, tiles));
        }
    }

    // ---- the tiles

    private const double TileArt = 92, TopicArt = 168;

    private static CornerRadius Round(double by) => new(Product.Cp77 ? 0 : by);

    private Grid TileFace(double art, Border picture, UIElement foot)
    {
        var face = new Grid();
        face.RowDefinitions.Add(new RowDefinition { Height = new GridLength(art) });
        face.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var top = Product.Cp77 ? new CornerRadius(0) : new CornerRadius(8, 8, 0, 0);
        picture.CornerRadius = top;
        face.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(0x0B, 0x0E, 0x14)), CornerRadius = top });
        face.Children.Add(picture);
        var words = new Border { Child = foot, Padding = new Thickness(11, 7, 9, 8), Height = 52 };
        Grid.SetRow(words, 1);
        face.Children.Add(words);
        return face;
    }

    private Button TileButton(UIElement face) => new()
    {
        Style = (Style)FindResource("HubButton"), Content = face, Padding = new Thickness(0), Margin = new Thickness(0, 0, 10, 10),
        HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, Background = Ink(0x14),
    };

    private static TextBlock TileName(string text) => new() { Text = text, Foreground = Ink(0xF2), FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };

    private static TextBlock TileNote(string text) => new() { Text = text, Foreground = Ink(0xA6), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) };

    private FrameworkElement TopicTile(HubTopic topic)
    {
        var words = new StackPanel();
        words.Children.Add(TileName(topic.Name()));
        words.Children.Add(TileNote(Loc.T(topic.Note)));
        var tile = TileButton(TileFace(HubSmall ? 104 : TopicArt, new Border { Background = Picture(topic.Picture) }, words));
        AutomationProperties.SetName(tile, topic.Name());
        tile.Click += (_, _) => topic.Tab.IsChecked = true;
        return tile;
    }

    /// <summary>A setting as a picture of what it stands at: a click flips a switch or opens the choices, a slider sits on the tile itself.</summary>
    private FrameworkElement SettingTile(HubItem item, List<Action> refresh)
    {
        var picture = new Border();
        var name = TileName(item.Name());
        var value = TileNote("");
        if (item.Kind == HubKind.Slider)
        {
            var slider = ((Grid)item.Control).Children.OfType<Slider>().First();
            var head = new DockPanel();
            DockPanel.SetDock(value, Dock.Right);
            value.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(value);
            head.Children.Add(name);
            var twin = new Slider
            {
                Style = (Style)FindResource("GlassSlider"), Minimum = slider.Minimum, Maximum = slider.Maximum, SmallChange = slider.SmallChange,
                LargeChange = slider.LargeChange, TickFrequency = slider.TickFrequency, IsSnapToTickEnabled = slider.IsSnapToTickEnabled,
            };
            twin.SetBinding(RangeBase.ValueProperty, new Binding(nameof(Slider.Value)) { Source = slider, Mode = BindingMode.TwoWay });
            var foot = new StackPanel();
            foot.Children.Add(head);
            foot.Children.Add(twin);
            picture.Background = Picture(item.Id);
            var plate = new Border { Background = Ink(0x14), Margin = new Thickness(0, 0, 10, 10), Child = TileFace(TileArt, picture, foot), ToolTip = Tip(item) };
            plate.SetResourceReference(Border.CornerRadiusProperty, "FloeCorner");
            refresh.Add(() =>
            {
                name.Text = item.Name();
                value.Text = item.Show(item.Get());
                AutomationProperties.SetName(twin, item.Name());
                plate.IsEnabled = item.Control.IsEnabled;
                plate.Opacity = item.Control.IsEnabled ? 1 : 0.45;
            });
            return plate;
        }

        var words = new StackPanel();
        words.Children.Add(name);
        words.Children.Add(value);
        var row = new DockPanel();
        Border? knob = null, track = null;
        if (item.Kind == HubKind.Toggle)
        {
            knob = new Border { Width = 14, Height = 14, CornerRadius = Round(7), Background = Brushes.White, Margin = new Thickness(3, 0, 3, 0) };
            track = new Border { Width = 34, Height = 20, CornerRadius = Round(10), Child = knob, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(track, Dock.Right);
            row.Children.Add(track);
        }
        else
        {
            var more = new TextBlock { Text = "›", FontSize = 18, Foreground = Ink(0x80), Margin = new Thickness(6, -4, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(more, Dock.Right);
            row.Children.Add(more);
        }

        row.Children.Add(words);
        var tile = TileButton(TileFace(TileArt, picture, row));
        tile.ToolTip = Tip(item);
        tile.Click += (_, _) =>
        {
            if (item.Kind == HubKind.Toggle) item.Set(item.Get() == "1" ? "0" : "1");
            else OpenGallery(item);
        };
        refresh.Add(() =>
        {
            name.Text = item.Name();
            value.Text = item.Show(item.Get());
            AutomationProperties.SetName(tile, name.Text + ": " + value.Text);
            tile.IsEnabled = item.Control.IsEnabled;
            tile.Opacity = item.Control.IsEnabled ? 1 : 0.45;
            if (track is null)
            {
                picture.Background = item.Options.FirstOrDefault(option => option.On())?.Picture ?? Picture(item.Id);
                return;
            }

            var on = item.Get() == "1";
            picture.Background = Picture(item.Id);
            picture.Opacity = on ? 1 : 0.38;
            knob!.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            if (on) track.SetResourceReference(Border.BackgroundProperty, "FloeAccent");
            else track.Background = Ink(0x3A);
        });
        return tile;
    }

    private static object? Tip(HubItem item) => item.Notes.Count > 0 && item.Kind != HubKind.Choice
        ? string.Join('\n', item.Notes.Select(note => note.Text))
        : item.Control.ToolTip ?? ((item.Frame.Child as Panel)?.Children[0] as FrameworkElement)?.ToolTip;

    // ---- moving about

    private void OpenTab()
    {
        _openGallery = null;
        if (SearchBox.Text.Length > 0) SearchBox.Text = ""; // shows the page itself
        else ShowHub();
    }

    private void OpenGallery(HubItem item)
    {
        _openGallery = item;
        if (SearchBox.Text.Length > 0) SearchBox.Text = "";
        else ShowHub();
    }

    /// <summary>One step back: out of the search, then the choices, then the topic. False on the first page.</summary>
    private bool GoBack()
    {
        if (SearchBox.Text.Length > 0) SearchBox.Text = "";
        else if (_openGallery is { } open)
        {
            _openGallery = null;
            // a setting found by the search was opened from there: its topic is one step up all the same
            if (open.Tab.IsChecked == true) ShowHub();
            else open.Tab.IsChecked = true;
        }
        else if (_homeEdit || _homeNaming)
        {
            _homeEdit = _homeNaming = false;
            BuildHome();
        }
        else if (TabHome.IsChecked != true) TabHome.IsChecked = true;
        else return false;
        return true;
    }

    private HubTopic? OpenTopic => _topics.FirstOrDefault(topic => topic.Tab.IsChecked == true);

    private void ShowHub()
    {
        var topic = OpenTopic;
        var query = HubSearch.Query(SearchBox.Text);
        var searching = query.Length > 0;
        var plain = !searching && _openGallery is null;
        TopicTiles.Visibility = plain && topic is null ? Visibility.Visible : Visibility.Collapsed;
        foreach (var other in _topics)
        {
            var open = plain && other == topic;
            other.Tiles.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            foreach (var page in other.Pages) page.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        }

        foreach (var item in _hub)
        {
            if (item.Gallery is { } choices) choices.Visibility = !searching && item == _openGallery ? Visibility.Visible : Visibility.Collapsed;
        }

        _ownColours.Visibility = !searching && _openGallery?.Id is "HologramTint" or "DustColors" ? Visibility.Visible : Visibility.Collapsed;
        PageNotes.Children.Clear();
        if (!searching && _openGallery is not null)
        {
            foreach (var note in _openGallery.Notes) PageNotes.Children.Add(note);
        }

        var found = ShowHits(searching ? query : null);
        SettingsTitle.Text = searching
            ? found > 0 ? string.Format(Loc.T("“{0}” için {1} sonuç"), SearchBox.Text.Trim(), found) : Loc.T("Sonuç yok")
            : _openGallery?.Name() ?? topic?.Name() ?? Loc.T("Ayarlar");
        var up = searching ? null : _openGallery is not null ? _topics.First(other => other.Tab == _openGallery.Tab).Name() : topic is not null ? Loc.T("Ayarlar") : null;
        BackButton.Visibility = up is null ? Visibility.Collapsed : Visibility.Visible;
        BackButton.Content = "‹ " + up;

        PageScroller.ScrollToTop();
        if (plain && topic is not null && topic.Tab == _tabScenes) BuildHome();
        object place = searching ? "search" : (object?)_openGallery ?? (object?)topic ?? "home";
        if (_shownPlace is not null && !place.Equals(_shownPlace) && !searching && SystemParameters.ClientAreaAnimation && IsLoaded) FadeIn(PageStack);
        _shownPlace = place;
        RefreshHub();
        if (HubSmall) RefitHeight();
    }

    private static void FadeIn(FrameworkElement page)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
        ((TranslateTransform)page.RenderTransform).BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
    }

    /// <summary>Whether the setting shows at all now: the profile has it and the switch it hangs on is on.</summary>
    private bool Offered(HubItem item)
    {
        if (item.Tab.Visibility != Visibility.Visible || item.Control.Visibility != Visibility.Visible) return false;
        for (var parent = LogicalTreeHelper.GetParent(item.Frame); parent is UIElement element && element != item.Page; parent = LogicalTreeHelper.GetParent(parent))
        {
            if (element.Visibility != Visibility.Visible) return false;
        }

        return true;
    }

    private static bool OptionOffered(HubOption option) => option.Source is null || option.Source.Visibility == Visibility.Visible;

    private static string[] OptionTerms(HubOption option) => HubSearch.Words(option.Label());

    private string[] ItemTerms(HubItem item) =>
        HubSearch.Words(item.Name() + " " + HubWords.GetValueOrDefault(item.Id, "") + " " + (item.Tab.Content as string));

    // "ışık çöl": one word may name the setting, but at least one has to name the option itself
    private static bool FitsOption(HubOption option, string[] itemTerms, string[] query)
    {
        var own = OptionTerms(option);
        return query.Any(asked => HubSearch.Hits(asked, own)) && query.All(asked => HubSearch.Hits(asked, own) || HubSearch.Hits(asked, itemTerms));
    }

    /// <summary>What the search named: the settings as their tiles, the choices as cards of their own.</summary>
    private int ShowHits(string[]? query)
    {
        SearchHits.Children.Clear();
        _hitRefresh.Clear();
        SearchHits.Visibility = query is null ? Visibility.Collapsed : Visibility.Visible;
        if (query is null) return 0;
        var items = _hub.Where(item => Offered(item) && HubSearch.Matches(query, ItemTerms(item))).ToList();
        var options = _hub.Where(item => item.Kind == HubKind.Choice && item.Tab.Visibility == Visibility.Visible && (Offered(item) || Galleries.ContainsKey(item.Id)))
            .SelectMany(item => item.Options.Where(option => OptionOffered(option) && FitsOption(option, ItemTerms(item), query)).Select(option => (Item: item, Option: option)))
            .Take(16).ToList();
        if (items.Count > 0)
        {
            var tiles = new UniformGrid { Columns = HubSmall ? 2 : 4, Margin = new Thickness(0, 0, -10, 4) };
            foreach (var item in items) tiles.Children.Add(SettingTile(item, _hitRefresh));
            SearchHits.Children.Add(tiles);
        }

        if (options.Count > 0)
        {
            var cards = new UniformGrid { Columns = HubSmall ? 2 : 4, Margin = new Thickness(0, 0, -10, 0) };
            foreach (var (item, option) in options) cards.Children.Add(OptionCard(item, option, "HubHit", true, _hitRefresh));
            SearchHits.Children.Add(cards);
        }

        return items.Count + options.Count;
    }

    // ---- the two sizes

    private void SetSmall(bool small)
    {
        if (_hubState.Small == small) return;
        _hubState.Small = small;
        SaveHub();
        LayHub();
        ShowHub();
        RefitHeight();
    }

    private void LayHub()
    {
        var small = HubSmall;
        WideSearchHost.Child = null;
        SmallSearchHost.Child = null;
        (small ? SmallSearchHost : WideSearchHost).Child = SearchField;
        WideSearchHost.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
        SmallSearchHost.Visibility = small ? Visibility.Visible : Visibility.Collapsed;
        GrowPanelButton.Content = Loc.T(small ? "Genişlet" : "Küçült");
        Hub.Margin = small ? new Thickness(16, 14, 16, 10) : new Thickness(20, 16, 20, 12);
        foreach (var item in _hub.Where(item => item.Gallery is not null))
        {
            foreach (var cards in item.Gallery!.Children.OfType<UniformGrid>()) cards.Columns = small ? 2 : 4;
        }

        foreach (var topic in _topics)
        {
            foreach (var (_, grid, _) in topic.Grids) grid.Columns = small ? 2 : 4;
        }

        TopicTiles.Children.Clear();
        TopicTiles.Columns = small ? 2 : 5;
        foreach (var topic in _topics.Where(topic => topic.Tab.Visibility == Visibility.Visible)) TopicTiles.Children.Add(TopicTile(topic));
        FitHub(IsLoaded ? GetWorkArea(this) : SystemParameters.WorkArea);
    }

    // never taller than what the screen leaves beside the dock: the page scrolls inside
    private void FitHub(Rect work)
    {
        var beside = DockSettings.Edge is DockEdge.Left or DockEdge.Right ? 40 : 150;
        var height = Math.Max(320, work.Height - beside);
        Hub.Width = HubSmall ? SmallWidth : Math.Min(WideWidth, Math.Max(620, work.Width - 60));
        Hub.Height = HubSmall ? double.NaN : Math.Min(WideHeight, height);
        PageScroller.MaxHeight = HubSmall ? Math.Min(560, height - 90) : double.PositiveInfinity;
    }

    // ---- values

    private static bool Same(HubItem item, string? value) => value is null || item.Get() == value;

    private static bool Changed(HubItem item) =>
        _hubFirst is not null && _hubFirst.TryGetValue(item.Id, out var first) && first.Length > 0 && !Same(item, first);

    private Dictionary<string, string> Capture()
    {
        var values = new Dictionary<string, string>();
        foreach (var item in _hub)
        {
            if (item.Get() is { Length: > 0 } value) values[item.Id] = value;
        }

        return values;
    }

    // the seven prisms share the dock light's setting: which one is only meant while the light is a prism
    private bool Counts(HubItem item, Dictionary<string, string> values) =>
        item.Id != "Prismatic" || values.GetValueOrDefault("DockLight", DockLightPrismatic.IsChecked == true ? nameof(DockLightPrismatic) : "") == nameof(DockLightPrismatic);

    private List<HubItem> Differing(Dictionary<string, string> values) =>
        _hub.Where(item => values.TryGetValue(item.Id, out var value) && Counts(item, values) && !Same(item, value)
            && item.Tab.Visibility == Visibility.Visible).ToList();

    private int ApplyValues(Dictionary<string, string> values)
    {
        var set = 0;
        // in the pages' order; the light comes before its prism, and picking the light may already have set that one
        foreach (var item in Differing(values))
        {
            if (Same(item, values[item.Id])) continue;
            item.Set(values[item.Id]);
            set++;
        }

        QueueHub();
        return set;
    }

    private void Revert(HubItem item)
    {
        if (_hubFirst?.GetValueOrDefault(item.Id) is not { } first) return;
        ApplyValues(new Dictionary<string, string> { [item.Id] = first });
    }

    private void ShowToast(string text, Dictionary<string, string>? back)
    {
        ToastText.Text = text;
        _toastBack = back;
        ToastUndo.Visibility = back is null ? Visibility.Collapsed : Visibility.Visible;
        Toast.Visibility = Visibility.Visible;
        if (_toastTimer is null)
        {
            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
            _toastTimer.Tick += (_, _) =>
            {
                if (Toast.IsMouseOver) return;
                _toastTimer.Stop();
                Toast.Visibility = Visibility.Collapsed;
            };
            Closed += (_, _) => _toastTimer.Stop();
        }

        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void QueueHub()
    {
        if (_hubQueued) return;
        _hubQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _hubQueued = false;
            RefreshHub();
        });
    }

    private void RefreshHub()
    {
        foreach (var refresh in _tileRefresh) refresh();
        foreach (var refresh in _hitRefresh) refresh();
        foreach (var refresh in _homeRefresh) refresh();
        foreach (var (head, _, tiles) in _topics.SelectMany(topic => topic.Grids))
        {
            foreach (var (item, tile) in tiles) tile.Visibility = Offered(item) ? Visibility.Visible : Visibility.Collapsed;
            if (head is not null) head.Visibility = tiles.Any(pair => pair.Tile.Visibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
        }

        if (_tabScenes.IsChecked == true) FillChanges();
    }

    private void SaveHub()
    {
        if (_hubSaves) _hubState.Save();
    }

    // ---- home

    /// <summary>The first run: the scenes start from the dock as it stands, so "Günlük" is always the way back to it.</summary>
    private HubSettings FirstHub()
    {
        var now = Capture();
        string[] keys = Product.Cp77
            ? ["VisualizerToggle", "VisualizerLook", "StrandWallpaperToggle", "AutoHideToggle", "HideOnFullscreenToggle", "AiMessagesToggle", "Performance"]
            : ["Surface", "DockLight", "Prismatic", "RainSlider", "VisualizerToggle", "VisualizerLook", "StrandWallpaperToggle", "DesktopScene", "AutoHideToggle", "HideOnFullscreenToggle", "AiMessagesToggle", "Performance"];
        HubScene Scene(string name, string note, params (string Id, string Value)[] own)
        {
            var values = keys.Where(now.ContainsKey).ToDictionary(key => key, key => now[key]);
            foreach (var (id, value) in own)
            {
                if (keys.Contains(id)) values[id] = value;
            }

            return new HubScene { Name = Loc.T(name), Note = note, Values = values };
        }

        var state = new HubSettings { Current = 0 };
        state.Scenes.Add(Scene("Günlük", "Şimdiki ayarların"));
        state.Scenes.Add(Scene("Film", "Dock gizli, müzik kapalı", ("VisualizerToggle", "0"), ("DockLight", nameof(DockLightOff)), ("RainSlider", "0"),
            ("AutoHideToggle", "1"), ("HideOnFullscreenToggle", "1"), ("StrandWallpaperToggle", "0"), ("AiMessagesToggle", "0")));
        state.Scenes.Add(Scene("Oyun", "Akıcılık önde, süs yok", ("VisualizerToggle", "0"), ("DockLight", nameof(DockLightOff)), ("RainSlider", "0"),
            ("Surface", nameof(SurfaceGraphite)), ("StrandWallpaperToggle", "0"), ("AutoHideToggle", "0"), ("AiMessagesToggle", "0"), ("Performance", nameof(PerformanceSmooth))));
        if (!Product.Cp77)
        {
            state.Scenes.Add(Scene("Müzik", "İyon fırtınası, neon tüp", ("VisualizerToggle", "1"), ("VisualizerLook", nameof(VisualizerLookIonStorm)), ("DockLight", nameof(DockLightNeon)),
                ("RainSlider", "0"), ("StrandWallpaperToggle", "1"), ("DesktopScene", nameof(DesktopSceneStrands)), ("AutoHideToggle", "0"), ("Performance", nameof(PerformanceQuality))));
            state.Scenes.Add(Scene("Gece", "Ateşböcekleri, kor, yağmur", ("VisualizerToggle", "1"), ("VisualizerLook", nameof(VisualizerLookFireflies)), ("DockLight", nameof(DockLightEmbers)),
                ("Surface", nameof(SurfaceMica)), ("RainSlider", "0.5"), ("StrandWallpaperToggle", "0"), ("AutoHideToggle", "0")));
        }

        return state;
    }

    private TextBlock HomeTitle(string text) => new() { Text = Loc.T(text), Foreground = Ink(0xF2), FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };

    private Button HomeButton(string text, Action click)
    {
        var button = new Button { Style = (Style)FindResource("HubButton"), Content = text, Margin = new Thickness(6, 0, 0, 0) };
        button.Click += (_, _) => click();
        return button;
    }

    private static DockPanel HomeHead(UIElement title, double top, params UIElement[] right)
    {
        var row = new DockPanel { Margin = new Thickness(0, top, 0, 8), MinHeight = 32, LastChildFill = false };
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var part in right) actions.Children.Add(part);
        DockPanel.SetDock(actions, Dock.Right);
        row.Children.Add(actions);
        row.Children.Add(title);
        return row;
    }

    private void BuildHome()
    {
        HomePage.Children.Clear();
        _homeRefresh.Clear();

        // scenes
        var actions = new List<UIElement>();
        if (_homeNaming)
        {
            var box = new TextBox { Style = (Style)FindResource("GlassTextBox"), Width = 150, MaxLength = 18 };
            AutomationProperties.SetName(box, Loc.T("Sahnenin adı"));
            void Keep()
            {
                var name = box.Text.Trim();
                if (name.Length == 0)
                {
                    box.Focus();
                    return;
                }

                _homeNaming = false;
                var values = Capture().Where(pair => !NotInScenes.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value);
                _hubState.Scenes.Add(new HubScene { Name = name, Note = "Kendi sahnen", Values = values });
                _hubState.Current = _hubState.Scenes.Count - 1;
                SaveHub();
                BuildHome();
                ShowToast(string.Format(Loc.T("{0} kaydedildi"), name), null);
            }

            box.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                Keep();
            };
            box.Loaded += (_, _) => box.Focus();
            actions.Add(box);
            actions.Add(HomeButton(Loc.T("Kaydet"), Keep));
        }
        else
        {
            var update = HomeButton("", UpdateScene);
            _homeRefresh.Add(() =>
            {
                var scene = CurrentScene;
                update.Visibility = scene is not null && Differing(scene.Values).Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (scene is null) return;
                update.Content = string.Format(Loc.T("{0}: güncelle"), scene.Name);
                update.ToolTip = Loc.T("Şu anki ayarları bu sahneye yazar");
            });
            actions.Add(update);
            actions.Add(HomeButton(Loc.T("Yeni sahne"), () =>
            {
                _homeNaming = true;
                BuildHome();
            }));
        }

        actions.Add(HomeButton(Loc.T(_homeEdit ? "Bitti" : "Düzenle"), () =>
        {
            _homeEdit = !_homeEdit;
            BuildHome();
        }));
        HomePage.Children.Add(HomeHead(new TextBlock { Text = Loc.T("Bir sahne, birçok ayarı birden değiştirir."), Foreground = Ink(0x99), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center }, 0, actions.ToArray()));
        var scenes = new UniformGrid { Columns = HubSmall ? 2 : 4, Margin = new Thickness(0, 0, -8, 0) };
        for (var i = 0; i < _hubState.Scenes.Count; i++) scenes.Children.Add(SceneCard(i));
        HomePage.Children.Add(scenes);

        (_homeChanges.Parent as Panel)?.Children.Remove(_homeChanges);
        HomePage.Children.Add(_homeChanges);
        foreach (var refresh in _homeRefresh) refresh();
        FillChanges();
        if (HubSmall) RefitHeight();
    }

    private HubScene? CurrentScene => _hubState.Current >= 0 && _hubState.Current < _hubState.Scenes.Count ? _hubState.Scenes[_hubState.Current] : null;

    private void UpdateScene()
    {
        if (CurrentScene is not { } scene) return;
        var now = Capture();
        foreach (var key in scene.Values.Keys.ToList())
        {
            if (now.TryGetValue(key, out var value)) scene.Values[key] = value;
        }

        scene.Note = "Kendi sahnen";
        SaveHub();
        BuildHome();
        ShowToast(string.Format(Loc.T("{0} güncellendi"), scene.Name), null);
    }

    // a scene wears the look it plays, else the light it lights
    private Brush? ScenePicture(HubScene scene)
    {
        if (scene.Values.GetValueOrDefault("VisualizerToggle") == "1" && LookPicture(scene.Values.GetValueOrDefault("VisualizerLook", "")) is { } look) return look;
        if (!Product.Cp77 && scene.Values.GetValueOrDefault("DockLight") is { } light && light != nameof(DockLightOff) && LookPicture(light) is { } lit) return lit;
        // a quiet scene shows what it is for: a film over the whole screen, or a dock that keeps out of a game's way
        if (scene.Values.GetValueOrDefault("AutoHideToggle") == "1") return Picture("HideOnFullscreenToggle");
        return Picture(scene.Values.GetValueOrDefault("Performance") == nameof(PerformanceSmooth) ? nameof(PerformanceSmooth) : "ThemeNone");
    }

    private FrameworkElement WithRemove(FrameworkElement face, string what, string word, Action remove)
    {
        if (!_homeEdit) return face;
        var cell = new Grid();
        cell.Children.Add(face);
        var button = new Button
        {
            Style = (Style)FindResource("HubButton"), Content = Loc.T(word), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Padding = new Thickness(7, 1, 7, 2),
            Background = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x7A)), Foreground = new SolidColorBrush(Color.FromRgb(0x2A, 0x05, 0x05)),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 13, 0),
        };
        AutomationProperties.SetName(button, Loc.T(word) + ": " + what);
        button.Click += (_, _) => remove();
        cell.Children.Add(button);
        return cell;
    }

    private Button Tile(UIElement content, Brush? picture, double height, bool foot)
    {
        var face = new Grid();
        if (picture is not null)
        {
            var corner = new CornerRadius(Product.Cp77 ? 0 : 9);
            face.Children.Add(new Border { Background = picture, CornerRadius = corner });
            var shade = foot
                ? new LinearGradientBrush(Color.FromArgb(0x20, 0x10, 0x14, 0x1C), Color.FromArgb(0xE0, 0x10, 0x14, 0x1C), 90)
                : new LinearGradientBrush(Color.FromArgb(0xF7, 0x20, 0x26, 0x32), Color.FromArgb(0x50, 0x20, 0x26, 0x32), 0);
            face.Children.Add(new Border { Background = shade, CornerRadius = corner });
        }

        face.Children.Add(new Border { Child = content, Padding = new Thickness(10, 6, 8, 7) });
        return new Button
        {
            Style = (Style)FindResource("HubButton"), Content = face, Padding = new Thickness(0), Height = height, Margin = new Thickness(0, 0, 8, 8),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, Background = Ink(0x14),
        };
    }

    private FrameworkElement SceneCard(int index)
    {
        var scene = _hubState.Scenes[index];
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        words.Children.Add(new TextBlock { Text = scene.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        var note = new TextBlock { FontSize = 11, Foreground = Ink(0xCC), TextWrapping = TextWrapping.Wrap, Height = 30, LineHeight = 14, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
        words.Children.Add(note);
        var card = Tile(words, ScenePicture(scene), 112, foot: true);
        AutomationProperties.SetName(card, scene.Name);
        card.Click += (_, _) => PlayScene(index);
        _homeRefresh.Add(() =>
        {
            var differs = Differing(scene.Values).Count > 0;
            note.Text = Loc.T(differs && index == _hubState.Current ? "Değiştirildi" : scene.Note);
            // two scenes can hold the same values; the one that was played is the one that is on
            if (!differs && index == _hubState.Current) card.SetResourceReference(BorderBrushProperty, "FloeAccent");
            else card.BorderBrush = Brushes.Transparent;
        });
        return WithRemove(card, scene.Name, "Sil", () =>
        {
            _hubState.RemoveScene(index);
            SaveHub();
            BuildHome();
        });
    }

    private void PlayScene(int index)
    {
        var scene = _hubState.Scenes[index];
        var before = Capture();
        var last = _hubState.Current;
        _hubState.Current = index;
        SaveHub();
        var set = ApplyValues(scene.Values);
        ShowToast(set == 0 ? string.Format(Loc.T("{0} zaten açık"), scene.Name) : string.Format(Loc.T("{0}: {1} ayar değişti"), scene.Name, set), set == 0 ? null : before);
        if (last != index) RefreshHub();
    }

    /// <summary>What differs from how the dock stood when the panel first opened, each with its way back.</summary>
    private void FillChanges()
    {
        _homeChanges.Children.Clear();
        var changed = _hub.Where(item => Changed(item) && Offered(item)).ToList();
        if (changed.Count == 0) return;
        _homeChanges.Children.Add(HomeHead(HomeTitle("Değiştirdiklerin"), 8, HomeButton(Loc.T("Hepsini geri al"), () =>
        {
            var before = Capture();
            var set = ApplyValues(_hubFirst!);
            ShowToast(string.Format(Loc.T("{0} ayar geri alındı"), set), before);
        })));
        foreach (var item in changed)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            var undo = new Button { Style = (Style)FindResource("HubLink"), Content = Loc.T("Geri al"), Margin = new Thickness(10, 0, 0, 0) };
            AutomationProperties.SetName(undo, Loc.T("Geri al") + ": " + item.Name());
            undo.Click += (_, _) => Revert(item);
            DockPanel.SetDock(undo, Dock.Right);
            var values = new TextBlock { FontSize = 12.5, Foreground = Ink(0x99), VerticalAlignment = VerticalAlignment.Center };
            values.Inlines.Add(item.Show(_hubFirst![item.Id]) + " → ");
            values.Inlines.Add(new System.Windows.Documents.Run(item.Show(item.Get())) { Foreground = Ink(0xF2), FontWeight = FontWeights.SemiBold });
            DockPanel.SetDock(values, Dock.Right);
            var open = new Button { Style = (Style)FindResource("HubLink"), Content = item.Name(), Foreground = Ink(0xF2), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-6, 0, 0, 0) };
            open.Click += (_, _) =>
            {
                if (item.Kind == HubKind.Choice) OpenGallery(item);
                else item.Tab.IsChecked = true;
            };
            row.Children.Add(undo);
            row.Children.Add(values);
            row.Children.Add(open);
            _homeChanges.Children.Add(new Border { BorderBrush = Ink(0x12), BorderThickness = new Thickness(0, 0, 0, 1), Child = row });
        }
    }

    // ---- previews and checks

    /// <summary>
    /// For the stills: <c>--hub-small</c>, <c>--hub-tab=Dock</c>, <c>--hub-search=yağmur</c>, <c>--hub-gallery=DockLight</c>,
    /// <c>--hub-scene=3</c>, <c>--hub-edit</c>. A still never writes the panel's own file.
    /// </summary>
    internal void PreviewHub(string[] args)
    {
        string? Value(string name) => args.FirstOrDefault(a => a.StartsWith(name, StringComparison.OrdinalIgnoreCase))?[name.Length..];
        _hubSaves = false;
        if (args.Contains("--hub-small", StringComparer.OrdinalIgnoreCase)) SetSmall(true);
        if (args.Contains("--hub-wide", StringComparer.OrdinalIgnoreCase)) SetSmall(false);
        if (Value("--hub-tab=") is { } tab && _topics.FirstOrDefault(topic => topic.Picture.Equals("Topic" + tab, StringComparison.OrdinalIgnoreCase)) is { } section) section.Tab.IsChecked = true;
        if (Value("--hub-gallery=") is { } id && _hub.FirstOrDefault(item => item.Id == id) is { Gallery: not null } looks) OpenGallery(looks);
        if (int.TryParse(Value("--hub-scene="), out var scene) && scene >= 0 && scene < _hubState.Scenes.Count) PlayScene(scene);
        if (args.Contains("--hub-edit", StringComparer.OrdinalIgnoreCase))
        {
            _homeEdit = true;
            BuildHome();
        }

        if (Value("--hub-search=") is { } words) SearchBox.Text = words;
        RefreshHub();
    }

    /// <summary>
    /// <c>--hub-check=file</c>: walks the panel as a hand would (every section, picture page, scene, pin, search, both sizes)
    /// and writes what did not hold. The values are put back at the end.
    /// </summary>
    internal string CheckHub()
    {
        var wrong = new List<string>();
        void Hold(bool ok, string what)
        {
            if (!ok) wrong.Add(what);
        }

        var before = Capture();
        var scenes = _hubState.Scenes.Count;
        var topics = _topics.Where(topic => topic.Tab.Visibility == Visibility.Visible).ToList();
        Hold(_hub.Select(item => item.Id).Distinct().Count() == _hub.Count, "two settings share an id");
        foreach (var item in _hub) Hold(_topics.Count(topic => topic.Grids.Any(grid => grid.Tiles.Any(pair => pair.Item == item))) == 1, item.Id + ": not on exactly one topic");
        foreach (var small in new[] { true, false })
        {
            SetSmall(small);
            foreach (var topic in topics)
            {
                topic.Tab.IsChecked = true;
                Hold(TopicTiles.Visibility != Visibility.Visible && _topics.All(other => (other.Tiles.Visibility == Visibility.Visible) == (other == topic)), $"{topic.Picture}: wrong page (small={small})");
                Hold(topic.Tab == _tabScenes || topic.Grids.Any(grid => grid.Tiles.Any(pair => pair.Tile.Visibility == Visibility.Visible)), topic.Picture + ": empty");
                Hold(GoBack() && TopicTiles.Visibility == Visibility.Visible, topic.Picture + ": back did not return to the topics");
            }

            foreach (var item in _hub.Where(item => item.Kind == HubKind.Choice && Offered(item)))
            {
                item.Tab.IsChecked = true;
                OpenGallery(item);
                Hold(item.Gallery!.Visibility == Visibility.Visible && _topics.All(topic => topic.Tiles.Visibility != Visibility.Visible), item.Id + ": choices did not open");
                Hold(GoBack() && item.Gallery.Visibility != Visibility.Visible && OpenTopic?.Tab == item.Tab, item.Id + ": back did not return to its topic");
            }
        }

        foreach (var item in _hub.Where(Offered).ToList())
        {
            SearchBox.Text = item.Name();
            Hold(HubSearch.Matches(HubSearch.Query(item.Name()), ItemTerms(item)) && SearchHits.Children.Count > 0, item.Id + ": its own name does not find it");
        }

        SearchBox.Text = "zzzz";
        Hold(SearchHits.Children.Count == 0, "a senseless search shows something");
        Hold(GoBack() && SearchBox.Text.Length == 0, "back did not clear the search");

        for (var i = 0; i < scenes; i++)
        {
            PlayScene(i);
            Hold(Differing(_hubState.Scenes[i].Values).Count == 0, $"{_hubState.Scenes[i].Name}: still differs: {string.Join(", ", Differing(_hubState.Scenes[i].Values).Select(item => item.Id))}");
        }

        // every choice can be picked, and read back; the profile and the language restart things, so they are left alone
        foreach (var item in _hub.Where(item => item.Kind == HubKind.Choice && item.Tab.Visibility == Visibility.Visible && !NotInScenes.Contains(item.Id)))
        {
            foreach (var option in item.Options.Where(OptionOffered))
            {
                option.Pick();
                Hold(item.Get() == option.Key, $"{item.Id}: {option.Key} did not take");
            }
        }

        foreach (var item in _hub)
        {
            if (item.Kind != HubKind.Choice) Hold(Picture(item.Id) is not null, "no picture: " + item.Id);
            foreach (var option in item.Options.Where(OptionOffered)) Hold(option.Picture is not null, $"no picture: {item.Id} / {option.Key} ({option.Label()})");
        }

        foreach (var topic in _topics) Hold(Picture(topic.Picture) is not null, "no picture: " + topic.Picture);
        ApplyValues(before);
        Hold(Differing(before).Count == 0, "not all put back: " + string.Join(", ", Differing(before).Select(item => item.Id)));
        return wrong.Count == 0 ? $"OK: {_hub.Count} settings, {topics.Count} topics, {scenes} scenes" : string.Join('\n', wrong);
    }

    /// <summary>One line per setting found on the pages, for <c>--hub-list=file</c>.</summary>
    internal string ListHub() => string.Join('\n', _hub.Select(item =>
        $"{item.Tab.Name}\t{item.Id}\t{item.Name()}\t{item.Get()}\t{item.Show(item.Get())}\t{(Offered(item) ? "" : "hidden")}\t{item.Options.Count}"));
}
