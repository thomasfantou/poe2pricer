using OpenCvSharp;
using Poe2Pricer.Core.Market;
using Tune = Poe2Pricer.Core.Tuning.Favours;

namespace Poe2Pricer.Core;

// The War Spoils window (the league mechanic of Conquerors of Wraeclast: some uniques, one of which
// may be taken): the price of every unique in it that is told for certain (SpoilsItems). A
// Runemastered or Runeforged one looks like the plain one and gets the plain one's price
// (PriceBook.AddUniques).
// What lies in it stays where it is, so it is read as a whole: when the window opens, and once
// more whenever the picture changed and stands still again (a tooltip came or went, an item was
// taken). Every cell is remembered as it was read (CellMemory): that tells what a tooltip covers.
// The inventory is open beside it; StashBesideInventory shows the two together.
public sealed class SpoilsGameWindow(Pipeline pipeline) : IGameWindow
{
    private const int Columns = SpoilsPlace.Columns,
        Cells = SpoilsPlace.Columns * SpoilsPlace.Rows;

    // The window moved by more than this: read anew.
    private const int PlaceSlack = 2;

    private readonly SpoilsItems items = new(pipeline.Recognizer);

    private Pipeline Shared => pipeline;

    public WindowProfile Profile { get; } = new("War Spoils", AutoSwitch.Spoils);

    public bool IsThere(GameCapture.Frame frame) => pipeline.Spoils.Locate(frame.Image) is not null;

    public async Task<IOpenWindow?> LookAsync(GameCapture.Frame frame, LookContext context) =>
        pipeline.Spoils.Locate(frame.Image) is { } grid
            ? await Task.Run(() => new Open(this, grid, new State(CellMemory.Empty(grid), [], new double[Cells], [], false, null)).Read(frame, context))
            : null;

    private static Box CellBox(FavoursGrid grid, int cell) => FavoursLocator.CellBox(grid, cell % Columns, cell / Columns, 1, 1);

    // The mean brightness of every cell.
    private static double[] MeansOf(Mat frame, FavoursGrid grid) =>
        [.. Enumerable.Range(0, Cells).Select(c =>
        {
            using var part = new Mat(frame, CellBox(grid, c).Rect());
            var mean = Cv2.Mean(part);
            return (mean.Val0 + mean.Val1 + mean.Val2) / 3;
        })];

    // Memory: every cell as it was read; Light: its brightness then. Means: the brightness on the
    // picture last looked at. Settled: nothing changed since all was read. Catalog: the one all was
    // read with; items added since (NewItems) may be among what was not known then.
    private sealed record State(CellMemory Memory, InventoryItem[] Items, double[] Light, double[] Means, bool Settled, Catalog? Catalog);

    // The brightness the follow was last asked for (Open.Glance); shared by the window's instances.
    private sealed class Asked
    {
        public double[]? For;
    }

    private sealed record Open(SpoilsGameWindow Kind, FavoursGrid Grid, State State) : IOpenWindow
    {
        private readonly Asked asked = new();

        public IGameWindow Window => Kind;

        private Pipeline Pipeline => Kind.Shared;

        public Box? GlanceArea => Pipeline.Spoils.LookArea(Grid);

        // Why the window is no longer to be shown as it was; null: it stands. A large tooltip can
        // cover two pieces of the frame; the cells that look as they were read then tell.
        private string? Closed(Mat frame) =>
            Pipeline.Spoils.Locate(frame) is { } now
                ? Math.Abs(now.Bounds.X - Grid.Bounds.X) > PlaceSlack || Math.Abs(now.Bounds.Y - Grid.Bounds.Y) > PlaceSlack ? "War Spoils moved" : null
                : State.Memory.StillThere(GridPicture.Of(frame, Grid)) ? null : "War Spoils no longer detected";

        private bool Same(double[] means) => means.Zip(State.Means).All(m => Math.Abs(m.First - m.Second) <= Tune.CellMoved);

