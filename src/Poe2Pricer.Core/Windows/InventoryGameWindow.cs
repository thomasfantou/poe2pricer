using OpenCvSharp;
using Poe2Pricer.Core.Market;
using Tune = Poe2Pricer.Core.Tuning.Favours;

namespace Poe2Pricer.Core;

// The inventory (alone, at a vendor, beside an ordinary stash tab): the price of one at every
// currency, stackable and unique item that is told for certain (InventoryItems); nothing at gear.
// Every cell is remembered as it looked when it was read (CellMemory, from the Favours window).
// Unlike there items come, go and change places all the time, so a cell that looks different is
// read again at once, on the glance's own picture; a cell a tooltip darkens keeps its item and
// loses its label. That alone loses items of several cells: one that comes in stages, lights up
// under the mouse or comes out from under a tooltip is read in pieces, and no piece is the item
// (22.12.2026: two uniques stayed without a price until the inventory was opened anew). So once
// the picture stands still after a change, all that is to be seen is read as at the first look.
// before: the windows that come first (a special stash tab, the Ritual window, the lists). The
// engine shows one window at a time, so the inventory gives way when one of them appears.
// tooltips: a waystone's or tablet's tooltip is content of this window, as of the stash window.
// Beside a special stash tab the inventory is content of that window instead (hosted,
// StashBesideInventory): it gives way to nothing then, and the tooltips are the stash window's.
public sealed class InventoryGameWindow(Pipeline pipeline, IReadOnlyList<IGameWindow> before, TooltipGameWindow? tooltips = null) : IGameWindow
{
    private const int Columns = InventoryPlace.Columns,
        Cells = InventoryPlace.Columns * InventoryPlace.Rows;

    // A cell's colour (the shares of blue, green and red in it) moved by more than this: another
    // item of the same shape (essences and liquids differ in colour only).
    private const double ColourMoved = .03;

    // The panel moved by more than this: read anew.
    private const int PlaceSlack = 2;

    private InventoryItems items = new(pipeline.Recognizer.Catalog, pipeline.Corners);

    // Made anew when items were added to the catalogue (NewItems).
    private InventoryItems Items => ReferenceEquals(items.Catalog, pipeline.Recognizer.Catalog) ? items : items = new(pipeline.Recognizer.Catalog, pipeline.Corners);

    public WindowProfile Profile { get; } = new("Inventory", AutoSwitch.Inventory);

    public bool IsThere(GameCapture.Frame frame) => pipeline.Place.Locate(frame.Image) is not null;

    public async Task<IOpenWindow?> LookAsync(GameCapture.Frame frame, LookContext context) => await LookAsync(frame, context, hosted: false);

    internal async Task<Open?> LookAsync(GameCapture.Frame frame, LookContext context, bool hosted)
    {
        if (pipeline.Place.Locate(frame.Image) is not { } grid)
            return null;
        var tooltip = hosted ? Task.FromResult<IOpenTooltip?>(null) : Task.Run(() => TooltipAsync(frame, context, null));
        // What lies under a popup now is read once it is free.
        var popups = Task.Run(() => Popups(frame, grid));
        try
        {
            var catalog = pipeline.Recognizer.Catalog;
            var all = Read(frame.Image, grid, Enumerable.Range(0, Cells));
            var covered = CoveredBy(await popups, grid);
            var state = State.Empty(grid).With(frame.Image, grid, Enumerable.Range(0, Cells).Where(c => !covered.Contains(c)).ToHashSet(), all.Where(i => !CellsOf(i).Any(covered.Contains))) with { Settled = true, Catalog = catalog };
            context.Log($"inventory: {state.Items.Length} items told for certain, {covered.Count} cells covered");
            return new Open(this, grid, state, await tooltip, hosted);
        }
        catch
        {
            // The caller disposes the picture; neither of the two must still look at it.
            await Task.WhenAll(tooltip, popups).ContinueWith(t => t.Exception, TaskScheduler.Default);
            throw;
        }
    }

