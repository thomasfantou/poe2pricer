# The full value of the open stash tab

Status: approved in conversation on 2026-12-22 (the open tab only, nothing saved, at the top of the
stash). The place, the reading of the counts and the limits below are the builder's call.

## Why

The stash tabs show the price of one of each item. What the tab is worth as a whole has to be
worked out by hand: every count times its price.

## What

- A special stash tab is open: a plate left of the "Stash" title says what everything in it is
  worth together, `Tab 12.31 div`.
- Counted is every item with a name and a poe.ninja price: its count times the price of one. An
  item without a price adds nothing. The price floor hides labels, it does not lower the total.
- Written in the user's price unit (exalted or chaos), from one divine on in divine, as every price.
- It follows the tab: another tab, another count, new prices.
- A stack under a tooltip keeps the count that was read before, as long as the tab stays open.
- A count that was never read for certain counts as one, and the total then starts with `≥`: at least
  this much. No wrong number instead of a missing one.
- Nothing is saved, and nothing is requested.

Not now: a total over all tabs, ordinary tabs, gear, the inventory, the controller layout.

## Approaches

1. The open tab only (picked by the user): nothing to save, never out of date.
2. The whole wealth: the counts of every tab kept in a file as the tabs are opened. A tab not opened
   is missing, one not opened lately is out of date. Can be added later on the same reading.
3. The stash from the game's website: needs the user's login.

## The counts

The game draws the count at the top left of a slot: white digits with a black outline, at a fixed
place, over the item's art. They are compared with pictures of the digits, cut from two saved
captures (the game streamed at 3440×1440, and at 2160 lines). The first digit always stands at the
same place; behind the last one nothing may come near a digit, or the number is not told. Nor may a
later digit stand off the line, or be fainter than the game's lettering.

Measured: all 38 counts on both captures. Beyond them 21,344 made-up numbers of one to four digits
over the 667 item pictures: none read wrong; not told 1 % of those lined up as the game does it on
the streamed capture, 3 % on the sharp one.

- Three items with dark art (Armourer's Scrap, Arcanist's Etcher, Artificer's Shard) passed for empty
  slots and had no price. A slot with a count is filled, so they have one now.
- Under a tooltip a filled slot looks empty, and the total would drop at every hover. The tab's ground
  around the slot tells: unchanged when an item is taken out, at most .70 of its brightness under a
  tooltip. A slot that vanished under one keeps its item and its count.

The overlay's own labels are not in the picture the program reads, so its coin icon does not hide
the fourth digit of a large stack.

Not seen yet: the other special tabs with their counts (only the Orbs tab was at hand), counts of four
digits in play, a real tooltip over the tab (the test draws one as dark as the game's).
