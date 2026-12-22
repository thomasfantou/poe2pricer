namespace Poe2Pricer.Core.Market;

// What everything in the open special stash tab is worth together: every count times the price of
// one, on a plate left of the "Stash" title. Of the open tab only, nothing is kept or saved.
public static class StashTotal
{
    // px at 1440. The title's plate begins at 275; the stash stands at the left edge of the
    // picture at every width, and inside a folder too its head stays where it is. Keyboard and
    // mouse; the controller UI has another head.
    private static readonly Box Place = new(60, 77, 202, 32);

    // Under something: the ground around a slot is darker than this share of what it was. Measured on
    // the Orbs tab: 1.00 when the item is taken out, .37 to .70 under a plate that lets a quarter
    // through, as the game's tooltip does (.26).
    private const double DarkerThan = .75;

    // The slots as they are now, with what a popup hides taken from the look before: a covered
    // slot shows no count, and under a tooltip's body a filled one looks empty — the total would
    // drop whenever the mouse rests on an item. before: the same tab; none: another one.
    public static StashSlot[] Carry(StashSlot[] before, StashSlot[] now) =>
        before.Length != now.Length ? now : now.Select((slot, i) => Carry(before[i], slot)).ToArray();

    private static StashSlot Carry(StashSlot was, StashSlot slot)
    {
        bool hidden = slot.Covered || slot.Around < was.Around * DarkerThan;
        if (!was.Present || !hidden)
            return slot;
        // The count known before counts: a tooltip's own writing may stand where the number does. The
        // surroundings stay those of the look that saw it, for the next one to compare with.
        double around = Math.Max(was.Around, slot.Around);
        return slot.Present && !slot.Covered
            ? slot with { Count = was.Count ?? slot.Count, Around = around }
            : slot with { Present = true, Covered = true, Name = was.Name, NamedBy = was.NamedBy, Count = was.Count ?? slot.Count, Around = around };
    }

    // slots: named (StashIdentifier). null: nothing with a price is there. The price floor takes
    // labels away, not money.
    public static Label? Of(IEnumerable<StashSlot> slots, StashTabWindow tab, PriceBook prices, string unit)
    {
        if (tab.Mode != UiMode.KeyboardMouse)
            return null;
        Price? total = null;
        bool atLeast = false;
        foreach (var slot in slots.Where(s => s.Present))
        {
            if (slot.Name is null)
            {
                // Its picture is not there yet, or it lies under a popup since the tab was opened.
                atLeast |= slot.Covered || slot.NamedBy == StashIdentifier.Pending;
                continue;
            }
            if (prices.Find(slot.Name) is not { } price)
                continue;
            atLeast |= slot.Count is null;
            decimal worth = price.Divine * (slot.Count ?? 1);
            total = price with { Divine = worth + (total?.Divine ?? 0), Listings = null };
        }
        if (total is null)
            return null;
        string word = Texts.Get("OverlayTabTotal");
        return new(Place, total.TextIn(unit), null, total.UnitIn(unit), Labels.TierOf(total.Divine), false, Row: true, AlignRight: true, Arrow: atLeast ? word + " ≥" : word);
    }
}
