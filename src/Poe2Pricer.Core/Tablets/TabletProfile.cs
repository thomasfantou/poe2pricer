using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Core.Tablets;

// What the player asks of a tablet of one kind: uses left at least this many, mods wanted
// (with a value at least this high) and mods not wanted. One profile per kind: the kind is
// the profile's name. As WaystoneProfile, it yields the search text for the stash search
// (TabletSearch), the trade query (TabletTradeQuery) and the vocabulary of the live question
// at a tooltip.
public sealed record TabletProfile
{
    public string Kind { get; init; } = "";
    public int? UsesMin { get; init; }
    // The mod rows in groups (ModGroup: and, or, not), joined by "and".
    public ModGroup<TabletModRule>[] Groups { get; init; } = [];
    // At a tooltip the trade site is asked only for a tablet that fits a group (Wants).
    public bool OnlyMatching { get; init; }

    // Rows a group of the Tablets tab takes at most: a tablet carries four mods.
    public const int MaxRules = 4;

    // Not a property: a get-only property would be written into settings.json.
    public TabletKind? KindOf() => TabletMods.KindNamed(Kind);

    public bool Equals(TabletProfile? other) =>
        other is not null && (Kind, UsesMin, OnlyMatching) == (other.Kind, other.UsesMin, other.OnlyMatching) && Groups.SequenceEqual(other.Groups);

    public override int GetHashCode() => HashCode.Combine(Kind, UsesMin, Groups.Length);

    // The profile's conditions, each as met or not by a tablet read from its tooltip: the
    // kind; uses exactly (uses the OCR did not read count as 0); a wanted mod met when the
    // tablet has it (under either wording of a twin pair) with at least the minimum less the
    // tolerance (per cent); a mod not wanted met when the tablet lacks it.
    public IEnumerable<bool> Conditions(TabletReading reading, int tolerance)
    {
        if (UsesMin is { } uses)
            yield return (reading.Uses ?? 0) >= uses;
        var paired = Groups.Paired();
        foreach (var met in Groups.Conditions(rule => Has(reading, rule, tolerance, paired), rule => reading.Mods.Any(m => rule.Names(m.Mod, !paired.Contains(rule)))))
            yield return met;
    }

    private static bool Has(TabletReading reading, TabletModRule rule, int tolerance, HashSet<TabletModRule> paired) =>
        reading.Mods.Any(m => rule.Names(m.Mod, !paired.Contains(rule)) && (rule.Min is not { } min || m.Value is { } v && Tolerance.Reaches(Math.Abs(v), min, tolerance)));

    // Whether a tablet of the kind is worth a question to the trade site: any is, unless only
    // those that fit a group are asked for (OnlyMatching, GroupMatch).
    public bool Wants(TabletReading reading, int tolerance)
    {
        if (!OnlyMatching)
            return true;
        var paired = Groups.Paired();
        return Groups.AnyMatches(rule => Has(reading, rule, tolerance, paired)) ?? true;
    }

    public int ConditionCount() => (UsesMin is null ? 0 : 1) + Groups.Sum(g => g.Kind == GroupKind.Or ? (g.Rules.Length > 0 ? 1 : 0) : g.Rules.Length);

    // Every mod row of the groups of these kinds.
    public IEnumerable<TabletModRule> RulesOf(params GroupKind[] kinds) => Groups.RulesOf(kinds);

    public int Satisfied(TabletReading reading, int tolerance) => Conditions(reading, tolerance).Count(met => met);

    // Whether the tablet is of the kind and meets every condition.
    public bool Matches(TabletReading reading, int tolerance = 0) =>
        string.Equals(reading.Kind.Name, Kind, StringComparison.OrdinalIgnoreCase) && Conditions(reading, tolerance).All(met => met);
}

// A mod on a profile's list, by its text; Min: the value at least this high.
public sealed record TabletModRule(string Text, int? Min = null)
{
    // Looked up, not stored (WaystoneModRule.Mod).
    [System.Text.Json.Serialization.JsonIgnore]
    public TabletMod? Mod => TabletMods.All.FirstOrDefault(m => m.Text == Text);

    // Whether the row names a mod: its own text, and with withTwin the other wording of a twin
    // pair too (TabletMod.Twin; on an Overseer Tablet the suffix at 1 reads like the prefix).
    public bool Names(TabletMod mod, bool withTwin = true) => mod.Text == Text || withTwin && mod.Twin?.Text == Text;
}