        // All that is to be seen is read. Covered is what lies under a popup that was found, and
        // what is darker than it was read, in its picture and as a whole: a cell read under a
        // tooltip nobody noticed was black with the tooltip's writing on it, and by the writing alone
        // the free cell would be a darkened one for good. An item that is partly covered stays as
        // it is known.
        public Open Read(GameCapture.Frame frame, LookContext context)
        {
            var picture = GridPicture.Of(frame.Image, Grid);
            var means = MeansOf(frame.Image, Grid);
            var looks = State.Memory.Look(picture);
            Box[] popups =
                [
                    .. Pipeline.Occluders.TooltipsOver(frame.Image, new Box(0, 0, frame.Image.Width, Grid.Bounds.Bottom), frame.Popup),
                    .. Pipeline.Occluders.Hints(frame.Image, Grid.Bounds),
                ];
            var covered = Enumerable.Range(0, Cells)
                .Where(c => looks[c] is { Covered: true } && means[c] < State.Light[c] || popups.Any(p => p.Overlaps(CellBox(Grid, c), Tuning.Occluders.HideOverlap)))
                .ToHashSet();
            var kept = State.Items.Where(i => SpoilsItems.CellsOf(i).Any(covered.Contains)).ToArray();
            var free = Enumerable.Range(0, Cells).Except(covered).Except(kept.SelectMany(SpoilsItems.CellsOf)).ToHashSet();
            var catalog = Pipeline.Recognizer.Catalog;
            InventoryItem[] read = [.. kept.Concat(Kind.items.Read(frame.Image, Grid, free.Contains)).OrderBy(i => i.Row).ThenBy(i => i.Column)];
            if (State.Catalog is null || !read.SequenceEqual(State.Items))
                context.Log($"War Spoils: {read.Length} uniques told for certain ({string.Join(", ", read.Select(i => i.Name))}), {covered.Count} cells covered");
            return this with
            {
                State = new State(
                    State.Memory.With(picture, free, c => Recognizer.CellOccupied(frame.Image, Grid, c % Columns, c / Columns)),
                    read,
                    [.. State.Light.Select((light, c) => free.Contains(c) ? means[c] : light)],
                    means,
                    true,
                    catalog
                ),
            };
        }

        public Glance Glance(Mat frame, PriceBook? ready, LookContext context)
        {
            if (Closed(frame) is { } why)
                return new Glance.Gone(why);
            var means = MeansOf(frame, Grid);
            // The labels at once, by what is covered now; reading waits until the picture stands.
            if (!Same(means))
                return new Glance.Relabel(this with { State = State with { Means = means, Settled = false } });
            // Asked for once; the popups need the whole picture.
            if (State.Settled || ReferenceEquals(asked.For, State.Means))
                return Core.Glance.Unchanged;
            asked.For = State.Means;
            return new Glance.Reread(this, ClearNow: false);
        }

        public async Task<IOpenWindow?> FollowAsync(GameCapture.Frame frame, LookContext context)
        {
            if (Closed(frame.Image) is { } why)
            {
                context.Log($"hidden: {why}");
                return null;
            }
            return State.Settled && ReferenceEquals(State.Catalog, Pipeline.Recognizer.Catalog) && Same(MeansOf(frame.Image, Grid))
                ? this
                : await Task.Run(() => Read(frame, context));
        }

        // Where the price of an item is drawn: centred on its lower edge (LabelLayer).
        private static Box Spot(InventoryItem item) =>
            new(item.Bounds.X + (item.Bounds.Width - Tune.LabelSpotWidth) / 2, item.Bounds.Bottom - Tune.LabelSpotHeight, Tune.LabelSpotWidth, Tune.LabelSpotHeight);

        public async Task<Picture> LabelAsync(GameCapture.Frame frame, Task<PriceBook> prices, LookContext context)
        {
            // A price goes when its place is covered, as in the inventory.
            var picture = GridPicture.Of(frame.Image, Grid);
            var hints = Pipeline.Occluders.Hints(frame.Image, Grid.Bounds);
            var free = State.Items.Where(i => !hints.Any(h => h.Overlaps(Spot(i), Tuning.Occluders.HideOverlap)) && State.Memory.Look(picture, Spot(i)) is { Covered: false, Replaced: false }).ToArray();
            var book = await prices;
            var settings = context.Settings;
            var labels = Labels.ForStash(free.Where(i => book.Find(i.Name) is not null).Select(i => new StashSlot(0, i.Name, i.Bounds, true, 0)), book, Labels.FloorInDivine(settings.FloorValue, settings.FloorUnit, book), settings.PriceUnit);
            return new Picture(
                this,
                labels,
                null,
                Texts.Get("SpoilsStatus", Texts.Count("Items", State.Items.Length), Texts.Count("Prices", labels.Count(l => l.Text is not null)), book.League),
                $"War Spoils, {State.Items.Length} items, {labels.Length} labels",
                new { Window = "War Spoils", Grid, State.Items, Labels = labels }
            );
        }
    }
}
