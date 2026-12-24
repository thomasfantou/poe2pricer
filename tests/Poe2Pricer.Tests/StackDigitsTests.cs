using System.Runtime.CompilerServices;
using OpenCvSharp;
using Poe2Pricer.Core;

namespace Poe2Pricer.Tests;

// The Orbs tab of a real stash (22.12.2026, brought to 1440 px high): streamed at 3440×1440 and
// shown at 5120×2160, and streamed at 5120×2160 (sharper). The digits in data/ui/stack are cut
// from another picture of the first. The game has drawn the tab's ground anew since (24.12.2026),
// so these two only serve the digits; Carved is the tab as it looks now, streamed at 3440×1440.
public sealed class StashPictures
{
    public const string Streamed = "stash-orbs.png", Sharp = "stash-orbs-sharp.png", Carved = "stash-orbs-carved.png";

    // Where the tab stands on all of them.
    public static readonly StashTabWindow Tab = new("Orbs", UiMode.KeyboardMouse, 0, 0, 1);

    // The counts as they stand on Streamed and Sharp, by slot; what is not listed is empty.
    public static readonly IReadOnlyDictionary<int, int> Counts = new Dictionary<int, int>
    {
        [0] = 47, [1] = 36, [2] = 1, [3] = 68, [4] = 14, [5] = 2, [6] = 13, [7] = 7,
        [9] = 86, [10] = 80, [11] = 1, [12] = 7, [14] = 8, [15] = 51, [16] = 17, [17] = 3,
        [18] = 1, [21] = 21, [22] = 110, [23] = 31, [24] = 60, [25] = 4, [26] = 3,
        [27] = 18, [28] = 17, [29] = 18, [30] = 9, [32] = 35, [34] = 2, [35] = 2,
        [36] = 4, [37] = 8, [38] = 6, [39] = 1, [40] = 4, [41] = 4, [42] = 1, [43] = 3,
    };

    // The same for Carved.
    public static readonly IReadOnlyDictionary<int, int> CarvedCounts = new Dictionary<int, int>
    {
        [0] = 50, [1] = 56, [2] = 5, [3] = 69, [4] = 25, [5] = 2, [6] = 13, [7] = 9, [8] = 1,
        [9] = 86, [10] = 85, [11] = 2, [12] = 7, [15] = 51, [16] = 15, [17] = 7, [18] = 1,
        [21] = 29, [22] = 150, [23] = 23, [24] = 21, [25] = 20, [26] = 3, [27] = 26, [28] = 27,
        [29] = 14, [30] = 10, [32] = 35, [34] = 2, [35] = 4, [36] = 5, [37] = 8, [38] = 6,
        [39] = 1, [40] = 4, [41] = 4, [42] = 1, [43] = 3, [44] = 1,
    };

    public static IReadOnlyDictionary<int, int> CountsOf(string name) => name == Carved ? CarvedCounts : Counts;

    public static string Ui => Path.GetFullPath(Path.Combine(Here(), "..", "..", "data", "ui"));

    public static Mat Read(string name) => Cv2.ImRead(Path.Combine(Here(), "pictures", name));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}

public sealed class StackDigitsTests
{
    private static readonly StashTabReader Stash = new(StashPictures.Ui);
    private static readonly StackDigits Digits = new(StashPictures.Ui);

    private static StashSlot[] Slots(Mat picture) => Stash.Read(picture, StashPictures.Tab);

    [Theory]
    [InlineData(StashPictures.Streamed)]
    [InlineData(StashPictures.Sharp)]
    [InlineData(StashPictures.Carved)]
    public void Every_count_of_the_tab_is_read(string name)
    {
        var counts = StashPictures.CountsOf(name);
        using var picture = StashPictures.Read(name);
        var slots = Slots(picture);
        var read = slots.Where(s => counts.ContainsKey(s.Index)).ToDictionary(s => s.Index, s => Digits.Read(picture, s.Bounds));
        Assert.Equal(counts.OrderBy(c => c.Key).Select(c => $"{c.Key}: {c.Value}"), read.OrderBy(c => c.Key).Select(c => $"{c.Key}: {c.Value}"));
    }

    [Fact]
    public void An_empty_slot_has_no_count()
    {
        using var picture = StashPictures.Read(StashPictures.Streamed);
        Assert.All(Slots(picture).Where(s => !StashPictures.Counts.ContainsKey(s.Index)), s => Assert.Null(Digits.Read(picture, s.Bounds)));
    }

    // What stands behind the first digit is a digit, but not where the game writes one: the number
    // is not told, instead of being told without it.
    [Fact]
    public void A_digit_off_the_line_spoils_the_number()
    {
        using var picture = StashPictures.Read(StashPictures.Streamed);
        var slot = Slots(picture)[0].Bounds; // 47
        var seven = new Rect(slot.X + 18, slot.Y + 6, 12, 19);
        Move(picture, seven, seven + new Point(0, 2));
        Assert.Null(Digits.Read(picture, slot));
    }

    // Large stacks: up to four digits, put together from the picture's own.
    [Fact]
    public void A_number_of_four_digits_is_read()
    {
        using var picture = StashPictures.Read(StashPictures.Streamed);
        var slots = Slots(picture);
        var (from, to) = (slots[23].Bounds, slots[22].Bounds); // 31 in the place of the 0 of 110
        Move(picture, new Rect(from.X + 7, from.Y + 4, 19, 26), new Rect(to.X + 22, to.Y + 4, 19, 26));
        Assert.Equal(1131, Digits.Read(picture, to));
    }

    private static void Move(Mat picture, Rect from, Rect to)
    {
        using var part = new Mat(picture, from).Clone();
        using var place = new Mat(picture, to);
        part.CopyTo(place);
    }
}
