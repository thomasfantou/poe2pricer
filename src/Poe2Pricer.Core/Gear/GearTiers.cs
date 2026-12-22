using System.Text.Json;
using System.Text.Json.Serialization;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Core.Gear;

// From which tier in the game a mod of an item type is marked, S or A, on a magic and on a rare
// item. MagicS 2: T2 or better is an S on a magic item; null: never.
public sealed record GearRule(
    string Class,
    string Kind,
    string Text,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? MagicS = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? MagicA = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? RareS = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? RareA = null)
{
    // The mark of this mod at this tier (1 is the best); null: none.
    public ModTier? Mark(bool rare, int tier) =>
        tier <= (rare ? RareS : MagicS) ? ModTier.S : tier <= (rare ? RareA : MagicA) ? ModTier.A : null;

    // Whether any tier of it is marked on such an item.
    public bool Counts(bool rare) => (rare ? RareS ?? RareA : MagicS ?? MagicA) is not null;

    [JsonIgnore]
    public bool Empty => MagicS is null && MagicA is null && RareS is null && RareA is null;

    public bool IsFor(GearRule other) => Class == other.Class && Kind == other.Kind && Text == other.Text;
}

// The list the program comes with (data/gear/tiers.json, built in).
public static class GearTiers
{
    private sealed record Line(string[] Classes, string Kind, string Text, int? MagicS, int? MagicA, int? RareS, int? RareA);
    private sealed record Data(string Source, Line[] Rules);

    public static IReadOnlyList<GearRule> Shipped { get; } = Load();

    private static GearRule[] Load()
    {
        using var stream = typeof(GearTiers).Assembly.GetManifestResourceStream("Gear.tiers.json") ?? throw new InvalidDataException("Gear.tiers.json is missing");
        var data = JsonSerializer.Deserialize<Data>(stream, JsonFiles.Options) ?? throw new InvalidDataException("Gear.tiers.json is empty");
        return data.Rules.SelectMany(r => r.Classes.Select(c => new GearRule(c, r.Kind, r.Text, r.MagicS, r.MagicA, r.RareS, r.RareA))).ToArray();
    }
}

// What the player changed in the "Gear" tab: only the mods that differ from the shipped list, so
// that a better list reaches the rest. A shipped mod taken out is kept as an empty rule.
public sealed record GearSettings
{
    public GearRule[] Changed { get; init; } = [];

    // What is marked on this item type: the shipped list with the player's changes.
    public GearRule[] RulesOf(string itemClass) =>
        GearTiers.Shipped.Where(r => r.Class == itemClass && !Changed.Any(r.IsFor))
            .Concat(Changed.Where(r => r.Class == itemClass && !r.Empty))
            .ToArray();

    // The settings with these rules for the item type, whatever stood there before.
    public GearSettings With(string itemClass, IEnumerable<GearRule> rules)
    {
        var wanted = rules.Where(r => !r.Empty).ToArray();
        var shipped = GearTiers.Shipped.Where(r => r.Class == itemClass).ToArray();
        return this with
        {
            Changed =
            [
                .. Changed.Where(r => r.Class != itemClass),
                .. wanted.Where(r => !shipped.Contains(r)),
                .. shipped.Where(s => !wanted.Any(s.IsFor)).Select(s => new GearRule(s.Class, s.Kind, s.Text)),
            ],
        };
    }

    // Value equality over the changes, whatever their order (a record compares arrays by reference).
    public bool Equals(GearSettings? other) => other is not null && Changed.Length == other.Changed.Length && Changed.ToHashSet().SetEquals(other.Changed);

    public override int GetHashCode() => Changed.Length;
}
