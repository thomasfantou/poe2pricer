using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Core.Waystones;

// What the player asks of a waystone: tier, the summary values
// at least this high, corrupted or not, mods wanted (with a value at least this high) and
// mods not wanted. The same profile yields the search text for the game's stash search
// (SearchRegex), the trade site's query (profile price) and, at a tooltip read from the
// screen, the vocabulary of the live question (TradeQuery.ForReading): among the saved
// profiles the one the waystone has most in common with is taken (Choose). Mods are named by
// their text, the key of WaystoneMods.
public sealed record WaystoneProfile
{
    public string Name { get; init; } = "default";
    public int? TierMin { get; init; }
    public int? TierMax { get; init; }
    public int? RevivesMin { get; init; }
    public int? RevivesMax { get; init; }
    public int? ItemRarity { get; init; }
    public int? PackSize { get; init; }
    public int? MonsterRarity { get; init; }
    public int? Effectiveness { get; init; }
    public int? DropChance { get; init; }
    public CorruptedChoice Corrupted { get; init; } = CorruptedChoice.Any;
    // The mod rows in groups (ModGroup: and, or, not), joined by "and".
    public ModGroup<WaystoneModRule>[] Groups { get; init; } = [];
    // At a tooltip the trade site is asked only for a waystone that fits a group or reaches one
    // of the summary minimums (Wants).
    public bool OnlyMatching { get; init; }

    public static readonly WaystoneProfile Empty = new();

    // Rows a group of the Waystones tab takes at most: a waystone carries eight mods.
    public const int MaxRules = 8;

    // Value equality over the lists too (a record compares arrays by reference): settings
    // saved and loaded again are the same settings.
    public bool Equals(WaystoneProfile? other) =>
        other is not null && (Name, TierMin, TierMax, RevivesMin, RevivesMax, ItemRarity, PackSize, MonsterRarity, Effectiveness, DropChance, Corrupted, OnlyMatching)
            == (other.Name, other.TierMin, other.TierMax, other.RevivesMin, other.RevivesMax, other.ItemRarity, other.PackSize, other.MonsterRarity, other.Effectiveness, other.DropChance, other.Corrupted, other.OnlyMatching)
        && Groups.SequenceEqual(other.Groups);

    public override int GetHashCode() => HashCode.Combine(Name, TierMin, TierMax, Effectiveness, MonsterRarity, Groups.Length);

    // The profile's conditions, each as met or not by a waystone read from its tooltip: tier
    // and revives exactly; a summary minimum met when the value is not more than the tolerance
    // (per cent) under it (a line the tooltip does not show stands for 0, a value the OCR
    // could not read never meets a minimum); corrupted as asked; a wanted mod met when the
    // waystone has it with at least the minimum less the tolerance; an "or" group one condition,
    // met by any of its rows; a mod of a "not" group met when the waystone lacks it. Methods,
    // not properties: a property would be saved.
    public IEnumerable<bool> Conditions(WaystoneReading reading, int tolerance)
    {
        if (TierMin is { } tierMin)
            yield return reading.Tier >= tierMin;
        if (TierMax is { } tierMax)
            yield return reading.Tier <= tierMax;
        if (RevivesMin is { } revivesMin)
            yield return (reading.Revives ?? 0) >= revivesMin;
        if (RevivesMax is { } revivesMax)
            yield return (reading.Revives ?? 0) <= revivesMax;
        foreach (var met in Minimums(reading, tolerance))
            yield return met;
        if (Corrupted != CorruptedChoice.Any)
            yield return Corrupted == CorruptedChoice.Yes == reading.Corrupted;
        foreach (var met in Groups.Conditions(rule => Has(reading, rule, tolerance), rule => reading.Mods.Any(m => m.Mod.Text == rule.Text)))
            yield return met;
    }

