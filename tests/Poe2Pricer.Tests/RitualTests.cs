using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using OpenCvSharp;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Tests;

// The recognition with its item pictures, loaded once for all tests of the class (seconds).
public sealed class RitualFixture : IDisposable
{
    public Pipeline Pipeline { get; }
    public Mat Rolled { get; }
    public FavoursGrid Grid { get; }
    public PriceBook Book { get; } = new("Test");

    public RitualFixture()
    {
        string root = Path.GetFullPath(Path.Combine(Here(), "..", ".."));
        Pipeline = new Pipeline(Path.Combine(root, "data", "catalog"), Path.Combine(root, "data", "ui"), new IconStore(Path.Combine(Path.GetTempPath(), "poe2pricer-tests-nowhere"), fetch: false));
        Rolled = Cv2.ImRead(Path.Combine(Here(), "pictures", "ritual-rolled.png"));
        Grid = Pipeline.Locator.Locate(Rolled)!;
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
        Rolled.Dispose();
    }
}

// A reroll while the Ritual window stays open, on a stream too soft for the number on the reroll
// button to be found: then the items tell the new roll. The picture is a real screen after a
// reroll (GeForce NOW, 3440×1440 streamed to 5120×2160, 22.12.2026, brought to 1440 px high, the
// scene around the window blackened). There is none from before the reroll: the earlier roll is
// put together from the same items at other places.
public sealed class RitualTests(RitualFixture world) : IClassFixture<RitualFixture>
{
    // As they lie in the picture (0-based).
    private static readonly string[] After =
    [
        "Omen of Catalysing Exaltation 0,0",
        "Titanrot Cataphract 2,0",
        "Brynhand's Mark 4,0",
        "Icefang Orbit 0,1",
        "Northpaw 0,2",
        "Oaksworn 2,3",
        "Pillar of the Caged God 0,4",
        "Brynhand's Mark 2,6",
        "Omen of Refreshment 0,8",
    ];

    private readonly List<string> log = [];

    private LookContext Context => new(RumourBook.LoadCached(Path.Combine(Path.GetTempPath(), "poe2pricer-tests-nowhere")), new Settings(), log.Add);

    private int Rolls => log.Count(l => l.StartsWith("new roll detected"));

    private Rect Cells(int column, int row, int columns, int rows) => FavoursLocator.CellBox(world.Grid, column, row, columns, rows).Rect();

    private Mat Rolled() => world.Rolled.Clone();

    private void Put(Mat to, int toColumn, int toRow, int fromColumn, int fromRow, int columns, int rows)
    {
        using var from = new Mat(world.Rolled, Cells(fromColumn, fromRow, columns, rows));
        using var at = new Mat(to, Cells(toColumn, toRow, columns, rows));
        Cv2.Resize(from, at, at.Size());
    }

    private void Clear(Mat picture, int column, int row, int columns, int rows) => Put(picture, column, row, 8, 0, columns, rows);

    // The roll before: two uniques changed places, the boots and one hammer lay elsewhere. The
    // omen, the ring, the staff and the second hammer were deferred and stay.
    private Mat Earlier()
    {
        var picture = Rolled();
        Put(picture, 2, 0, 2, 3, 2, 3);
        Put(picture, 2, 3, 2, 0, 2, 3);
        Clear(picture, 4, 0, 2, 3);
        Put(picture, 6, 2, 4, 0, 2, 3);
        Clear(picture, 0, 2, 2, 2);
        Put(picture, 4, 0, 0, 2, 2, 2);
        return picture;
    }

    // As the stream's compression leaves it: every pixel a little off, the picture the same.
    private static Mat Compressed(Mat picture, int quality)
    {
        using var held = picture;
        Cv2.ImEncode(".jpg", held, out byte[] bytes, new ImageEncodingParam(ImwriteFlags.JpegQuality, quality));
        return Cv2.ImDecode(bytes, ImreadModes.Color);
    }

    private Mat Times(Mat picture, double factor, int column, int row, int columns, int rows)
    {
        using var part = new Mat(picture, Cells(column, row, columns, rows));
        part.ConvertTo(part, -1, factor);
        return picture;
    }

    private static string[] Names(Picture picture) => [.. ((Recognition)((dynamic)picture.Description).Favours).Items.OrderBy(i => i.Row).ThenBy(i => i.Column).Select(i => $"{i.Name} {i.Column},{i.Row}")];

    private async Task<Picture> Labelled(IOpenWindow open, GameCapture.Frame frame) => await open.LabelAsync(frame, Task.FromResult(world.Book), Context);

