using OpenCvSharp;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Core.Tablets;
using Poe2Pricer.Core.Waystones;

namespace Poe2Pricer.Tests;

// The marks beside the lines of a tooltip that make the item worth looking at: a mod in tier S
// or A, a waystone's total that reaches its minimum. The lines come as the text recognition
// gives them, words with their places; no picture is involved.
public sealed class HighlightTests : IDisposable
{
    private const string Pack = "#% increased Pack Size in Map", Gold = "#% increased Gold found in Map";
    private static readonly Box Tooltip = new(300, 200, 900, 70);
    private static readonly TabletKind Abyss = TabletMods.KindNamed("Abyss Tablet")!;

    private readonly Hovering hovering = new();

    public void Dispose() => hovering.Dispose();

    // A line of words 10 px a letter, 20 high, its middle over the tooltip's (x 750), as the game
    // sets it; lost: so many words at its start were not read.
    private static OcrLine Line(string text, int y, int lost = 0)
    {
        int x = 750 - text.Length * 10 / 2;
        var words = new List<OcrWord>();
        foreach (var word in text.Split(' '))
        {
            words.Add(new(word, new Rect(x, y, word.Length * 10, 20)));
            x += (word.Length + 1) * 10;
        }
        words.RemoveRange(0, lost);
        return new(string.Join(" ", words.Select(w => w.Text)), words);
    }

    private static TooltipGameWindow.Place[] Places(params OcrLine[][] readings) => TooltipGameWindow.PlacesOf(readings, Tooltip, line => (null, TabletTooltip.ModOf(line, Abyss)));

    private static TooltipGameWindow.Reading Tablet(params string[] mods) =>
        new(null, Written.Tablet("Abyss Tablet", mods)) { Places = Places(mods.Select((m, i) => Line(m, 400 + 30 * i)).ToArray()) };

    private static TooltipGameWindow.Reading Waystone(params string[] lines) =>
        new(Written.Waystone(lines), null) { Places = TooltipGameWindow.PlacesOf([lines.Select((l, i) => Line(l, 400 + 30 * i)).ToArray()], Tooltip, line => WaystoneTooltip.LineOf(line)) };

    private static Settings Tiers(params string[] tiers) =>
        new() { Tablets = new() { Tiers = [new("Abyss Tablet", Written.Tiers(tiers, _ => true))] } };

    // "S 400": the letter and the height of the line it stands beside.
    private static string[] Marks(Shown shown) => shown.Beside.Select(l => $"{l.Stat} {l.Bounds.Y}".Trim()).ToArray();

    [Fact]
    public async Task Mods_in_a_tier_are_marked_with_its_letter_and_the_rest_is_not()
    {
        var shown = await hovering.Over(Tablet("6% increased Pack Size in Map", "15% increased Experience gain in Map", "30% increased Gold found in Map"), Tiers("S: " + Pack, "A: " + Gold), exact: false);
        Assert.Equal(["S 400", "A 460"], Marks(shown));
        // Beside the line: its box begins with the line's first letter.
        Assert.Equal(750 - "6% increased Pack Size in Map".Length * 5, shown.Beside[0].Bounds.X);
    }

    [Theory]
    [InlineData("34% increased Gold found in Map", "S 400")]
    [InlineData("30% increased Gold found in Map", "A 400")]
    [InlineData("26% increased Gold found in Map", null)]
    public async Task The_letter_follows_the_value(string mod, string? mark) =>
        Assert.Equal(mark is null ? [] : [mark], Marks(await hovering.Over(Tablet(mod), Tiers("S >= 33: " + Gold, "A >= 28: " + Gold), exact: false)));

    // The live price is off here, as it is by default: nothing at the title bar, no request.
    [Fact]
    public async Task Marks_ask_nothing_and_need_no_live_price()
    {
        var shown = await hovering.Over(Tablet("6% increased Pack Size in Map"), Tiers("S: " + Pack), exact: false);
        Assert.Single(shown.Beside);
        Assert.Equal((null, null, 0), (shown.Price, shown.Mark, hovering.Site.Requests));
    }

