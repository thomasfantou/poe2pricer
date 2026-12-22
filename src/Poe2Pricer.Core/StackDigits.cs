using OpenCvSharp;

namespace Poe2Pricer.Core;

// The count the game draws at the top left of a slot of a special stash tab: white digits with a
// black outline, over the art of the item. Compared with pictures of the digits, glyph and outline
// only: whatever art lies around them takes no part. The darkest channel is compared, which leaves
// white and takes the colour off the art. px at 1440, standard UI Text Size.
//
// Two pictures of every digit (data/ui/stack), cut from the user's game on 22.12.2026: streamed at
// 3440×1440 and shown larger (soft), and streamed at 2160 lines (sharp). One set alone fits the
// other's digits at .53 to .95.
//
// No count rather than a wrong one. The game starts every number at the same place, so its first
// digit cannot go missing unnoticed; behind the last one nothing may stand that comes near a digit.
public sealed class StackDigits
{
    // Pixels: those of glyph and outline, as steps in the area from the glyph's left edge and the
    // picture's top. Values: theirs, mean-free and of unit length; Contrast: the length they had.
    // Width: of the white glyph. Reach: the box they lie in.
    private sealed record Digit(int Value, int[] Pixels, float[] Values, float Contrast, int Width, (int Left, int Right, int Bottom) Reach);

    // The part of a slot the number stands in; the pictures' first row is its row Line.
    private const int AreaWidth = 60, AreaHeight = 34, Line = 2;
    // Where the first digit's left edge stands, and how far up or down (measured: 7 to 9; 0 to 2).
    private const int Left = 5, Right = 11, Up = -2, Down = 4;
    // A digit starts this far behind the end of the one before (measured: 1 to 3), on the same line
    // give or take a pixel. Looked at is more: what comes near a digit just outside of that is no
    // art but a digit this reader does not understand, and the number is not told.
    private const int NearestGap = 0, WidestGap = 4, LineMoves = 1;
    private const int Beyond = 2;
    private const int Most = 4;

    // White on black: from here on a pixel of a digit's picture is glyph, not outline.
    private const int White = 120;

    // How well a digit's picture fits. Measured on the user's Orbs tab (38 numbers): the streamed
    // picture at least .92, the sharp one .77 but for one digit over white art (.66), what stands
    // behind a number at most .53. How white on black it is there: digits at least .56 of their
    // picture, art at most .34 (an omen with a stroke like a "1" fits at .73, but at .26).
    // 21,344 made-up numbers of one to four digits over all 667 item pictures: none read wrong.
    // Art can pass for one more digit, but not for the first: nothing in the 667 fits there. So the
    // first may fit less well than those behind it.
    private const double Match = .62;
    private const double MatchBehind = .72;
    private const double Doubt = .50;
    private const double Lettering = .45;

    private readonly Digit[] digits;

    public StackDigits(string uiDirectory)
    {
        digits = new[] { "", "-sharp" }
            .SelectMany(set => Enumerable.Range(0, 10).Select(value => Load(Path.Combine(uiDirectory, "stack", $"{value}{set}.png"), value)))
            .ToArray();
    }

    private static Digit Load(string file, int value)
    {
        using var picture = Cv2.ImRead(file, ImreadModes.Unchanged);
        if (picture.Empty() || picture.Channels() != 4)
            throw Texts.Failure(m => new InvalidDataException(m), "MissingFile", file);
        var seen = new List<(int X, int Y, float Value)>();
        for (int y = 0; y < picture.Height; y++)
        for (int x = 0; x < picture.Width; x++)
            if (picture.At<Vec4b>(y, x) is { Item3: > 0 } p)
                seen.Add((x, y, p.Item0));
        int left = seen.Where(p => p.Value >= White).Min(p => p.X),
            right = seen.Where(p => p.Value >= White).Max(p => p.X);
        float mean = seen.Average(p => p.Value),
            length = (float)Math.Sqrt(seen.Sum(p => (p.Value - mean) * (p.Value - mean)));
        return new(
            value,
            seen.Select(p => p.Y * AreaWidth + p.X - left).ToArray(),
            seen.Select(p => (p.Value - mean) / length).ToArray(),
            length,
            right - left + 1,
            (seen.Min(p => p.X) - left, seen.Max(p => p.X) - left, seen.Max(p => p.Y))
        );
    }

    // The count in this slot; null: none is drawn, or it cannot be told for certain.
    public int? Read(Mat bgr, Box slot)
    {
        var place = new Rect(slot.X, slot.Y, AreaWidth, AreaHeight);
        if (place.X < 0 || place.Y < 0 || place.Right > bgr.Width || place.Bottom > bgr.Height || slot.Width < AreaWidth || slot.Height < AreaHeight)
            return null;
        var area = Darkest(bgr, place);
        var found = Best(area, Left, Right, Line + Up, Line + Down);
        if (found.Score < Match)
            return null;
        int number = found.Digit!.Value;
        for (int count = 1; ; count++)
        {
            int end = found.X + found.Digit!.Width;
            var next = Best(area, end + NearestGap - Beyond, end + WidestGap + Beyond, found.Y - LineMoves - Beyond, found.Y + LineMoves + Beyond);
            if (next.Score < Doubt)
                return number;
            bool inPlace = next.X >= end + NearestGap && next.X <= end + WidestGap && Math.Abs(next.Y - found.Y) <= LineMoves;
            if (next.Score < MatchBehind || !inPlace || count == Most)
                return null;
            number = number * 10 + next.Digit!.Value;
            found = next;
        }
    }

    // The digit that fits best, as white on black as lettering is, with its left edge and its top within these bounds (both included).
    private (Digit? Digit, double Score, double Strength, int X, int Y) Best(float[] area, int left, int right, int top, int bottom)
    {
        (Digit? Digit, double Score, double Strength, int X, int Y) best = (null, 0, 0, 0, 0);
        foreach (var digit in digits)
            for (int y = Math.Max(0, top); y <= Math.Min(bottom, AreaHeight - 1 - digit.Reach.Bottom); y++)
            for (int x = Math.Max(left, -digit.Reach.Left); x <= Math.Min(right, AreaWidth - 1 - digit.Reach.Right); x++)
                if (Score(area, y * AreaWidth + x, digit) is var (score, strength) && strength >= Lettering && score > best.Score)
                    best = (digit, score, strength, x, y);
        return best;
    }

    // How well the digit fits, and how white on black it stands there against its picture (1: alike).
    private static (double Score, double Strength) Score(float[] area, int origin, Digit digit)
    {
        var (at, values) = (digit.Pixels, digit.Values);
        float sum = 0, squares = 0, dot = 0;
        for (int i = 0; i < at.Length; i++)
        {
            float v = area[origin + at[i]];
            sum += v;
            squares += v * v;
            dot += v * values[i];
        }
        float spread = squares - sum * sum / at.Length;
        return spread > 1 ? (dot / Math.Sqrt(spread), dot / digit.Contrast) : (0, 0);
    }

    private static float[] Darkest(Mat bgr, Rect place)
    {
        using var part = new Mat(bgr, place).Clone();
        part.GetArray(out Vec3b[] pixels);
        return Array.ConvertAll(pixels, p => (float)Math.Min(p.Item0, Math.Min(p.Item1, p.Item2)));
    }
}
