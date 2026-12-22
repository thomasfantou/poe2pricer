using OpenCvSharp;

namespace Poe2Pricer.Core;

// The War Spoils window ("Take 1 item", Conquerors of Wraeclast) and its grid, keyboard UI. Found
// by pieces of its frame at their height over the whole width (Anchor): the ends of the title
// plate and the close button, without lettering, so in every language of the game. Two of them have
// to agree, since a tooltip may cover the third and another window can have a close button too.
public sealed class SpoilsPlace : IDisposable
{
    // The 12 × 12 cells are as large as in the Favours grid.
    public const int Columns = 12, Rows = 12;

    // The grid's upper edge on the reference picture (1440 px high), and how far off the window may
    // stand (a stream whose black bars are not cut to the pixel).
    private const int Top = 205, SlackY = 6;

    // How far two pieces may disagree on the place.
    private const int Agree = 3;

    // The pieces (data/ui/spoils-<name>.png), cut from a screenshot of 22.12.2026 brought to 1440 px
    // high, by their place from the grid's corner. A piece counts from PieceFrom: with the window
    // open 1.00 (the picture they were cut from), a scene without it at most .60.
    private static readonly (string Name, int X, int Y)[] Cut = [("plate-left", 217, -60), ("plate-right", 577, -60), ("close", 852, -39)];
    private const double PieceFrom = .70;

    private readonly (Mat Drawn, Point Offset)[] pieces;

    public SpoilsPlace(string uiDirectory) => pieces = [.. Cut.Select(p => (Anchor.Load(uiDirectory, $"spoils-{p.Name}.png"), new Point(p.X, p.Y)))];

    // null: the window is not open.
    public FavoursGrid? Locate(Mat bgr)
    {
        var hits = new List<(double Score, int X, int Y)>();
        foreach (var (piece, offset) in pieces)
        {
            if (Anchor.InRow(bgr, piece, Top + offset.Y, SlackY) is not { } found || found.Score < PieceFrom)
                continue;
            var (score, x, y) = (found.Score, found.At.X - offset.X, found.At.Y - offset.Y);
            foreach (var other in hits)
                if (Math.Abs(other.X - x) <= Agree && Math.Abs(other.Y - y) <= Agree)
                {
                    var better = other.Score >= score ? other : (score, x, y);
                    int size = (int)Math.Round(Columns * Tuning.Favours.Cell);
                    var bounds = new Box(better.Item2, better.Item3, size, size);
                    return bounds.X >= 0 && bounds.Right <= bgr.Width && bounds.Bottom <= bgr.Height
                        ? new(UiMode.KeyboardMouse, bounds, Tuning.Favours.Cell, Math.Min(other.Score, score))
                        : null;
                }
            hits.Add((score, x, y));
        }
        return null;
    }

    // The part of the picture Locate needs to find the window again where it stood, and the cells.
    public Box LookArea(FavoursGrid grid)
    {
        var area = grid.Bounds;
        foreach (var (piece, offset) in pieces)
            area = area.Union(new Box(grid.Bounds.X + offset.X - 2 * SlackY, grid.Bounds.Y + offset.Y - 2 * SlackY, piece.Width + 4 * SlackY, piece.Height + 4 * SlackY));
        return area;
    }

    public void Dispose()
    {
        foreach (var (piece, _) in pieces)
            piece.Dispose();
    }
}
