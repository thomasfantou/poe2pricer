using OpenCvSharp;
using Poe2Pricer.Core;

namespace Poe2Pricer.Tests;

// A special stash tab is known by the ground between its slots (data/ui/stash-*.png). When the
// game draws that ground anew, the tab is no longer found and gets no prices.
public sealed class StashTabTests
{
    private static readonly StashTabReader Stash = new(StashPictures.Ui);

    // The patch of December 2026 put carved ornaments in the place of the plain cloth.
    [Fact]
    public void The_currency_tab_is_found_by_its_carved_ground()
    {
        using var picture = StashPictures.Read(StashPictures.Carved);
        var found = Stash.Locate(picture);
        Assert.Equal(("Orbs", UiMode.KeyboardMouse, 0, 0), (found?.Kind, found?.Mode, found?.OffsetX, found?.OffsetY));
    }

    [Fact]
    public void A_filled_slot_is_told_from_an_empty_one()
    {
        using var picture = StashPictures.Read(StashPictures.Carved);
        var filled = Stash.Read(picture, StashPictures.Tab).Where(s => s.Present).Select(s => s.Index);
        Assert.Equal(StashPictures.CarvedCounts.Keys.Order(), filled);
    }
}
