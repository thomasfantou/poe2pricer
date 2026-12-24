using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OpenCvSharp;
using Poe2Pricer.Core;

namespace Poe2Pricer.Tests;

// A tooltip drawn with the ends of the game's title bar and its digits (data/ui), for items no
// screenshot is at hand of. The words are in a lettering of Windows and not the game's: it says whether the program finds its
// way through such a tooltip, not how well the game's letters are read.
internal static class DrawnTooltip
{
    private const int Left = 400, Width = 900, TitleHeight = 46;

    private static readonly Color Blue = Color.FromRgb(136, 136, 255), Grey = Color.FromRgb(127, 127, 127), White = Color.FromRgb(220, 220, 220), Mark = Color.FromRgb(170, 170, 170), Red = Color.FromRgb(210, 0, 0);

    // The rows begin right below "PREFIX", which stands at markY; a row is 29.5 px high.
    public static GameCapture.Frame Magic(string title, string type, int markY, string[] prefixes, string[] suffixes, bool corrupted, bool french = false)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(8, 8, 8)), null, new System.Windows.Rect(0, 0, 3440, 1440));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(20, 20, 32)), null, new System.Windows.Rect(Left, 0, Width, TitleHeight));
            foreach (var (piece, atLeft) in new[] { ("left", true), ("right", false) })
            {
                var art = new BitmapImage(new Uri(Path.Combine(Here(), "..", "..", "data", "ui", $"tooltip-header-magic-{piece}.png")));
                double w = art.PixelWidth * Tuning.Occluders.HeaderScale, h = art.PixelHeight * Tuning.Occluders.HeaderScale;
                dc.DrawImage(art, new System.Windows.Rect(atLeft ? Left : Left + Width - w, 0, w, h));
            }
            void Text(string text, double y, Color colour, double size, double? x = null)
            {
                var drawn = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Palatino Linotype"), size, new SolidColorBrush(colour), 1);
                dc.DrawText(drawn, new System.Windows.Point(x ?? Left + (Width - drawn.Width) / 2, y - drawn.Height / 2));
            }
            Text(title, 22, Blue, 24);
            Text(type, TitleHeight + 26, White, 20);
            Text(french ? "PRÉREQUIS : NIVEAU 78, 163 DEX" : "REQUIRES: LEVEL 78, 163 DEX", TitleHeight + 26 + 41, White, 20);
            double row = markY + Tuning.Gear.MarkAbove;
            foreach (var (mark, mods) in new[] { (french ? "PRÉFIXE" : "PREFIX", prefixes), (french ? "SUFFIXE" : "SUFFIX", suffixes) })
            {
                Text(mark, row - Tuning.Gear.MarkAbove, Mark, 13, Left + 6);
                foreach (string mod in mods)
                {
                    Mod(dc, mod, row);
                    row += Tuning.Gear.Pitch;
                }
            }
            if (corrupted)
                Text(french ? "CORROMPU" : "CORRUPTED", row + 10, Red, 20);
        }
        var bitmap = new RenderTargetBitmap(3440, 1440, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        using var pixels = new Mat(1440, 3440, MatType.CV_8UC4);
        bitmap.CopyPixels(Int32Rect.Empty, pixels.Data, (int)(pixels.Step() * pixels.Rows), (int)pixels.Step());
        var screen = new Mat();
        Cv2.CvtColor(pixels, screen, ColorConversionCodes.BGRA2BGR);
        return new(screen, new Box(0, 0, screen.Width, screen.Height));
    }

    // A mod's row: each word that begins with a number in the game's digits.
    private static void Mod(DrawingContext dc, string mod, double y)
    {
        var words = mod.Split(' ').Select(w => w.Any(char.IsDigit) ? (object)w.Select(Digit).ToArray() : new FormattedText(w, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Palatino Linotype"), 20, new SolidColorBrush(Blue), 1)).ToArray();
        double WidthOf(object word) => word is BitmapSource[] digits ? digits.Sum(d => d.PixelWidth + 1.5) : ((FormattedText)word).Width;
        double x = Left + (Width - words.Sum(WidthOf) - 10 * (words.Length - 1)) / 2;
        foreach (var word in words)
        {
            if (word is FormattedText text)
                dc.DrawText(text, new System.Windows.Point(x, y - text.Height / 2));
            else
            {
                double at = x;
                foreach (var digit in (BitmapSource[])word)
                {
                    // White on black: laid over the blue as its mask.
                    dc.PushOpacityMask(new ImageBrush(digit));
                    dc.DrawRectangle(new SolidColorBrush(Blue), null, new System.Windows.Rect(Math.Round(at), Math.Round(y - digit.PixelHeight / 2.0), digit.PixelWidth, digit.PixelHeight));
                    dc.Pop();
                    at += digit.PixelWidth + 1.5;
                }
            }
            x += WidthOf(word) + 10;
        }
    }

    private static BitmapSource Digit(char character)
    {
        using var grey = Cv2.ImRead(Path.Combine(Here(), "..", "..", "data", "ui", "glyphs", NumberGlyphs.Names.Single(n => n.Value == character.ToString()).Key + ".png"), ImreadModes.Grayscale);
        // The brightness as opacity.
        var pixels = new byte[grey.Rows * grey.Cols * 4];
        for (int y = 0; y < grey.Rows; y++)
            for (int x = 0; x < grey.Cols; x++)
                pixels[(y * grey.Cols + x) * 4 + 3] = (byte)Math.Min(255, grey.At<byte>(y, x) * 255 / 170);
        return BitmapSource.Create(grey.Cols, grey.Rows, 96, 96, PixelFormats.Bgra32, null, pixels, grey.Cols * 4);
    }

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
