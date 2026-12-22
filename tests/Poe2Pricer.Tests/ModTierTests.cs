using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Core.Tablets;
using Poe2Pricer.Core.Waystones;

namespace Poe2Pricer.Tests;

// The mods in tier S or A decide whether the trade site is asked, and for what. Each scenario:
// the tiers, the item under the mouse, and the mods the search names, each with its minimum (the
// item's own value less 10 %); none: no request at all.
public sealed class ModTierTests : IDisposable
{
    private static readonly string[] NoRequest = [];

    private readonly Hovering hovering = new();

    public void Dispose() => hovering.Dispose();

    public static TheoryData<string, string[], string[], string[]> Tablets => new()
    {
        {
            "one S mod among four: it alone is searched",
            ["S: #% increased Pack Size in Map", "A: #% increased Gold found in Map"],
            ["6% increased Pack Size in Map", "15% increased Experience gain in Map", "Map contains an additional Shrine", "Map has 80% increased chance to contain Essences"],
            ["#% increased Pack Size in Map >= 6"]
        },
        {
            "one A mod alone will do",
            ["S: #% increased Pack Size in Map", "A: #% increased Gold found in Map"],
            ["30% increased Gold found in Map", "Map contains an additional Shrine"],
            ["#% increased Gold found in Map >= 27"]
        },
        {
            "S and A together: both are searched, the rest is not",
            ["S: #% increased Pack Size in Map", "A: #% increased Gold found in Map", "A: Map contains an additional Shrine"],
            ["6% increased Pack Size in Map", "30% increased Gold found in Map", "Map has 80% increased chance to contain Essences"],
            ["#% increased Pack Size in Map >= 6", "#% increased Gold found in Map >= 27"]
        },
        {
            "a mod without a number",
            ["S: Abyss Pits in Map are twice as likely to have Rewards"],
            ["15% increased Experience gain in Map", "Abyss Pits in Map are twice as likely to have Rewards"],
            ["Abyss Pits in Map are twice as likely to have Rewards"]
        },
        {
            "four mods, none in a tier",
            ["S: #% increased Pack Size in Map", "A: #% increased Gold found in Map"],
            ["15% increased Experience gain in Map", "10% increased Rarity of Items found in Map", "Map contains an additional Shrine", "Map has 80% increased chance to contain Essences"],
            NoRequest
        },
        {
            "a mod of similar words is another mod",
            ["S: #% increased Rarity of Items found in Map"],
            ["Map has 18% increased Monster Rarity"],
            NoRequest
        },
        {
            "a roll at the value it counts from",
            ["S >= 6: #% increased Pack Size in Map"],
            ["6% increased Pack Size in Map", "30% increased Gold found in Map"],
            ["#% increased Pack Size in Map >= 6"]
        },
        {
            "a roll one below it: the tolerance does not help it over",
            ["S >= 30: #% increased Gold found in Map"],
            ["29% increased Gold found in Map"],
            NoRequest
        },
        {
            "below S and good enough for A",
            ["S >= 33: #% increased Gold found in Map", "A >= 28: #% increased Gold found in Map"],
            ["30% increased Gold found in Map"],
            ["#% increased Gold found in Map >= 27"]
        },
        {
            "one reaches its value and one does not: only the first is searched",
            ["S >= 7: #% increased Pack Size in Map", "A >= 28: #% increased Gold found in Map"],
            ["6% increased Pack Size in Map", "30% increased Gold found in Map"],
            ["#% increased Gold found in Map >= 27"]
        },
        {
            "a count of two where two is asked for",
            ["S >= 2: Map has # additional random Modifier"],
            ["Map has 2 additional random Modifiers"],
            ["Map has # additional random Modifier >= 2"]
        },
        {
            "a count of one in words where two is asked for",
            ["S >= 2: Map has # additional random Modifier"],
            ["Map has an additional random Modifier"],
            NoRequest
        },
        {
            "a count of one, any will do: searched without a value",
            ["S: Map has # additional random Modifier"],
            ["Map has an additional random Modifier"],
            ["Map has # additional random Modifier"]
        },
        {
            "a tablet without mods",
            ["S: #% increased Pack Size in Map"],
            [],
            NoRequest
        },
    };

