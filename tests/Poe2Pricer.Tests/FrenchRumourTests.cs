using System.Runtime.CompilerServices;
using Poe2Pricer.Core;

namespace Poe2Pricer.Tests;

// The rumour lines of the French client, drawn as the program draws them. Which handwriting the French
// client uses is not known, so this says that the drawn lines are told apart, not that the game's are
// recognised.
public sealed class FrenchRumourTests
{
    private const string Fr = GameLanguage.French;

    private static readonly Lazy<RumourShapes> Shapes = new(() =>
    {
        var shapes = RumourShapes.InMemory();
        Assert.Equal(RumourTexts.All.Count, shapes.Draw(Fr));
        Assert.Equal(RumourTexts.All.Count, shapes.Draw(GameLanguage.German));
        return shapes;
    });

    [Fact]
    public void Every_rumour_and_its_island_have_a_French_name()
    {
        Assert.Equal(RumourTexts.All.Count, RumourTexts.All.Select(t => RumourTexts.Shown(Fr, t.Text)!.Value.Rumour).Distinct().Count());
        Assert.Equal(RumourTexts.All.Count, RumourTexts.All.Select(t => RumourTexts.Shown(Fr, t.Text)!.Value.Island).Distinct().Count());
        Assert.Equal(("Tout ce qui brille…", "Naufrage"), RumourTexts.Shown(Fr, "All that glitters..."));
    }

    [Fact]
    public void Every_French_line_names_its_own_rumour()
    {
        // A size between those the program holds.
        var lines = RumourLineArt.Draw(RumourTexts.In(Fr).Select(t => t.Shown).ToArray(), RumourLineArt.HandOf(Fr), 1.01);
        Assert.Equal(RumourTexts.All.Select(t => t.Text), lines.Select(l => Shapes.Value.Match(l!, n => n, Fr)));
    }

    // A German line is no French one: it stays without a rumour instead of getting a wrong one.
    [Fact]
    public void A_line_in_another_language_names_no_other_rumour()
    {
        var german = RumourTexts.In(GameLanguage.German).ToArray();
        var lines = RumourLineArt.Draw(german.Select(t => t.Shown).ToArray(), RumourLineArt.HandOf(GameLanguage.German));
        Assert.All(german.Zip(lines), l => Assert.True(Shapes.Value.Match(l.Second!, n => n, Fr) is null, l.First.Shown));
    }

    // The game in English under a French window.
    [Fact]
    public void An_English_line_is_named_too()
    {
        var shapes = RumourShapes.InMemory();
        var english = new LineShape(40, 12, Enumerable.Range(0, 480).Select(i => i % 7 < 3).ToArray());
        shapes.SetDrawn([("Sulphite!", english)]);
        Assert.Equal("Sulphite!", shapes.Match(english, n => n, Fr));
        Assert.Null(shapes.Match(english, n => n, GameLanguage.German));
    }
}
