using System.Net;
using System.Text.Json.Nodes;
using OpenCvSharp;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Tests;

// The things of the Sanguar sieges (Conquerors of Wraeclast): no stash tab of their own, so they lie
// in the free slots of the currency tab, and poe.ninja has them in a category of their own. A
// stand-in answers for poe.ninja; the pictures are those the program fetched from it on 24.12.2026.
public sealed class ForgemarksTests : IDisposable
{
    private static readonly string Pictures = Path.GetFullPath(Path.Combine(StashPictures.Ui, "..", "..", "tests", "Poe2Pricer.Tests", "pictures", "forgemarks"));

    // All of the category, as poe.ninja names them.
    private static readonly string[] Names =
    [
        "Crimson Iron", "Sanguine Iron", "Sovereign Iron",
        "Scarlet Hide", "Incurable Hide", "Undying Hide",
        "Vermilion Gold", "Auric Gold", "Eternal Gold",
        "Sanguar Thread", "Sanguar Resin", "Sanguar Oil", "Raw Bloodstone",
        "Bloodvial of Eldra", "Bloodvial of Komaki", "Bloodvial of Rithva", "Bloodvial of Sevira",
    ];

    private static readonly StashTabReader Stash = new(StashPictures.Ui);

    private readonly string folder = Directory.CreateTempSubdirectory("poe2pricer-forgemarks-").FullName;
    private readonly IconStore icons = new(Pictures, fetch: false);

    public void Dispose()
    {
        icons.Dispose();
        Directory.Delete(folder, recursive: true);
    }

    // poe.ninja with prices for this category alone; the others are there without any.
    private sealed class Ninja : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string[] names = request.RequestUri!.Query.EndsWith("type=Forgemarks") ? Names : [];
            var answer = new JsonObject
            {
                ["core"] = new JsonObject { ["primary"] = "divine", ["rates"] = new JsonObject { ["exalted"] = 100m, ["chaos"] = 20m } },
                ["items"] = new JsonArray([.. names.Select((n, i) => (JsonNode)new JsonObject { ["id"] = $"i{i}", ["name"] = n, ["image"] = $"https://assets.poe.ninja/{i}.webp" })]),
                ["lines"] = new JsonArray([.. names.Select((_, i) => (JsonNode)new JsonObject { ["id"] = $"i{i}", ["primaryValue"] = 1m })]),
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer.ToJsonString()) });
        }
    }

    private async Task<PriceBook> Prices()
    {
        using var ninja = new NinjaClient(folder, new Ninja(), TimeSpan.Zero);
        return await ninja.PricesAsync("Test");
    }

    private StashSlot[] Named(Mat picture, StashSlot[] slots, PriceBook book) =>
        new StashIdentifier(icons).Identify(picture, StashPictures.Tab, slots, book, Stash.CategoriesOf("Orbs"));

    [Fact]
    public async Task They_have_prices()
    {
        var book = await Prices();
        Assert.All(Names, n => Assert.NotNull(book.Find(n)));
    }

    [Theory]
    [InlineData(StashPictures.Carved)]
    [InlineData(StashPictures.Streamed)]
    [InlineData(StashPictures.Sharp)]
    public async Task In_the_free_slots_of_the_currency_tab_they_are_named(string name)
    {
        using var picture = StashPictures.Read(name);
        var named = Named(picture, Stash.Read(picture, StashPictures.Tab), await Prices());
        Assert.Equal(
            ["37: Crimson Iron", "38: Scarlet Hide", "40: Sanguar Thread", "41: Sanguar Resin", "42: Sanguar Oil", "43: Vermilion Gold"],
            named.Where(s => s.Free && s.Name is not null).Select(s => $"{s.Index}: {s.Name}"));
    }

    // Three grades of iron, hide and gold and four vials, one of a kind worth a thousand times the
    // other: each drawn into a free slot, as soft as a stream shows it, is told from the rest.
    [Fact]
    public async Task None_is_taken_for_another()
    {
        var book = await Prices();
        using var tab = StashPictures.Read(StashPictures.Carved);
        var slot = Stash.Read(tab, StashPictures.Tab).Single(s => s.Index == 50);
        var told = Names.Select(n =>
        {
            using var picture = tab.Clone();
            Draw(picture, slot.Bounds, icons.Get(n)!);
            return Named(picture, [slot with { Present = true, Covered = false }], book).Single().Name ?? "-";
        });
        Assert.Equal(Names, told);
    }

    private static void Draw(Mat picture, Box slot, Mat art)
    {
        using var place = new Mat(picture, new Rect(slot.X + 3, slot.Y + 3, slot.Width - 6, slot.Height - 6));
        using var sized = new Mat();
        Cv2.Resize(art, sized, place.Size(), 0, 0, InterpolationFlags.Area);
        for (int y = 0; y < place.Rows; y++)
        for (int x = 0; x < place.Cols; x++)
        {
            var p = sized.At<Vec4b>(y, x);
            byte On(byte colour, byte ground) => (byte)((colour * p.Item3 + ground * (255 - p.Item3)) / 255);
            place.Set(y, x, new Vec3b(On(p.Item0, 55), On(p.Item1, 14), On(p.Item2, 14)));
        }
        Cv2.GaussianBlur(place, place, new Size(3, 3), 0);
    }
}
