using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Core.Tablets;
using Poe2Pricer.Core.Waystones;

namespace Poe2Pricer.Tests;

// "Only search if a group matches": which items the trade site is asked for, and which cost no
// request. Each scenario: the groups of the profile, the item under the mouse, asked or not.
// No mod is in a tier here: with one there, the tiers decide (ModTierTests).
public sealed class OnlyMatchingTests : IDisposable
{
    private const bool Asks = true, NoRequest = false;

    private readonly Hovering hovering = new();

    public void Dispose() => hovering.Dispose();

    public static TheoryData<string, string[], string[], bool> Tablets => new()
    {
        {
            "and: both mods there, two others beside them",
            ["and: #% increased Pack Size in Map | #% increased Gold found in Map"],
            ["6% increased Pack Size in Map", "30% increased Gold found in Map", "Map contains an additional Shrine", "Map contains an additional Abyss"],
            Asks
        },
        {
            "and: only the first of the two",
            ["and: #% increased Pack Size in Map | #% increased Gold found in Map"],
            ["6% increased Pack Size in Map", "Map contains an additional Shrine"],
            NoRequest
        },
        {
            "and: only the second of the two",
            ["and: #% increased Pack Size in Map | #% increased Gold found in Map"],
            ["30% increased Gold found in Map", "Map contains an additional Shrine"],
            NoRequest
        },
        {
            "and: four mods, none of them wanted",
            ["and: #% increased Pack Size in Map | #% increased Gold found in Map"],
            ["15% increased Experience gain in Map", "Map contains 2 additional Rare Chests", "Map contains an additional Shrine", "Map contains an additional Abyss"],
            NoRequest
        },
        {
            "and + or: the second group matches alone",
            ["and: #% increased Pack Size in Map | #% increased Gold found in Map", "or: #% increased Pack Size in Map"],
            ["6% increased Pack Size in Map", "Map contains an additional Shrine"],
            Asks
        },
        {
            "and + or: half of the first group, nothing of the second",
            ["and: #% increased Pack Size in Map | #% increased Gold found in Map", "or: #% increased Pack Size in Map"],
            ["30% increased Gold found in Map", "Map contains an additional Shrine"],
            NoRequest
        },
        {
            "or: the last of three",
            ["or: #% increased Pack Size in Map | #% increased Gold found in Map | #% increased Rarity of Items found in Map"],
            ["10% increased Rarity of Items found in Map", "Map contains an additional Shrine"],
            Asks
        },
        {
            "or: none of three",
            ["or: #% increased Pack Size in Map | #% increased Gold found in Map | #% increased Rarity of Items found in Map"],
            ["15% increased Experience gain in Map", "Map contains an additional Shrine"],
            NoRequest
        },
        {
            "or + or: the second group",
            ["or: #% increased Pack Size in Map", "or: #% increased Gold found in Map"],
            ["30% increased Gold found in Map"],
            Asks
        },
        {
            "a mod of similar words is another mod",
            ["or: #% increased Rarity of Items found in Map"],
            ["Map has 18% increased Monster Rarity"],
            NoRequest
        },
        {
            "a mod of this kind of tablet",
            ["or: Map contains an additional Abyss"],
            ["Map contains an additional Abyss"],
            Asks
        },
        {
            "a mod of this kind of tablet, another one like it",
            ["or: Map contains an additional Abyss"],
            ["Map has 30% chance to contain four additional Abysses"],
            NoRequest
        },
        {
            "minimum 30 less 10 %: 27 will do",
            ["or: #% increased Gold found in Map >= 30"],
            ["27% increased Gold found in Map"],
            Asks
        },
        {
            "minimum 30 less 10 %: 26 will not",
            ["or: #% increased Gold found in Map >= 30"],
            ["26% increased Gold found in Map"],
            NoRequest
        },
        {
            "and: both there, one below its minimum",
            ["and: #% increased Pack Size in Map | #% increased Gold found in Map >= 30"],
            ["6% increased Pack Size in Map", "26% increased Gold found in Map"],
            NoRequest
        },
        {
            "not: lacking an unwanted mod is no match",
            ["or: #% increased Pack Size in Map", "not: #% increased Experience gain in Map"],
            ["30% increased Gold found in Map"],
            NoRequest
        },
        {
            "not: an unwanted mod beside a wanted one prevents nothing",
            ["or: #% increased Pack Size in Map", "not: #% increased Experience gain in Map"],
            ["6% increased Pack Size in Map", "15% increased Experience gain in Map"],
            Asks
        },
        {
            "only a not group: nothing to match by, asked as without the tick",
            ["not: #% increased Experience gain in Map"],
            ["30% increased Gold found in Map"],
            Asks
        },
        {
            "a tablet without mods",
            ["or: #% increased Pack Size in Map"],
            [],
            NoRequest
        },
    };

