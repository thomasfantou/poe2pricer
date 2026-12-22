using System.Collections.Concurrent;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using OpenCvSharp;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Tests;

// Items poe.ninja prices and the shipped catalogue does not know. The inventory is the one of
// InventoryTests; the catalogue here is a small one without the items in question, and a stand-in
// serves their pictures as poe.ninja and the game's picture server do. No network.
public sealed class NewItemsTests : IDisposable
{
    private const string Corona = "Corona of the Red Sun",
        CoronaArt = "2DItems/Armours/Helmets/Uniques/CoronaOfTheRedSun",
        Scroll = "Scroll of Wisdom";

    private static readonly string Root = Path.GetFullPath(Path.Combine(Here(), "..", ".."));
    private static readonly Catalog Shipped = JsonFiles.Read<Catalog>(Path.Combine(Root, "data", "catalog", "catalog.json"));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    private readonly string folder = Directory.CreateTempSubdirectory("poe2pricer-new-").FullName;
    private readonly Server server = new();
    private readonly List<string> log = [];
    private readonly List<IDisposable> held = [];
    private readonly LookContext context;

    public NewItemsTests() => context = new(RumourBook.LoadCached(Path.Combine(folder, "nowhere")), new Settings(), _ => { });

    public void Dispose()
    {
        held.ForEach(h => h.Dispose());
        Directory.Delete(folder, recursive: true);
    }

