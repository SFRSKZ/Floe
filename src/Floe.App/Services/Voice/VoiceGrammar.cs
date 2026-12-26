using System.Text;
using System.Text.RegularExpressions;

namespace Floe.App.Services.Voice;

/// <summary>One value a setting can take by name.</summary>
public sealed record VoiceChoice(string Label, Action Apply, params string[] Names)
{
    /// <summary>What "kapat" picks in this setting.</summary>
    public bool IsOff { get; init; }
}

/// <summary>
/// A setting as it can be spoken of. It has a switch, a level (0 .. 100), named choices or a plain action, and each kind
/// brings its own verbs. The names are phrases; every word of one has to be heard, in any order and with any ending.
/// </summary>
public sealed record VoiceSetting(string Label, params string[] Names)
{
    public Action<bool>? Switch { get; init; }

    public Func<double>? Level { get; init; }

    public Action<double>? SetLevel { get; init; }

    /// <summary>The level "aç" gives; null: the level cannot be turned on and off.</summary>
    public double? OnLevel { get; init; }

    public IReadOnlyList<VoiceChoice> Choices { get; init; } = [];

    /// <summary>The choices are everyday words (alt, düz, otomatik): they count only beside the setting's name.</summary>
    public bool NeedsName { get; init; }

    /// <summary>The switch hides something: "gizle" turns it on and "göster" off.</summary>
    public bool Hides { get; init; }

    /// <summary>
    /// The names are what the switch hides, not the hiding itself: "kapat" puts it away and "aç" brings it back, unless the
    /// sentence speaks of the hiding ("görev çubuğunu gizlemeyi kapat").
    /// </summary>
    public bool NamesTheHidden { get; init; }

    /// <summary>
    /// Said in full, the name makes the sentence this setting's: another one has to be named beside it. Without that, a
    /// colour the dock does not have went to the effects, which share the word "renk".
    /// </summary>
    public bool OwnsName { get; init; }

    public Action? Run { get; init; }

    /// <summary>Takes note of the value now and returns the way back to it.</summary>
    public Func<Action>? Snapshot { get; init; }
}

/// <summary>What a sentence asked for. <see cref="Apply"/> is null when it named two settings equally well.</summary>
public sealed record VoiceMatch(VoiceSetting? Setting, string Text, Action? Apply);

/// <summary>
/// Finds the setting change a spoken Turkish sentence asks for. Words are compared by their sound (g/k/ğ, b/p, d/t alike,
/// so "ışığı" finds "ışık") and by their beginning (Turkish puts the endings last), with a letter or two of tolerance.
/// </summary>
public static partial class VoiceGrammar
{
    private static readonly (string Word, int Value)[] Tens =
        [("on", 10), ("yirmi", 20), ("otuz", 30), ("kırk", 40), ("elli", 50), ("altmış", 60), ("yetmiş", 70), ("seksen", 80), ("doksan", 90), ("yüz", 100), ("sıfır", 0)];

    private static readonly (string Word, int Value)[] Units =
        [("bir", 1), ("iki", 2), ("üç", 3), ("dört", 4), ("beş", 5), ("altı", 6), ("yedi", 7), ("sekiz", 8), ("dokuz", 9)];

