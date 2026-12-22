using Poe2Pricer.Core;
using Poe2Pricer.Core.Gear;
using Poe2Pricer.Core.Runes;
using Poe2Pricer.Ui.ViewModels;

namespace Poe2Pricer.Tests;

// The "Gear" tab, and what settings.json keeps of it.
public sealed class GearTabTests
{
    private const string Physical = "#% increased Physical Damage", Speed = "#% increased Attack Speed";

    private readonly List<GearSettings> stored = [];
    private readonly List<StatusMessage> said = [];

    private GearViewModel Tab(GearSettings? settings = null, string itemClass = "Bow")
    {
        var tab = new GearViewModel(settings ?? new(), said.Add, stored.Add);
        tab.Selected = tab.Classes.Single(c => c.Id == itemClass);
        return tab;
    }

    private static GearRowViewModel Row(GearViewModel tab, string mod) => tab.Rows.Single(r => r.Text == mod);

    private static string Of(GearRowViewModel row) => $"{row.MagicS} {row.MagicA} {row.RareS} {row.RareA}";

    [Fact]
    public void Every_mod_of_the_item_type_with_the_shipped_tiers()
    {
        var tab = Tab();
        Assert.Equal(GearMods.Class("Bow")!.Mods.Length, tab.Rows.Count);
        Assert.Equal("T2 T3 T1 –", Of(Row(tab, Physical)));
        Assert.Equal("– – – –", Of(Row(tab, Speed)));
        Assert.StartsWith("Prefix · T1 170–179 · T2 155–169 · T3 135–154", Row(tab, Physical).Tiers);
        Assert.Equal(["–", "T1", "T2", "T3", "T4", "T5"], Row(tab, Speed).Choices);
        // Those that are marked stand first.
        Assert.DoesNotContain(tab.Rows.SkipWhile(r => !r.Rule.Empty), r => !r.Rule.Empty);
        Assert.False(tab.ResetCommand.CanExecute(null));
        // To look is no change.
        tab.Selected = tab.Classes.Single(c => c.Id == "Ring");
        Assert.False(tab.ClearCommand.CanExecute(null));
        Assert.Empty(stored);
    }

    [Fact]
    public void A_choice_is_saved_at_once_and_only_the_difference()
    {
        var tab = Tab();
        Row(tab, Speed).RareS = "T1";
        Assert.Equal([new GearRule("Bow", "suffix", Speed, RareS: 1)], Assert.Single(stored).Changed);
        Row(tab, Physical).MagicA = "T4";
        Assert.Equal(2, stored[^1].Changed.Length);
        // Read again from what was stored.
        Assert.Equal("T2 T4 T1 –", Of(Row(Tab(stored[^1]), Physical)));
        // Put back by hand: nothing left to store.
        Row(tab, Speed).RareS = "–";
        Row(tab, Physical).MagicA = "T3";
        Assert.Empty(stored[^1].Changed);
        // Another item type is not touched by it.
        Assert.Equal("T2 T3 T1 –", Of(Row(Tab(stored[1], "Spear"), Physical)));
    }

    [Fact]
    public void Clear_and_default()
    {
        var tab = Tab();
        tab.ClearCommand.Execute(null);
        Assert.Single(stored);
        Assert.All(tab.Rows, r => Assert.True(r.Rule.Empty));
        Assert.Empty(stored[0].RulesOf("Bow"));
        Assert.NotEmpty(stored[0].RulesOf("Spear"));
        tab.ResetCommand.Execute(null);
        Assert.Equal(2, stored.Count);
        Assert.Empty(stored[1].Changed);
        Assert.Equal("T2 T3 T1 –", Of(Row(tab, Physical)));
    }

    [Fact]
    public void A_file_that_cannot_be_written_is_said()
    {
        var tab = new GearViewModel(new(), said.Add, _ => throw new IOException("locked"));
        tab.Rows[0].RareA = "T5";
        Assert.Contains("locked", Assert.Single(said).Text);
    }

    // "Save" on the Settings tab writes all settings: the gear choices made since the start with it.
    [Fact]
    public void The_window_s_save_keeps_the_gear_choices()
    {
        Settings? saved = null;
        var rumours = RumourBook.LoadCached(Path.Combine(Path.GetTempPath(), "poe2pricer-tests-nowhere"));
        var window = new MainViewModel(new Settings(), ["Standard"], rumours, store: s => saved = s, storeGear: stored.Add);
        Row(window.Gear, Speed).RareS = "T2";
        window.Settings.SaveCommand.Execute(null);
        Assert.Equal([new GearRule("Bow", "suffix", Speed, RareS: 2)], saved!.Gear.Changed);
    }
}