    // A waystone's or tablet's tooltip, as the stash window holds it (StashGameWindow). It
    // belongs to the stash's switch: without that one, tooltips stay without a price.
    private async Task<IOpenTooltip?> TooltipAsync(GameCapture.Frame frame, LookContext context, IOpenTooltip? shown)
    {
        if (tooltips is null || !tooltips.Profile.Auto.Get(context.Settings))
        {
            shown?.Drop();
            return null;
        }
        if (shown is not null && await shown.FollowAsync(frame, context) is IOpenTooltip followed)
            return followed;
        return await tooltips.LookAsync(frame, context, hosted: true) as IOpenTooltip;
    }

    // Item tooltips and key hints over the grid. A tooltip usually begins far above it, so title
    // bars are looked for in the whole picture down to the grid's lower edge.
    private Box[] Popups(GameCapture.Frame frame, FavoursGrid grid) =>
        [
            .. pipeline.Occluders.TooltipsOver(frame.Image, new Box(0, 0, frame.Image.Width, grid.Bounds.Bottom), frame.Popup),
            .. pipeline.Occluders.Hints(frame.Image, grid.Bounds),
        ];

    private static HashSet<int> CoveredBy(Box[] popups, FavoursGrid grid) =>
        Enumerable.Range(0, Cells).Where(c => popups.Any(p => p.Overlaps(CellBox(grid, c), Tuning.Occluders.HideOverlap))).ToHashSet();

    private static Box CellBox(FavoursGrid grid, int cell) => FavoursLocator.CellBox(grid, cell % Columns, cell / Columns, 1, 1);

    private static IEnumerable<int> CellsOf(InventoryItem item)
    {
        for (int y = item.Row; y < item.Row + item.Rows; y++)
        for (int x = item.Column; x < item.Column + item.Columns; x++)
            yield return y * Columns + x;
    }

    // The items on these cells. The others are left black for the recognition, which takes them
    // for empty: a few cells are read in a fraction of the time all of them take.
    private InventoryItem[] Read(Mat frame, FavoursGrid grid, IEnumerable<int> cells)
    {
        using var picture = new Mat(grid.Bounds.Height, grid.Bounds.Width, MatType.CV_8UC3, Scalar.All(0));
        foreach (int cell in cells)
        {
            var box = CellBox(grid, cell);
            using var from = new Mat(frame, box.Rect());
            using var to = new Mat(picture, new Rect(box.X - grid.Bounds.X, box.Y - grid.Bounds.Y, box.Width, box.Height));
            from.CopyTo(to);
        }
        var items = Items;
        return pipeline
            .Recognizer.Recognize(picture, grid with { Bounds = grid.Bounds with { X = 0, Y = 0 } })
            .Items.Select(i => items.Read(frame, i with { Bounds = i.Bounds with { X = i.Bounds.X + grid.Bounds.X, Y = i.Bounds.Y + grid.Bounds.Y } }))
            .OfType<InventoryItem>()
            .ToArray();
    }

    // What is known of the grid. Memory: every cell as it was read; Colours: its colour then
    // (the shares of blue and green, and the brightness).
    // Means: the brightness (MeansOf) on the picture last compared, so that a glance at an
    // unchanged picture ends there. Dark: the cells that were covered on it. Settled: nothing
    // changed and nothing was covered or uncovered since all was read (Open.Settle). Catalog: the
    // one all was read with; items added since (NewItems) may be among what was not known then.
    internal sealed record State(CellMemory Memory, InventoryItem[] Items, (double Blue, double Green, double Light)[] Colours, double[] Means, int[] Dark, bool Settled, Catalog? Catalog = null)
    {
        public static State Empty(FavoursGrid grid) => new(CellMemory.Empty(grid), [], new (double, double, double)[Cells], [], [], false);

        // These cells as they are on this picture, with the items read from them.
        public State With(Mat frame, FavoursGrid grid, IReadOnlySet<int> cells, IEnumerable<InventoryItem> read)
        {
            var colours = ((double, double, double)[])Colours.Clone();
            foreach (int c in cells)
                colours[c] = Colour(frame, CellBox(grid, c));
            return this with
            {
                Memory = Memory.With(GridPicture.Of(frame, grid), cells, c => Recognizer.CellOccupied(frame, grid, c % Columns, c / Columns)),
                Items = [.. Items.Where(i => !CellsOf(i).Any(cells.Contains)).Concat(read).OrderBy(i => i.Row).ThenBy(i => i.Column)],
                Colours = colours,
                Means = MeansOf(frame, grid),
            };
        }
    }