    public static VoiceMatch? Find(string text, IEnumerable<VoiceSetting> settings)
    {
        var words = Words(text);
        if (words.Count == 0) return null;
        // "kapatma", "yapma": the sentence takes its own command back
        if (Negated().IsMatch(words[^1])) return null;

        bool Any(Regex pattern) => words.Any(word => pattern.IsMatch(word));
        bool open = Any(Open()), close = Any(Close()), hide = Any(Hide()), show = Any(Show());
        bool up = Any(Up()), down = Any(Down()), most = Any(Most()), least = Any(Least());
        var number = Number(text, out bool target);

        var heard = Heard(words);
        var all = settings.ToList();
        var owner = all.Where(setting => setting.OwnsName).MaxBy(setting => Spoken(setting, words).Count);
        var owned = owner is null ? [] : Spoken(owner, words);

        var found = new List<(double Score, VoiceMatch Match)>();
        foreach (var setting in all)
        {
            double name = setting.Names.Select(phrase => Hear(phrase, heard)).DefaultIfEmpty(0).Max();
            var own = Spoken(setting, words);
            bool named = owned.All(own.Contains); // it is the owner, goes by the same name, or nobody owns one here
            if (!named && !NamedBeside(setting, owned, words, heard)) continue;

            // the owner's words are no choice of another setting ("görev" is no "kor"), and a choice heard only in the words
            // that already say its own setting counts half: "dock ışığını kenar tüpü yap" is no "kenar ışığı"
            var said = named ? heard : Heard(Without(words, owned));
            var rest = own.Count == 0 ? said : Heard(Without(words, named ? own : [.. own, .. owned]));

            // aç and kapat say it outright; gizle and göster only when neither is there ("gizlemeyi kapat")
            bool away = setting.NamesTheHidden && !hide;
            bool? on = close ? away : open ? !away : hide ? setting.Hides : show ? !setting.Hides : null;

            if (name > 0 && setting.Run is { } run) found.Add((name * 2, new VoiceMatch(setting, setting.Label, run)));

            foreach (var choice in setting.Choices)
            {
                double value = choice.Names.Select(phrase => (Hear(phrase, said) + Hear(phrase, rest)) / 2).DefaultIfEmpty(0).Max();
                if (choice.IsOff && name > 0 && close) value = Math.Max(value, 5);
                if (value <= 0 || (setting.NeedsName && name <= 0) || (close && !choice.IsOff)) continue;
                found.Add(((value * 2) + name, new VoiceMatch(setting, $"{setting.Label}: {choice.Label}", choice.Apply)));
            }

            if (name <= 0) continue;
            if (setting.Switch is { } turn && on is { } state)
            {
                found.Add(((name * 2) + 1, new VoiceMatch(setting, $"{setting.Label}: {Loc.T(state ? "Açık" : "Kapalı")}", () => turn(state))));
            }

            if (setting.SetLevel is { } set && setting.Level is { } level)
            {
                double? to = most ? 100 : least ? 0
                    : (up || down) && !(number is not null && target) ? level() + ((up ? 1 : -1) * (number ?? 20))
                    : number ?? (setting.OnLevel is { } usual && on is { } lit ? (lit ? usual : 0) : null);
                if (to is { } percent)
                {
                    percent = Math.Clamp(percent, 0, 100);
                    found.Add(((name * 2) + 1, new VoiceMatch(setting, "", () => set(percent))));
                }
            }
        }

        if (found.Count == 0) return null;
        double best = found.Max(f => f.Score);
        var top = found.Where(f => f.Score > best - .01).Select(f => f.Match).ToList();
        if (top.Select(match => match.Setting).Distinct().Count() == 1) return top[0];
        return new VoiceMatch(null, string.Join(" / ", top.Select(match => match.Setting!.Label).Distinct()), null);
    }

    /// <summary>The words, and each two in a row as one: "black wall", "yıldıztozu".</summary>
    private static List<string> Heard(List<string> words)
    {
        var heard = new List<string>(words);
        for (int i = 0; i + 1 < words.Count; i++) heard.Add(words[i] + words[i + 1]);
        return heard;
    }

    /// <summary>Where the sentence says the setting's name of two words or more, letter for letter; the longest such name, empty when there is none.</summary>
    private static List<int> Spoken(VoiceSetting setting, List<string> words)
    {
        List<int> best = [];
        int longest = 0;
        foreach (var name in setting.Names.Select(Words).Where(name => name.Count > 1))
        {
            var at = name.Select(part => words.FindIndex(word => Starts(part, word))).ToList();
            int length = name.Sum(part => part.Length);
            if (at.Contains(-1) || length <= longest) continue;
            (best, longest) = (at, length);
        }

        return best;
    }

    private static List<string> Without(List<string> words, List<int> spent) => words.Where((_, at) => !spent.Contains(at)).ToList();

    /// <summary>Whether a name of the setting is heard in a word that is not one of the <paramref name="owned"/>.</summary>
    private static bool NamedBeside(VoiceSetting setting, List<int> owned, List<string> words, List<string> heard)
        => setting.Names.Any(phrase => Hear(phrase, heard) > 0
            && Words(phrase).Any(part => Without(words, owned).Any(word => Alike(part, word) > 0)));

    /// <summary>How much of the sentence a phrase accounts for, in letters; 0 unless all of its words are there.</summary>
    private static double Hear(string phrase, List<string> heard)
    {
        if (heard.Count == 0) return 0;
        var words = Words(phrase);
        double apart = 0;
        foreach (var word in words)
        {
            double best = heard.Max(token => Alike(word, token));
            if (best <= 0)
            {
                apart = 0;
                break;
            }

            apart += best;
        }

        if (words.Count < 2) return apart;
        var joined = string.Concat(words);
        return Math.Max(apart, heard.Max(token => Alike(joined, token)));
    }

    // a short word inside a much longer one is another word ("sol" in "solungaç")
    private static bool Starts(string word, string token)
        => token.StartsWith(word, StringComparison.Ordinal) && (word.Length > 3 || token.Length - word.Length <= 3);

    private static double Alike(string word, string token)
    {
        if (token.StartsWith(word, StringComparison.Ordinal)) return Starts(word, token) ? word.Length : 0;

        int allowed = word.Length >= 8 ? 2 : word.Length >= 5 ? 1 : 0;
        if (allowed == 0) return 0;
        int least = int.MaxValue;
        for (int length = word.Length - 1; length <= word.Length + 1; length++)
        {
            if (length <= token.Length) least = Math.Min(least, Distance(word, token[..length]));
        }

        return least <= allowed ? word.Length - (least * 1.5) : 0;
    }

