using System.Diagnostics;
using System.Runtime.InteropServices;
using OpenCvSharp;

namespace Poe2Pricer.Core;

// GeForce NOW keeps the shape of the stream: in a window of another shape the picture stands in
// the middle, with black bars above and below it, or left and right of it (3440×1440 streamed to
// 5120×2160: 8 px above, 9 below; 22.12.2026). They belong to the window, not to the game; with
// them left in, every window of the game is looked for at a wrong place and in a wrong size, and
// none is found. The client tells nobody the size it streams at, so the bars are measured on the
// screen.
//
// A dark scene or a loading screen looks like wider bars than there are, a message over the
// window like none. The stream always fills the window one way, so bars both beside and above
// it are no bars; and another width counts only once it was measured several times in a row (the
// stream was started again at another resolution). Live on 22.12.2026, before both rules:
// 702 px beside and 8 above on a loading screen, one reading of 0 in the middle of play.
public sealed class StreamBars(TimeProvider clock)
{
    public static readonly StreamBars Shared = new(TimeProvider.System);

    // How often the screen is measured, and how many times in a row other bars must be seen.
    // Chosen: a changed resolution is noticed within seconds.
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(1);
    public const int Confirmations = 3;

    // The bars are pure black (0 measured); the picture beside them is not, even where it is dark.
    private const int Black = 2;

    // The first strip looked at from each edge, doubled while it is all black, up to this share
    // of the window; black beyond it is a black picture and says nothing about the bars.
    private const int FirstStrip = 64;
    private const double Widest = .4;

    // Told when the bars change.
    public Action<string>? Log { get; set; }

    private readonly Lock gate = new();
    private (nint Window, int Width, int Height) measured;
    private (int X, int Y)? known;
    private (int X, int Y) other;
    private int seen;
    private long? lookedAt;

    // The width of the bars left and right (X) and above and below (Y) in this window's client
    // area. grab: a part of the client area as it is on the screen.
    public (int X, int Y) Of(nint window, int width, int height, Func<Rect, Mat?> grab)
    {
        lock (gate)
        {
            if (measured != (window, width, height))
            {
                measured = (window, width, height);
                (known, seen, lookedAt) = (null, 0, null);
            }
            if (lookedAt is { } at && clock.GetElapsedTime(at) < Every)
                return known ?? (0, 0);
            lookedAt = clock.GetTimestamp();
            if (Measure(width, height, grab) is not { } now)
                return known ?? (0, 0);
            if (known is { } bars && now != bars)
            {
                seen = now == other ? seen + 1 : 1;
                other = now;
                if (seen < Confirmations)
                    return bars;
            }
            seen = 0;
            if (known != now)
                Log?.Invoke($"Stream: black bars {now.X} px left and right, {now.Y} px above and below in a window of {width}x{height}");
            known = now;
            return now;
        }
    }

    // The bars as the screen shows them now; null when the picture is black or stands free on
    // all sides (a loading screen). The stream stands in the middle, so the narrower of two
    // opposite bars counts.
    public static (int X, int Y)? Measure(int width, int height, Func<Rect, Mat?> grab)
    {
        int? above = Edge(height, (from, size) => new Rect(0, from, width, size), true, false, grab),
            below = Edge(height, (from, size) => new Rect(0, height - from - size, width, size), true, true, grab);
        if ((above ?? below) is null)
            return null;
        int? left = Edge(width, (from, size) => new Rect(from, 0, size, height), false, false, grab),
            right = Edge(width, (from, size) => new Rect(width - from - size, 0, size, height), false, true, grab);
        if ((left ?? right) is null)
            return null;
        var (x, y) = (Math.Min(left ?? int.MaxValue, right ?? int.MaxValue), Math.Min(above ?? int.MaxValue, below ?? int.MaxValue));
        return x > 0 && y > 0 ? null : (x, y);
    }

    // How many lines (rows, or columns) from one edge are black; null: all that were looked at.
    private static int? Edge(int length, Func<int, int, Rect> strip, bool rows, bool fromEnd, Func<Rect, Mat?> grab)
    {
        int limit = (int)(length * Widest);
        for (int from = 0, size = FirstStrip; from < limit; from += size, size *= 2)
        {
            size = Math.Min(size, limit - from);
            using var part = grab(strip(from, size));
            if (part is null)
                return null;
            var lines = Brightest(part, rows);
            if (fromEnd)
                Array.Reverse(lines);
            int lit = Array.FindIndex(lines, b => b > Black);
            if (lit >= 0)
                return from + lit;
        }
        return null;
    }

    // The brightest value of every row, or of every column.
    private static byte[] Brightest(Mat bgr, bool rows)
    {
        using var turned = rows ? null : bgr.T().ToMat();
        using var values = (turned ?? bgr).Reshape(1);
        using var most = new Mat();
        Cv2.Reduce(values, most, ReduceDimension.Column, ReduceTypes.Max, -1);
        most.GetArray(out byte[] lines);
        return lines;
    }

    private static (nint Window, bool Stream) asked;

    // The window is GeForce NOW's (asked once per window).
    public static bool IsStream(nint window)
    {
        var last = asked;
        if (last.Window == window)
            return last.Stream;
        bool stream = false;
        try
        {
            GetWindowThreadProcessId(window, out uint id);
            using var process = Process.GetProcessById((int)id);
            stream = process.ProcessName.Equals(GameCapture.StreamClient, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }
        asked = (window, stream);
        return stream;
    }

    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
}
