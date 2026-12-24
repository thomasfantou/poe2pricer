using System.Globalization;
using System.Text;
using OpenCvSharp;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Gear;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Ui.ViewModels;

namespace Poe2Pricer.Tests;

// The gear marks in French, from the game's published texts (FrenchGameTests): no French client was at
// hand.
public sealed class FrenchGearTests : IClassFixture<GearFixture>, IDisposable
{
    private const string Fr = GameLanguage.French;

    private readonly GearFixture world;
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"poe2pricer-gear-fr-{Guid.NewGuid():N}");
    private readonly FakeTradeSite site = new();
    private readonly TradeClient client;

    public FrenchGearTests(GearFixture world) => (this.world, client) = (world, new TradeClient(() => new PriceBook("Standard"), handler: site));

    public void Dispose()
    {
        Assert.Equal(0, site.Requests);
        client.Dispose();
        site.Dispose();
        if (Directory.Exists(folder))
            Directory.Delete(folder, true);
    }

    // As the English text recognition may give it: capitals, the accents gone.
    private static string Bare(string text) =>
        new(text.Replace("œ", "oe").Normalize(NormalizationForm.FormD).Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).Select(char.ToUpperInvariant).ToArray());

    // A mod's text with the numbers of a tier as Alt shows them: "175(170-179)".
    private static string[] Rolled(string text, GearTier tier)
    {
        int at = 0;
        return string.Concat(text.Select(c =>
        {
            if (c != '#')
                return c.ToString();
            var roll = tier.Rolls[at++];
            return roll.Fixed ? roll.Low.ToString(CultureInfo.InvariantCulture) : $"{roll.High.ToString(CultureInfo.InvariantCulture)}({roll})";
        })).Split('\n');
    }

    // Rows below "PRÉFIXE", one under the other, read alike three times.
    private static GearReading Read(string itemClass, string mark, IReadOnlyList<string> rows, string language = Fr)
    {
        string[] lines = [$"299 6-60 12 {mark}", .. rows.Select((r, n) => $"{305 + (int)(n * 29.5)} {400 - Math.Min(r.Length * 6, 330)}-{400 + Math.Min(r.Length * 6, 330)} 18 {r}")];
        IReadOnlyList<OcrLine> reading = lines.Select(GearReadingTests.Line).ToArray();
        return GearReading.Of(GearMods.Class(itemClass)!, [reading, reading, reading], new Box(0, 0, 800, 700), 400, 1, language: language);
    }

    [Fact]
    public void Every_mod_has_its_French_text_with_the_same_numbers()
    {
        foreach (var mod in GearMods.Classes.SelectMany(c => c.Mods))
        {
            Assert.NotNull(mod.Fr);
            Assert.Equal(mod.Text.Split('\n').Select(l => l.Count(c => c == '#')), mod.Fr.Split('\n').Select(l => l.Count(c => c == '#')));
        }
    }

    public static TheoryData<string> Classes => new(GearMods.Classes.Select(c => c.Id));

    // Whatever English tells apart, French does too.
    [Theory]
    [MemberData(nameof(Classes))]
    public void Every_tier_of_every_mod_is_told_in_French(string itemClass)
    {
        var wrong = new List<string>();
        foreach (var mod in GearMods.Class(itemClass)!.Mods)
            foreach (var (tier, place) in mod.Tiers.Select((t, i) => (t, i + 1)))
            {
                string Told(GearReading reading) => string.Join("; ", reading.Rows.Select(r => $"T{r.Tier} {r.Mod}"));
                string mark = mod.Kind == "prefix" ? "PREFIX" : "SUFFIX";
                string english = Told(Read(itemClass, mark, Rolled(mod.Text, tier), "en"));
                var french = Rolled(mod.Fr!, tier);
                foreach (var rows in new[] { french, french.Select(Bare).ToArray(), Rolled(mod.Text, tier) })
                    if (Told(Read(itemClass, mark + "E", rows)) is var said && said != english)
                        wrong.Add($"T{place} {string.Join(" / ", rows)}: {said} instead of {english}");
            }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong.Take(20)));
    }

    [Fact]
    public void Without_French_a_French_line_is_no_known_mod() =>
        Assert.False(Assert.Single(Read("Bow", "PREFIX", ["175(170-179)% d'Augmentation des Dégâts physiques"], "en").Rows).Known);

    // A mod nobody marks is known: "✗" at the title, and not "?".
    [Fact]
    public void An_ordinary_French_mod_hides_nothing()
    {
        var accuracy = GearMods.Class("Bow")!.Mods.Single(m => m.Text == "+# to Accuracy Rating");
        Assert.False(Read("Bow", "PREFIXE", Rolled(accuracy.Fr!, accuracy.Tiers[0])).Hides(new GearSettings().RulesOf("Bow"), rare: true));
    }

    [Theory]
    [InlineData("Arc: Niveau de l'objet 80", true, 80)]
    [InlineData("ARC : NIVEAU DE L’OBJET 80", true, 80)]
    [InlineData("BOW: ITEM LEVEL 80", true, 80)]
    [InlineData("ARC", false, null)]
    [InlineData("Prérequis : Niveau 78, 163 Dex", false, null)]
    public void The_French_type_line_names_the_item_level_only_with_Alt(string line, bool alt, int? level) => Assert.Equal((alt, level), GearReading.TypeLine([line], Fr));

    [Theory]
    [InlineData("CORROMPU", true, false)]
    [InlineData("Non identifié", false, true)]
    [InlineData("REFLETE", false, false)]
    public void What_stands_below_the_mods(string line, bool corrupted, bool unidentified)
    {
        var bow = GearMods.Class("Bow")!;
        var physical = bow.Mods.Single(m => m.Text == "#% increased Physical Damage");
        var read = Read("Bow", "PREFIXE", [.. Rolled(physical.Fr!, physical.Tiers[0]), line]);
        Assert.Equal((corrupted, unidentified, 1), (read.Corrupted, read.Unidentified, read.Rows.Length));
    }

    [Theory]
    [InlineData("Bow", "Gemini Bow", "{0} tyrannique du Vampire")]
    [InlineData("Wand", "Siphoning Wand", "Branche empyréenne\n{0}")]
    [InlineData("Boots", "Daggerfoot Shoes", "{0}")]
    [InlineData("Body Armour", "Vile Robe", "Robe du Néant\n{0}")]
    public void A_French_title_names_the_base(string itemClass, string name, string title)
    {
        string french = GameNames.In(Fr, name);
        Assert.NotEqual(name, french);
        var lines = string.Format(title, french).Split('\n');
        Assert.Equal((itemClass, name, french), GearMods.OfTitle(lines, Fr) is { } found ? (found.Class.Id, found.Base, found.Shown) : default);
        Assert.Equal(itemClass, GearMods.OfTitle(lines.Select(Bare).ToArray(), Fr)?.Class.Id);
        // With Alt held it may be the English one.
        Assert.Equal((itemClass, name), GearMods.OfTitle([name], Fr) is { } english ? (english.Class.Id, english.Base) : default);
    }

    [Theory]
    [InlineData("Pierre de téléportation (Palier 15)")]
    [InlineData("Tablette du Superviseur")]
    [InlineData("Flacon de vie ultime")]
    [InlineData("Orbe divin")]
    public void What_is_no_gear_names_no_base(string title) => Assert.Null(GearMods.OfTitle([title], Fr));

    // Drawn, with the game's digits and the words in a lettering of Windows: the way through the text
    // recognition, not how well the game's own letters are read.
    [Theory]
    [InlineData(false, new[] { "S in row 1", "S in row 2", "A in row 3" })]
    [InlineData(true, new[] { "✗" })]
    public async Task A_magic_French_bow(bool corrupted, string[] marks)
    {
        var bow = GearMods.Class("Bow")!;
        string Row(string text, string numbers)
        {
            var with = new Queue<string>(numbers.Split(' '));
            return string.Concat(bow.Mods.Single(m => m.Text == text).Fr!.Replace("\n", "|").Select(c => c == '#' ? with.Dequeue() : c.ToString())).ToUpper(CultureInfo.GetCultureInfo("fr"));
        }
        string[] prefixes =
        [
            Row("Adds # to # Physical Damage", "25(21-31) 40(36-53)"), Row("#% increased Physical Damage", "175(170-179)"),
            .. Row("#% increased Physical Damage\n+# to Accuracy Rating", "70(65-74) 160(150-174)").Split('|'),
        ];
        string title = $"{GameNames.In(Fr, "Gemini Bow")} tyrannique du Vampire".ToUpper(CultureInfo.GetCultureInfo("fr"));
        using var frame = DrawnTooltip.Magic(title, "ARC: NIVEAU DE L'OBJET 80", 299, prefixes, [Row("#% increased Attack Speed", "18(17-19)")], corrupted, french: true) with { Language = Fr };
        var window = new TooltipGameWindow(world.Pipeline, client, new PriceHistory(folder));
        var context = new LookContext(RumourBook.LoadCached(Path.Combine(Path.GetTempPath(), "poe2pricer-tests-nowhere")), new Settings(), _ => { });
        var open = Assert.IsType<GearTooltip.Open>(await window.LookAsync(frame, context, hosted: true));
        await open.Reading!.Task;
        Assert.Equal(("Bow", false, 80), (open.Item.Class.Id, open.Item.Rare, open.Level));
        open = Assert.IsType<GearTooltip.Open>(Assert.IsType<Glance.Relabel>(open.Glance(frame.Image, new PriceBook("Standard"), context)).Next);
        var labels = (await open.LabelAsync(frame, Task.FromResult(new PriceBook("Standard")), context)).Labels;
        var drawn = labels.Select(l => l.Stat is { } stat ? $"{stat} in row {1 + Math.Round((l.Bounds.Y + l.Bounds.Height / 2.0 - 299 - Tuning.Gear.MarkAbove) / Tuning.Gear.Pitch)}" : l.Mark!).ToArray();
        Assert.True(marks.SequenceEqual(drawn), string.Join(" | ", drawn.Concat(open.Said!.Rows.Select(r => $"{r.Box.Y} T{r.Tier} {r.Line}")).Concat(open.Reading!.Lines.SelectMany(l => l.Where(x => x.Text.Contains("25(")).Select(x => string.Join(" ", x.Words.Select(w => $"[{w.Box.X}-{w.Box.Right} {w.Text}]")))))));
    }

    // ---- The tab ------------------------------------------------------------------------

    [Fact]
    public void The_tab_shows_types_and_mods_in_the_language_of_the_game()
    {
        var stored = new List<GearSettings>();
        var tab = new GearViewModel(new(), _ => { }, stored.Add);
        Assert.Equal("Bows", tab.ClassNames[0]);
        tab.GameLanguage = Fr;
        Assert.Equal("Arcs", tab.SelectedName);
        var row = tab.Rows.Single(r => r.Rule.Text == "#% increased Physical Damage");
        Assert.Equal(GearMods.Class("Bow")!.Mods.Single(m => m.Text == "#% increased Physical Damage").Fr, row.Text);
        Assert.StartsWith("Préfixe · T1 170–179", row.Tiers);
        tab.SelectedName = "Baguettes";
        Assert.Equal("Wand", tab.Selected.Id);
        Assert.Empty(stored);
        // What is set there stays with the English text.
        tab.Rows[0].RareA = "T1";
        Assert.All(stored[^1].RulesOf("Wand"), r => Assert.NotNull(GearMods.Class("Wand")!.Mod(r.Kind, r.Text)));
        tab.GameLanguage = "en";
        Assert.Equal("Wands", tab.SelectedName);
    }
}