    [Theory]
    [MemberData(nameof(Tablets))]
    public async Task Tablet(string scenario, string[] tiers, string[] item, string[] searched)
    {
        var shown = await hovering.Over(Written.Tablet("Abyss Tablet", item), Abyss(tiers));
        Costs(searched, shown, scenario, id => TabletMods.All.First(m => m.Trade == id).Text);
        // A tablet nearly used up is not worth a new one: the uses it has left go along.
        if (searched.Length > 0)
            Assert.Contains("\"" + TabletTradeQuery.UsesStat + "\",\"value\":{\"min\":10}", hovering.Site.Search!.ToJsonString());
    }

    public static TheoryData<string, string[], string[], string[]> Waystones => new()
    {
        {
            "one S mod among three",
            ["S: Monsters deal #% of Damage as Extra Fire", "A: Monsters are Armoured"],
            ["Item Rarity: +45%", "Monsters deal 20% of Damage as Extra Fire", "25% more Monster Life", "Monsters are Evasive"],
            ["Monsters deal #% of Damage as Extra Fire >= 18"]
        },
        {
            "S and A together",
            ["S: Monsters deal #% of Damage as Extra Fire", "A: Monsters are Armoured"],
            ["Monsters deal 20% of Damage as Extra Fire", "Monsters are Armoured", "25% more Monster Life"],
            ["Monsters deal #% of Damage as Extra Fire >= 18", "Monsters are Armoured"]
        },
        {
            "from a value on: the top roll of a mod",
            ["S >= 26: #% more Monster Life", "A >= 20: Monsters deal #% of Damage as Extra Fire"],
            ["Monsters deal 19% of Damage as Extra Fire", "28% more Monster Life"],
            ["#% more Monster Life >= 26"]
        },
        {
            "none in a tier, whatever its item rarity",
            ["S: Monsters deal #% of Damage as Extra Fire"],
            ["Item Rarity: +90%", "Monsters deal 20% of Damage as Extra Cold", "25% more Monster Life"],
            NoRequest
        },
    };

    [Theory]
    [MemberData(nameof(Waystones))]
    public async Task Waystone(string scenario, string[] tiers, string[] item, string[] searched) =>
        Costs(searched, await hovering.Over(Written.Waystone(item), Tier15(tiers)), scenario, id => WaystoneMods.All.First(m => m.Trade == id).Text);

    // The minimums the program ships: item rarity 55, monster rarity 55, effectiveness 29, drop
    // chance 105. Searched: the totals by the site's names, each less 10 %.
    public static TheoryData<string, string[], string[]> Totals => new()
    {
        { "effectiveness just there", ["Monster Effectiveness: +29%"], ["map_magic_monsters >= 27"] },
        { "one under: the tolerance does not help it over", ["Monster Effectiveness: +28%"], NoRequest },
        { "monster rarity", ["Monster Rarity: +67%"], ["map_rare_monsters >= 61"] },
        { "item rarity", ["Item Rarity: +60%"], ["map_iir >= 54"] },
        { "drop chance", ["Waystone Drop Chance: +120%"], ["map_bonus >= 108"] },
        { "a total too low is not searched along", ["Item Rarity: +15%", "Pack Size: +16%", "Monster Effectiveness: +40%", "Waystone Drop Chance: +90%"], ["map_magic_monsters >= 36"] },
        { "two that are there", ["Monster Rarity: +60%", "Monster Effectiveness: +40%"], ["map_rare_monsters >= 54", "map_magic_monsters >= 36"] },
        { "a cheap one: each total is there, none high", ["Item Rarity: +52%", "Pack Size: +27%", "Monster Rarity: +43%", "Monster Effectiveness: +28%", "Waystone Drop Chance: +100%"], NoRequest },
        { "pack size has no minimum", ["Pack Size: +41%"], NoRequest },
        { "no total at all", [], NoRequest },
    };

    [Theory]
    [MemberData(nameof(Totals))]
    public async Task Waystone_by_its_totals(string scenario, string[] totals, string[] searched)
    {
        var shown = await hovering.Over(Written.Waystone([.. totals, "Monsters are Armoured", "25% more Monster Life"]), new Settings { LiveTradePrice = true });
        Assert.True(searched.Length > 0 == hovering.Site.Requests > 0, $"{scenario}: {hovering.Site.Requests} requests");
        Assert.Equal(searched.Length > 0 ? null : "✗", shown.Mark);
        if (searched.Length == 0)
            return;
        var map = hovering.Site.Search!["query"]!["filters"]!["map_filters"]!["filters"]!.AsObject();
        Assert.Equal(searched.Order(), map.Where(f => f.Key != "map_tier").Select(f => $"{f.Key} >= {f.Value!["min"]}").Order());
        Assert.Empty(Searched(id => id));
    }

