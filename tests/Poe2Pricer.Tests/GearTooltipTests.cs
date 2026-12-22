using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using OpenCvSharp;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Gear;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Tests;

// The recognition with its pictures, and the user's boots (3.6.2026) and wand (18.11.2026) as they
// stood on the 3440x1440 stream, each without and with Alt, cut to the tooltip.
public sealed class GearFixture : IDisposable
{
    public Pipeline Pipeline { get; }

    private readonly Dictionary<string, Mat> pictures = [];

    public GearFixture()
    {
        string root = Path.GetFullPath(Path.Combine(Here(), "..", ".."));
        Pipeline = new Pipeline(Path.Combine(root, "data", "catalog"), Path.Combine(root, "data", "ui"), new IconStore(Path.Combine(Path.GetTempPath(), "poe2pricer-tests-nowhere"), fetch: false));
        foreach (string name in new[] { "boots", "boots-alt", "wand", "wand-alt", "numbers" })
            pictures[name] = Cv2.ImRead(Path.Combine(Here(), "pictures", $"gear-{name}.png"));
        pictures["nothing"] = new Mat(10, 10, MatType.CV_8UC3, Scalar.Black);
        pictures["inventory"] = Cv2.ImRead(Path.Combine(Here(), "pictures", "inventory-uniques.png"));
    }

    // A screen with this tooltip on it, its left upper corner at x 400; inventory: with the
    // inventory open at the right.
    public GameCapture.Frame Screen(string name, bool inventory = false)
    {
        var screen = new Mat(1440, 3440, MatType.CV_8UC3, Scalar.Black);
        if (inventory)
            Put(screen, pictures["inventory"], screen.Width - pictures["inventory"].Width);
        Put(screen, pictures[name], 380);
        return new(screen, new Box(0, 0, screen.Width, screen.Height));
    }

    // The same with something done to the picture first.
    public GameCapture.Frame Screen(string name, Action<Mat> change)
    {
        var screen = new Mat(1440, 3440, MatType.CV_8UC3, Scalar.Black);
        using var changed = pictures[name].Clone();
        change(changed);
        Put(screen, changed, 380);
        return new(screen, new Box(0, 0, screen.Width, screen.Height));
    }

    // A piece of one of the pictures.
    public Mat Piece(string name, Rect place)
    {
        using var part = new Mat(pictures[name], place);
        return part.Clone();
    }

    private static void Put(Mat screen, Mat picture, int x)
    {
        using var there = new Mat(screen, new Rect(x, 0, picture.Width, picture.Height));
        picture.CopyTo(there);
    }

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    public void Dispose()
    {
        Pipeline.Dispose();
        foreach (var picture in pictures.Values)
            picture.Dispose();
    }
}

