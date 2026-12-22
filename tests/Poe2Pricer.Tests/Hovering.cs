using OpenCvSharp;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Core.Tablets;
using Poe2Pricer.Core.Waystones;

namespace Poe2Pricer.Tests;

// What stands at the title bar once the trade site has answered: a price, or a mark; and the
// status line. Beside: the lines marked as worth looking at.
internal sealed record Shown(string? Price, string? Mark, string Status, Label[] Beside);

// An item under the mouse, taken through the overlay's own code (TooltipGameWindow) and the
// program's trade client, with a trade site that counts instead of the real one
// (FakeTradeSite). The item comes as it was read; no picture is involved.
internal sealed class Hovering : IDisposable
{
    private readonly TradeClient client;
    private readonly PriceHistory? history;
    private readonly PriceBook book = new("Standard");
    private readonly Mat blank = new(1440, 2560, MatType.CV_8UC3, Scalar.Black);

    public FakeTradeSite Site { get; } = new();

    public Hovering(PriceHistory? history = null)
    {
        client = new TradeClient(() => book, handler: Site);
        this.history = history;
    }

    public Task<Shown> Over(TabletReading tablet, Settings settings, bool exact = false) => Over(new TooltipGameWindow.Reading(null, tablet), settings, exact);

    public Task<Shown> Over(WaystoneReading waystone, Settings settings, bool exact = false) => Over(new TooltipGameWindow.Reading(waystone, null), settings, exact);

    // exact: the key "Force live price" was pressed.
    public async Task<Shown> Over(TooltipGameWindow.Reading reading, Settings settings, bool exact)
    {
        IOpenWindow open = new TooltipGameWindow.Open(new TooltipGameWindow(null!, client, history), new Box(300, 200, 900, 70), reading, 1, null);
        if (exact)
            open = TooltipGameWindow.Exact(open)!;
        var picture = await Label(open, settings);
        // The question runs in the background; its answer is drawn with the next labels.
        if (picture.Next is TooltipGameWindow.Open { Fetch: { } fetch })
        {
            await fetch.Task.WaitAsync(TimeSpan.FromSeconds(10));
            picture = await Label(picture.Next, settings);
        }
        var label = picture.Labels.SingleOrDefault(l => l.Stat is null);
        return new(label?.Text, label?.Mark, picture.Status, picture.Labels.Where(l => l.Stat is not null).ToArray());
    }

    // The mouse leaves the item while the trade site is still asked; its answer comes all the same.
    public async Task Leaves(TabletReading tablet, Settings settings, LatePrices prices)
    {
        var picture = await Label(new TooltipGameWindow.Open(new TooltipGameWindow(null!, prices, history), new Box(300, 200, 900, 70), new(null, tablet), 1, null), settings);
        var left = Assert.IsType<TooltipGameWindow.Open>(picture.Next);
        left.Drop();
        prices.Answers();
        await left.Fetch!.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private Task<Picture> Label(IOpenWindow open, Settings settings)
    {
        var frame = new GameCapture.Frame(blank, new Box(0, 0, blank.Width, blank.Height));
        // A folder that is not there: nothing of the user's own rumour table is read.
        var context = new LookContext(RumourBook.LoadCached(Path.Combine(Path.GetTempPath(), "poe2pricer-tests-nowhere")), settings, _ => { });
        return open.LabelAsync(frame, Task.FromResult(book), context);
    }

    public void Dispose()
    {
        client.Dispose();
        Site.Dispose();
        blank.Dispose();
    }
}

// Prices that come when told to, whether or not anyone still waits for them: 2 divine.
internal sealed class LatePrices : ITradePrices
{
    private readonly TaskCompletionSource<TradeAnswer> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Answers() => answer.SetResult(new(new TradePrice(2, 3, default, "")));

    public Task<TradeAnswer> ForAsync(WaystoneReading reading, WaystoneProfile? profile, int tolerance, string league, CancellationToken token = default) => answer.Task;

    public Task<TradeAnswer> ForAsync(TabletReading reading, TabletProfile? profile, int tolerance, string league, CancellationToken token = default) => answer.Task;
}
