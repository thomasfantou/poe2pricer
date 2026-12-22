using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OpenCvSharp;

namespace Poe2Pricer.Core.Market;

// Items poe.ninja prices and the shipped catalogue does not know, because the game got them later.
// With every load of prices their pictures are fetched (IconStore: once, then from the disk) and
// given to the recognition (Pipeline.Learn), so that they are priced in the inventory and the Ritual
// window without a new version. Nothing else is stored: without prices nothing is priced anyway.
// What the catalogue has stays as it is.
public sealed partial class NewItems(Pipeline pipeline, Action<string> log)
{
    // One item to add. Art: the game's name of its picture, without folders, in lower case.
    private sealed record Found(string Name, string Address, string Kind, string Art, (int Width, int Height)? Size);

    // Uniques left out for good, each with its line in the log written.
    private readonly HashSet<string> leftOut = [];
    private readonly SemaphoreSlim one = new(1, 1);

    public async Task AddAsync(PriceBook book, CancellationToken token = default)
    {
        await one.WaitAsync(token);
        try
        {
            var catalog = pipeline.Recognizer.Catalog;
            var known = catalog.Items.Select(i => i.NameEn).ToHashSet(StringComparer.OrdinalIgnoreCase);
            bool New(string name) => !known.Contains(name) && !leftOut.Contains(name) && book.Find(name) is not null;
            var found = book.Images.Where(p => New(p.Key)).Select(p => new Found(p.Key, p.Value.Path, "currency", ArtOf(p.Value.Path), null))
                .Concat(book.UniqueArt.Where(p => New(p.Key)).Select(p => Unique(p.Key, p.Value)).OfType<Found>())
                .DistinctBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (found.Length == 0)
                return;
            await pipeline.Icons.EnsureAsync(found.Select(f => (f.Name, f.Address)), token);

            // The picture of a known item under another name: both count as one picture then, and
            // neither is told for certain (Recognizer.Propose, InventoryItems).
            var pictures = catalog.Items.Where(i => i.Art != "").GroupBy(i => ArtOf(i.Art)).ToDictionary(g => g.Key, g => g.First().Image);
            var ids = catalog.Items.Select(i => i.Id).ToHashSet();
            var added = new List<(CatalogItem Item, Mat Picture, (int Width, int Height)[] Sizes)>();
            foreach (var f in found)
            {
                string id = IdOf(f.Name);
                // No picture: it did not come, and is asked for again with the next prices.
                if (pipeline.Icons.Get(f.Name) is not { } file || !ids.Add(id))
                    continue;
                var picture = Drawn(file, f.Address);
                var size = f.Size ?? (1, 1);
                added.Add((
                    new CatalogItem(id, f.Name, null, f.Kind, pictures.GetValueOrDefault(f.Art, f.Address), size.Width, size.Height, "poe.ninja", f.Address, null, OmenArt().Replace(f.Art, "2DItems/Currency/Omens/VoodooOmens$1")),
                    picture,
                    f.Size is null ? SizesOf(picture) : [size]
                ));
            }
            if (added.Count == 0)
                return;
            pipeline.Learn(added);
            log($"new items: {added.Count} beside the catalogue ({string.Join(", ", added.Select(a => a.Item.NameEn))})");
            foreach (var (_, picture, _) in added)
                picture.Dispose();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // The prices are there without them.
            log($"new items: not added ({e.Message})");
        }
        finally
        {
            one.Release();
        }
    }

    // A unique by its address, which holds the art and the size in cells. null: left out. A rare
    // looks like its base, so a unique drawn with the picture of its base would give its price to
    // every rare on it (22.12.2026: Caged Mammoth, drawn as Titan Mitts). The art of a unique lies in
    // a folder "Uniques"; of the others only things of one cell are taken (the jewels).
    private Found? Unique(string name, string address)
    {
        var (art, size) = Packed(address);
        string? why =
            size is not { } s ? "no size in cells given"
            : art.Contains("/Basetypes/", StringComparison.OrdinalIgnoreCase) || s != (1, 1) && !art.Contains("Unique", StringComparison.OrdinalIgnoreCase) ? $"drawn like an ordinary item ({art})"
            : null;
        if (why is null)
            return new(name, address, "unique", ArtOf(art), size);
        leftOut.Add(name);
        log($"new items: {name} left out, {why}");
        return null;
    }

    // /gen/image/<base64 of [25,14,{"f":"2DItems/…","w":2,"h":3,…}]>/<signature>/<name>.png
    private static (string Art, (int Width, int Height)? Size) Packed(string address)
    {
        try
        {
            string packed = address.Split("/gen/image/")[1].Split('/')[0].Replace('-', '+').Replace('_', '/');
            var what = JsonNode.Parse(Convert.FromBase64String(packed.PadRight((packed.Length + 3) / 4 * 4, '=')))![2]!;
            return what["f"] is { } art && what["w"] is { } width && what["h"] is { } height ? (art.GetValue<string>(), (width.GetValue<int>(), height.GetValue<int>())) : ("", null);
        }
        catch (Exception e) when (e is IndexOutOfRangeException or FormatException or JsonException or InvalidOperationException or NullReferenceException or ArgumentException)
        {
            return ("", null);
        }
    }

    // The game's name of a picture, from an art path or an address: poe.ninja names its files by it
    // (all 647 that could be compared on 22.12.2026).
    private static string ArtOf(string path) => Path.GetFileNameWithoutExtension(path.Split('?')[0].Split('/')[^1]).ToLowerInvariant();

    // The omens drawn alike are told by this part of the art path (OmenGroups).
    [GeneratedRegex(@"^voodooomens(\d+[a-z]*)$")]
    private static partial Regex OmenArt();

    [GeneratedRegex("[^A-Za-z0-9-]+")]
    private static partial Regex Punctuation();

    // As tools/catalog_update.py makes them: "Omen_of_Light".
    private static string IdOf(string name) => Punctuation().Replace(name.Replace("'", ""), "_").Trim('_');

    // poe.ninja's files are the game's pictures at Enlarged times their size, filled up to a
    // multiple of four at the right and below: 64 px make 105 in a file of 108. The filling goes; with
    // it the picture lies off, and a scroll of .92 falls to .62. The game's are 16 px or a multiple.
    private const double Enlarged = 1.64;
    private const int Step = 16;

    private static Mat Drawn(Mat file, string address)
    {
        int Edge(int length) => Math.Clamp((int)Math.Round((int)(length / Enlarged / Step) * Step * Enlarged), 1, length);
        return address.StartsWith("https://assets.poe.ninja/", StringComparison.OrdinalIgnoreCase) ? new Mat(file, new Rect(0, 0, Edge(file.Width), Edge(file.Height))) : new Mat(file, new Rect(0, 0, file.Width, file.Height));
    }

    // The size of an item in cells where the address does not give it: one. The game's picture of a
    // cell is 64 px. A larger one can still be an item of one cell (Origin Core) or of as many cells
    // as the picture has (Breachlord Sac, 2×2): both are looked for.
    private static (int Width, int Height)[] SizesOf(Mat picture)
    {
        int Cells(int length) => Math.Max(1, (int)Math.Round(length / (64 * Enlarged)));
        return [.. new[] { (1, 1), (Cells(picture.Width), Cells(picture.Height)) }.Distinct()];
    }
}