    // The summary minimums the profile sets, each as reached or not.
    private IEnumerable<bool> Minimums(WaystoneReading reading, int tolerance)
    {
        foreach (var (minimum, value) in new[] { (ItemRarity, reading.ItemRarity), (PackSize, reading.PackSize), (MonsterRarity, reading.MonsterRarity), (Effectiveness, reading.Effectiveness), (DropChance, reading.DropChance) })
            if (minimum is { } m)
                yield return Tolerance.Reaches(value ?? 0, m, tolerance);
    }

    private static bool Has(WaystoneReading reading, WaystoneModRule rule, int tolerance) =>
        reading.Mods.Any(m => m.Mod.Text == rule.Text && (rule.Min is not { } min || m.Value is { } v && Tolerance.Reaches(Math.Abs(v), min, tolerance)));

    // Whether the waystone is worth a question to the trade site: any is, unless only those
    // that match are asked for (OnlyMatching): it fits a group (GroupMatch) or reaches one of
    // the summary minimums, which make a waystone worth something without any mod. Tier,
    // revives and corrupted are no match: nearly every waystone would do.
    public bool Wants(WaystoneReading reading, int tolerance)
    {
        if (!OnlyMatching)
            return true;
        var minimums = Minimums(reading, tolerance).ToList();
        bool? group = Groups.AnyMatches(rule => Has(reading, rule, tolerance));
        return group is null && minimums.Count == 0 || group == true || minimums.Contains(true);
    }

    // Every mod row of the groups of these kinds.
    public IEnumerable<WaystoneModRule> RulesOf(params GroupKind[] kinds) => Groups.RulesOf(kinds);

    public int ConditionCount() => Conditions(new("", 0, null, null, null, null, null, null, [], false, []), 0).Count();

    public int Satisfied(WaystoneReading reading, int tolerance) => Conditions(reading, tolerance).Count(met => met);

    // Whether the waystone meets every condition.
    public bool Matches(WaystoneReading reading, int tolerance = 0) => Conditions(reading, tolerance).All(met => met);

    // The profile a waystone's live question is asked in: of the saved profiles with any
    // condition, the one with the most conditions the waystone meets; on a tie the one in use
    // in the tab, else the first saved. A profile that does not want the waystone (Wants) is
    // passed over. null: no profile with a condition is saved, the question is then the
    // waystone itself (TradeQuery.ForReading); or none wants it (Unwanted), nothing is asked.
    // Where mods are in a tier or totals have a minimum (WaystoneSettings.ByTier), they alone decide.
    public static WaystoneProfile? Choose(WaystoneSettings settings, WaystoneReading reading)
    {
        if (settings.ByTier())
            return settings.TierProfile(reading);
        WaystoneProfile? best = null;
        int bestScore = -1;
        foreach (var profile in settings.Profiles)
        {
            if (profile.ConditionCount() == 0 || !profile.Wants(reading, settings.Tolerance))
                continue;
            int score = profile.Satisfied(reading, settings.Tolerance);
            if (score > bestScore || score == bestScore && profile.Name == settings.Active && best?.Name != settings.Active)
                (best, bestScore) = (profile, score);
        }
        return best;
    }

    // Whether profiles with a condition are saved and none of them wants the waystone.
    // With tiers: whether it has none of their mods and reaches none of the totals.
    public static bool Unwanted(WaystoneSettings settings, WaystoneReading reading)
    {
        if (settings.ByTier())
            return settings.TierProfile(reading) is null;
        var asking = settings.Profiles.Where(p => p.ConditionCount() > 0).ToList();
        return asking.Count > 0 && !asking.Any(p => p.Wants(reading, settings.Tolerance));
    }
}

public enum CorruptedChoice { Any, Yes, No }

// A mod on a profile's list: by its text (WaystoneMod.Text); Min: the value at least this
// high, for a wanted mod with a number.
public sealed record WaystoneModRule(string Text, int? Min = null)
{
    // Looked up, not stored: settings.json keeps the text and the minimum only.
    [System.Text.Json.Serialization.JsonIgnore]
    public WaystoneMod? Mod => WaystoneMods.All.FirstOrDefault(m => m.Text == Text);
}