    private sealed class Server : HttpMessageHandler
    {
        public ConcurrentDictionary<string, byte[]> Pictures { get; } = new();
        public ConcurrentQueue<string> Asked { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string address = request.RequestUri!.AbsoluteUri;
            Asked.Enqueue(address);
            return Task.FromResult(Pictures.TryGetValue(address, out var picture) ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(picture) } : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private static CatalogItem Item(string name) => Shipped.Items.Single(i => i.NameEn == name);

    private static string PictureOf(string name) => Path.Combine(Root, "data", "catalog", Item(name).Image);

    // The program's recognition with what lies in the inventory of the picture and some other
    // uniques and omens, but not with these.
    private Pipeline Knowing(params string[] without)
    {
        string[] there = ["Orb of Transmutation", "Orb of Augmentation", "Regal Orb", "Exalted Orb"];
        var items = Shipped
            .Items.Where(i => there.Any(i.NameEn.EndsWith) || i.NameEn is Scroll or Corona or "Kulemak's Invitation" or "Font of Power" || i.NameEn.StartsWith("Omen of ") || i.Kind == "unique" && i.Id.StartsWith('B'))
            .Where(i => !without.Contains(i.NameEn))
            .Select(i => i with { Image = Path.Combine(Root, "data", "catalog", i.Image) })
            .ToArray();
        string data = Directory.CreateDirectory(Path.Combine(folder, "catalogue")).FullName;
        JsonFiles.Write(Path.Combine(data, "catalog.json"), Shipped with { Items = items });
        var pipeline = new Pipeline(data, Path.Combine(Root, "data", "ui"), new IconStore(Path.Combine(folder, "icons"), handler: server));
        held.Add(pipeline);
        return pipeline;
    }

    // A unique's address as poe.ninja gives it: the art and its size in cells stand in it.
    private static string Address(string art, int? width = null, int? height = null)
    {
        var what = new JsonObject { ["f"] = art, ["scale"] = 1, ["realm"] = "poe2" };
        if (width is not null)
            (what["w"], what["h"]) = (width, height);
        string packed = Convert.ToBase64String(Encoding.UTF8.GetBytes(new JsonArray(25, 14, what).ToJsonString())).TrimEnd('=');
        return $"https://web.poecdn.com/gen/image/{packed}/0123456789/{art.Split('/')[^1]}.png";
    }

    private static JsonObject Core() => new() { ["primary"] = "divine", ["rates"] = new JsonObject { ["exalted"] = 100m } };

    private static PriceBook Uniques(params (string Name, string Address)[] uniques)
    {
        var book = new PriceBook("Test");
        book.AddUniques(new JsonObject
        {
            ["core"] = Core(),
            ["lines"] = new JsonArray([.. uniques.Select(u => (JsonNode)new JsonObject { ["name"] = u.Name, ["baseType"] = "Base", ["primaryValue"] = 1m, ["listingCount"] = 5, ["icon"] = u.Address })]),
        }, "UniqueArmours");
        return book;
    }

    private static PriceBook Others(params (string Name, string Address)[] items)
    {
        var book = new PriceBook("Test");
        book.AddExchange(new JsonObject
        {
            ["core"] = Core(),
            ["items"] = new JsonArray([.. items.Select((x, i) => (JsonNode)new JsonObject { ["id"] = $"i{i}", ["name"] = x.Name, ["image"] = x.Address })]),
            ["lines"] = new JsonArray([.. items.Select((_, i) => (JsonNode)new JsonObject { ["id"] = $"i{i}", ["primaryValue"] = 1m })]),
        }, "Currency");
        return book;
    }

    private Task Learn(Pipeline pipeline, PriceBook book) => new NewItems(pipeline, log.Add).AddAsync(book);

    private GameCapture.Frame Bag()
    {
        var frame = GameCapture.Stored(Cv2.ImRead(Path.Combine(Here(), "pictures", "inventory-uniques.png")));
        held.Add(frame);
        return frame;
    }

    private async Task<int> Prices(IOpenWindow open, GameCapture.Frame frame, PriceBook book) =>
        (await open.LabelAsync(frame, Task.FromResult(book), context)).Labels.Count(l => l.Text is not null);

    private async Task<int> PricesAtFirstLook(Pipeline pipeline, PriceBook book)
    {
        var frame = Bag();
        return await Prices((await new InventoryGameWindow(pipeline, []).LookAsync(frame, context))!, frame, book);
    }

    [Fact]
    public async Task A_new_unique_is_priced()
    {
        var pipeline = Knowing(without: Corona);
        string address = Address(CoronaArt, 2, 2);
        server.Pictures[address] = File.ReadAllBytes(PictureOf(Corona));
        var book = Uniques((Corona, address));
        Assert.Equal(0, await PricesAtFirstLook(pipeline, book));

        await Learn(pipeline, book);

        Assert.Equal(1, await PricesAtFirstLook(pipeline, book));
        Assert.Contains(log, l => l.Contains(Corona));
    }

    // The inventory was open while the prices came.
    [Fact]
    public async Task An_open_inventory_is_read_again()
    {
        var pipeline = Knowing(without: Corona);
        string address = Address(CoronaArt, 2, 2);
        server.Pictures[address] = File.ReadAllBytes(PictureOf(Corona));
        var book = Uniques((Corona, address));
        var frame = Bag();
        var open = (await new InventoryGameWindow(pipeline, []).LookAsync(frame, context))!;
        open = (await open.FollowAsync(frame, context))!;

        await Learn(pipeline, book);

        open = (await open.FollowAsync(frame, context))!;
        Assert.Equal(1, await Prices(open, frame, book));
    }

    // poe.ninja's own files: 1.64 times the picture of the game, filled up at the right and below.
    [Fact]
    public async Task A_new_stackable_item_is_priced()
    {
        var pipeline = Knowing(without: Scroll);
        const string address = "https://assets.poe.ninja/poe2/items/stackablecurrency/currencyidentification.webp";
        using (var small = Cv2.ImRead(PictureOf(Scroll), ImreadModes.Unchanged))
        using (var file = new Mat(108, 108, MatType.CV_8UC4, Scalar.All(0)))
        using (var place = new Mat(file, new Rect(0, 0, 105, 105)))
        {
            Assert.Equal(64, small.Width);
            Cv2.Resize(small, place, place.Size(), 0, 0, InterpolationFlags.Cubic);
            server.Pictures[address] = file.ImEncode(".webp", new ImageEncodingParam(ImwriteFlags.WebPQuality, 95));
        }
        var book = Others((Scroll, address));

        await Learn(pipeline, book);

        Assert.Equal(1, await PricesAtFirstLook(pipeline, book));
    }

    // A rare on that base looks the same and would get the unique's price.
    [Theory]
    [InlineData("2DItems/Armours/Gloves/Basetypes/GlovesStr07", 2, 2)]
    [InlineData("2DItems/Offhand/Shields/Crest06", 2, 2)]
    [InlineData(CoronaArt, null, null)]
    public async Task A_unique_that_cannot_be_told_from_an_ordinary_item_is_left_out(string art, int? width, int? height)
    {
        var pipeline = Knowing();
        var book = Uniques(("Caged Mammoth", Address(art, width, height)));
        var news = new NewItems(pipeline, log.Add);

        await news.AddAsync(book);
        await news.AddAsync(book);

        Assert.Empty(server.Asked);
        Assert.DoesNotContain(pipeline.Recognizer.Catalog.Items, i => i.NameEn == "Caged Mammoth");
        Assert.Single(log, l => l.Contains("Caged Mammoth"));
    }

    [Fact]
    public async Task What_the_catalogue_knows_is_not_asked_for()
    {
        var pipeline = Knowing();
        var before = pipeline.Recognizer.Catalog;

        await Learn(pipeline, Uniques((Corona, Address(CoronaArt, 2, 2))));

        Assert.Empty(server.Asked);
        Assert.Same(before, pipeline.Recognizer.Catalog);
    }

    [Fact]
    public async Task The_next_prices_add_nothing_twice()
    {
        var pipeline = Knowing(without: Corona);
        string address = Address(CoronaArt, 2, 2);
        server.Pictures[address] = File.ReadAllBytes(PictureOf(Corona));

        await Learn(pipeline, Uniques((Corona, address)));
        await Learn(pipeline, Uniques((Corona, address)));

        Assert.Single(server.Asked);
        Assert.Single(pipeline.Recognizer.Catalog.Items, i => i.NameEn == Corona);
    }

    // The picture server did not answer: tried again with the next prices.
    [Fact]
    public async Task A_picture_that_did_not_come_is_fetched_with_the_next_prices()
    {
        var pipeline = Knowing(without: Corona);
        string address = Address(CoronaArt, 2, 2);
        var news = new NewItems(pipeline, log.Add);
        await news.AddAsync(Uniques((Corona, address)));
        Assert.DoesNotContain(pipeline.Recognizer.Catalog.Items, i => i.NameEn == Corona);

        server.Pictures[address] = File.ReadAllBytes(PictureOf(Corona));
        await news.AddAsync(Uniques((Corona, address)));

        Assert.Contains(pipeline.Recognizer.Catalog.Items, i => i.NameEn == Corona);
    }

    // Two items, one picture: which of them it is cannot be told, so neither gets a price.
    [Fact]
    public async Task A_new_item_with_the_picture_of_a_known_one_leaves_both_without_a_price()
    {
        var pipeline = Knowing();
        string address = Address(CoronaArt, 2, 2);
        server.Pictures[address] = File.ReadAllBytes(PictureOf(Corona));
        var book = Uniques((Corona, address), ("Corona of the Blue Moon", address));
        Assert.Equal(1, await PricesAtFirstLook(pipeline, book));

        await Learn(pipeline, book);

        Assert.Equal(0, await PricesAtFirstLook(pipeline, book));
    }

    // Omens of one shape differ in colour only; greyed out they are told by their tooltip.
    [Fact]
    public async Task A_new_omen_joins_the_group_of_its_shape()
    {
        const string known = "Omen of Sinistral Exaltation", added = "Omen of Sinistral Novelty";
        var pipeline = Knowing();
        const string address = "https://assets.poe.ninja/poe2/items/omen/voodooomens2green.webp";
        server.Pictures[address] = File.ReadAllBytes(PictureOf(known));

        await Learn(pipeline, Others((added, address)));

        string id = pipeline.Recognizer.Catalog.Items.Single(i => i.NameEn == added).Id;
        Assert.StartsWith("Omen_", id);
        Assert.Contains(id, pipeline.Groups.GroupOf(Item(known).Id)!);
    }

    [Fact]
    public async Task Every_load_of_prices_is_told()
    {
        using var ninja = new NinjaClient(Path.Combine(folder, "ninja"), new Economy(), TimeSpan.Zero);
        using var prices = new NinjaPrices(new Settings { League = "Test" }, ninja);
        var loaded = new List<PriceBook>();
        prices.Loaded += loaded.Add;

        var first = await prices.ReloadAsync();
        var second = await prices.ReloadAsync();

        Assert.Equal([first, second], loaded);
    }

    // poe.ninja with a price for the Divine Orb and none for anything else.
    private sealed class Economy : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string answer = request.RequestUri!.Query.Contains("type=Currency")
                ? """{"core":{"primary":"divine","rates":{"exalted":100}},"items":[{"id":"divine","name":"Divine Orb"}],"lines":[{"id":"divine","primaryValue":1}]}"""
                : """{"core":{"primary":"divine","rates":{}},"items":[],"lines":[]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, Encoding.UTF8, "application/json") });
        }
    }
}
