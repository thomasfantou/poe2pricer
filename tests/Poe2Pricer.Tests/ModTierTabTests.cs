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
        row.IsS = true;
        Assert.Equal((true, false), (row.IsS, row.IsA));
        row.IsA = true;
        Assert.Equal((false, true), (row.IsS, row.IsA));
        row.IsA = false;
        Assert.Null(row.Tier);
    }

    [Fact]
    public void Tablet_tiers_are_saved_for_their_kind_and_shown_again()
    {
        TabletSettings? stored = null;
        var tab = new TabletsViewModel(new(), _ => { }, store: s => stored = s) { SelectedKind = "Abyss Tablet" };
        tab.Tiers.ClearCommand.Execute(null);
        Row(tab.Tiers, Pack).IsS = true;
        Row(tab.Tiers, Gold).IsA = true;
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
        Row(tab.Tiers, Pack).IsS = !Row(tab.Tiers, Pack).IsS;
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
        row.Tier = row.Tier == ModTier.S ? ModTier.A : ModTier.S;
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
        Row(tab.Tiers, "Monsters are Armoured").IsS = true;
        tab.SaveProfileCommand.Execute(null);
        tab.SelectedProfile = "b";
        Assert.True(Row(tab.Tiers, "Monsters are Armoured").IsS);
        tab.RemoveProfileCommand.Execute(null);
        Assert.Equal([new TieredMod("Monsters are Armoured", ModTier.S)], stored!.Tiers!);
    }
}