// The totals of a waystone that make it worth a question, each by itself; null: not looked at.
public sealed record WaystoneMinimums(int? ItemRarity = null, int? PackSize = null, int? MonsterRarity = null, int? Effectiveness = null, int? DropChance = null)
{
    public static readonly WaystoneMinimums None = new();

    public int? Of(WaystoneTotal total) =>
        total switch
        {
            WaystoneTotal.ItemRarity => ItemRarity,
            WaystoneTotal.PackSize => PackSize,
            WaystoneTotal.MonsterRarity => MonsterRarity,
            WaystoneTotal.Effectiveness => Effectiveness,
            _ => DropChance,
        };
}

// The Waystones tab's settings: the profiles, which one is in use, and the tolerance
// (Tolerance, per cent; Market.Tolerance). The live price is switched in Settings.LiveTradePrice.
public sealed record WaystoneSettings
{
    public WaystoneProfile[] Profiles { get; init; } = [];
    public string? Active { get; init; }
    public int Tolerance { get; init; } = Market.Tolerance.Default;

    // The mods in a tier and the minimums of the totals as the player set them; null: the
    // program's own (ModTiers). None in either: the profiles decide.
    public TieredMod[]? Tiers { get; init; }
    public WaystoneMinimums? Minimums { get; init; }

    // The tiers and minimums that count. Methods, these and the ones below: a property would be
    // saved.
    public TieredMod[] TiersInUse() => Tiers ?? ModTiers.Waystone;

    // The tier a mod of the waystone is in, by its value; null: in none.
    public TieredMod? TierOf(WaystoneModReading mod) => ModTiers.Of(TiersInUse(), mod.Mod.Text, mod.Value);

    public WaystoneMinimums MinimumsInUse() => Minimums ?? ModTiers.WaystoneMinimums;

    // Whether tiers decide at a tooltip.
    public bool ByTier() => TiersInUse().Length > 0 || MinimumsInUse() != WaystoneMinimums.None;

    // The minimum of a total the waystone reaches, as it stands: the tolerance is for the price,
    // not for what is worth one. null: it does not, or the total has none.
    public int? Reached(WaystoneReading reading, WaystoneTotal total) =>
        MinimumsInUse().Of(total) is { } minimum && reading.Of(total) >= minimum ? minimum : null;

    // What a waystone is asked for with by its tiers: the totals that reach their minimum and the
    // mods in a tier it has. null: it has neither, and is not asked for.
    public WaystoneProfile? TierProfile(WaystoneReading reading)
    {
        var mods = reading.Mods.Select(m => (Mod: m, Tier: TierOf(m))).Where(m => m.Tier is not null)
            .Select(m => new WaystoneModRule(m.Mod.Mod.Text, m.Mod.Value is null ? m.Tier!.Min : null)).ToArray();
        var profile = new WaystoneProfile
        {
            Name = "S/A",
            ItemRarity = Reached(reading, WaystoneTotal.ItemRarity),
            PackSize = Reached(reading, WaystoneTotal.PackSize),
            MonsterRarity = Reached(reading, WaystoneTotal.MonsterRarity),
            Effectiveness = Reached(reading, WaystoneTotal.Effectiveness),
            DropChance = Reached(reading, WaystoneTotal.DropChance),
            Groups = mods.Length > 0 ? [new(GroupKind.Or, mods)] : [],
        };
        return profile.ConditionCount() > 0 ? profile : null;
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public WaystoneProfile ActiveProfile => Profiles.FirstOrDefault(p => p.Name == Active) ?? Profiles.FirstOrDefault() ?? WaystoneProfile.Empty;

    public bool Equals(WaystoneSettings? other) =>
        other is not null && (Active, Tolerance) == (other.Active, other.Tolerance) && Profiles.SequenceEqual(other.Profiles)
        && Minimums == other.Minimums && (Tiers is null ? other.Tiers is null : other.Tiers is not null && ModTiers.Same(Tiers, other.Tiers));

    public override int GetHashCode() => HashCode.Combine(Active, Tolerance, Profiles.Length);
}
