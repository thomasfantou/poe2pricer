# Prices in the War Spoils window

Status: approved in conversation on 2026-12-22 (what it shows, uniques only, the normal price, its own
tickbox). Measures and limits are the builder's call.

## Why

The league mechanic of Conquerors of Wraeclast ends in a window "War Spoils" with some unique items,
of which one may be taken ("Take 1 item"). The prices tell which.

## What

- The window opens: every unique in it that is recognised for certain gets its price at its lower
  edge, no key. The inventory beside it keeps its own prices.
- Not recognised for certain, or without a market price: no label. Under a tooltip: hidden.
- An own tickbox "War Spoils" beside the other windows of the automatic scan, on by default.
- Only uniques are looked for: the window holds nothing else (the user, 2026-12-22).

Not now:

- **Runemastered and Runeforged uniques.** They share name and picture with the plain one and can
  cost a hundred times as much (Briarpatch 0.0025 div, Runemastered 0.68). The price shown is the
  plain one's, as everywhere (`PriceBook.AddUniques`). Whether War Spoils can hold them is not known;
  the user looks at the base named in some tooltips. If one turns up, this has to change.
- The controller layout.
- A waystone's or tablet's tooltip in the inventory gets no price while War Spoils is open.

## Approaches

1. An own window that uses the recognition of the inventory, with the inventory beside it as with a
   special stash tab (picked).
2. The inventory window for both grids: one class, but its rules for items that come and go all the
   time are not needed here, and it is being changed for the gear marks at the same time.
3. Reading tooltips: one item at a time, so nothing to compare.

## How an item is told

Measured on the one screenshot there is (5120×2160 brought to 1440 px high, six uniques).

| | Score | Lead over the next picture |
|---|---|---|
| Four uniques without a socket | .85–.90 | .32 and more |
| Two with an empty socket, as they are | .65, .70 | .42 and more |
| The same two, nothing compared under the socket | .89, .84 | .64 and more |
| Best of all wrong places | .86 | .08 (over all of them from .75 on: .17 at most) |

So the inventory's limit for uniques (score .75, lead .20) holds here too and nothing is loosened;
instead each place is compared as if it had no, one or two sockets, and the best of the three
counts. Sockets are discs of .42 cells: one in the middle of the item, two side by side (one above
the other on an item one cell wide), as the game draws them on worn gear. Items of one cell have none.

The grid has 12 × 12 cells, more than the recognition of the Ritual window can take (12 × 10), and its
search for the best partition ends at 128 cells. Here the best place wins, then the best of those that
do not overlap it: with the limits above no wrong place comes through.

The window is found by three pieces of its frame, the ends of the title plate and the close button; two
have to agree. No lettering, so the game's language does not matter.

## How it is built

| File | Change |
|---|---|
| `Core/SpoilsPlace.cs` (new) | the window by its frame, the grid from it |
| `Core/SpoilsItems.cs` (new) | the table above: which uniques lie where |
| `Core/Windows/SpoilsGameWindow.cs` (new) | the window: look, glance, follow, labels |
| `Core/Recognizer.cs` | `Compare`: one place against the pictures, without what a socket hides |
| `Core/CellMemory.cs` | as many rows as the grid has, instead of ten |
| `Core/Windows/StashBesideInventory.cs` | takes any window beside the inventory |
| `Core/Windows/GameWindows.cs`, `Core/Settings.cs`, `Core/Pipeline.cs` | the window in the list, its switch |
| `Ui/Views/MainWindow.xaml`, `Core/Languages/Strings*.resx`, `README.md` | the tickbox, its text, the guide |

Tests: `tests/Poe2Pricer.Tests/SpoilsTests.cs`, on the real screenshot.