    private async Task<Picture> Opened(Mat picture)
    {
        using var held = picture;
        using var frame = GameCapture.Stored(held);
        return await Labelled((await new FavoursGameWindow(world.Pipeline).LookAsync(frame, Context))!, frame);
    }

    // The picture stands for some seconds: a glance and a follow each, as the overlay takes them.
    private async Task<Picture> Stands(Picture before, Mat picture, int seconds = 2)
    {
        using var held = picture;
        using var frame = GameCapture.Stored(held);
        var shown = before;
        for (int i = 0; i < seconds; i++)
        {
            var open = shown.Next;
            using var part = GameCapture.Stored(held, area: open.GlanceArea);
            var glance = open.Glance(part.Image, world.Book, Context);
            Assert.IsNotType<Glance.Gone>(glance);
            if (glance is Glance.Reread reread)
                open = reread.Next;
            shown = await Labelled((await open.FollowAsync(frame, Context))!, frame);
        }
        return shown;
    }

    // What the other tests rest on.
    [Fact]
    public async Task The_number_cannot_be_found_and_the_items_can()
    {
        Assert.Null(RerollMark.Of(world.Rolled, world.Grid));
        Assert.Equal(After, Names(await Opened(Rolled())));
    }

    [Fact]
    public async Task A_reroll_is_read_and_priced()
    {
        var shown = await Stands(await Opened(Earlier()), Rolled());
        Assert.Equal(After, Names(shown));
        Assert.Equal(After.Length, shown.Labels.Count(l => l.Text is not null));
        Assert.Equal(1, Rolls);
    }

    // Nearly everything was deferred. The new items are darker in places than the old ones were
    // there, which must not pass for a tooltip.
    [Fact]
    public async Task A_reroll_that_changes_two_items_only()
    {
        var before = Rolled();
        Put(before, 2, 0, 2, 3, 2, 3);
        Put(before, 2, 3, 2, 0, 2, 3);
        Assert.Equal(After, Names(await Stands(await Opened(before), Rolled())));
        Assert.Equal(1, Rolls);
    }

    [Fact]
    public async Task Two_rerolls_one_after_the_other()
    {
        var first = await Opened(Rolled());
        var second = await Stands(first, Earlier());
        Assert.Contains("Oaksworn 2,0", Names(second));
        Assert.Equal(After, Names(await Stands(second, Rolled())));
        Assert.Equal(2, Rolls);
    }

    [Theory]
    [InlineData(90)]
    [InlineData(50)]
    [InlineData(25)]
    public async Task The_same_roll_through_the_streams_compression(int quality)
    {
        var shown = await Stands(await Opened(Rolled()), Compressed(Rolled(), quality));
        Assert.Equal(After, Names(shown));
        Assert.Equal(0, Rolls);
    }

    [Fact]
    public async Task Bought_items_are_no_reroll()
    {
        var bought = Rolled();
        Clear(bought, 2, 0, 2, 3);
        Clear(bought, 0, 2, 2, 2);
        var shown = await Stands(await Opened(Rolled()), bought);
        Assert.Equal(After.Where(n => !n.StartsWith("Titanrot") && !n.StartsWith("Northpaw")), Names(shown));
        Assert.Equal(0, Rolls);
    }

    [Fact]
    public async Task Greyed_items_are_no_reroll()
    {
        var greyed = Times(Times(Rolled(), .6, 0, 0, 6, 3), .6, 0, 3, 4, 3);
        Assert.Equal(After, Names(await Stands(await Opened(Rolled()), greyed)));
        Assert.Equal(0, Rolls);
    }

    // A tooltip's body darkens what lies under it, its title bar replaces it.
    private Mat Tooltip(Mat picture)
    {
        Times(picture, .2, 1, 1, 8, 4);
        using var title = new Mat(picture, Cells(1, 1, 8, 1));
        title.SetTo(new Scalar(30, 42, 60));
        Cv2.PutText(title, "TITANROT CATAPHRACT", new Point(60, 45), HersheyFonts.HersheyComplex, 1.2, new Scalar(90, 150, 200), 2);
        return picture;
    }

    [Fact]
    public async Task A_tooltip_is_no_reroll()
    {
        var under = await Stands(await Opened(Rolled()), Tooltip(Rolled()));
        Assert.Equal(After, Names(await Stands(under, Rolled())));
        Assert.Equal(0, Rolls);
    }

    [Fact]
    public async Task A_reroll_first_seen_under_a_tooltip()
    {
        var under = await Stands(await Opened(Earlier()), Tooltip(Rolled()));
        Assert.Equal(After, Names(await Stands(under, Rolled())));
    }
}
