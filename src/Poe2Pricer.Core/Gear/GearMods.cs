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
// Tiers: the best first, so that Tiers[0] is the game's T1.
public sealed record GearMod(string Kind, string Text, GearTier[] Tiers)
{
    public GearLine[] Lines { get; } = LinesOf(Text);

    public override string ToString() => Text.Replace("\n", " / ");

    private static GearLine[] LinesOf(string text)
    {
        var lines = new List<GearLine>();
        int first = 0;
        foreach (string line in text.Split('\n'))
        {
            int count = line.Count(c => c == '#');
            lines.Add(new(line, GearMods.KeyOf(line), first, count));
            first += count;
        }
        return lines.ToArray();
    }
}

// A line of a mod: its letters, and which of the mod's rolls stand in it.
public sealed record GearLine(string Text, string Key, int FirstRoll, int Rolls);

// An item type: the game's id for it ("Warstaff"), its name for the player ("Quarterstaves"),
// its bases and what it can roll.
public sealed record GearClass(string Id, string Name, string[] Bases, GearMod[] Mods)
{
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

    private static readonly Data File = Load();

    // The version of the game the table was made from.
    public static string Game => File.Game;

    public static IReadOnlyList<GearClass> Classes { get; } = File.Classes
        .Select(c => new GearClass(c.Id, c.Name, c.Bases, c.Mods
            .Select(m => new GearMod(m.Kind, m.Text, m.Tiers.Select(t => new GearTier(t.Level, t.Rolls.Select(r => new GearRoll(r[0], r[1])).ToArray())).ToArray()))
            .ToArray()))
        .ToArray();

    public static GearClass? Class(string id) => Classes.FirstOrDefault(c => c.Id == id);

    // The letters of every line a mod on gear can have, whether or not it drops today: a line
    // that is one of them is a mod, and not something misread.
    public static IReadOnlySet<string> Known { get; } = File.Known.Select(KeyOf).Where(k => k.Length > 0).ToHashSet();

    // What a line is compared by: its letters.
    public static string KeyOf(string line) => new(line.Where(char.IsAsciiLetter).Select(char.ToLowerInvariant).ToArray());

    private sealed record Base(GearClass Class, string Name, string Words, string Key);

    // The longest first: "Gemini Bow" before a base called "Bow".
    private static readonly Base[] Bases = Classes.SelectMany(c => c.Bases.Select(b => new Base(c, b, Words(b), KeyOf(b)))).OrderByDescending(b => b.Key.Length).ThenBy(b => b.Name, StringComparer.Ordinal).ToArray();

    // The base an item's title names. A rare item has it on a line of its own, the last one; in a
    // magic item's one line it stands between the names of its mods ("Tyrannical Gemini Bow of
    // the Vampire"). A letter in seven may be misread, if only one item type comes that near.
    public static (GearClass Class, string Base)? OfTitle(params IReadOnlyList<string> lines)
    {
        string whole = Words(string.Join(' ', lines));
        if (lines.Count > 1 && Exactly(Words(lines[^1])) is { } last)
            return (last.Class, last.Name);
        if (Exactly(whole) is { } named)
            return (named.Class, named.Name);
        string key = KeyOf(whole);
        Base? best = null;
        int bestDistance = int.MaxValue;
        bool torn = false;
        foreach (var b in Bases)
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
        return best is null || torn ? null : (best.Class, best.Name);
    }

    private const int LettersPerMistake = 7;

    private static Base? Exactly(string words) => Bases.FirstOrDefault(b => words.Contains(b.Words, StringComparison.Ordinal));

    // Lower case, single spaces, one at either end: a name is found in it as whole words only.
    private static string Words(string text) =>
        " " + string.Join(' ', new string(text.Where(c => c != '\'' && c != '’').Select(c => char.IsAsciiLetter(c) ? char.ToLowerInvariant(c) : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries)) + " ";

    private static Data Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Gear.mods.json") ?? throw new InvalidDataException("Gear.mods.json is missing");
        return JsonSerializer.Deserialize<Data>(stream, JsonFiles.Options) ?? throw new InvalidDataException("Gear.mods.json is empty");
    }
}
