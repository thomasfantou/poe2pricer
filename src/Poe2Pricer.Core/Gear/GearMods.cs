using System.Reflection;
using System.Text.Json;
using Poe2Pricer.Core.Waystones;

namespace Poe2Pricer.Core.Gear;

// The span a number of a mod rolls in at one tier; Low == High: it does not roll.
public readonly record struct GearRoll(decimal Low, decimal High)
{
    public bool Fixed => Low == High;

    public bool Holds(decimal value) => value >= Low && value <= High;

    public override string ToString() => Fixed ? Text(Low) : $"{Text(Low)}-{Text(High)}";

    private static string Text(decimal value) => value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
}

// One tier of a mod: the item level it needs and a roll for each number of its text.
public sealed record GearTier(int Level, GearRoll[] Rolls);

// A mod an item type can roll. Text: as the game writes it, "#" where a number stands, a line
// break between the lines of a hybrid; with Kind it names the mod within its item type.
// Tiers: the best first, so that Tiers[0] is the game's T1. Fr: as the French client writes it, with
// the same numbers in the same places; Text stays the mod's name everywhere else.
public sealed record GearMod(string Kind, string Text, GearTier[] Tiers, string? Fr = null)
{
    public GearLine[] Lines { get; } = LinesOf(Text);

    // Under a French window (GameConfig) the English lines and the French ones.
    private readonly GearLine[] both = Fr is null ? LinesOf(Text) : LinesOf(Text).Concat(LinesOf(Fr, GameLanguage.French)).DistinctBy(l => (l.Key, l.FirstRoll)).ToArray();

    public GearLine[] LinesIn(string language) => language == GameLanguage.French ? both : Lines;

    // The text in the words of the client, on one line.
    public string Worded(string language) => ((language == GameLanguage.French ? Fr : null) ?? Text).Replace("\n", " / ");

    public override string ToString() => Text.Replace("\n", " / ");

    private static GearLine[] LinesOf(string text, string language = GameLanguage.English)
    {
        var lines = new List<GearLine>();
        int first = 0;
        foreach (string line in text.Split('\n'))
        {
            int count = line.Count(c => c == '#');
            lines.Add(new(line, GearMods.KeyOf(line, language), first, count));
            first += count;
        }
        return lines.ToArray();
    }
}

// A line of a mod: its letters, and which of the mod's rolls stand in it.
public sealed record GearLine(string Text, string Key, int FirstRoll, int Rolls);

// An item type: the game's id for it ("Warstaff"), its name for the player ("Quarterstaves"),
// its bases and what it can roll. Fr: the name in French.
public sealed record GearClass(string Id, string Name, string[] Bases, GearMod[] Mods, string? Fr = null)
{
    public string Worded(string language) => (language == GameLanguage.French ? Fr : null) ?? Name;

    public GearMod? Mod(string kind, string text) => Mods.FirstOrDefault(m => m.Kind == kind && m.Text == text);

    public override string ToString() => Id;
}

// Every item type with its mods and their tiers, from data/gear/mods.json (tools/gear_mods.py,
// from the game's files). Within an item type the text and the range of the roll name one tier
// only; the generator stops if they ever do not.
public static class GearMods
{
    private sealed record TierData(int Level, decimal[][] Rolls);
    private sealed record ModData(string Kind, string Text, TierData[] Tiers);
    private sealed record ClassData(string Id, string Name, string[] Bases, ModData[] Mods);
    private sealed record Data(string Source, string Game, ClassData[] Classes, string[] Known);

    // The French texts, by the English ones and the id of the item type (data/gear/fr.json,
    // tools/french_texts.py).
    private sealed record FrenchData(string Source, Dictionary<string, string> Classes, Dictionary<string, string> Mods, string[] Known);

    private static readonly Data File = Load<Data>("Gear.mods.json");
    private static readonly FrenchData French = Load<FrenchData>("Gear.fr.json");

    // The version of the game the table was made from.
    public static string Game => File.Game;

    public static IReadOnlyList<GearClass> Classes { get; } = File.Classes
        .Select(c => new GearClass(c.Id, c.Name, c.Bases, c.Mods
            .Select(m => new GearMod(m.Kind, m.Text, m.Tiers.Select(t => new GearTier(t.Level, t.Rolls.Select(r => new GearRoll(r[0], r[1])).ToArray())).ToArray(), French.Mods.GetValueOrDefault(m.Text)))
            .ToArray(), French.Classes.GetValueOrDefault(c.Id)))
        .ToArray();

