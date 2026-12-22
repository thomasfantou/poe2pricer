using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Core.Tablets;
using Poe2Pricer.Core.Waystones;
using Poe2Pricer.Ui.ViewModels;

namespace Poe2Pricer.Tests;

// The section "Mod tiers" of both tabs, and what settings.json keeps of it.
public sealed class ModTierTabTests
{
    private const string Pack = "#% increased Pack Size in Map", Gold = "#% increased Gold found in Map";

    private static TierRowViewModel Row(TierListViewModel tiers, string mod) => tiers.Rows.Single(r => r.Mod.ModText == mod);

    [Fact]
    public void A_letter_pressed_again_or_the_other_one_changes_the_tier()
    {
        var row = Row(new TabletsViewModel(new(), _ => { }).Tiers, Pack);
        row.S.On = true;
        Assert.Equal((true, false), (row.S.On, row.A.On));
        row.A.On = true;
        Assert.Equal((false, true), (row.S.On, row.A.On));
        row.A.On = false;
        Assert.Null(row.Tier);
    }

    private const string Rares = "Unstable Breaches in Map spawn # additional Rare Monsters when Stabilised", Rerolls = "Ritual Altars in Map allow rerolling Favours # additional times";

    private static TabletsViewModel Tab(string kind, Action<TabletSettings>? store = null, TabletSettings? settings = null) => new(settings ?? new(), _ => { }, store: store) { SelectedKind = kind };

    [Fact]
    public void With_a_value_on_one_letter_the_other_can_be_pressed_too()
    {
        TabletSettings? stored = null;
        var tab = Tab("Ritual Tablet", s => stored = s);
        var row = Row(tab.Tiers, Rerolls);
        (row.S.On, row.A.On) = (false, false);
        row.S.On = true;
        row.S.Text = "3";
        row.A.On = true;
        Assert.Equal((true, true), (row.S.On, row.A.On));
        tab.SaveProfileCommand.Execute(null);
        Assert.Equal([new(Rerolls, ModTier.S, 3), new(Rerolls, ModTier.A)], stored!.TiersOf("Ritual Tablet").Where(t => t.Text == Rerolls));

        var again = Row(Tab("Ritual Tablet", settings: stored).Tiers, Rerolls);
        Assert.Equal((true, "3", true, ""), (again.S.On, again.S.Text, again.A.On, again.A.Text));
    }

    [Fact]
    public void The_value_stands_beside_a_pressed_letter_of_a_mod_that_rolls()
    {
        var tiers = Tab("Breach Tablet").Tiers;
        var rares = Row(tiers, Rares);
        // As shipped: S from 2, A from any roll.
        Assert.Equal((true, "2", true), (rares.S.On, rares.S.Text, rares.S.ShowFrom));
        Assert.Equal((true, "", true), (rares.A.On, rares.A.Text, rares.A.ShowFrom));
        rares.A.On = false;
        Assert.Equal((true, false), (rares.S.ShowFrom, rares.A.ShowFrom));
        // One roll only, and a mod without a number.
        foreach (var mod in new[] { "Map is inhabited by # additional Rogue Exile", "Map contains an additional Shrine" })
        {
            var row = Row(tiers, mod);
            row.S.On = true;
            Assert.False(row.S.ShowFrom);
        }
    }

    [Theory]
    [InlineData("a lot", false)]
    [InlineData("0", false)]
    [InlineData("3", false)] // rolls 1 to 2: never reached
    [InlineData("1", true)]
    [InlineData("", true)]
    public void A_value_the_mod_never_rolls_is_marked_and_not_saved(string value, bool valid)
    {
        TabletSettings? stored = null;
        var tab = Tab("Breach Tablet", s => stored = s);
        var letter = Row(tab.Tiers, Rares).S;
        letter.Text = value;
        tab.SaveProfileCommand.Execute(null);
        Assert.Equal((valid, !valid), (stored is not null, letter.Invalid));
    }

    [Fact]
    public void A_value_changed_and_not_saved_is_asked_about()
    {
        int asked = 0;
        var tab = Tab("Breach Tablet");
        tab.AskSave = _ => { asked++; return false; };
        Row(tab.Tiers, Rares).S.Text = "1";
        Assert.False(tab.Tiers.IsDefault);
        tab.SelectedKind = "Abyss Tablet";
        tab.SelectedKind = "Breach Tablet";
        Assert.Equal((1, "2"), (asked, Row(tab.Tiers, Rares).S.Text));
    }