    [Fact]
    public async Task Waystone_with_a_mod_in_a_tier_needs_no_total()
    {
        var settings = Tier15(["S: Monsters are Armoured"]);
        settings = settings with { Waystones = settings.Waystones with { Minimums = new(Effectiveness: 29) } };
        Assert.NotNull((await hovering.Over(Written.Waystone("Monster Effectiveness: +13%", "Monsters are Armoured"), settings)).Price);
        Assert.Equal(["Monsters are Armoured"], Searched(id => WaystoneMods.All.First(m => m.Trade == id).Text));
    }

    // Neither a minimum nor a tier: the profile asks as before.
    [Fact]
    public async Task Waystone_without_minimums_and_tiers_goes_by_its_profile()
    {
        var settings = Tier15([]);
        settings = settings with { Waystones = settings.Waystones with { Profiles = [new() { Name = "a", PackSize = 10 }] } };
        Assert.NotNull((await hovering.Over(Written.Waystone("Pack Size: +16%"), settings)).Price);
    }

    [Fact]
    public async Task The_force_key_asks_for_the_whole_item()
    {
        await hovering.Over(Written.Tablet("Abyss Tablet", "15% increased Experience gain in Map", "Map contains an additional Shrine"), Abyss(["S: #% increased Pack Size in Map"]), exact: true);
        Assert.Equal(2, Searched(id => TabletMods.All.First(m => m.Trade == id).Text).Length);
    }

    [Theory]
    [InlineData("Breach Tablet", "Unstable Breaches in Map spawn an additional Rare Monster when Stabilised", 1)]
    [InlineData("Breach Tablet", "Unstable Breaches in Map spawn 2 additional Rare Monsters when Stabilised", 2)]
    [InlineData("Breach Tablet", "Unstable Breaches in Map spawn additional Rare Monsters when Stabilised", null)] // the number lost
    [InlineData("Ritual Tablet", "Ritual Altars in Map allow rerolling Favours an additional time", 1)]
    [InlineData("Expedition Tablet", "The first unearthed Runic Monster will be a Rare Monster in Map", 1)]
    [InlineData("Expedition Tablet", "The first unearthed Runic Monsters will be Rare Monsters in Map", null)] // the number lost
    [InlineData("Overseer Tablet", "Map contains an additional Azmeri Spirit", 1)]
    public void A_count_of_one_is_read_from_its_words(string kind, string line, int? value) => Assert.Equal(value, Assert.Single(Written.Tablet(kind, line).Mods).Value);

    // The shipped tiers: more Rare Monsters from unstable Breaches are S from 2, A at 1. With the
    // number lost it is the A.
    [Theory]
    [InlineData("an additional Rare Monster", ModTier.A, "")]
    [InlineData("2 additional Rare Monsters", ModTier.S, " >= 2")]
    [InlineData("additional Rare Monsters", ModTier.A, "")]
    public async Task Breach_rares_as_shipped(string count, ModTier tier, string searched)
    {
        var tablet = Written.Tablet("Breach Tablet", $"Unstable Breaches in Map spawn {count} when Stabilised");
        Assert.Equal(tier, new TabletSettings().TierOf(tablet.Kind, Assert.Single(tablet.Mods))?.Tier);
        Assert.NotNull((await hovering.Over(tablet, new Settings { LiveTradePrice = true })).Price);
        Assert.Equal([Rares + searched], Searched(id => TabletMods.All.First(m => m.Trade == id).Text));
    }

    // S from 2 and no A: 1 is in no tier. The number lost: asked for all the same, with the least
    // the tier asks for.
    [Theory]
    [InlineData("an additional Rare Monster", false)]
    [InlineData("2 additional Rare Monsters", true)]
    [InlineData("additional Rare Monsters", true)]
    public async Task A_count_below_its_value_does_not_count_and_one_not_read_does(string count, bool counts)
    {
        var settings = new Settings { LiveTradePrice = true, Tablets = new() { Tiers = [new("Breach Tablet", [new(Rares, ModTier.S, 2)])] } };
        var shown = await hovering.Over(Written.Tablet("Breach Tablet", $"Unstable Breaches in Map spawn {count} when Stabilised"), settings);
        Assert.Equal((counts ? null : "✗", counts), (shown.Mark, hovering.Site.Requests > 0));
        if (counts)
            Assert.Equal([Rares + " >= 2"], Searched(id => TabletMods.All.First(m => m.Trade == id).Text));
    }

