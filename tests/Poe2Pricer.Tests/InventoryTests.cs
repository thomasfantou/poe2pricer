using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using OpenCvSharp;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Tests;

// The recognition with its item pictures, loaded once for all tests of the class (seconds).
public sealed class InventoryFixture : IDisposable
{
    public Pipeline Pipeline { get; }
    public Mat Bag { get; }
    public FavoursGrid Grid { get; }
    public PriceBook Book { get; } = new("Test");

    public InventoryFixture()
    {
        string root = Path.GetFullPath(Path.Combine(Here(), "..", ".."));
        Pipeline = new Pipeline(Path.Combine(root, "data", "catalog"), Path.Combine(root, "data", "ui"), new IconStore(Path.Combine(Path.GetTempPath(), "poe2pricer-tests-nowhere"), fetch: false));
        Bag = Cv2.ImRead(Path.Combine(Here(), "pictures", "inventory-uniques.png"));
        Grid = Pipeline.Place.Locate(Bag)!;
        // Every item of the catalogue at one divine.
        var names = Pipeline.Recognizer.Catalog.Items.Select(i => i.NameEn).Distinct().ToArray();
        Book.AddExchange(new JsonObject
        {
            ["core"] = new JsonObject { ["primary"] = "divine", ["rates"] = new JsonObject { ["exalted"] = 100m } },
            ["items"] = new JsonArray([.. names.Select((n, i) => (JsonNode)new JsonObject { ["id"] = $"i{i}", ["name"] = n })]),
            ["lines"] = new JsonArray([.. names.Select((_, i) => (JsonNode)new JsonObject { ["id"] = $"i{i}", ["primaryValue"] = 1m })]),
        }, "Currency");
    }

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    public void Dispose()
    {
        Pipeline.Dispose();
        Bag.Dispose();
    }
}

// The inventory's prices while items come, go and are pointed at. The picture is the right part of
// a real screen (22.12.2026, brought to 1440 px high): six priced one-cell items and two uniques,
// a helmet (2×2) and a sceptre (2×3). A unique whose cells did not all change at once was read in
// pieces and stayed without a price until the inventory was opened anew.
public sealed class InventoryTests(InventoryFixture world) : IClassFixture<InventoryFixture>
{
    private static readonly (int Row, int Column)[] Helmet = [(1, 10), (1, 11), (2, 10), (2, 11)],
        Sceptre = [(2, 8), (2, 9), (3, 8), (3, 9), (4, 8), (4, 9)],
        Uniques = [.. Helmet, .. Sceptre];

    private Rect Cell(int row, int column) => FavoursLocator.CellBox(world.Grid, column - 1, row - 1, 1, 1).Rect();

    private Mat Full() => world.Bag.Clone();

    // The inventory with nothing on these cells.
    private Mat Without(params (int Row, int Column)[] cells)
    {
        var picture = Full();
        using var empty = new Mat(world.Bag, Cell(5, 6));
        foreach (var (row, column) in cells)
        {
            using var to = new Mat(picture, Cell(row, column));
            Cv2.Resize(empty, to, to.Size());
        }
        return picture;
    }

    private Mat Darkened(Mat picture, int row, int column, int columns, int rows)
    {
        using var part = new Mat(picture, FavoursLocator.CellBox(world.Grid, column - 1, row - 1, columns, rows).Rect());
        part.ConvertTo(part, -1, .2);
        return picture;
    }

    // The sceptre's cells on the green ground of an item under the mouse.
    private Mat Pointed(Mat picture)
    {
        foreach (var (row, column) in Sceptre)
        {
            using var cell = new Mat(picture, Cell(row, column));
            for (int y = 0; y < cell.Rows; y++)
            for (int x = 0; x < cell.Cols; x++)
                if (cell.At<Vec3b>(y, x) is var p && ItemGround.Blue(p) && p.Item2 < 40)
                    cell.Set(y, x, new Vec3b(5, 45, 5));
        }
        return picture;
    }

    private static GameCapture.Frame Frame(Mat picture, Box? area = null)
    {
        var held = new Mat(picture.Size(), picture.Type(), Scalar.All(0));
        var part = (area?.Rect() ?? new Rect(0, 0, picture.Width, picture.Height)).Intersect(new Rect(0, 0, picture.Width, picture.Height));
        using (var from = new Mat(picture, part))
        using (var to = new Mat(held, part))
            from.CopyTo(to);
        return GameCapture.Stored(held);
    }