// The marks at a piece of gear, from the picture on: nothing without Alt, the marks with it, all
// gone when it is let go; and never a request to the trade site.
public sealed class GearTooltipTests : IClassFixture<GearFixture>, IDisposable
{
    private readonly GearFixture world;
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"poe2pricer-gear-{Guid.NewGuid():N}");
    private readonly FakeTradeSite site = new();
    private readonly PriceBook book = new("Standard");
    private readonly TradeClient client;
    private readonly PriceHistory history;
    private readonly TooltipGameWindow window;
    private readonly ConcurrentQueue<string> log = new();

    public GearTooltipTests(GearFixture world)
    {
        this.world = world;
        client = new TradeClient(() => book, handler: site);
        history = new PriceHistory(folder);
        window = new TooltipGameWindow(world.Pipeline, client, history);
    }

    public void Dispose()
    {
        Assert.Equal(0, site.Requests);
        client.Dispose();
        site.Dispose();
        if (Directory.Exists(folder))
            Directory.Delete(folder, true);
    }

    // With the live price on: gear has none all the same.
    private static readonly Settings Standard = new() { LiveTradePrice = true };

    private LookContext Context(Settings? settings = null) =>
        new(RumourBook.LoadCached(Path.Combine(Path.GetTempPath(), "poe2pricer-tests-nowhere")), settings ?? Standard, log.Enqueue);

    private async Task<GearTooltip.Open?> Look(string picture, Settings? settings = null, bool hosted = true)
    {
        using var frame = world.Screen(picture);
        return await window.LookAsync(frame, Context(settings), hosted) as GearTooltip.Open;
    }

    private async Task<IOpenWindow?> Follow(IOpenWindow open, string picture, Settings? settings = null)
    {
        using var frame = world.Screen(picture);
        return await open.FollowAsync(frame, Context(settings));
    }

    private Glance Glance(IOpenWindow open, string picture)
    {
        using var frame = world.Screen(picture);
        return open.Glance(frame.Image, book, Context());
    }

    // "S 340": the letter of a mark and how far below the title it stands; "✗" and "?" at the title.
    private async Task<string[]> Drawn(IOpenWindow open, Settings? settings = null)
    {
        using var frame = world.Screen("nothing");
        return (await open.LabelAsync(frame, Task.FromResult(book), Context(settings))).Labels.Select(l => l.Stat is { } stat ? $"{stat} {(l.Bounds.Y + l.Bounds.Height / 2 + 5) / 10 * 10}" : l.Mark!).ToArray();
    }

    private static async Task<GearTooltip.Open> Read(GearTooltip.Open? open)
    {
        await open!.Reading!.Task.WaitAsync(TimeSpan.FromSeconds(30));
        return open;
    }

    [Fact]
    public async Task Alt_over_the_boots_marks_their_movement_speed()
    {
        var open = await Read(await Look("boots-alt"));
        Assert.Equal(("Boots", "Daggerfoot Shoes", true, 84), (open.Item.Class.Id, open.Item.Base, open.Item.Rare, open.Level));
        Assert.Equal(["S 340"], await Drawn(open));
        // In the history once, with the tier and no price: some of its lines cannot be read, so it is
        // written when the mouse leaves.
        await Drawn(open);
        Assert.False(File.Exists(history.Place));
        open.Drop();
        open.Drop();
        var line = JsonNode.Parse(Assert.Single(File.ReadAllLines(history.Place)))!;
        Assert.Equal(("gear", "Boots", "Daggerfoot Shoes", "rare", 84), ((string)line["item"]!, (string)line["type"]!, (string)line["base"]!, (string)line["rarity"]!, (int)line["level"]!));
        var mod = Assert.Single(line["mods"]!.AsArray(), m => m!["mark"] is not null)!;
        Assert.Equal(("#% increased Movement Speed", 35, 1, "S"), ((string)mod["text"]!, (int)mod["values"]![0]!, (int)mod["tier"]!, (string)mod["mark"]!));
        Assert.Null(line["divine"]);
    }

    // +5 to cold spells was a tier then and is none now: on the list, not certain.
    [Fact]
    public async Task A_mod_on_the_list_without_a_certain_tier_is_a_question()
    {
        Assert.Equal(["?"], await Drawn(await Read(await Look("wand-alt"))));
        Assert.Contains(log, l => l.Contains("gear mod without a tier in the table"));
        Assert.False(File.Exists(history.Place));
    }

    [Fact]
    public async Task The_players_own_list_decides()
    {
        GearRule Cast(int? rareA) => new("Wand", "suffix", "#% increased Cast Speed", RareA: rareA);
        var own = Standard with { Gear = new GearSettings().With("Wand", [Cast(8)]) };
        var open = await Read(await Look("wand-alt", own));
        Assert.Equal(["A 480"], await Drawn(open, own));
        // The tier it asks for is not reached: read, and nothing in it.
        Assert.Equal(["✗"], await Drawn(open, Standard with { Gear = new GearSettings().With("Wand", [Cast(2)]) }));
        Assert.Empty(await Drawn(open, own with { HighlightTiers = false }));
    }

    [Theory]
    [InlineData("boots")]
    [InlineData("wand")]
    public async Task Without_Alt_nothing_is_drawn(string picture)
    {
        // Held by the inventory, silent; by itself no window at all.
        var held = await Look(picture);
        Assert.True(held!.Silent);
        Assert.Empty(await Drawn(held));
        Assert.Null(await Look(picture, hosted: false));
        Assert.Null(await Look(picture, hosted: false));
    }

    [Fact]
    public async Task Switched_off_the_tooltip_is_left_alone() =>
        Assert.Null(await Look("boots-alt", Standard with { HighlightTiers = false }));

    [Theory]
    [InlineData("boots", "S 340")]
    [InlineData("wand", "?")]
    public async Task Alt_down_and_up_again(string item, string mark)
    {
        IOpenWindow open = (await Look(item))!;
        Assert.IsType<Glance.Same>(Glance(open, item));

        // Down: the follow is asked for once, and the marks come as they are read.
        var down = Assert.IsType<Glance.Reread>(Glance(open, item + "-alt"));
        Assert.False(down.ClearNow);
        Assert.IsType<Glance.Same>(Glance(down.Next, item + "-alt"));
        open = await Read(Assert.IsType<GearTooltip.Open>(await Follow(down.Next, item + "-alt")));
        var read = Assert.IsType<Glance.Relabel>(Glance(open, item + "-alt"));
        Assert.Equal([mark], await Drawn(read.Next));
        Assert.IsType<Glance.Same>(Glance(read.Next, item + "-alt"));

        // Up: the marks go after two glances, the follow makes sure.
        Assert.IsType<Glance.Same>(Glance(read.Next, item));
        var up = Assert.IsType<Glance.Relabel>(Glance(read.Next, item));
        Assert.Empty(await Drawn(up.Next));
        var sure = Assert.IsType<Glance.Reread>(Glance(up.Next, item));
        open = Assert.IsType<GearTooltip.Open>(await Follow(sure.Next, item));
        Assert.Null(((GearTooltip.Open)open).Reading);
        Assert.IsType<Glance.Same>(Glance(open, item));
        Assert.IsType<Glance.Reread>(Glance(open, item + "-alt"));
    }

    [Fact]
    public async Task Another_item_with_Alt_still_held()
    {
        IOpenWindow open = await Read(await Look("boots-alt"));
        Glance glance = Poe2Pricer.Core.Glance.Unchanged;
        for (int i = 0; i < Tuning.Waystones.GoneAfterMisses; i++)
        {
            Assert.IsType<Glance.Same>(glance);
            glance = Glance(open, "wand-alt");
        }
        // The old marks go, then the look for the next item comes at once.
        var gone = Assert.IsType<Glance.Relabel>(glance);
        Assert.Empty(await Drawn(gone.Next));
        var next = Assert.IsType<Glance.Reread>(Glance(gone.Next, "wand-alt"));
        Assert.Null(await Follow(next.Next, "wand-alt"));
        Assert.Equal("Siphoning Wand", (await Look("wand-alt"))!.Item.Base);
    }

    // A tooltip that is no more certain after a round is read again with the next follows, three
    // rounds in all.
    [Fact]
    public async Task What_is_not_certain_is_read_again_and_then_left()
    {
        var open = await Read(await Look("wand-alt"));
        for (int round = 2; round <= Tuning.Gear.Rounds; round++)
        {
            var seen = Glance(open, "wand-alt") is Glance.Relabel news ? news.Next : open;
            Assert.Equal(["?"], await Drawn(seen));
            open = Assert.IsType<GearTooltip.Open>(await Follow(seen, "wand-alt"));
            // The sign stays while it is read again.
            Assert.Equal(["?"], await Drawn(open));
            open = await Read(open);
            Assert.Equal(round, open.Round);
        }
        var settled = Glance(open, "wand-alt") is Glance.Relabel last ? last.Next : open;
        Assert.Same(settled, await Follow(settled, "wand-alt"));
        // What is certain needs no second round.
        var boots = Assert.IsType<Glance.Relabel>(Glance(await Read(await Look("boots-alt", Only("#% increased Movement Speed"))), "boots-alt")).Next;
        Assert.Equal(["S 340"], await Drawn(boots));
    }

    private static readonly Scalar Ground = new(20, 26, 30);

    // Without a line for the quality "Requires: Level 64" stands right below the item type.
    [Fact]
    public async Task An_item_without_quality_is_not_taken_for_Alt()
    {
        using var frame = world.Screen("wand", picture =>
        {
            const int from = 118, rows = 31;
            using var lower = new Mat(picture, new Rect(0, from + rows, picture.Width, picture.Height - from - rows)).Clone();
            using var there = new Mat(picture, new Rect(0, from, lower.Width, lower.Height));
            lower.CopyTo(there);
        });
        var open = Assert.IsType<GearTooltip.Open>(await window.LookAsync(frame, Context(), hosted: true));
        Assert.Null(open.Reading);
        Assert.False(open.Due);
    }

    private static readonly Settings Both = Standard with
    {
        Gear = new GearSettings().With("Wand", [new("Wand", "suffix", "#% increased Cast Speed", RareA: 8), new("Wand", "prefix", "+# to Level of all Spell Skills", RareS: 3)]),
    };

    // "Compare", one of the key hints that lie over the boots, put beside and between the rows of the
    // wand, the last three right at the end of a mod that gets a mark. (Names of the world that show
    // through a tooltip are too dark for the recognition: it reads none of them.)
    [Theory]
    [InlineData(700, 318)]
    [InlineData(690, 349)]
    [InlineData(120, 378)]
    [InlineData(700, 408)]
    [InlineData(690, 437)]
    [InlineData(700, 467)]
    [InlineData(600, 393)]
    [InlineData(160, 393)]
    [InlineData(600, 482)]
    public async Task Key_hints_beside_the_rows(int x, int y)
    {
        using var hint = world.Piece("boots-alt", new Rect(104, 412, 72, 24));
        using var frame = world.Screen("wand-alt", picture =>
        {
            using var there = new Mat(picture, new Rect(x, y - 12, hint.Width, hint.Height));
            hint.CopyTo(there);
        });
        var open = await Read(await window.LookAsync(frame, Context(Both), hosted: true) as GearTooltip.Open);
        Assert.Equal(["S 390", "A 480"], await Drawn(open, Both));
    }

    [Fact]
    public async Task A_key_hint_over_the_word_prefix()
    {
        using var hint = world.Piece("boots-alt", new Rect(58, 384, 110, 24));
        using var frame = world.Screen("wand-alt", picture =>
        {
            using var there = new Mat(picture, new Rect(20, 288, hint.Width, hint.Height));
            hint.CopyTo(there);
        });
        var open = await Read(await window.LookAsync(frame, Context(Both), hosted: true) as GearTooltip.Open);
        Assert.Equal(["S 390", "A 480"], await Drawn(open, Both));
    }

    // An orb used on a rare item with Alt held: the name stays, a mod does not.
    [Fact]
    public async Task An_item_that_is_crafted_on_is_read_again()
    {
        IOpenWindow open = Assert.IsType<Glance.Relabel>(Glance(await Read(await Look("boots-alt")), "boots-alt")).Next;
        Assert.Equal(["S 340"], await Drawn(open));
        using var frame = world.Screen("boots-alt", picture => Cv2.Rectangle(picture, new Rect(140, 326, 520, 28), Ground, -1));
        Assert.IsType<Glance.Same>(open.Glance(frame.Image, book, Context()));
        open = (await open.FollowAsync(frame, Context()))!;
        // The old marks stay until the new round is through.
        Assert.Equal(["S 340"], await Drawn(open));
        await Read(open as GearTooltip.Open);
        open = Assert.IsType<Glance.Relabel>(open.Glance(frame.Image, book, Context())).Next;
        Assert.Equal(["?"], await Drawn(open));
    }

    // The mouse was away for a moment while the overlay was busy and did not hear of it.
    [Fact]
    public async Task A_reading_that_was_cut_off_is_begun_again()
    {
        var open = await Look("boots-alt");
        open!.Reading!.Cancel.Cancel();
        await Read(open);
        open = await Read(await Follow(open, "boots-alt") as GearTooltip.Open);
        Assert.Equal(["S 340"], await Drawn(open));
        // And a glance alone cuts nothing off.
        for (int i = 0; i < Tuning.Waystones.GoneAfterMisses; i++)
            Glance(open, "wand-alt");
        Assert.False(open.Reading!.Cancel.IsCancellationRequested);
    }

    // The line with the item level cannot be read: it is looked at again, and not taken for "no Alt".
    [Fact]
    public async Task A_type_line_that_cannot_be_read_is_asked_for_again()
    {
        using var frame = world.Screen("wand-alt", picture => Cv2.Rectangle(picture, new Rect(220, 88, 400, 26), Ground, -1));
        var open = Assert.IsType<GearTooltip.Open>(await window.LookAsync(frame, Context(), hosted: true));
        Assert.True(open.Due);
        Assert.Equal(["?"], await Drawn(await Read(await Follow(open, "wand-alt") as GearTooltip.Open)));
    }

    // "Corrupted" takes the marks of a magic item away, and the first reading may lose it.
    [Fact]
    public async Task A_magic_item_is_marked_only_once_it_is_read_to_the_end()
    {
        var read = await Read(await Look("boots-alt"));
        var magic = read with { Item = read.Item with { Rare = false }, Said = read.Reading!.Said! with { Corrupted = false }, Reading = new GearTooltip.Readings([]) };
        Assert.Empty(await Drawn(magic));
        Assert.Equal(["S 340"], await Drawn(magic with { Told = true }));
        Assert.Equal(["✗"], await Drawn(magic with { Told = true, Said = magic.Said! with { Corrupted = true } }));
    }

    // The wand with other numbers, put together from the game's own digits on the same picture. The
    // recognition leaves out "175(170-179)%" at twice the size, whatever the preparation.
    [Fact]
    public async Task Numbers_the_recognition_leaves_out()
    {
        var open = await Read(await Look("numbers", Standard with { Gear = new GearSettings().With("Wand", [new("Wand", "prefix", "+# to maximum Mana", RareS: 1)]) }));
        Assert.Equal(["162(155-169)%", "175(170-179)%", "170(170-179)%", "156(155-169)%", "70(65-74)%", "75(75-79)%", "165(155-169)%"], open.Said is null ? open.Reading!.Said!.Rows.Select(r => r.Line.Replace(" INCREASED ELEMENTAL DAMAGE", "")) : []);
        // By the game's digits alone, from one reading at the size that loses them.
        using var frame = world.Screen("numbers");
        var place = new Box(open.Tooltip.X, open.Tooltip.Y, 797, 860);
        var lines = await world.Pipeline.Titles.ReadLinesAsync(frame.Image, place.Rect(), 2, TextPrep.Plain);
        Assert.DoesNotContain(lines, l => l.Text.Contains("175("));
        var said = GearReading.Of(open.Item.Class, [lines], place, open.Item.Middle, 1, number: hole => world.Pipeline.Glyphs.Read(frame.Image, hole.Rect() with { X = hole.X + place.X, Y = hole.Y + place.Y }, 1));
        Assert.StartsWith("175(170-179)%", said.Rows[1].Line);
        Assert.StartsWith("170(170-179)%", said.Rows[2].Line);
    }

    // No picture of a magic item is at hand: one drawn with the game's title bar and
    // digits, the words in another lettering. Two numbers in one mod and a hybrid are on none of the pictures either.
    [Theory]
    [InlineData(false, new[] { "S 300", "S 330", "A 360" })]
    [InlineData(true, new[] { "✗" })]
    public async Task A_magic_bow(bool corrupted, string[] marks)
    {
        using var frame = DrawnTooltip.Magic("TYRANNICAL GEMINI BOW OF THE VAMPIRE", "BOW: ITEM LEVEL 80", 299,
            ["ADDS 25(21-31) TO 40(36-53) PHYSICAL DAMAGE", "175(170-179)% INCREASED PHYSICAL DAMAGE", "70(65-74)% INCREASED PHYSICAL DAMAGE", "+160(150-174) TO ACCURACY RATING"], ["18(17-19)% INCREASED ATTACK SPEED"], corrupted);
        var open = await Read(await window.LookAsync(frame, Context(), hosted: true) as GearTooltip.Open);
        Assert.Equal(("Gemini Bow", false, 80), (open.Item.Base, open.Item.Rare, open.Level));
        open = Assert.IsType<GearTooltip.Open>(Assert.IsType<Glance.Relabel>(open.Glance(frame.Image, book, Context())).Next);
        string[] drawn = await Drawn(open);
        Assert.True(string.Join('|', marks) == string.Join('|', drawn), string.Join(" | ", drawn.Concat(open.Said!.Rows.Select(r => $"{r.Box.Y} T{r.Tier} {r.Line}")).Concat(open.Reading!.Lines.SelectMany(l => l.Select(x => $"[{x.CenterY:0} {x.Left}-{x.Right} {x.Text}]")))));
    }

    private static Settings Only(string text) => Standard with { Gear = new GearSettings().With("Boots", new GearSettings().RulesOf("Boots").Where(r => r.Text == text)) };

    // The bars of magic and rare items are of much the same shape; the colour of the title tells.
    // For a magic one the picture with blue and red changed places, and a bar that begins at the
    // second line: the base in the first and only line.
    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, true)]
    public async Task Magic_or_rare_is_told_by_the_colour_too(bool blue, bool isRare, bool isMagic)
    {
        using var frame = world.Screen("boots-alt");
        var (style, box) = Assert.Single(world.Pipeline.StyledTooltips(frame.Image));
        Assert.Equal("rare", style);
        var title = await world.Pipeline.Titles.ReadLinesAsync(frame.Image, new Rect(box.X, box.Y, box.Width, 76));
        using var picture = frame.Image.Clone();
        if (blue)
            Cv2.CvtColor(picture, picture, ColorConversionCodes.BGR2RGB);
        var oneLine = box with { Y = box.Y + 31, Height = box.Height - 31 };
        Assert.Equal(isRare, GearTooltip.ItemOf(picture, "rare", box, title, 1) is { Rare: true });
        Assert.Equal(isMagic, GearTooltip.ItemOf(picture, "magic", oneLine, title.Where(l => l.CenterY > oneLine.Y).ToArray(), 1) is { Rare: false });
        Assert.Null(GearTooltip.ItemOf(picture, "unique", box, title, 1));
    }

    // As the engine has it: the inventory holds the tooltip, and its prices stay.
    [Fact]
    public async Task In_the_inventory()
    {
        var inventory = new InventoryGameWindow(world.Pipeline, [], window);
        async Task<IOpenWindow?> Followed(IOpenWindow open, string picture)
        {
            using var frame = world.Screen(picture, inventory: true);
            return await open.FollowAsync(frame, Context());
        }
        Glance Glanced(IOpenWindow open, string picture)
        {
            using var frame = world.Screen(picture, inventory: true);
            return open.Glance(frame.Image, book, Context());
        }
        IOpenWindow open;
        using (var frame = world.Screen("boots", inventory: true))
            open = (await inventory.LookAsync(frame, Context()))!;
        Assert.True(Assert.IsType<GearTooltip.Open>(((ITooltipHost)open).Tooltip).Silent);
        using (var frame = world.Screen("boots", inventory: true))
        {
            var picture = await open.LabelAsync(frame, Task.FromResult(book), Context());
            Assert.DoesNotContain(picture.Labels, l => l.Stat is not null);
            // The silent tooltip is still held.
            open = picture.Next;
        }
        open = Assert.IsType<Glance.Reread>(Glanced(open, "boots-alt")).Next;
        open = (await Followed(open, "boots-alt"))!;
        await Read(((ITooltipHost)open).Tooltip as GearTooltip.Open);
        open = Assert.IsType<Glance.Relabel>(Glanced(open, "boots-alt")).Next;
        using (var frame = world.Screen("boots-alt", inventory: true))
            Assert.Equal("S", Assert.Single((await open.LabelAsync(frame, Task.FromResult(book), Context())).Labels, l => l.Stat is not null).Stat);
        // The exact-price key has nothing to ask for here.
        Assert.Null(TooltipGameWindow.Exact(open));
        // The tooltip closes: marks gone, inventory still there.
        for (int i = 0; i < Tuning.Waystones.GoneAfterMisses; i++)
            if (Glanced(open, "nothing") is Glance.Relabel relabel)
                open = relabel.Next;
        open = Assert.IsType<Glance.Reread>(Glanced(open, "nothing")).Next;
        open = (await Followed(open, "nothing"))!;
        Assert.Null(((ITooltipHost)open).Tooltip);
    }
}