    private static (double Blue, double Green, double Light) Colour(Mat frame, Box cell)
    {
        using var part = new Mat(frame, cell.Rect());
        var mean = Cv2.Mean(part);
        double sum = mean.Val0 + mean.Val1 + mean.Val2 + 1;
        return (mean.Val0 / sum, mean.Val1 / sum, sum);
    }

    // Every cell, then every cell's corner with the tier mark: another tier of the same orb
    // changes the brightness of the whole cell by less than Tune.CellMoved.
    private static double[] MeansOf(Mat frame, FavoursGrid grid)
    {
        var cells = Enumerable.Range(0, Cells).Select(c => CellBox(grid, c)).ToArray();
        return cells.Select(c => c.Rect()).Concat(cells.Select(InventoryItems.MarkArea)).Select(area =>
        {
            using var part = new Mat(frame, area);
            var mean = Cv2.Mean(part);
            return (mean.Val0 + mean.Val1 + mean.Val2) / 3;
        }).ToArray();
    }

    // Dark: the cells that are covered. Changed: those to read again, not covered and another picture, colour or tier mark than
    // the one remembered, or clearly brighter (read under a tooltip nobody noticed). Cells never
    // read are not among them: whether they are free cannot be told by comparing (the follow
    // looks for the popups then).
    // Covered: darkened, also as a whole. A cell read under an unnoticed tooltip was black with
    // the tooltip's writing on it; by the writing alone (the pixels CellLook measures) the free
    // cell would be a darkened one for good.
    private static (HashSet<int> Changed, int[] Dark) Compare(Mat frame, FavoursGrid grid, State state)
    {
        var looks = state.Memory.Look(GridPicture.Of(frame, grid));
        var colours = Enumerable.Range(0, Cells).Select(c => Colour(frame, CellBox(grid, c))).ToArray();
        bool Free(int c) => looks[c] is { } look && !(look.Covered && colours[c].Light < state.Colours[c].Light);
        var changed = new HashSet<int>();
        for (int c = 0; c < Cells; c++)
        {
            if (!Free(c) || looks[c] is not { } look)
                continue;
            bool filled = Recognizer.CellOccupied(frame, grid, c % Columns, c / Columns);
            if (filled != state.Memory.Occupied(c))
                changed.Add(c);
            else if (filled)
            {
                var (now, then) = (colours[c], state.Colours[c]);
                if (!look.Same || look.Brightness > Tune.DoubtfulBrighter || Math.Abs(now.Blue - then.Blue) > ColourMoved || Math.Abs(now.Green - then.Green) > ColourMoved)
                    changed.Add(c);
            }
        }
        foreach (var item in state.Items)
            if (item.Tier is not null && Free(item.Row * Columns + item.Column) && InventoryItems.TierMark(frame, item.Bounds) != item.Tier)
                changed.Add(item.Row * Columns + item.Column);
        // An item is read as a whole, as far as it is to be seen.
        foreach (int c in state.Items.Where(i => CellsOf(i).Any(changed.Contains)).SelectMany(CellsOf).ToArray())
            if (Free(c))
                changed.Add(c);
        return (changed, Enumerable.Range(0, Cells).Where(c => looks[c] is not null && !Free(c)).ToArray());
    }

    // The state settling was last asked for (Open.Glance); shared by the window's instances.
    private sealed class Asked
    {
        public State? For;
    }

    // Where the price of an item is drawn: centred on its lower edge (LabelLayer).
    private static Box Spot(InventoryItem item) =>
        new(item.Bounds.X + (item.Bounds.Width - Tune.LabelSpotWidth) / 2, item.Bounds.Bottom - Tune.LabelSpotHeight, Tune.LabelSpotWidth, Tune.LabelSpotHeight);

