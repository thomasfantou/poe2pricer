using Poe2Pricer.Core;
using Poe2Pricer.Core.Gear;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Tests;

// The table of gear mods and the list of those that are marked.
public sealed class GearTiersTests
{
    private static GearMod Mod(string itemClass, string text) => GearMods.Class(itemClass)!.Mods.Single(m => m.Text == text);

    [Theory]
    [InlineData("Bow", "#% increased Physical Damage", "170-179 155-169 135-154")]
    [InlineData("Boots", "#% increased Movement Speed", "35 30 25")]
    [InlineData("Bow", "Adds # to # Physical Damage", "26-39,44-66 21-31,36-53 16-24,28-42")]
    [InlineData("Amulet", "+# to Level of all Projectile Skills", "3 2 1")]
    public void The_table_has_the_best_tier_first(string itemClass, string text, string first) =>
        Assert.Equal(first, string.Join(' ', Mod(itemClass, text).Tiers.Take(3).Select(t => string.Join(',', t.Rolls))));

    [Theory]
    [InlineData("Bow", "Gemini Bow", "TYRANNICAL GEMINI BOW OF THE VAMPIRE")]
    [InlineData("Boots", "Daggerfoot Shoes", "WOE TRAIL", "DAGGERFOOT SHOES")]
    [InlineData("Boots", "Daggerfoot Shoes", "WOE TRAIL", "DACCERFOOT SHOES")] // so read off the user's screen
    [InlineData("Wand", "Siphoning Wand", "EMPYREAN BRANCH", "SIPHONING WAND")]
    [InlineData("TrapTool", "Arsonist's Trap", "HEAVY ARSONIST'S TRAP")]
    [InlineData("One Hand Sword", "Sabre", "KEEN SABRE OF SKILL")]
    [InlineData(null, null, "WAYSTONE (TIER 15)")]
    [InlineData(null, null, "OVERSEER TABLET")]
    [InlineData(null, null, "DOOM SPARK", "RUBY")]
    [InlineData(null, null, "SEETHING ULTIMATE LIFE FLASK OF THE SABREUR")]
    [InlineData(null, null)]
    public void The_title_names_the_base(string? itemClass, string? name, params string[] title)
    {
        var found = GearMods.OfTitle(title);
        Assert.Equal((itemClass, name), (found?.Class.Id, found?.Base));
    }

    // The mods of the spec's table, "S/A on magic, S/A on rare": from which tier each counts.
    [Theory]
    [InlineData("Bow", "#% increased Physical Damage", "2/3 1/-")]
    [InlineData("Dagger", "Adds # to # Physical Damage", "2/3 1/-")]
    [InlineData("TrapTool", "+# to Level of all Trap Skills", "2/3 1/-")]
    [InlineData("Spear", "+# to Level of all Melee Skills", "2/3 1/-")]
    [InlineData("Spear", "+# to Level of all Projectile Skills", "2/3 1/-")]
    [InlineData("Crossbow", "#% increased Physical Damage\n+# to Accuracy Rating", "-/2 -/1")]
    [InlineData("Spear", "+# to Accuracy Rating", "2/3 1/-")]
    [InlineData("Bow", "+# to Accuracy Rating", null)]
    [InlineData("Bow", "Bow Attacks have +#% Surpassing chance to fire an additional Projectile", "2/3 1/-")]
    [InlineData("Staff", "+# to Level of all Spell Skills", "2/3 1/-")]
    [InlineData("Wand", "+# to Level of all Spell Skills", "2/- 1/-")]
    [InlineData("Wand", "+# to Level of all Cold Spell Skills", "2/3 1/-")]
    [InlineData("Sceptre", "#% increased Spirit", "2/3 1/-")]
    [InlineData("Boots", "#% increased Movement Speed", "2/3 1/-")]
    [InlineData("Amulet", "+# to Spirit", "2/3 1/-")]
    [InlineData("Amulet", "+# to Level of all Minion Skills", "2/- 1/-")]
    [InlineData("Body Armour", "+# to Spirit", "-/2 -/1")]
    [InlineData("Gloves", "#% increased Attack Speed", "-/1 -/1")]
    [InlineData("Helmet", "+# to Level of all Minion Skills", "-/1 -/1")]
    [InlineData("Quiver", "Bow Attacks have +#% Surpassing chance to fire an additional Projectile", "-/1 -/1")]
    public void The_list_comes_with_these_tiers(string itemClass, string text, string? tiers)
    {
        var rule = new GearSettings().RulesOf(itemClass).SingleOrDefault(r => r.Text == text);
        string Of(int? tier) => tier?.ToString() ?? "-";
        Assert.Equal(tiers, rule is null ? null : $"{Of(rule.MagicS)}/{Of(rule.MagicA)} {Of(rule.RareS)}/{Of(rule.RareA)}");
    }

    [Fact]
    public void Every_mod_on_the_list_can_roll_on_its_item_type()
    {
        Assert.DoesNotContain(GearTiers.Shipped, r => GearMods.Class(r.Class)?.Mod(r.Kind, r.Text) is not { } mod || new[] { r.MagicS, r.MagicA, r.RareS, r.RareA }.Any(t => t > mod.Tiers.Length));
        Assert.DoesNotContain(GearTiers.Shipped.GroupBy(r => (r.Class, r.Kind, r.Text)), g => g.Count() > 1);
        Assert.All(new[] { "Ring", "Belt", "Focus", "Buckler", "Targe", "CrestShield", "TowerShield" }, c => Assert.Empty(new GearSettings().RulesOf(c)));
    }

    [Theory]
    [InlineData(false, 1, ModTier.S)]
    [InlineData(false, 2, ModTier.S)]
    [InlineData(false, 3, ModTier.A)]
    [InlineData(false, 4, null)]
    [InlineData(true, 1, ModTier.S)]
    [InlineData(true, 2, null)]
    public void A_magic_item_is_marked_further_down_than_a_rare_one(bool rare, int tier, ModTier? mark) =>
        Assert.Equal(mark, new GearRule("Bow", "prefix", "x", 2, 3, 1).Mark(rare, tier));

    [Fact]
    public void Only_what_the_player_changed_is_stored()
    {
        var shipped = new GearSettings().RulesOf("Boots");
        Assert.Empty(new GearSettings().With("Boots", shipped).Changed);

        // One mod changed, one added: two entries, and the other item types follow the list.
        var physical = new GearSettings().RulesOf("Bow");
        var changed = physical.Select(r => r.Text == "#% increased Physical Damage" ? r with { RareA = 2 } : r).Append(new GearRule("Bow", "suffix", "#% increased Attack Speed", RareS: 1));
        var settings = new GearSettings().With("Bow", changed);
        Assert.Equal(2, settings.Changed.Length);
        Assert.Equal(changed.ToHashSet(), settings.RulesOf("Bow").ToHashSet());
        Assert.Equal(shipped, settings.RulesOf("Boots"));

        // Cleared, saved, loaded: nothing is marked on bows; put back: nothing is stored.
        string file = Path.Combine(Path.GetTempPath(), $"poe2pricer-gear-{Guid.NewGuid():N}.json");
        try
        {
            (new Settings() with { Gear = settings.With("Bow", []) }).Save(file);
            var loaded = Settings.Load(file, out var problem);
            Assert.Null(problem);
            Assert.Empty(loaded.Gear.RulesOf("Bow"));
            Assert.Equal(settings.With("Bow", []), loaded.Gear);
            Assert.Empty(loaded.Gear.With("Bow", physical).Changed);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
