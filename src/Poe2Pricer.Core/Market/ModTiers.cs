using System.Text.Json;
using Poe2Pricer.Core.Waystones;

namespace Poe2Pricer.Core.Market;

// What a mod is worth to a buyer: S sells an item by itself, A adds to it. A mod in neither
// tier is not looked at.
public enum ModTier { S, A }

// A mod in a tier, by its text (TabletMod.Text, WaystoneMod.Text). Min: only with a value at
// least this high; null: with any. A mod can be in both tiers, S from a higher value than A.
public sealed record TieredMod(string Text, ModTier Tier, int? Min = null);

// The tiers of one kind of tablet.
public sealed record KindTiers(string Kind, TieredMod[] Mods)
{
    // Value equality over the mods, whatever their order (a record compares arrays by reference).
    public bool Equals(KindTiers? other) => other is not null && Kind == other.Kind && ModTiers.Same(Mods, other.Mods);

    public override int GetHashCode() => HashCode.Combine(Kind, Mods.Length);
}

// The mods in a tier decide at a tooltip whether the trade site is asked, and for what: an item
// with one of them at least is asked for with those it has, less the tolerance, and nothing
// else of it; an item with none costs no request (TabletSettings.For, WaystoneProfile.Choose).
// Where no mod is in a tier, the profile's groups decide as before. A waystone counts by its
// totals too (WaystoneMinimums): each of its mods adds a fixed bonus to one of them, and it is
// the totals that sell it.
// The defaults (data/tiers/defaults.json, built in) come from guides and the trade site; what
// the player sets instead is kept in settings.json, only where it differs from them.
public static class ModTiers
{
    private sealed record Shipped(string Measured, KindTiers[] Tablets, TieredMod[] Waystones, WaystoneMinimums WaystoneMinimums);

    private static readonly Shipped Defaults = Load();

    public static TieredMod[] Tablet(string kind) => Defaults.Tablets.FirstOrDefault(k => string.Equals(k.Kind, kind, StringComparison.OrdinalIgnoreCase))?.Mods ?? [];

    public static TieredMod[] Waystone => Defaults.Waystones;

    public static WaystoneMinimums WaystoneMinimums => Defaults.WaystoneMinimums;

    // When and in which league the defaults were measured, for the window.
    public static string Measured => Defaults.Measured;

    // The tier a mod with this value is in, the best it reaches; null: in none. A value that was
    // not read (null) counts for the tier that asks least: a good item is not to be missed.
    public static TieredMod? Of(IEnumerable<TieredMod> tiers, string text, int? value)
    {
        var own = tiers.Where(t => t.Text == text).OrderBy(t => t.Tier).ToArray();
        return value is { } v ? own.FirstOrDefault(t => t.Min is not { } min || Math.Abs(v) >= min) : own.MinBy(t => t.Min ?? 0);
    }

    public static bool Same(IReadOnlyCollection<TieredMod> a, IReadOnlyCollection<TieredMod> b) => a.Count == b.Count && a.ToHashSet().SetEquals(b);

    private static Shipped Load()
    {
        using var stream = typeof(ModTiers).Assembly.GetManifestResourceStream("Tiers.defaults.json") ?? throw new InvalidDataException("Tiers.defaults.json is missing");
        return JsonSerializer.Deserialize<Shipped>(stream, JsonFiles.Options) ?? throw new InvalidDataException("Tiers.defaults.json is empty");
    }
}