    private const string Rares = "Unstable Breaches in Map spawn # additional Rare Monsters when Stabilised";

    [Fact]
    public async Task Tiers_go_before_the_groups()
    {
        // The groups want Gold and would ask; the tiers do not know it.
        var settings = Abyss(["S: #% increased Pack Size in Map"]);
        settings = settings with { Tablets = settings.Tablets with { Profiles = [new() { Kind = "Abyss Tablet", Groups = Written.TabletGroups(["or: #% increased Gold found in Map"]) }] } };
        var shown = await hovering.Over(Written.Tablet("Abyss Tablet", "30% increased Gold found in Map"), settings);
        Assert.Equal(("✗", 0), (shown.Mark, hovering.Site.Requests));
    }

    [Fact]
    public async Task Tiers_of_one_kind_are_not_those_of_another()
    {
        var settings = Abyss(["S: #% increased Pack Size in Map"]);
        settings = settings with { Tablets = settings.Tablets with { Tiers = [.. settings.Tablets.Tiers, new("Breach Tablet", Written.Tiers(["S: #% increased Gold found in Map"], _ => true))] } };
        Assert.Equal("✗", (await hovering.Over(Written.Tablet("Breach Tablet", "6% increased Pack Size in Map"), settings)).Mark);
        Assert.NotNull((await hovering.Over(Written.Tablet("Abyss Tablet", "6% increased Pack Size in Map"), settings)).Price);
    }

    // The tiers shipped with the program: every line one the kind can roll, none twice.
    [Fact]
    public void The_default_tiers_name_mods_there_are()
    {
        Assert.All(TabletMods.Kinds, kind =>
        {
            var tiers = ModTiers.Tablet(kind.Name);
            Assert.All(tiers, t => Assert.Contains(TabletMods.For(kind), m => m.Text == t.Text));
            Assert.Equal(tiers.Length, tiers.Select(t => (t.Text, t.Tier)).Distinct().Count());
            // A value to count from is one the mod rolls.
            Assert.All(tiers.Where(t => t.Min is not null), t => Assert.InRange(t.Min!.Value, 1, TabletMods.For(kind).First(m => m.Text == t.Text).Max ?? 0));
        });
        Assert.All(ModTiers.Waystone, t => Assert.Contains(WaystoneMods.All, m => m.Text == t.Text));
        Assert.Equal(new WaystoneMinimums(ItemRarity: 55, MonsterRarity: 55, Effectiveness: 29, DropChance: 105), ModTiers.WaystoneMinimums);
    }

    private void Costs(string[] searched, Shown shown, string scenario, Func<string, string> textOf)
    {
        if (searched.Length == 0)
        {
            Assert.True(hovering.Site.Requests == 0, $"{scenario}: {hovering.Site.Requests} requests");
            Assert.Equal((null, "✗"), (shown.Price, shown.Mark));
            return;
        }
        Assert.NotNull(shown.Price);
        Assert.Equal(searched.Order(), Searched(textOf).Order());
    }

    // The mods of the last search as text, with their minimum.
    private string[] Searched(Func<string, string> textOf) =>
        (hovering.Site.Search!["query"]!["stats"]?.AsArray() ?? []).SelectMany(g => g!["filters"]!.AsArray())
            .Select(f => (Id: f!["id"]!.GetValue<string>(), Min: f["value"]?["min"]?.GetValue<int>()))
            .Where(f => !f.Id.StartsWith("pseudo.")).Select(f => textOf(f.Id) + (f.Min is { } min ? $" >= {min}" : "")).ToArray();

    private static Settings Abyss(string[] tiers) =>
        new() { LiveTradePrice = true, Tablets = new() { Tiers = [new("Abyss Tablet", Written.Tiers(tiers, text => TabletMods.For(TabletMods.KindNamed("Abyss Tablet")!).Any(m => m.Text == text)))] } };

    private static Settings Tier15(string[] tiers) =>
        new() { LiveTradePrice = true, Waystones = new() { Tiers = Written.Tiers(tiers, text => WaystoneMods.All.Any(m => m.Text == text)), Minimums = WaystoneMinimums.None } };
}
