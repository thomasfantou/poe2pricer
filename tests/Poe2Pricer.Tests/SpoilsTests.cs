using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using OpenCvSharp;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Tests;

// The recognition with its item pictures, loaded once for all tests of the class (seconds).
public sealed class SpoilsFixture : IDisposable
{
    public Pipeline Pipeline { get; }
    public Mat Screen { get; }
    public FavoursGrid Grid { get; } = new(UiMode.KeyboardMouse, new Box(73, 205, 842, 842), Tuning.Favours.Cell, 1);
    public PriceBook Book { get; } = new("Test");

    public SpoilsFixture()
    {
        string root = Path.GetFullPath(Path.Combine(Here(), "..", ".."));
        Pipeline = new Pipeline(Path.Combine(root, "data", "catalog"), Path.Combine(root, "data", "ui"), new IconStore(Path.Combine(Path.GetTempPath(), "poe2pricer-tests-nowhere"), fetch: false));
        Screen = Cv2.ImRead(Path.Combine(Here(), "pictures", "war-spoils.png"));
        // Every item of the catalogue at one divine.
        var names = Pipeline.Recognizer.Catalog.Items.Select(i => i.NameEn).Distinct().ToArray();
        Book.AddExchange(new JsonObject
        {
            ["core"] = new JsonObject { ["primary"] = "divine", ["rates"] = new JsonObject { ["exalted"] = 100m } },
            ["items"] = new JsonArray([.. names.Select((n, i) => (JsonNode)new JsonObject { ["id"] = $"i{i}", ["name"] = n })]),
            ["lines"] = new JsonArray([.. names.Select((_, i) => (JsonNode)new JsonObject { ["id"] = $"i{i}", ["primaryValue"] = 1m })]),
        }, "Currency");
    }

    public static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    public void Dispose()
    {
        Pipeline.Dispose();
        Screen.Dispose();
    }
}

// The War Spoils window (22.12.2026, a real screen brought to 1440 px high, the scene around it
// blackened): six uniques, two of them with an empty socket, the inventory beside it.
public sealed class SpoilsTests(SpoilsFixture world) : IClassFixture<SpoilsFixture>
{
    private static readonly (string Name, int Column, int Row, int Columns, int Rows)[] Six =
    [
        ("Shankgonne", 0, 0, 2, 2),
        ("Torchoak Step", 2, 0, 2, 2), // with a socket
        ("Geofri's Sanctuary", 0, 2, 2, 3), // on red: the character cannot wear it
        ("The Barrow Dweller", 0, 5, 2, 3),
        ("Bushwhack", 0, 8, 2, 2), // with a socket
        ("Briarpatch", 0, 10, 2, 2),
    ];

    private static (string, int, int, int, int)[] Told(IEnumerable<InventoryItem> items) => [.. items.Select(i => (i.Name, i.Column, i.Row, i.Columns, i.Rows))];

    [Fact]
    public void The_window_is_found_by_its_frame()
    {
        var grid = world.Pipeline.Spoils.Locate(world.Screen);
        Assert.NotNull(grid);
        Assert.InRange(grid.Bounds.X, world.Grid.Bounds.X - 2, world.Grid.Bounds.X + 2);
        Assert.InRange(grid.Bounds.Y, world.Grid.Bounds.Y - 2, world.Grid.Bounds.Y + 2);
        Assert.Equal(world.Grid.Bounds.Width, grid.Bounds.Width);
        Assert.Equal(world.Grid.Bounds.Height, grid.Bounds.Height);
    }

    [Fact]
    public void The_inventory_alone_is_not_the_window()
    {
        using var other = Cv2.ImRead(Path.Combine(SpoilsFixture.Here(), "pictures", "inventory-uniques.png"));
        Assert.Null(world.Pipeline.Spoils.Locate(other));
    }

    [Fact]
    public void All_six_uniques_are_told_also_with_a_socket() =>
        Assert.Equal(Six, Told(new SpoilsItems(world.Pipeline.Recognizer).Read(world.Screen, world.Grid, _ => true)));

    // The green armour's upper row lies under something: it is not told by the rest of it.
    [Fact]
    public void An_item_that_is_partly_covered_is_not_read() =>
        Assert.Equal(Six.Where(i => i.Row != 5), Told(new SpoilsItems(world.Pipeline.Recognizer).Read(world.Screen, world.Grid, cell => cell / SpoilsPlace.Columns != 5)));

    private Rect Place(int column, int row, int columns, int rows) => FavoursLocator.CellBox(world.Grid, column, row, columns, rows).Rect();

    private Mat Full() => world.Screen.Clone();

