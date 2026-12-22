using OpenCvSharp;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Core;

// A special stash tab with the inventory beside it, both with their prices. The engine shows one
// window at a time; to it this is the stash window (same profile, same switch), which holds the
// inventory as content. Without the inventory's switch, or with no inventory in view, it is the
// stash window alone. The War Spoils window stands beside the inventory in the same way
// (SpoilsGameWindow), in the stash's place.
public sealed class StashBesideInventory(IGameWindow stash, InventoryGameWindow inventory) : IGameWindow
{
    public WindowProfile Profile => stash.Profile;

    public bool IsThere(GameCapture.Frame frame) => stash.IsThere(frame);

    public async Task<IOpenWindow?> LookAsync(GameCapture.Frame frame, LookContext context)
    {
        if (!stash.IsThere(frame))
            return null;
        var (tab, bag) = await Both(() => stash.LookAsync(frame, context), () => InventoryAsync(frame, context, null));
        return tab is null ? null : new Open(this, tab, bag);
    }

    // The inventory followed, or looked for when none is shown.
    private async Task<InventoryGameWindow.Open?> InventoryAsync(GameCapture.Frame frame, LookContext context, InventoryGameWindow.Open? shown)
    {
        if (!inventory.Profile.Auto.Get(context.Settings))
            return null;
        if (shown is not null && await shown.FollowAsync(frame, context) is InventoryGameWindow.Open followed)
            return followed;
        return await inventory.LookAsync(frame, context, hosted: true);
    }

    // Side by side; both are waited for even when one fails: the caller disposes the picture then.
    private static async Task<(IOpenWindow? Tab, InventoryGameWindow.Open? Bag)> Both(Func<Task<IOpenWindow?>> tab, Func<Task<InventoryGameWindow.Open?>> bag)
    {
        var (one, other) = (Task.Run(tab), Task.Run(bag));
        await Task.WhenAll(one, other);
        return (await one, await other);
    }

    private enum Side { Both, Tab, Bag }

    // Whose turn the next glance is; shared by the window's instances.
    private sealed class Turn
    {
        public bool Bag;
    }

    // The tab stands at the left end of the screen, the inventory at the right. A picture of both
    // takes twice as long as one of either (22.12.2026 at 5120×2160: 116 ms the whole, 50 ms a
    // part), so the glances take turns. Seen: the side the picture of the last glance holds; the
    // other keeps the labels it was drawn with (TabPicture, BagPicture).
    private sealed record Open(StashBesideInventory Kind, IOpenWindow Tab, InventoryGameWindow.Open? Bag, Side Seen = Side.Both, Picture? TabPicture = null, Picture? BagPicture = null) : IOpenWindow, ITooltipHost
    {
        private readonly Turn turn = new();

        public IGameWindow Window => Kind;

        IOpenWindow? ITooltipHost.Tooltip => (Tab as ITooltipHost)?.Tooltip;

        public IOpenWindow WithTooltip(IOpenWindow tooltip) => this with { Tab = ((ITooltipHost)Tab).WithTooltip(tooltip) };

        public Box? GlanceArea => Bag is not null && turn.Bag ? Bag.GlanceArea : Tab.GlanceArea;

        public Box? FollowArea => Bag is null ? Tab.FollowArea : null;

        public Glance Glance(Mat frame, PriceBook? ready, LookContext context)
        {
            bool bag = Bag is not null && turn.Bag;
            turn.Bag = !bag;
            if (bag)
                return Bag!.Glance(frame, ready, context) switch
                {
                    // Looked for again with the next follow.
                    Core.Glance.Gone => new Glance.Relabel(this with { Bag = null, BagPicture = null, Seen = Side.Bag }),
                    Core.Glance.Relabel relabel => new Glance.Relabel(this with { Bag = (InventoryGameWindow.Open)relabel.Next, Seen = Side.Bag }),
                    Core.Glance.Reread reread => new Glance.Reread(this with { Bag = (InventoryGameWindow.Open)reread.Next, Seen = Side.Both }, reread.ClearNow),
                    var same => same,
                };
            return Tab.Glance(frame, ready, context) switch
            {
                // Another kind of tab, or the stash is closed: the inventory goes on alone, at
                // once instead of with the next scan; its follow tells whether it is there still.
                Core.Glance.Gone gone when Bag is not null => Alone(gone.Why, context),
                Core.Glance.Reread reread => new Glance.Reread(this with { Tab = reread.Next, Seen = Side.Both }, reread.ClearNow),
                Core.Glance.Relabel relabel => new Glance.Relabel(this with { Tab = relabel.Next, Seen = Side.Tab }),
                var other => other,
            };
        }

        private Glance Alone(string why, LookContext context)
        {
            context.Log($"{why}, the inventory goes on alone");
            return new Glance.Reread(Bag! with { Hosted = false }, ClearNow: true);
        }

        public async Task<IOpenWindow?> FollowAsync(GameCapture.Frame frame, LookContext context)
        {
            var (tab, bag) = await Both(() => Tab.FollowAsync(frame, context), () => Kind.InventoryAsync(frame, context, Bag));
            return tab is null ? bag is null ? null : bag with { Hosted = false } : this with { Tab = tab, Bag = bag, Seen = Side.Both };
        }

        public async Task<Picture> LabelAsync(GameCapture.Frame frame, Task<PriceBook> prices, LookContext context)
        {
            var tab = Seen == Side.Bag && TabPicture is not null ? TabPicture : await Tab.LabelAsync(frame, prices, context);
            var bag = Bag is null ? null : Seen == Side.Tab && BagPicture is not null ? BagPicture : await Bag.LabelAsync(frame, prices, context);
            var next = this with
            {
                Tab = ReferenceEquals(tab, TabPicture) ? Tab : tab.Next,
                Bag = ReferenceEquals(bag, BagPicture) ? Bag : (InventoryGameWindow.Open?)bag?.Next,
                Seen = Side.Both,
                TabPicture = tab,
                BagPicture = bag,
            };
            return bag is null
                ? tab with { Next = next }
                : tab with
                {
                    Next = next,
                    Labels = [.. tab.Labels, .. bag.Labels],
                    Shown = $"{tab.Shown}; {bag.Shown}",
                    Description = new { Window = "stash and inventory", Stash = tab.Description, Inventory = bag.Description },
                };
        }
    }
}