    internal sealed record Open(InventoryGameWindow Kind, FavoursGrid Grid, State State, IOpenTooltip? Tooltip = null, bool Hosted = false) : IOpenWindow, ITooltipHost
    {
        private readonly Asked asked = new();

        public IGameWindow Window => Kind;

        IOpenWindow? ITooltipHost.Tooltip => Tooltip;

        public IOpenWindow WithTooltip(IOpenWindow tooltip) => this with { Tooltip = (IOpenTooltip)tooltip };

        private Pipeline Pipeline => Kind.Shared;

        public Box? GlanceArea
        {
            get
            {
                var area = Pipeline.Place.LookArea(Grid);
                return Tooltip?.GlanceArea is { } title ? area.Union(title) : area;
            }
        }

        // The whole picture: the windows this one gives way to may open anywhere, a tooltip too.
        public Box? FollowArea => null;

        // Why the window is no longer to be shown as it was; null: it stands. A large tooltip can
        // cover all but one piece of the panel; the cells that look as they were read then tell.
        private string? Closed(Mat frame) =>
            Pipeline.Place.Locate(frame) is { } now
                ? Math.Abs(now.Bounds.X - Grid.Bounds.X) > PlaceSlack || Math.Abs(now.Bounds.Y - Grid.Bounds.Y) > PlaceSlack ? "inventory moved" : null
                : State.Memory.StillThere(GridPicture.Of(frame, Grid)) ? null : "inventory no longer detected";

        private Open Compared(Mat frame, LookContext context)
        {
            var (changed, dark) = Compare(frame, Grid, State);
            bool settled = State.Settled && changed.Count == 0 && dark.AsSpan().SequenceEqual(State.Dark);
            if (changed.Count == 0)
                return this with { State = State with { Means = MeansOf(frame, Grid), Dark = dark, Settled = settled } };
            var next = this with { State = State.With(frame, Grid, changed, Kind.Read(frame, Grid, changed)) with { Dark = dark, Settled = false } };
            if (!next.State.Items.SequenceEqual(State.Items))
                context.Log($"inventory: {changed.Count} cells changed, {next.State.Items.Length} items told for certain");
            return next;
        }

        // All that is to be seen is read, as at the first look. An item that is still partly
        // covered, by a popup or darkened by one that was not found, stays as it is.
        private Open Settle(GameCapture.Frame frame, HashSet<int> covered, LookContext context)
        {
            var kept = State.Items.Where(i => CellsOf(i).Any(c => covered.Contains(c) || State.Dark.Contains(c))).SelectMany(CellsOf).ToHashSet();
            var cells = Enumerable.Range(0, Cells).Where(c => !covered.Contains(c) && !kept.Contains(c)).ToHashSet();
            var catalog = Pipeline.Recognizer.Catalog;
            var state = State.With(frame.Image, Grid, cells, Kind.Read(frame.Image, Grid, cells));
            state = state with { Dark = Compare(frame.Image, Grid, state).Dark, Settled = true, Catalog = catalog };
            if (!state.Items.SequenceEqual(State.Items))
                context.Log($"inventory: settled, {state.Items.Length} items told for certain, {covered.Count} cells covered");
            return this with { State = state };
        }

        public Glance Glance(Mat frame, PriceBook? ready, LookContext context)
        {
            if (Closed(frame) is { } why)
            {
                Tooltip?.Drop();
                return new Glance.Gone(why);
            }
            var means = MeansOf(frame, Grid);
            bool still = State.Means.Length == means.Length && !means.Where((m, c) => Math.Abs(m - State.Means[c]) > Tune.CellMoved).Any();
            var next = still ? this : Compared(frame, context);
            switch (Tooltip?.Glance(frame, ready, context))
            {
                case Core.Glance.Gone gone:
                    if (Tooltip.Misses == Tuning.Waystones.GoneAfterMisses)
                        context.Log(gone.Why);
                    next = next with { Tooltip = null };
                    break;
                case Core.Glance.Relabel relabel:
                    next = next with { Tooltip = (IOpenTooltip)relabel.Next };
                    break;
                // Alt went down over a piece of gear, or the mouse left one.
                case Core.Glance.Reread reread:
                    return new Glance.Reread(next with { Tooltip = (IOpenTooltip)reread.Next }, reread.ClearNow);
            }
            if (!ReferenceEquals(next, this))
                return new Glance.Relabel(next);
            // Still, and something changed before: the follow reads all of it, now instead of at
            // the next full second. Asked for once; the popups need the whole picture.
            if (State.Settled || ReferenceEquals(asked.For, State))
                return Core.Glance.Unchanged;
            asked.For = State;
            return new Glance.Reread(this, ClearNow: false);
        }