    private readonly LookContext context = new(RumourBook.LoadCached(Path.Combine(Path.GetTempPath(), "poe2pricer-tests-nowhere")), new Settings(), _ => { });

    private async Task<Picture> Labelled(IOpenWindow open, GameCapture.Frame frame) => await open.LabelAsync(frame, Task.FromResult(world.Book), context);

    private async Task<IOpenWindow> Opened(Mat picture)
    {
        using var held = picture;
        using var frame = Frame(held);
        return (await Labelled((await new InventoryGameWindow(world.Pipeline, []).LookAsync(frame, context))!, frame)).Next;
    }

    // The picture stands for a second: some glances as the overlay's control takes them, and the
    // follow at its end.
    private async Task<(IOpenWindow Open, int Prices, int Follows)> Stands(IOpenWindow open, Mat picture)
    {
        using var held = picture;
        using var whole = Frame(held);
        int follows = 0;
        for (int i = 0; i < 4; i++)
        {
            using var part = Frame(held, open.GlanceArea);
            switch (open.Glance(part.Image, world.Book, context))
            {
                case Glance.Relabel relabel:
                    open = (await Labelled(relabel.Next, part)).Next;
                    break;
                case Glance.Reread reread:
                    follows++;
                    open = (await Labelled((await reread.Next.FollowAsync(whole, context))!, whole)).Next;
                    break;
                case Glance.Gone gone:
                    Assert.Fail(gone.Why);
                    break;
            }
        }
        var last = await Labelled((await open.FollowAsync(whole, context))!, whole);
        return (last.Next, last.Labels.Count(l => l.Text is not null), follows);
    }

    [Fact]
    public async Task A_fresh_look_prices_everything()
    {
        Assert.Equal(8, (await Stands(await Opened(Full()), Full())).Prices);
        Assert.Equal(6, (await Stands(await Opened(Without(Uniques)), Without(Uniques))).Prices);
    }

    [Fact]
    public async Task Uniques_that_arrive_at_once() => Assert.Equal(8, (await Stands(await Opened(Without(Uniques)), Full())).Prices);

    [Fact]
    public async Task Uniques_that_arrive_in_two_stages()
    {
        var open = await Opened(Without(Uniques));
        (open, _, _) = await Stands(open, Without([.. Helmet[..2], .. Sceptre[..3]]));
        Assert.Equal(8, (await Stands(open, Full())).Prices);
    }

    [Fact]
    public async Task A_unique_under_the_mouse_keeps_its_price()
    {
        var (open, prices, _) = await Stands(await Opened(Full()), Pointed(Full()));
        Assert.Equal(8, prices);
        Assert.Equal(8, (await Stands(open, Full())).Prices);
    }

    [Fact]
    public async Task A_unique_that_arrives_half_under_a_tooltip()
    {
        var (open, _, _) = await Stands(await Opened(Without(Uniques)), Darkened(Full(), 1, 7, 5, 2));
        Assert.Equal(8, (await Stands(open, Full())).Prices);
    }

    [Fact]
    public async Task A_tooltip_over_a_unique_and_gone_again()
    {
        var (open, prices, _) = await Stands(await Opened(Full()), Darkened(Full(), 1, 7, 5, 2));
        Assert.Equal(7, prices); // the helmet lies under it
        Assert.Equal(8, (await Stands(open, Full())).Prices);
    }

    [Fact]
    public async Task A_unique_dropped_from_the_cursor()
    {
        var held = Without(Uniques);
        var at = FavoursLocator.CellBox(world.Grid, 7, 1, 2, 3).Rect();
        using (var from = new Mat(world.Bag, at))
        using (var to = new Mat(held, new Rect(at.X - 25, at.Y - 20, at.Width, at.Height)))
            from.CopyTo(to);
        var (open, _, _) = await Stands(await Opened(Without(Uniques)), held);
        Assert.Equal(8, (await Stands(open, Full())).Prices);
    }

    [Fact]
    public async Task Uniques_taken_out_lose_their_price()
    {
        var (open, prices, _) = await Stands(await Opened(Full()), Without(Uniques));
        Assert.Equal(6, prices);
        Assert.Equal(8, (await Stands(open, Full())).Prices);
    }

    // The whole grid is read once after something changed, not again and again.
    [Fact]
    public async Task A_picture_that_stands_still_is_left_alone()
    {
        var (open, _, _) = await Stands(await Opened(Without(Uniques)), Full());
        Assert.Equal(0, (await Stands(open, Full())).Follows);
    }
}
