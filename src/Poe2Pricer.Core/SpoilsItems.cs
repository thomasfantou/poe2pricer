using OpenCvSharp;

namespace Poe2Pricer.Core;

// Which uniques lie where in the War Spoils window. It holds nothing but uniques, so nothing else is
// looked for; the limits are the inventory's all the same (InventoryItems): no name rather than a
// wrong one. An item may have sockets, and a socket hides a good part of its picture: every place
// is compared as if it had none, one or two, and the best of the three counts.
// Measured 22.12.2026 on the six uniques of one window: .84–.90 with a lead of .28 and more; the two
// with a socket .65 and .70 when the socket is compared too. Wrong places from .75 on have a lead of
// .17 at most.
public sealed class SpoilsItems(Recognizer recognizer)
{
    private const double Minimum = .75, Lead = .20;

    // A socket with its ring, in cells.
    private const double Radius = .42;

    // free: whether this cell (row × 12 + column) is to be seen; an item is read only when all of
    // its cells are.
    public InventoryItem[] Read(Mat bgr, FavoursGrid grid, Func<int, bool> free)
    {
        const int columns = SpoilsPlace.Columns, rows = SpoilsPlace.Rows;
        var filled = Enumerable.Range(0, columns * rows).Select(c => free(c) && Recognizer.CellOccupied(bgr, grid, c % columns, c / columns)).ToArray();
        var places =
            from size in recognizer.Catalog.Items.Where(Unique).Select(i => (i.Width, i.Height)).Distinct()
            from y in Enumerable.Range(0, Math.Max(0, rows - size.Height + 1))
            from x in Enumerable.Range(0, Math.Max(0, columns - size.Width + 1))
            where Cells(x, y, size.Width, size.Height).All(c => filled[c])
            select (X: x, Y: y, size.Width, size.Height);
        var found = places.AsParallel().Select(p => Told(p.X, p.Y, p.Width, p.Height)).OfType<(InventoryItem Item, double Score)>().ToArray();

        // The best place first, then the best of those that do not overlap it.
        var taken = new HashSet<int>();
        var items = new List<InventoryItem>();
        foreach (var (item, _) in found.OrderByDescending(f => f.Score))
            if (!CellsOf(item).Any(taken.Contains))
            {
                taken.UnionWith(CellsOf(item));
                items.Add(item);
            }
        return [.. items.OrderBy(i => i.Row).ThenBy(i => i.Column)];

        (InventoryItem Item, double Score)? Told(int x, int y, int width, int height)
        {
            var place = FavoursLocator.CellBox(grid, x, y, width, height);
            Candidate[]? best = null;
            foreach (var sockets in Sockets(width, height))
                if (recognizer.Compare(bgr, place, width, height, Unique, sockets) is { Length: > 0 } like && like[0].Score > (best?[0].Score ?? 0))
                    best = like;
            // Two uniques drawn alike have no lead over each other: neither is told.
            return best is null || best[0].Score < Minimum || best.Length > 1 && best[0].Score - best[1].Score < Lead
                ? null
                : (new InventoryItem(best[0].Name, place, x, y, width, height, null), best[0].Score);
        }
    }

    private static bool Unique(CatalogItem item) => item.Kind == "unique";

    private static IEnumerable<int> Cells(int x, int y, int width, int height) =>
        from dy in Enumerable.Range(0, height)
        from dx in Enumerable.Range(0, width)
        select (y + dy) * SpoilsPlace.Columns + x + dx;

    public static IEnumerable<int> CellsOf(InventoryItem item) => Cells(item.Column, item.Row, item.Columns, item.Rows);

    // Where the game draws the sockets of an item of this size (seen on worn gear, 22.12.2026): one in
    // the middle, two side by side, on an item one cell wide one above the other. Rings, amulets
    // and jewels have none.
    private static (double X, double Y, double Radius)[][] Sockets(int width, int height)
    {
        double x = width / 2.0, y = height / 2.0;
        return width * height == 1 ? [[]]
            : width == 1 ? [[], [(x, y, Radius)], [(x, y - .5, Radius), (x, y + .5, Radius)]]
            : [[], [(x, y, Radius)], [(x - .5, y, Radius), (x + .5, y, Radius)]];
    }
}