    [Theory]
    [MemberData(nameof(Tablets))]
    public async Task Tablet(string scenario, string[] groups, string[] item, bool asks) =>
        Costs(asks, await hovering.Over(Written.Tablet("Abyss Tablet", item), AbyssProfile(groups, ticked: true)), scenario);

    [Theory]
    [MemberData(nameof(Tablets))]
    public async Task Tablet_with_the_tick_off_is_always_asked_for(string scenario, string[] groups, string[] item, bool _) =>
        Costs(Asks, await hovering.Over(Written.Tablet("Abyss Tablet", item), AbyssProfile(groups, ticked: false)), scenario);

    [Theory]
    [MemberData(nameof(Tablets))]
    public async Task Tablet_with_the_force_key_is_always_asked_for(string scenario, string[] groups, string[] item, bool _) =>
        Costs(Asks, await hovering.Over(Written.Tablet("Abyss Tablet", item), AbyssProfile(groups, ticked: true), exact: true), scenario);

    [Fact]
    public async Task Tablet_of_a_kind_without_a_profile_is_asked_for() =>
        Costs(Asks, await hovering.Over(Written.Tablet("Breach Tablet", "15% increased Experience gain in Map"), AbyssProfile(["or: #% increased Pack Size in Map"], ticked: true)), "Breach Tablet");

    [Fact]
    public async Task A_tablet_seen_before_costs_no_second_request()
    {
        var settings = AbyssProfile(["or: #% increased Pack Size in Map"], ticked: true);
        var wanted = Written.Tablet("Abyss Tablet", "6% increased Pack Size in Map");
        await hovering.Over(wanted, settings);
        await hovering.Over(Written.Tablet("Abyss Tablet", "Map contains an additional Shrine"), settings);
        int before = hovering.Site.Requests;
        Assert.NotNull((await hovering.Over(wanted, settings)).Price);
        Assert.Equal(before, hovering.Site.Requests);
    }

    public static TheoryData<string, string[], string[], bool> Waystones => new()
    {
        {
            "or: one of two",
            ["or: Monsters deal #% of Damage as Extra Fire | Monsters are Armoured"],
            ["Monsters are Armoured", "25% more Monster Life"],
            Asks
        },
        {
            "or: the same words with another element",
            ["or: Monsters deal #% of Damage as Extra Fire"],
            ["Monsters deal 18% of Damage as Extra Cold", "25% more Monster Life"],
            NoRequest
        },
        {
            "and: one of two",
            ["and: Monsters deal #% of Damage as Extra Fire | Monsters are Armoured"],
            ["Monsters are Armoured", "25% more Monster Life"],
            NoRequest
        },
        {
            "item rarity 50 less 10 %: 45 will do without any mod of the groups",
            ["item rarity >= 50", "or: Monsters are Armoured"],
            ["Item Rarity: +45%", "25% more Monster Life"],
            Asks
        },
        {
            "item rarity 50 less 10 %: 44 will not",
            ["item rarity >= 50", "or: Monsters are Armoured"],
            ["Item Rarity: +44%", "25% more Monster Life"],
            NoRequest
        },
        {
            "a value the waystone does not show",
            ["monster rarity >= 40"],
            ["Item Rarity: +80%", "25% more Monster Life"],
            NoRequest
        },
        {
            "the tier alone is no match",
            ["tier >= 15", "or: Monsters are Armoured"],
            ["25% more Monster Life"],
            NoRequest
        },
        {
            "only a tier: nothing to match by, asked as without the tick",
            ["tier >= 15"],
            ["25% more Monster Life"],
            Asks
        },
    };