    private static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int corner = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int above = row[j];
                row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), corner + (a[i - 1] == b[j - 1] ? 0 : 1));
                corner = above;
            }
        }

        return row[b.Length];
    }

    /// <summary>The words by sound, without what follows an apostrophe ("Dock'u" is "dock").</summary>
    internal static List<string> Words(string text) =>
        Separators().Split(Endings().Replace(text, "")).Select(Fold).Where(word => word.Length > 0).ToList();

    private static string Fold(string word)
    {
        var folded = new StringBuilder(word.Length);
        foreach (char raw in word)
        {
            char letter = raw switch { 'İ' or 'I' or 'ı' => 'i', _ => char.ToLowerInvariant(raw) };
            letter = letter switch
            {
                'ç' => 'c', 'ş' => 's', 'ö' => 'o', 'ü' => 'u', 'â' => 'a', 'î' => 'i', 'û' => 'u',
                'ğ' or 'g' or 'q' => 'k', 'b' => 'p', 'd' => 't', 'w' => 'v',
                _ => letter,
            };
            if (!char.IsLetterOrDigit(letter)) continue;
            // "dock" and "dok", "Blackwall" and "blakval" sound the same
            if (letter == 'k' && folded.Length > 0 && folded[^1] == 'c') folded.Length--;
            if (folded.Length > 0 && folded[^1] == letter && !char.IsDigit(letter)) continue;
            folded.Append(letter);
        }

        return folded.ToString();
    }

    /// <summary>The number in the sentence, in digits or words; <paramref name="target"/>: it is where to go ("seksene"), not by how much.</summary>
    internal static double? Number(string text, out bool target)
    {
        target = false;
        if (Digits().Match(text) is { Success: true } digits && double.TryParse(digits.Groups[1].Value, out double written))
        {
            target = digits.Groups[2].Length > 0;
            return written;
        }

        double? total = null;
        bool percent = false;
        foreach (var word in Words(text))
        {
            if (word is "yuste" or "yuzte") // yüzde
            {
                percent = true;
                continue;
            }

            if (word.StartsWith("yari", StringComparison.Ordinal))
            {
                target = true;
                return 50;
            }

            if (Counted(word, Tens, out bool toTen) is { } ten)
            {
                total = ten;
                target = toTen;
            }
            else if ((total is not null || percent) && Counted(word, Units, out bool toUnit) is { } unit)
            {
                total = (total ?? 0) + unit;
                target = toUnit;
            }
        }

        return total;
    }

    private static int? Counted(string word, (string Word, int Value)[] numbers, out bool target)
    {
        target = false;
        foreach (var (name, value) in numbers)
        {
            var stem = Fold(name);
            if (!word.StartsWith(stem, StringComparison.Ordinal)) continue;
            var ending = word[stem.Length..];
            if (ending is not ("" or "a" or "e" or "ya" or "ye")) continue;
            target = ending.Length > 0;
            return value;
        }

        return null;
    }

    // all of these see folded words: g and ğ are k, b is p, d is t
    [GeneratedRegex("^([uiy]?ac|acar|acin|acik|acalim|acsana|acilsin|paslat|etkinlestir|yak)$")]
    private static partial Regex Open();

    [GeneratedRegex("^(kapat|kapa|kapatir|kapatin|kapali|kapansin|kapatsana|turtur|kaltir|sontur|iptal)$")]
    private static partial Regex Close();

    [GeneratedRegex("^(kizle|sakla)")]
    private static partial Regex Hide();

    [GeneratedRegex("^(koster|korunsun)")]
    private static partial Regex Show();

    [GeneratedRegex("^(artir|artsin|arttir|yukselt|puyut|cokalt|puyusun)")]
    private static partial Regex Up();

    [GeneratedRegex("^(azalt|azalsin|tusur|kucult|kis$)")]
    private static partial Regex Down();

    [GeneratedRegex("^(maksimum|sonuna|tamamen|yuksek)")]
    private static partial Regex Most();

    [GeneratedRegex("^(minimum|tusuk)")]
    private static partial Regex Least();

    [GeneratedRegex("^(kapatma|acma|yapma|tekistirme|kizleme|kosterme|artirma|azaltma)$")]
    private static partial Regex Negated();

    [GeneratedRegex(@"(?<=\p{L}{2})['’`]\p{L}*|(?<=\d)['’`]\p{L}*")]
    private static partial Regex Endings();

    [GeneratedRegex(@"[\s\p{P}\p{S}]+")]
    private static partial Regex Separators();

    [GeneratedRegex(@"(\d{1,3})(?:\s*['’`]?(y?[ea])\b)?")]
    private static partial Regex Digits();
}