        public async Task<IOpenWindow?> FollowAsync(GameCapture.Frame frame, LookContext context)
        {
            if (Closed(frame.Image) is { } why)
            {
                Tooltip?.Drop();
                context.Log((Hosted ? "" : "hidden: ") + why);
                return null;
            }
            if (!Hosted && Kind.First(frame, context) is { } other)
            {
                Tooltip?.Drop();
                context.Log($"hidden: the inventory gives way to {other}");
                return null;
            }
            var next = Compared(frame.Image, context);
            if (!ReferenceEquals(next.State.Catalog, Pipeline.Recognizer.Catalog))
                next = next with { State = next.State with { Settled = false } };
            // Cells that lay under a popup at every look so far cannot be compared: whether they
            // are free is told by looking for the popups.
            var never = Enumerable.Range(0, Cells).Where(c => !next.State.Memory.Stored(c)).ToArray();
            if (!next.State.Settled || never.Length > 0)
            {
                var covered = CoveredBy(Kind.Popups(frame, Grid), Grid);
                if (!next.State.Settled || never.Any(c => !covered.Contains(c)))
                    next = next.Settle(frame, covered, context);
            }
            return Hosted ? next : next with { Tooltip = await Kind.TooltipAsync(frame, context, Tooltip) };
        }

        public async Task<Picture> LabelAsync(GameCapture.Frame frame, Task<PriceBook> prices, LookContext context)
        {
            // A price goes when its place is covered: darkened under a tooltip, replaced by its
            // title bar, or under the key hint beside the mouse.
            var picture = GridPicture.Of(frame.Image, Grid);
            var hints = Pipeline.Occluders.Hints(frame.Image, Grid.Bounds);
            bool Free(InventoryItem item) => !hints.Any(h => h.Overlaps(Spot(item), Tuning.Occluders.HideOverlap)) && State.Memory.Look(picture, Spot(item)) is { Covered: false, Replaced: false };
            var free = State.Items.Where(Free).ToArray();
            var book = await prices;
            var settings = context.Settings;
            // Only what has a market price: a "?" at every scroll would say nothing.
            var labels = Labels.ForStash(free.Where(i => book.Find(i.Name) is not null).Select(i => new StashSlot(0, i.Name, i.Bounds, true, 0)), book, Labels.FloorInDivine(settings.FloorValue, settings.FloorUnit, book), settings.PriceUnit);
            var tooltip = Tooltip is null or { Silent: true } ? null : await Tooltip.LabelAsync(frame, prices, context);
            string shown = $"inventory, {State.Items.Length} items, {labels.Length} labels";
            return new Picture(
                this with { Tooltip = tooltip is null ? Tooltip : tooltip.Next as IOpenTooltip },
                tooltip is null ? labels : [.. labels, .. tooltip.Labels],
                null,
                tooltip?.Status ?? Texts.Get("InventoryStatus", Texts.Count("Items", State.Items.Length), Texts.Count("Prices", labels.Count(l => l.Text is not null)), book.League),
                tooltip is null ? shown : $"{shown}; {tooltip.Shown}",
                new { Window = "inventory", Grid, State.Items, Labels = labels, Tooltip = tooltip?.Description }
            );
        }
    }

    private Pipeline Shared => pipeline;

    // The first of the windows that go before this one, if its switch is on and it is on the picture.
    private string? First(GameCapture.Frame frame, LookContext context) =>
        before.FirstOrDefault(w => w.Profile.Auto.Get(context.Settings) && w.IsThere(frame))?.Profile.Name;
}
