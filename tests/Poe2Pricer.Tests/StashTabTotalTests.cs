using OpenCvSharp;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Tests;

// The plate with the tab's full value while the tab is open: items come and go, a tooltip opens,
// another tab. The picture is a real Orbs tab (StashPictures); every item of the catalogue costs one
// divine, so the total is the number of items.
public sealed class StashTabTotalTests(InventoryFixture world) : IClassFixture<InventoryFixture>
{
    private readonly LookContext context = new(RumourBook.LoadCached(Path.Combine(Path.GetTempPath(), "poe2pricer-tests-nowhere")), new Settings { FloorValue = 1000, FloorUnit = "div" }, _ => { });

    private static GameCapture.Frame Frame(Mat picture) => GameCapture.Stored(picture.Clone());

    private static Mat Tab() => StashPictures.Read(StashPictures.Carved);

    private StashSlot[] Slots()
    {
        using var picture = Tab();
        return world.Pipeline.Stash.Read(picture, world.Pipeline.Stash.Locate(picture)!);
    }

    // The items the table of the tab names and the catalogue has.
    private int Worth(params int[] without) =>
        Slots().Where(s => s.Name is not null && world.Book.Find(s.Name) is not null && StashPictures.CarvedCounts.ContainsKey(s.Index) && !without.Contains(s.Index)).Sum(s => StashPictures.CarvedCounts[s.Index]);

    private static string Text(int divine) => $"{divine}.00 div";

    private static Label Plate(Picture picture) => Assert.Single(picture.Marks!, m => m.Arrow is not null);

    private async Task<Picture> Labelled(IOpenWindow open, Mat picture)
    {
        using var frame = Frame(picture);
        return await open.LabelAsync(frame, Task.FromResult(world.Book), context);
    }

    private async Task<Picture> Opened(Mat picture, IGameWindow? window = null)
    {
        using var frame = Frame(picture);
        return await Labelled((await (window ?? new StashGameWindow(world.Pipeline)).LookAsync(frame, context))!, picture);
    }

    private async Task<Picture> Follows(Picture shown, Mat picture)
    {
        using var frame = Frame(picture);
        return await Labelled((await shown.Next.FollowAsync(frame, context))!, picture);
    }

    // What the game's tooltip does to the picture: a quarter of it comes through, writing on top.
    private static Mat WithTooltip(Mat picture, Rect at)
    {
        using (var part = new Mat(picture, at))
            part.ConvertTo(part, -1, .26, 2);
        for (int y = at.Y + 30; y < at.Bottom - 8; y += 32)
            Cv2.PutText(picture, "Reforges a rare item", new Point(at.X + 20, y), HersheyFonts.HersheySimplex, .7, new Scalar(190, 170, 150), 1, LineTypes.AntiAlias);
        return picture;
    }

    private static Mat Without(Mat picture, StashSlot slot)
    {
        using var inside = new Mat(picture, new Rect(slot.Bounds.X + 4, slot.Bounds.Y + 4, slot.Bounds.Width - 8, slot.Bounds.Height - 8));
        inside.SetTo(new Scalar(22, 20, 20));
        return picture;
    }

    // The floor (1000 div) takes every label away, but not the total.
    [Fact]
    public async Task The_tab_is_worth_all_that_is_in_it()
    {
        using var tab = Tab();
        var shown = await Opened(tab);
        Assert.Equal((Text(Worth()), Texts.Get("OverlayTabTotal")), (Plate(shown).Text, Plate(shown).Arrow));
        Assert.DoesNotContain(shown.Labels, l => l.Arrow is not null);
    }

    [Fact]
    public async Task A_tooltip_over_the_tab_changes_nothing()
    {
        using var tab = Tab();
        using var pointed = WithTooltip(Tab(), new Rect(40, 195, 420, 330));
        var shown = await Follows(await Follows(await Opened(tab), pointed), pointed);
        Assert.Equal((Text(Worth()), Texts.Get("OverlayTabTotal")), (Plate(shown).Text, Plate(shown).Arrow));
        Assert.Equal(Text(Worth()), Plate(await Follows(shown, tab)).Text);
    }

    // The tooltip lies over the slots above the item; the item's own slot is to be seen.
    [Fact]
    public async Task An_item_taken_out_beside_its_tooltip_is_gone_at_once()
    {
        using var tab = Tab();
        var slot = Slots()[24]; // 21 Exalted Orbs
        using var taken = Without(WithTooltip(Tab(), new Rect(40, 195, 420, slot.Bounds.Y - 15 - 195)), slot);
        Assert.Equal(Text(Worth(without: 24)), Plate(await Follows(await Opened(tab), taken)).Text);
    }

    [Fact]
    public async Task Another_tab_starts_anew()
    {
        using var tab = Tab();
        var shown = await Opened(tab);
        using var bare = Cv2.ImRead(Path.Combine(StashPictures.Ui, "stash-blank-keyboard.png"));
        using var between = Tab();
        using (var place = new Mat(between, new Rect(40, 240, 820, 750)))
            bare.CopyTo(place);
        using var frame = Frame(between);
        var changing = Assert.IsType<Glance.Reread>(shown.Next.Glance(frame.Image, world.Book, context)).Next;
        Assert.DoesNotContain((await Labelled(changing, between)).Marks ?? [], m => m.Arrow is not null);
        // The first look at the next tab, a tooltip over it already: nothing is known of what is under it.
        using var pointed = WithTooltip(Tab(), new Rect(40, 195, 420, 330));
        using var next = Frame(pointed);
        var after = await Labelled((await changing.FollowAsync(next, context))!, pointed);
        Assert.NotEqual(Text(Worth()), Plate(after).Text);
    }

    [Fact]
    public async Task The_plate_stands_beside_the_inventory_too()
    {
        using var both = new Mat(1440, 900 + world.Bag.Width, MatType.CV_8UC3, Scalar.All(0));
        using (var tab = Tab())
        using (var left = new Mat(both, new Rect(0, 0, 900, 1440)))
        using (var right = new Mat(both, new Rect(900, 0, world.Bag.Width, 1440)))
        {
            tab.CopyTo(left);
            world.Bag.CopyTo(right);
        }
        var shown = await Opened(both, new StashBesideInventory(new StashGameWindow(world.Pipeline), new InventoryGameWindow(world.Pipeline, [])));
        Assert.Equal(Text(Worth()), Plate(shown).Text);
        Assert.Equal(Text(Worth()), Plate(await Follows(shown, both)).Text);
    }
}
