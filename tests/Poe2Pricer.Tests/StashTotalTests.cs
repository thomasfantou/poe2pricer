using System.Text.Json.Nodes;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Tests;

// What the open stash tab is worth together, from slots made up here: no picture, no network.
public sealed class StashTotalTests
{
    private static readonly StashTabWindow Tab = new("Orbs", UiMode.KeyboardMouse, 0, 0, 1);

    // One divine is 100 exalted or 20 chaos.
    private static PriceBook Book(params (string Name, decimal Divine)[] prices)
    {
        var book = new PriceBook("Test");
        book.AddExchange(new JsonObject
        {
            ["core"] = new JsonObject { ["primary"] = "divine", ["rates"] = new JsonObject { ["exalted"] = 100m, ["chaos"] = 20m } },
            ["items"] = new JsonArray([.. prices.Select((p, i) => (JsonNode)new JsonObject { ["id"] = $"i{i}", ["name"] = p.Name })]),
            ["lines"] = new JsonArray([.. prices.Select((p, i) => (JsonNode)new JsonObject { ["id"] = $"i{i}", ["primaryValue"] = p.Divine })]),
        }, "Currency");
        return book;
    }

    private static readonly PriceBook Prices = Book(("Orb", 2m), ("Shard", .5m), ("Scrap", .001m));

    private static StashSlot Slot(int index, string? name, int? count, bool covered = false, bool present = true, bool free = false, string? by = StashIdentifier.ByTable, double around = 60) =>
        new(index, name, new Box(index * 80, 300, 70, 70), present, present ? .8 : 0, free, by, null, covered, count, around);

    private static Label? Of(params StashSlot[] slots) => StashTotal.Of(slots, Tab, Prices, "chaos");

    [Fact]
    public void Every_count_times_its_price()
    {
        var label = Of(Slot(0, "Orb", 3), Slot(1, "Shard", 10));
        Assert.Equal(("11.00 div", "div"), (label!.Text, label.Unit));
        Assert.Equal(Texts.Get("OverlayTabTotal"), label.Arrow);
    }

    [Fact]
    public void Below_one_divine_in_the_users_unit()
    {
        Assert.Equal("10 chaos", Of(Slot(0, "Shard", 1))!.Text);
        Assert.Equal("50 ex", StashTotal.Of([Slot(0, "Shard", 1)], Tab, Prices, "ex")!.Text);
    }

    // At least one is there.
    [Fact]
    public void A_count_that_was_not_read_makes_it_at_least()
    {
        var label = Of(Slot(0, "Orb", 3), Slot(1, "Orb", null));
        Assert.Equal("8.00 div", label!.Text);
        Assert.Equal(Texts.Get("OverlayTabTotal") + " ≥", label.Arrow);
    }

    [Fact]
    public void An_item_that_is_not_named_yet_makes_it_at_least()
    {
        Assert.EndsWith("≥", Of(Slot(0, "Orb", 3), Slot(1, null, 5, free: true, by: StashIdentifier.Pending))!.Arrow);
        Assert.EndsWith("≥", Of(Slot(0, "Orb", 3), Slot(1, null, 5, covered: true, free: true, by: null))!.Arrow);
    }

    [Fact]
    public void An_item_without_a_price_adds_nothing()
    {
        var label = Of(Slot(0, "Orb", 3), Slot(1, "Unknown Thing", null), Slot(2, null, 4, by: "best .30"));
        Assert.Equal(("6.00 div", Texts.Get("OverlayTabTotal")), (label!.Text, label.Arrow));
    }

    [Fact]
    public void A_covered_item_counts_and_an_empty_slot_does_not() =>
        Assert.Equal("6.00 div", Of(Slot(0, "Orb", 3, covered: true), Slot(1, "Orb", 9, present: false))!.Text);

    [Fact]
    public void Nothing_to_say()
    {
        Assert.Null(Of());
        Assert.Null(Of(Slot(0, "Unknown Thing", 5)));
        Assert.Null(StashTotal.Of([Slot(0, "Orb", 3)], Tab, new PriceBook("Test"), "ex"));
        Assert.Null(StashTotal.Of([Slot(0, "Orb", 3)], Tab with { Mode = UiMode.Controller }, Prices, "ex"));
    }

    private static StashSlot Carried(StashSlot before, StashSlot now) => StashTotal.Carry([before], [now]).Single();

    [Fact]
    public void A_covered_slot_keeps_its_name_and_count()
    {
        var now = Carried(Slot(0, "Orb", 3, free: true, by: "best .90"), Slot(0, null, null, covered: true, free: true, by: null));
        Assert.Equal(("Orb", 3, true), (now.Name, now.Count, now.Covered));
    }

    // Under the body of a tooltip a filled slot looks like an empty one.
    [Fact]
    public void A_slot_that_vanished_under_something_is_still_there()
    {
        var now = Carried(Slot(0, "Orb", 3), Slot(0, "Orb", null, present: false, around: 10));
        Assert.Equal((true, true, 3), (now.Present, now.Covered, now.Count));
        Assert.False(Carried(Slot(0, "Orb", 3), Slot(0, "Orb", null, present: false)).Present);
    }

    [Fact]
    public void What_is_to_be_seen_counts_as_it_is()
    {
        Assert.Equal(7, Carried(Slot(0, "Orb", 3), Slot(0, "Orb", 7)).Count);
        Assert.Null(Carried(Slot(0, "Orb", 3), Slot(0, "Orb", null)).Count);
        Assert.Equal(3, Carried(Slot(0, "Orb", 3), Slot(0, "Orb", null, around: 10)).Count);
    }

    [Fact]
    public void An_empty_slot_stays_empty_under_a_tooltip() =>
        Assert.False(Carried(Slot(0, "Orb", null, present: false), Slot(0, "Orb", null, present: false, around: 10)).Present);

    [Fact]
    public void The_writing_of_a_tooltip_is_no_count() =>
        Assert.Equal(3, Carried(Slot(0, "Orb", 3), Slot(0, "Orb", 4111, covered: true, around: 10)).Count);

    // The tooltip stands for several looks.
    [Fact]
    public void A_tooltip_that_stays_and_goes()
    {
        var under = Slot(0, "Orb", null, present: false, around: 10);
        var second = Carried(Carried(Slot(0, "Orb", 3), under), under);
        Assert.Equal((true, 3), (second.Present, second.Count));
        Assert.False(Carried(second, Slot(0, "Orb", null, present: false)).Present);
        Assert.Equal(2, Carried(second, Slot(0, "Orb", 2)).Count);
    }

    [Fact]
    public void Nothing_known_before_changes_nothing()
    {
        StashSlot[] now = [Slot(0, "Orb", null, covered: true)];
        Assert.Equal(now, StashTotal.Carry([], now));
    }
}
