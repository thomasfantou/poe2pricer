using Poe2Pricer.Core;
using Poe2Pricer.Core.Tablets;
using Poe2Pricer.Core.Waystones;
using Poe2Pricer.Ui.ViewModels;

namespace Poe2Pricer.Tests;

// The tickbox in the Tablets and Waystones tabs, and what the settings file keeps of it.
public sealed class OnlyMatchingTabTests
{
    private static readonly TabletProfile Abyss = new() { Kind = "Abyss Tablet", Groups = Written.TabletGroups(["or: #% increased Pack Size in Map"]) };

    [Fact]
    public void Off_until_ticked_and_saved_with_the_profile()
    {
        TabletSettings? stored = null;
        var tab = new TabletsViewModel(new TabletSettings { Profiles = [Abyss] }, _ => { }, store: s => stored = s);
        Assert.False(tab.OnlyMatching);
        tab.OnlyMatching = true;
        tab.SaveProfileCommand.Execute(null);
        Assert.True(stored!.Profiles.Single().OnlyMatching);
    }

    [Fact]
    public void A_tick_not_saved_is_asked_about_and_thrown_away()
    {
        int asked = 0;
        var tab = new TabletsViewModel(new TabletSettings { Profiles = [Abyss] }, _ => { }) { AskSave = _ => { asked++; return false; } };
        tab.OnlyMatching = true;
        tab.SelectedKind = "Breach Tablet";
        Assert.Equal(1, asked);
        Assert.False(tab.OnlyMatching);
        tab.SelectedKind = "Abyss Tablet";
        Assert.False(tab.OnlyMatching);
    }

    [Fact]
    public void Clearing_a_profile_clears_the_tick()
    {
        var tab = new TabletsViewModel(new TabletSettings { Profiles = [Abyss with { OnlyMatching = true }] }, _ => { });
        Assert.True(tab.OnlyMatching);
        tab.RemoveProfileCommand.Execute(null);
        Assert.False(tab.OnlyMatching);
    }

    [Fact]
    public void Each_waystone_profile_has_its_own_tick()
    {
        WaystoneProfile a = new() { Name = "a", TierMin = 15, OnlyMatching = true }, b = new() { Name = "b", TierMin = 1 };
        var tab = new WaystonesViewModel(new WaystoneSettings { Profiles = [a, b], Active = "a" }, _ => { });
        Assert.True(tab.OnlyMatching);
        tab.SelectedProfile = "b";
        Assert.False(tab.OnlyMatching);
    }

    [Fact]
    public void The_settings_file_keeps_it_and_one_without_it_loads_unticked()
    {
        string file = Path.Combine(Path.GetTempPath(), $"poe2pricer-tests-{Guid.NewGuid():N}.json");
        try
        {
            var settings = new Settings { Tablets = new() { Profiles = [Abyss with { OnlyMatching = true }] }, Waystones = new() { Profiles = [new() { Name = "a", OnlyMatching = true }] } };
            JsonFiles.Write(file, settings);
            var back = Settings.Load(file, out var problem);
            Assert.Null(problem);
            Assert.Equal((settings.Tablets, settings.Waystones), (back.Tablets, back.Waystones));

            File.WriteAllText(file, File.ReadAllText(file).Replace("\"onlyMatching\": true", "\"unknown\": 0"));
            back = Settings.Load(file, out problem);
            Assert.Null(problem);
            Assert.False(back.Tablets.Profiles.Single().OnlyMatching);
            Assert.False(back.Waystones.Profiles.Single().OnlyMatching);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