    // Under a tooltip: the game darkens what lies behind one.
    private Mat Darkened(int column, int row, int columns, int rows)
    {
        var picture = Full();
        using var part = new Mat(picture, Place(column, row, columns, rows));
        part.ConvertTo(part, -1, .2);
        return picture;
    }

    // Something opaque over these cells.
    private Mat Hidden(int column, int row, int columns, int rows)
    {
        var picture = Full();
        Cv2.Rectangle(picture, Place(column, row, columns, rows), Scalar.All(0), -1);
        return picture;
    }

    // An item was taken out: its cells are empty.
    private Mat Without(int column, int row, int columns, int rows)
    {
        var picture = Full();
        using var empty = new Mat(world.Screen, Place(8, 4, 1, 1));
        for (int y = row; y < row + rows; y++)
        for (int x = column; x < column + columns; x++)
        {
            using var to = new Mat(picture, Place(x, y, 1, 1));
            Cv2.Resize(empty, to, to.Size());
        }
        return picture;
    }

    // War Spoils closed, the inventory still open.
    private Mat Closed()
    {
        var picture = Full();
        Cv2.Rectangle(picture, new Rect(0, 0, 1100, picture.Height), Scalar.All(0), -1);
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

    private async Task<IOpenWindow> Opened(Mat picture, IGameWindow? window = null)
    {
        using var held = picture;
        using var frame = Frame(held);
        return (await Labelled((await (window ?? new SpoilsGameWindow(world.Pipeline)).LookAsync(frame, context))!, frame)).Next;
    }

    // The picture stands for a second: some glances as the overlay's control takes them, and the
    // follow at its end.
    private async Task<(IOpenWindow Open, int Prices, int Follows)> Stands(IOpenWindow open, Mat picture)
    {
        using var held = picture;
        using var whole = Frame(held);
        int follows = 0;
        for (int i = 0; i < 6; i++)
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
    public async Task Every_unique_has_its_price() => Assert.Equal(6, (await Stands(await Opened(Full()), Full())).Prices);

    [Fact]
    public async Task A_tooltip_hides_the_prices_under_it_and_gives_them_back()
    {
        var (open, prices, _) = await Stands(await Opened(Full()), Darkened(0, 0, 6, 5));
        Assert.Equal(3, prices); // two pairs of boots and the robe lie under it
        Assert.Equal(6, (await Stands(open, Full())).Prices);
    }

    [Fact]
    public async Task What_was_hidden_when_the_window_opened_is_read_once_it_is_free()
    {
        var (open, prices, _) = await Stands(await Opened(Hidden(0, 0, 4, 1)), Hidden(0, 0, 4, 1));
        Assert.Equal(4, prices);
        Assert.Equal(6, (await Stands(open, Full())).Prices);
    }

    [Fact]
    public async Task What_was_dark_when_the_window_opened_is_read_once_it_is_free() =>
        Assert.Equal(6, (await Stands(await Opened(Darkened(0, 0, 6, 5)), Full())).Prices);

    [Fact]
    public async Task An_item_taken_out_loses_its_price() => Assert.Equal(5, (await Stands(await Opened(Full()), Without(0, 5, 2, 3))).Prices);

    [Fact]
    public async Task A_picture_that_stands_still_is_left_alone() => Assert.Equal(0, (await Stands(await Opened(Full()), Full())).Follows);

    // As the overlay finds them: the first window of the list whose switch is on.
    private async Task<Picture?> Shown(Mat picture, Settings settings)
    {
        using var held = picture;
        using var frame = Frame(held);
        var here = context with { Settings = settings };
        return await GameWindows.Standard(world.Pipeline).LookAsync(frame, here, w => w.Profile.Auto.Get(settings)) is { } open
            ? await open.LabelAsync(frame, Task.FromResult(world.Book), here)
            : null;
    }

    private async Task<int> InventoryPrices() => (await Stands(await Opened(Closed(), new InventoryGameWindow(world.Pipeline, [])), Closed())).Prices;

    [Fact]
    public async Task The_inventory_beside_it_keeps_its_prices()
    {
        int beside = await InventoryPrices();
        Assert.InRange(beside, 1, 20);
        Assert.Equal(6 + beside, (await Shown(Full(), new Settings()))!.Labels.Count(l => l.Text is not null));
        Assert.Equal(6, (await Shown(Full(), new Settings { AutoInventory = false }))!.Labels.Count(l => l.Text is not null));
        Assert.Equal(beside, (await Shown(Full(), new Settings { AutoSpoils = false }))!.Labels.Count(l => l.Text is not null));
    }

    [Fact]
    public async Task The_inventory_goes_on_alone_when_it_closes()
    {
        var both = (await Shown(Full(), new Settings()))!.Next;
        Assert.Equal(await InventoryPrices(), (await Stands(both, Closed())).Prices);
    }
}