    public static GearClass? Class(string id) => Classes.FirstOrDefault(c => c.Id == id);

    // The letters of every line a mod on gear can have, whether or not it drops today: a line
    // that is one of them is a mod, and not something misread.
    public static IReadOnlySet<string> Known { get; } = File.Known.Select(k => KeyOf(k)).Where(k => k.Length > 0).ToHashSet();

    private static readonly IReadOnlySet<string> KnownFr = Known.Concat(French.Known.Select(k => KeyOf(k, GameLanguage.French)).Where(k => k.Length > 0)).ToHashSet();

    public static IReadOnlySet<string> KnownIn(string language) => language == GameLanguage.French ? KnownFr : Known;

    // What a line is compared by: its letters. In French those with an accent count as the letter
    // without.
    public static string KeyOf(string line, string language = GameLanguage.English) => new(GameNames.Plain(language, line).Where(char.IsAsciiLetter).Select(char.ToLowerInvariant).ToArray());

    // Shown: the name in the title, Name the English one.
    private sealed record Base(GearClass Class, string Name, string Shown, string Words, string Key);

    // The longest first: "Gemini Bow" before a base called "Bow".
    private static readonly Base[] Bases = BasesIn(GameLanguage.English);

    // The French names and the English ones: with Alt held the game writes a title in English in every
    // client, on waystones and tablets at least.
    private static readonly Lazy<Base[]> BasesFr = new(() => BasesIn(GameLanguage.French));

    private static Base[] BasesIn(string language) => Classes.SelectMany(c => c.Bases.SelectMany(b => GameNames.Read(language, b).Select(shown => new Base(c, b, shown, Words(shown, language), KeyOf(shown, language)))))
        .OrderByDescending(b => b.Key.Length).ThenBy(b => b.Shown, StringComparer.Ordinal).ToArray();

    // The base an item's title names. A rare item has it on a line of its own, the last one; in a
    // magic item's one line it stands between the names of its mods ("Tyrannical Gemini Bow of
    // the Vampire"). A letter in seven may be misread, if only one item type comes that near.
    public static (GearClass Class, string Base, string Shown)? OfTitle(params IReadOnlyList<string> lines) => OfTitle(lines, GameLanguage.English);

    // language: the language the game is read in. Base: the English name, Shown: that in the title.
    public static (GearClass Class, string Base, string Shown)? OfTitle(IReadOnlyList<string> lines, string language)
    {
        var bases = language == GameLanguage.French ? BasesFr.Value : Bases;
        string whole = Words(string.Join(' ', lines), language);
        if (lines.Count > 1 && Exactly(bases, Words(lines[^1], language)) is { } last)
            return (last.Class, last.Name, last.Shown);
        if (Exactly(bases, whole) is { } named)
            return (named.Class, named.Name, named.Shown);
        string key = KeyOf(whole);
        Base? best = null;
        int bestDistance = int.MaxValue;
        bool torn = false;
        foreach (var b in bases)
        {
            int allowed = b.Key.Length / LettersPerMistake;
            if (allowed == 0 || key.Length < b.Key.Length - allowed)
                continue;
            int distance = WaystoneMods.PartDistance(b.Key, key);
            if (distance > allowed)
                continue;
            if (distance < bestDistance)
                (best, bestDistance, torn) = (b, distance, false);
            else if (distance == bestDistance && b.Class != best!.Class)
                torn = true;
        }
        return best is null || torn ? null : (best.Class, best.Name, best.Shown);
    }

    private const int LettersPerMistake = 7;

    private static Base? Exactly(Base[] bases, string words) => bases.FirstOrDefault(b => words.Contains(b.Words, StringComparison.Ordinal));

    // Lower case, single spaces, one at either end: a name is found in it as whole words only.
    private static string Words(string text, string language) =>
        " " + string.Join(' ', new string(GameNames.Plain(language, text).Where(c => c != '\'' && c != '’').Select(c => char.IsAsciiLetter(c) ? char.ToLowerInvariant(c) : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries)) + " ";

    private static T Load<T>(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new InvalidDataException(name + " is missing");
        return JsonSerializer.Deserialize<T>(stream, JsonFiles.Options) ?? throw new InvalidDataException(name + " is empty");
    }
}