    // A file from before the values: any roll.
    [Fact]
    public void Tiers_saved_without_a_value_count_for_any()
    {
        string file = Path.Combine(Path.GetTempPath(), $"poe2pricer-tests-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(file, $$"""{ "tablets": { "tiers": [ { "kind": "Breach Tablet", "mods": [ { "text": "{{Rares}}", "tier": "S" } ] } ] } }""");
            Assert.Equal([new TieredMod(Rares, ModTier.S)], Settings.Load(file, out _).Tablets.TiersOf("Breach Tablet"));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void Tablet_tiers_are_saved_for_their_kind_and_shown_again()
    {
        TabletSettings? stored = null;
        var tab = new TabletsViewModel(new(), _ => { }, store: s => stored = s) { SelectedKind = "Abyss Tablet" };
        tab.Tiers.ClearCommand.Execute(null);
        Row(tab.Tiers, Pack).S.On = true;
        Row(tab.Tiers, Gold).A.On = true;
        tab.SaveProfileCommand.Execute(null);

        string file = Path.Combine(Path.GetTempPath(), $"poe2pricer-tests-{Guid.NewGuid():N}.json");
        try
        {
            JsonFiles.Write(file, new Settings { Tablets = stored! });
            Assert.Contains("\"tier\": \"S\"", File.ReadAllText(file));
            var back = Settings.Load(file, out _).Tablets;
            Assert.Equal(stored, back);
            var again = new TabletsViewModel(back, _ => { }) { SelectedKind = "Abyss Tablet" };
            Assert.Equal([Pack, Gold], again.Tiers.Rows.Take(2).Select(r => r.Mod.ModText));
            again.SelectedKind = "Breach Tablet";
            Assert.True(again.Tiers.IsDefault);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void The_programs_own_tiers_are_not_written()
    {
        TabletSettings? tablets = null;
        WaystoneSettings? waystones = null;
        var tab = new TabletsViewModel(new(), _ => { }, store: s => tablets = s);
        Row(tab.Tiers, Pack).S.On = !Row(tab.Tiers, Pack).S.On;
        tab.Tiers.ResetCommand.Execute(null);
        tab.SaveProfileCommand.Execute(null);
        new WaystonesViewModel(new(), _ => { }, store: s => waystones = s).SaveProfileCommand.Execute(null);
        Assert.Empty(tablets!.Tiers);
        Assert.Null(waystones!.Tiers);
        Assert.Null(waystones.Minimums);
    }

    private static MinimumViewModel Total(WaystonesViewModel tab, string caption) => tab.Tiers.Minimums.Single(m => m.Caption == Texts.Get(caption));

    [Fact]
    public void Minimums_of_the_totals_are_saved_and_shown_again()
    {
        WaystoneSettings? stored = null;
        var tab = new WaystonesViewModel(new(), _ => { }, store: s => stored = s);
        Assert.Equal(["55", "", "55", "29", "105"], tab.Tiers.Minimums.Select(m => m.Text));
        Total(tab, "FieldEffectiveness").Text = "40";
        Total(tab, "FieldDropChance").Text = "";
        tab.SaveProfileCommand.Execute(null);

        string file = Path.Combine(Path.GetTempPath(), $"poe2pricer-tests-{Guid.NewGuid():N}.json");
        try
        {
            JsonFiles.Write(file, new Settings { Waystones = stored! });
            var back = Settings.Load(file, out _).Waystones;
            Assert.Equal(new WaystoneMinimums(ItemRarity: 55, MonsterRarity: 55, Effectiveness: 40), back.Minimums);
            Assert.Equal(stored, back);
            Assert.Equal(["55", "", "55", "40", ""], new WaystonesViewModel(back, _ => { }).Tiers.Minimums.Select(m => m.Text));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void Clear_all_leaves_the_profiles_to_decide_and_default_tiers_brings_the_minimums_back()
    {
        WaystoneSettings? stored = null;
        var tab = new WaystonesViewModel(new(), _ => { }, store: s => stored = s);
        Assert.False(tab.Tiers.ResetCommand.CanExecute(null));
        tab.Tiers.ClearCommand.Execute(null);
        Assert.Equal(Texts.Get("TierNone"), tab.Tiers.Summary);
        tab.SaveProfileCommand.Execute(null);
        Assert.False(stored!.ByTier());
        tab.Tiers.ResetCommand.Execute(null);
        Assert.Equal(["55", "", "55", "29", "105"], tab.Tiers.Minimums.Select(m => m.Text));
    }

    [Fact]
    public void A_minimum_that_is_no_number_is_marked_and_not_saved()
    {
        WaystoneSettings? stored = null;
        var tab = new WaystonesViewModel(new(), _ => { }, store: s => stored = s);
        Total(tab, "FieldEffectiveness").Text = "a lot";
        tab.SaveProfileCommand.Execute(null);
        Assert.Null(stored);
        Assert.True(Total(tab, "FieldEffectiveness").Invalid);
        Total(tab, "FieldEffectiveness").Text = "30";
        Assert.False(Total(tab, "FieldEffectiveness").Invalid);
        tab.SaveProfileCommand.Execute(null);
        Assert.Equal(30, stored!.Minimums!.Effectiveness);
    }

    [Fact]
    public void Tablets_have_no_totals() => Assert.Empty(new TabletsViewModel(new(), _ => { }).Tiers.Minimums);

    [Fact]
    public void Tiers_not_saved_are_asked_about_and_thrown_away()
    {
        int asked = 0;
        var tab = new TabletsViewModel(new(), _ => { }) { SelectedKind = "Abyss Tablet", AskSave = _ => { asked++; return false; } };
        var before = tab.Tiers.Mods();
        var row = Row(tab.Tiers, Gold);
        (row.S.On, row.A.On) = (!row.S.On, row.S.On);
        tab.SelectedKind = "Breach Tablet";
        tab.SelectedKind = "Abyss Tablet";
        Assert.Equal(1, asked);
        Assert.True(ModTiers.Same(before, tab.Tiers.Mods()));
    }

    [Fact]
    public void Waystone_tiers_count_for_every_profile_and_outlive_one_removed()
    {
        WaystoneSettings? stored = null;
        var tab = new WaystonesViewModel(new() { Profiles = [new() { Name = "a", TierMin = 15 }, new() { Name = "b", TierMin = 1 }], Active = "a" }, _ => { }, store: s => stored = s);
        tab.Tiers.ClearCommand.Execute(null);
        Row(tab.Tiers, "Monsters are Armoured").S.On = true;
        tab.SaveProfileCommand.Execute(null);
        tab.SelectedProfile = "b";
        Assert.True(Row(tab.Tiers, "Monsters are Armoured").S.On);
        tab.RemoveProfileCommand.Execute(null);
        Assert.Equal([new TieredMod("Monsters are Armoured", ModTier.S)], stored!.Tiers!);
    }
}
