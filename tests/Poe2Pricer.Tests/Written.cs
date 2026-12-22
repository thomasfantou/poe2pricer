using Poe2Pricer.Core.Market;
using Poe2Pricer.Core.Tablets;
using Poe2Pricer.Core.Waystones;

namespace Poe2Pricer.Tests;

// Profiles and items written down as text, for the scenarios.
// A group as in the tabs, its mods as the lists there name them, "|" between them and a
// minimum after ">=":  "or: #% increased Pack Size in Map | #% increased Gold found in Map >= 30"
// An item as its tooltip says it: "6% increased Pack Size in Map".
// A line the program does not know fails the test: a typing error must not pass for "no match".
internal static class Written
{
    public static ModGroup<TabletModRule>[] TabletGroups(IEnumerable<string> lines) =>
        lines.Select(l => Group(l, (text, min) => new TabletModRule(text, min), rule => rule.Mod is not null)).ToArray();

    // Beside groups a waystone's profile takes "tier >= 15", "item rarity >= 50" and "monster rarity >= 40".
    public static WaystoneProfile WaystoneProfile(string name, bool onlyMatching, params string[] lines)
    {
        var profile = new WaystoneProfile { Name = name, OnlyMatching = onlyMatching };
        foreach (var line in lines)
            profile = line.Split(" >= ") switch
            {
                ["tier", var n] => profile with { TierMin = int.Parse(n) },
                ["item rarity", var n] => profile with { ItemRarity = int.Parse(n) },
                ["monster rarity", var n] => profile with { MonsterRarity = int.Parse(n) },
                _ => profile with { Groups = [.. profile.Groups, Group(line, (text, min) => new WaystoneModRule(text, min), rule => rule.Mod is not null)] },
            };
        return profile;
    }

    // A tier as "S: #% increased Pack Size in Map", from a value on as "S >= 6: #% increased …".
    public static TieredMod[] Tiers(IEnumerable<string> lines, Func<string, bool> known) =>
        lines.Select(l =>
        {
            int colon = l.IndexOf(": ");
            var (letter, mod) = (l[..colon].Split(" >= "), l[(colon + 2)..]);
            Assert.True(known(mod), "no such mod: " + mod);
            return new TieredMod(mod, Enum.Parse<ModTier>(letter[0]), letter.Length > 1 ? int.Parse(letter[1]) : null);
        }).ToArray();

    public static TabletReading Tablet(string kind, params string[] mods)
    {
        var tablet = TabletTooltip.Parse(["Some Name", kind, "Tablet", "10 uses remaining", .. mods, "Can be used in a personal Map Device to add modifiers to a Map."]);
        Assert.NotNull(tablet);
        Assert.Empty(tablet.Unread);
        Assert.Equal(mods, tablet.Mods.Select(m => m.Line));
        return tablet;
    }

    // Tier 15; the lines are its values ("Item Rarity: +45%") and its mods.
    public static WaystoneReading Waystone(params string[] lines)
    {
        var waystone = WaystoneTooltip.Parse(["Some Name", "Waystone (Tier 15)", "Revives Available: 0", .. lines, "Can be used in a Map Device, allowing you to enter a Map."]);
        Assert.NotNull(waystone);
        Assert.Empty(waystone.Unread);
        Assert.Equal(lines.Where(l => !l.Contains(": ")), waystone.Mods.Select(m => m.Line));
        return waystone;
    }

    private static ModGroup<TRule> Group<TRule>(string line, Func<string, int?, TRule> rule, Func<TRule, bool> known)
    {
        int colon = line.IndexOf(": ");
        var rules = line[(colon + 2)..].Split(" | ").Select(m => m.Split(" >= ")).Select(m => rule(m[0], m.Length > 1 ? int.Parse(m[1]) : null)).ToArray();
        Assert.All(rules, r => Assert.True(known(r), $"no such mod: {r}"));
        return new(Enum.Parse<GroupKind>(line[..colon], ignoreCase: true), rules);
    }
}