    [Theory]
    [MemberData(nameof(Waystones))]
    public async Task Waystone(string scenario, string[] profile, string[] item, bool asks) =>
        Costs(asks, await hovering.Over(Written.Waystone(item), WaystoneProfiles(Written.WaystoneProfile("a", onlyMatching: true, profile))), scenario);

    [Theory]
    [MemberData(nameof(Waystones))]
    public async Task Waystone_with_the_tick_off_is_always_asked_for(string scenario, string[] profile, string[] item, bool _) =>
        Costs(Asks, await hovering.Over(Written.Waystone(item), WaystoneProfiles(Written.WaystoneProfile("a", onlyMatching: false, profile))), scenario);

    [Theory]
    [MemberData(nameof(Waystones))]
    public async Task Waystone_with_the_force_key_is_always_asked_for(string scenario, string[] profile, string[] item, bool _) =>
        Costs(Asks, await hovering.Over(Written.Waystone(item), WaystoneProfiles(Written.WaystoneProfile("a", onlyMatching: true, profile)), exact: true), scenario);

    [Theory]
    [InlineData("Monsters are Armoured", true, Asks)] // the first profile
    [InlineData("Monsters are Evasive", true, Asks)] // the second
    [InlineData("25% more Monster Life", true, NoRequest)] // neither
    [InlineData("25% more Monster Life", false, Asks)] // the second is not ticked and wants every waystone
    public async Task Waystone_with_two_profiles(string item, bool secondTicked, bool asks) =>
        Costs(asks, await hovering.Over(Written.Waystone(item), WaystoneProfiles(
            Written.WaystoneProfile("first", onlyMatching: true, "tier >= 15", "or: Monsters are Armoured"),
            Written.WaystoneProfile("second", onlyMatching: secondTicked, "or: Monsters are Evasive"))), item);

    // The first profile fits as well as the second (its tier) and would be taken, being the first:
    // the search would then leave out the one mod that made the waystone worth a request.
    [Fact]
    public void Waystone_is_searched_with_the_profile_that_wants_it()
    {
        var settings = WaystoneProfiles(
            Written.WaystoneProfile("first", onlyMatching: true, "tier >= 15", "or: Monsters are Armoured"),
            Written.WaystoneProfile("second", onlyMatching: true, "or: Monsters are Evasive"));
        Assert.Equal("second", WaystoneProfile.Choose(settings.Waystones, Written.Waystone("Monsters are Evasive"))?.Name);
    }

    // asks: a price stands at the tooltip and the site had a request; else "✗", and it had none.
    private void Costs(bool asks, Shown shown, string scenario)
    {
        Assert.True(asks == hovering.Site.Requests > 0, $"{scenario}: {hovering.Site.Requests} requests");
        Assert.Equal(asks ? null : "✗", shown.Mark);
        Assert.Equal(asks, shown.Price is not null);
        Assert.Equal(!asks, shown.Status.Contains(Texts.Get("TooltipUnwanted")));
    }

    private static Settings AbyssProfile(string[] groups, bool ticked) =>
        new() { LiveTradePrice = true, Tablets = new TabletSettings { Profiles = [new() { Kind = "Abyss Tablet", Groups = Written.TabletGroups(groups), OnlyMatching = ticked }], Tiers = TabletMods.Kinds.Select(k => new KindTiers(k.Name, [])).ToArray() } };

    private static Settings WaystoneProfiles(params WaystoneProfile[] profiles) =>
        new() { LiveTradePrice = true, Waystones = new WaystoneSettings { Profiles = profiles, Tiers = [], Minimums = WaystoneMinimums.None } };
}