    [Fact]
    public async Task Marks_stand_beside_the_price()
    {
        var shown = await hovering.Over(Tablet("6% increased Pack Size in Map"), Tiers("S: " + Pack) with { LiveTradePrice = true }, exact: false);
        Assert.NotNull(shown.Price);
        Assert.Equal(["S 400"], Marks(shown));
    }

    [Fact]
    public async Task Switched_off_nothing_is_marked() =>
        Assert.Empty((await hovering.Over(Tablet("6% increased Pack Size in Map"), Tiers("S: " + Pack) with { HighlightTiers = false }, exact: false)).Beside);

    [Fact]
    public async Task No_mod_in_a_tier_no_mark() =>
        Assert.Empty((await hovering.Over(Tablet("15% increased Experience gain in Map"), Tiers("S: " + Pack), exact: false)).Beside);

    // The shipped minimums: monster rarity 55, effectiveness 29, drop chance 105.
    [Fact]
    public async Task Totals_that_reach_their_minimum_get_the_bar_alone()
    {
        var item = Waystone("Monster Rarity: +59%", "Monster Effectiveness: +28%", "Waystone Drop Chance: +110%", "Monsters are Armoured");
        Assert.Equal(["400", "460"], Marks(await hovering.Over(item, new Settings(), exact: false)));
        // A mod of the waystone in a tier has its letter beside them.
        var settings = new Settings { Waystones = new() { Tiers = [new("Monsters are Armoured", ModTier.A)] } };
        Assert.Equal(["400", "460", "A 490"], Marks(await hovering.Over(item, settings, exact: false)));
    }

    [Fact]
    public void A_wrapped_mod_is_one_place_over_both_lines()
    {
        var place = Assert.Single(Places([Line("Abyssal Monsters have 10% increased Effectiveness", 400), Line("for each closed Pit, up to 100%", 424), Line("Map contains an additional Shrine", 454)]), p => p.Mod!.Contains("closed Pit"));
        Assert.Equal((200, 244), (place.Box.Y, place.Box.Bottom));
    }

    // "30% increased Gold found in Map" read from "increased" on: the mark would lie on the number.
    [Fact]
    public void A_line_that_lost_its_number_begins_where_the_number_does()
    {
        const string gold = "30% increased Gold found in Map";
        var places = Places([Line("6% increased Pack Size in Map", 400), Line("Map contains an additional Shrine", 430), Line(gold, 460, lost: 1)]);
        Assert.InRange(places.Single(p => p.Mod == Gold).Box.X, 450 - gold.Length * 5 - 5, 450 - gold.Length * 5 + 5);
    }

    [Fact]
    public void The_word_prefix_at_the_edge_is_no_part_of_the_line()
    {
        var line = Line("6% increased Pack Size in Map", 400);
        var held = new OcrLine("PREFIX " + line.Text, [new OcrWord("PREFIX", new Rect(302, 400, 60, 18)), .. line.Words]);
        Assert.Equal(Places([line]), Places([held]));
    }

    [Fact]
    public void A_line_only_a_later_reading_has_is_taken_from_it()
    {
        var places = Places([Line("6% increased Pack Size in Map", 400)], [Line("6% increased Pack Size in Map", 403), Line("30% increased Gold found in Map", 430)]);
        Assert.Equal([(Pack, 200), (Gold, 230)], places.Select(p => (p.Mod!, p.Box.Y)));
    }

    // Read again every second: a pixel off, the mark stays; with Alt held the lines move, and it goes along.
    [Fact]
    public void Marks_do_not_jitter_but_follow_lines_that_move()
    {
        TooltipGameWindow.Reading At(int y) => new(null, Written.Tablet("Abyss Tablet", "6% increased Pack Size in Map")) { Places = Places([Line("6% increased Pack Size in Map", y)]) };
        Assert.Equal(200, At(400).Merge(At(401)).Places.Single().Box.Y);
        Assert.Equal(225, At(400).Merge(At(425)).Places.Single().Box.Y);
        // Not read this time: kept.
        Assert.Single(At(400).Merge(At(400) with { Places = [] }).Places);
    }
}
