using OpenCvSharp;
using Tune = Poe2Pricer.Core.Tuning.Inventory;

namespace Poe2Pricer.Core;

// The inventory's grid, by a quick look at the one place where the game draws the panel (keyboard
// UI). InventoryPanel searches half the screen for it (125 ms at 3440×1440), too much for every
// automatic scan and glance; this takes a few ms. As there, the panel counts when two pieces of it
// agree, since a tooltip may cover the others. The tooltip of an item in the inventory opens
// upwards and hides most of the panel (22.12.2026: a sword's left one of the four pieces
// InventoryPanel knows), so two pieces from below the grid are looked for as well.
public sealed class InventoryPlace : IDisposable
{
    // The panel's origin from the right and the upper edge of the picture (1440 px high), measured
    // 22.12.2026 at 3440×1440 and 5120×2160: 877–879 and 93–94. The slack also takes in a stream
    // whose black bars are not cut to the pixel.
    private const int FromRight = 879, Top = 94, SlackX = 24, SlackY = 6;

    // How far two pieces may disagree on the origin. Measured: 1 px.
    private const int Agree = 3;

    // The 12 × 5 cells, from the panel's origin; the cells are as large as in the Favours grid.
    private const int GridX = 14, GridY = 693;
    public const int Columns = 12, Rows = 5;

    // Pieces of the strip below the grid (data/ui/inventory-<name>.png), cut from a screenshot
    // 1440 px high, by their place from the panel's origin: the coins in their box, without the
    // number beside them, and the arches under it.
    private static readonly (string Name, int X, int Y)[] Below = [("grid-gold", 11, 1062), ("grid-arches", 19, 1100)];

    private readonly (Mat Drawn, Point Offset)[] pieces;

    public InventoryPlace(string uiDirectory)
    {
        Mat Load(string name)
        {
            var piece = Cv2.ImRead(Path.Combine(uiDirectory, $"inventory-{name}.png"), ImreadModes.Grayscale);
            return piece.Empty() ? throw Texts.Failure(m => new InvalidDataException(m), "MissingFile", $"inventory-{name}.png") : piece;
        }
        var above = Tune.Pieces.Where(p => p.Only is null && !p.Native).Select(p =>
        {
            using var piece = Load(p.Name);
            var drawn = new Mat();
            Cv2.Resize(piece, drawn, new Size((int)Math.Round(piece.Width * Tune.KeyboardScale), (int)Math.Round(piece.Height * Tune.KeyboardScale)), 0, 0, InterpolationFlags.Area);
            return (drawn, new Point((int)Math.Round(p.X * Tune.KeyboardScale), (int)Math.Round(p.Y * Tune.KeyboardScale)));
        });
        pieces = [.. above, .. Below.Select(p => (Load(p.Name), new Point(p.X, p.Y)))];
    }

    // null: the inventory is not open (or in the controller UI).
    public FavoursGrid? Locate(Mat bgr)
    {
        var hits = new List<(double Score, int X, int Y)>();
        foreach (var (piece, offset) in pieces)
        {
            var area = new Rect(bgr.Width - FromRight + offset.X - SlackX, Top + offset.Y - SlackY, piece.Width + 2 * SlackX, piece.Height + 2 * SlackY).Intersect(new Rect(0, 0, bgr.Width, bgr.Height));
            if (area.Width < piece.Width || area.Height < piece.Height)
                continue;
            using var part = new Mat(bgr, area);
            using var gray = new Mat();
            Cv2.CvtColor(part, gray, ColorConversionCodes.BGR2GRAY);
            using var result = new Mat();
            Cv2.MatchTemplate(gray, piece, result, TemplateMatchModes.CCoeffNormed);
            Cv2.MinMaxLoc(result, out _, out double max, out _, out var at);
            if (max >= Tune.PieceFrom)
                hits.Add((max, area.X + at.X - offset.X, area.Y + at.Y - offset.Y));
        }
        // The best pair that agrees, ranked by its weaker piece; its better piece gives the place.
        var ranked = hits.OrderByDescending(h => h.Score).ToArray();
        for (int weaker = 1; weaker < ranked.Length; weaker++)
        for (int better = 0; better < weaker; better++)
            if (Math.Abs(ranked[better].X - ranked[weaker].X) <= Agree && Math.Abs(ranked[better].Y - ranked[weaker].Y) <= Agree)
            {
                var bounds = new Box(ranked[better].X + GridX, ranked[better].Y + GridY, (int)Math.Round(Columns * Tuning.Favours.Cell), (int)Math.Round(Rows * Tuning.Favours.Cell));
                return bounds.Right <= bgr.Width && bounds.Bottom <= bgr.Height ? new(UiMode.KeyboardMouse, bounds, Tuning.Favours.Cell, ranked[weaker].Score) : null;
            }
        return null;
    }

    // The part of the picture Locate and the grid need: the pieces with their slack, and the cells.
    public Box LookArea(FavoursGrid grid)
    {
        int x = grid.Bounds.X - GridX, y = grid.Bounds.Y - GridY;
        var area = grid.Bounds;
        foreach (var (piece, offset) in pieces)
            area = area.Union(new Box(x + offset.X - 2 * SlackX, y + offset.Y - 2 * SlackY, piece.Width + 4 * SlackX, piece.Height + 4 * SlackY));
        return area;
    }

    public void Dispose()
    {
        foreach (var (piece, _) in pieces)
            piece.Dispose();
    }
}
