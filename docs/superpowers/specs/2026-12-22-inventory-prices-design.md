# Prices in the inventory

Status: approved in conversation on 2026-12-22 (what it shows, "price each", the inventory on its
own first). The measures and the limits below are the builder's call.

## Why

The overlay prices stash tabs, the Ritual window and Expedition lists, but nothing in the
inventory. On GeForce NOW the tools that price an item by `Ctrl+C` do not work, so what was just
picked up can only be checked by putting it in the stash.

## What

- The inventory opens: every currency, stackable and unique item that is recognised for certain
  gets its price at its lower edge. No key.
- The number is the price of **one**, as on the stash tabs, not of the stack.
- Rares, magic items, waystones, tablets and everything not recognised for certain get nothing: no
  price rather than a wrong one, and no `?` either. Below the price floor: `<`, as elsewhere.
- A price under an open tooltip is hidden.
- A waystone's or tablet's tooltip is priced as before, together with the inventory's prices.
- An own tickbox "Inventory" beside the other windows of the automatic scan, on by default. The
  show/hide key works as for every window.
- Works wherever the game shows the inventory: alone, at a vendor, beside a stash tab. A special
  stash tab and the inventory show their prices together (the second step, built the same day).

Not now: the controller layout, rares.

## Approaches

1. An own window beside the others, using the recognition of the Ritual window (picked): the grid
   has the same cell size, the pictures are built in, upstream files hardly change.
2. The recognition of free stash slots (poe.ninja's art): needs pictures that currently cannot be
   downloaded, and compares single cells only.
3. Reading tooltips by OCR: one item at a time, only while hovering.

## How an item is told

Measured on five inventories at 3440×1440 and 5120×2160, one of them dimmed at a vendor.

| Case | Rule | Measured |
|---|---|---|
| Any item | score at least .70 and .045 ahead of the next picture; below .80, ahead by .20 | right ones .71 and more; parts of gear taken for currency at most .66, lead at most .16 |
| Larger than one cell (uniques) | score at least .75, ahead by .20 | the one unique .93; a rare body armour taken for a unique .64 |
| Orbs drawn alike in three tiers (Exalted, Greater, Perfect …) | the white strokes at the lower right: none = plain, II = Greater, III = Perfect; anything else = no price | 28 of 28 on the currency tab, all in the inventories; longest stroke without a mark 4 px, with one 13 px |
| Other items that share one picture | no price | |

The panel always stands at the same place, so a look at that place (a few ms) replaces the search
over half the screen (125 ms), which would otherwise run at every scan. The tooltip of an item in
the inventory opens upwards and hides most of the panel, so two pieces from below the grid (the
coins, the arches) are looked for too: two new pictures in `data/ui`.

## How it is built

| File | Change |
|---|---|
| `Core/Windows/InventoryGameWindow.cs` (new) | the window: look, glance, follow, labels; holds a waystone's or tablet's tooltip as the stash window does |
| `Core/InventoryItems.cs` (new) | the table above: which name, or none; the tier mark |
| `Core/InventoryPlace.cs` (new) | the quick look for the panel, the grid from it |
| `Core/Windows/StashBesideInventory.cs` (new) | the stash window with the inventory as its content: to the engine one window; its quick looks take turns between the two sides |
| `Core/Windows/GameWindows.cs`, `Core/Settings.cs` | the window in the list (after the stash and the lists, before the tooltips), its switch |
| `Ui/Views/MainWindow.xaml`, `Core/Languages/Strings*.resx`, `README.md` | the tickbox, its text, the guide |

Every cell is remembered as it was read (`CellMemory`, from the Ritual window). Cells that changed
are read again at once; a cell that is darkened by a tooltip keeps its name and loses its label. Once
the picture stands still after a change, everything that is to be seen is read as at the first look:
an item of several cells that arrives in stages is otherwise read in pieces and never named (found
in play with two uniques). The window gives way when one of the windows before it in the list
appears.

Tests: `tests/Poe2Pricer.Tests/InventoryTests.cs`, on a real inventory with two uniques: items that
come, go, light up under the mouse or lie under a tooltip. Also checked with a throwaway program
outside the repository on more saved pictures: names and tiers against what is on them, tooltips over the grid, items moved, the
panel closed, another window opened, and the time a look takes.
