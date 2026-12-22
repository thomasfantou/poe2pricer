using OpenCvSharp;

namespace Poe2Pricer.Core;

// An item of the inventory that is told for certain. Tier: 1 to 3 for an orb whose picture three
// tiers share, told by the mark the game draws on it (InventoryItems.TierMark); else null.
public sealed record InventoryItem(string Name, Box Bounds, int Column, int Row, int Columns, int Rows, int? Tier);

// Which item a place in the inventory holds, from what the Ritual window's recognition makes of
// it. Stricter than there: the Ritual window holds only things that can be priced, the inventory
// is full of gear, whose parts pass for currency now and then (a sword's tip for an Artificer's
// Orb at .66). No name rather than a wrong one.
public sealed class InventoryItems(Catalog catalog, RarityCorners corners)
{
    // Measured 22.12.2026 on five inventories at 3440×1440 and 5120×2160, one of them dimmed at a
    // vendor. One cell: right ones from .71, all but the least from .80, with a lead of .05 and
    // more; the weak ones (.71–.79) have a lead of .28 and more. Parts of gear: .66 at most, with
    // a lead of .16 at most. Larger ones: a unique .93, a rare taken for a unique .64.
    private const double Minimum = .70, Lead = .045, SureFrom = .80, WeakLead = .20, LargeMinimum = .75;

    // The one this was made for: it grows while the program runs (NewItems).
    public Catalog Catalog { get; } = catalog;

    private readonly Dictionary<string, CatalogItem> byId = catalog.Items.ToDictionary(i => i.Id);
    private readonly ILookup<string, CatalogItem> byPicture = catalog.Items.ToLookup(i => i.Image);

    public InventoryItem? Read(Mat bgr, ItemMatch item)
    {
        if (item.Candidates.Length == 0 || !byId.TryGetValue(item.Candidates[0].Id, out var best))
            return null;
        // Their price hangs on their mods: read from the tooltip (TooltipGameWindow).
        if (best.NameEn.StartsWith("Waystone (") || best.NameEn.EndsWith(" Tablet"))
            return null;
        bool large = item.Columns * item.Rows > 1;
        double score = item.Candidates[0].Score;
        if (score < (large ? LargeMinimum : Minimum))
            return null;
        // The lead over the next picture. Three tiers of one orb take all three candidates: the
        // lead is not known then, and the score alone decides.
        var alike = byPicture[best.Image].ToArray();
        if (item.Candidates.FirstOrDefault(c => byId.GetValueOrDefault(c.Id)?.Image != best.Image) is { } next
            && score - next.Score < (large || score < SureFrom ? WeakLead : Lead))
            return null;
        // A corner of a unique that was not recognised as a whole (RarityCorners).
        if (!large && best.Kind == Tuning.RarityCorner.CurrencyKind && corners.At(bgr, item.Bounds))
            return null;
        InventoryItem Named(string name, int? tier) => new(name, item.Bounds, item.Column, item.Row, item.Columns, item.Rows, tier);
        if (alike.Length == 1)
            return Named(best.NameEn, null);
        return Tiers(alike) is { } tiers && !large && TierMark(bgr, item.Bounds) is { } mark ? Named(tiers[mark - 1], mark) : null;
    }

    // The names of the three tiers that share a picture ("Exalted Orb", "Greater Exalted Orb",
    // "Perfect Exalted Orb"), plain one first; null: other items with one picture.
    private static string[]? Tiers(CatalogItem[] alike)
    {
        var names = alike.Select(i => i.NameEn).ToHashSet();
        if (names.Count != 3 || names.MinBy(n => n.Length) is not { } plain)
            return null;
        string[] tiers = [plain, "Greater " + plain, "Perfect " + plain];
        return names.SetEquals(tiers) ? tiers : null;
    }

    // The mark at a cell's lower right: "II" on the Greater, "III" on the Perfect orb, white; none
    // on the plain one. Counted as upright strokes: columns with a long run of bright pixels
    // without colour. 1, 2, 3, or null when it is neither clearly there nor clearly missing.
    // Measured on the 28 tiered slots of two currency tabs and the inventories, dimmed ones too:
    // the longest run without a mark 4 px, with one 13 px and more.
    private const double MarkLeft = .62, MarkTop = .66, MarkWidth = .35, MarkHeight = .29;
    private const int Colourless = 30, DarkestMark = 60, NoStroke = 6, Stroke = 10;
    private const double MarkShare = .6;

    // The corner of a cell the mark stands in.
    public static Rect MarkArea(Box cell) =>
        new(cell.X + (int)(cell.Width * MarkLeft), cell.Y + (int)(cell.Height * MarkTop), (int)(cell.Width * MarkWidth), (int)(cell.Height * MarkHeight));

    public static int? TierMark(Mat bgr, Box cell)
    {
        var area = MarkArea(cell).Intersect(new Rect(0, 0, bgr.Width, bgr.Height));
        if (area.Width <= 0 || area.Height <= 0)
            return null;
        using var corner = new Mat(bgr, area);
        var white = new int[area.Height, area.Width];
        int brightest = 0;
        for (int y = 0; y < area.Height; y++)
        for (int x = 0; x < area.Width; x++)
        {
            var p = corner.At<Vec3b>(y, x);
            int least = Math.Min(p.Item0, Math.Min(p.Item1, p.Item2)),
                most = Math.Max(p.Item0, Math.Max(p.Item1, p.Item2));
            white[y, x] = most - least <= Colourless ? least : 0;
            brightest = Math.Max(brightest, white[y, x]);
        }
        int level = Math.Max(DarkestMark, (int)(brightest * MarkShare)),
            longest = 0,
            strokes = 0;
        bool inStroke = false;
        for (int x = 0; x < area.Width; x++)
        {
            int run = 0,
                here = 0;
            for (int y = 0; y < area.Height; y++)
            {
                run = white[y, x] >= level ? run + 1 : 0;
                here = Math.Max(here, run);
            }
            longest = Math.Max(longest, here);
            if (here >= Stroke && !inStroke)
                strokes++;
            inStroke = here >= Stroke;
        }
        return longest < NoStroke ? 1 : strokes is 2 or 3 ? strokes : null;
    }
}