public static class TabletGroups
{
    // The rows whose twin stands in the same group as a row of its own: an Overseer Tablet can
    // carry the prefix "Map contains an additional Essence" and the suffix "Map contains #
    // additional Essences" at once (OFFEN Z2, 23.10.2026). Such a row stands for its own
    // wording alone, in the judgement at the tooltip, the search text and the trade query, so
    // that a group asking for both is met only by a tablet with both. Elsewhere a row takes
    // the twin too.
    // The set holds the rows themselves (reference equality): a row of the same wording and
    // minimum in another group is another row, and there the twin counts on (R6).
    public static HashSet<TabletModRule> Paired(this IEnumerable<ModGroup<TabletModRule>> groups)
    {
        var paired = new HashSet<TabletModRule>(ReferenceEqualityComparer.Instance);
        foreach (var group in groups)
            foreach (var rule in group.Rules)
                if (rule.Mod?.Twin is { } twin && group.Rules.Any(other => other.Text == twin.Text))
                    paired.Add(rule);
        return paired;
    }
}

// The Tablets tab's settings: one profile per kind and the tolerance (per cent;
// Market.Tolerance). The live price is switched in Settings.LiveTradePrice.
public sealed record TabletSettings
{
    public TabletProfile[] Profiles { get; init; } = [];
    public int Tolerance { get; init; } = Market.Tolerance.Default;

    // The mods in a tier as the player set them, for the kinds that differ from the program's own
    // (ModTiers). A kind with none in it goes by its groups.
    public KindTiers[] Tiers { get; init; } = [];

    public TieredMod[] TiersOf(string kind) => Tiers.FirstOrDefault(t => string.Equals(t.Kind, kind, StringComparison.OrdinalIgnoreCase))?.Mods ?? ModTiers.Tablet(kind);

    // The tier a mod of a tablet of the kind is in, by its value (ModTiers.Of); null: in none. The
    // other wording of a twin pair stands for it unless that is in a tier of its own
    // (TabletGroups.Paired).
    public TieredMod? TierOf(TabletKind kind, TabletModReading mod)
    {
        var tiers = TiersOf(kind.Name);
        string text = mod.Mod.Twin is { } twin && !tiers.Any(t => t.Text == mod.Mod.Text) ? twin.Text : mod.Mod.Text;
        return ModTiers.Of(tiers, text, mod.Value);
    }

    // What a tablet is asked for with. Where mods of its kind are in a tier: those of its mods that
    // are, and its uses left; a tablet nearly used up is not worth a new one. null: it has none and
    // is not asked for (Unwanted). Else the kind's profile, if it has one with a condition; null:
    // it is asked for as it is.
    public TabletProfile? For(TabletReading reading)
    {
        if (TiersOf(reading.Kind.Name).Length == 0)
            return Saved(reading.Kind);
        var rules = reading.Mods.Select(m => (Mod: m, Tier: TierOf(reading.Kind, m))).Where(m => m.Tier is not null)
            .Select(m => new TabletModRule(m.Mod.Mod.Text, m.Mod.Value is null ? m.Tier!.Min : null)).ToArray();
        return rules.Length > 0 ? new() { Kind = reading.Kind.Name, UsesMin = 1, Groups = [new(GroupKind.Or, rules)] } : null;
    }

    // Whether the tablet is worth no question: it has no mod in a tier, or its profile does not
    // want it.
    public bool Unwanted(TabletReading reading) =>
        TiersOf(reading.Kind.Name).Length > 0 ? For(reading) is null : Saved(reading.Kind)?.Wants(reading, Tolerance) == false;

    private TabletProfile? Saved(TabletKind kind) => Profiles.FirstOrDefault(p => string.Equals(p.Kind, kind.Name, StringComparison.OrdinalIgnoreCase) && p.ConditionCount() > 0);

    public bool Equals(TabletSettings? other) =>
        other is not null && Tolerance == other.Tolerance && Profiles.SequenceEqual(other.Profiles) && Tiers.SequenceEqual(other.Tiers);

    public override int GetHashCode() => HashCode.Combine(Tolerance, Profiles.Length);
}
