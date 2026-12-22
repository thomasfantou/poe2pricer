# New items from poe.ninja: design

Agreed with the user on 2026-12-22.

**Why.** The Ritual window and the inventory know an item by its picture, and only the pictures of
the catalogue shipped with the program (`data/catalog`, 2026-12-12). What the game adds later stays
without a price until somebody rebuilds the catalogue. On 2026-12-22 poe.ninja priced 20 items
the catalogue does not have.

**Goal.** An item poe.ninja prices is recognised and priced in the game without a new version and
without a restart.

**Not wanted.** A wrong name (no price is better), requests to the trade site or to any new server,
a catalogue that replaces the shipped one.

## Approaches

1. **In the program, with every load of prices** (chosen). poe.ninja's answer has the name, the
   price, the address of the picture and, for uniques, the size in cells.
2. `tools/catalog_update.py` on a schedule: every new item needs a new build, and it asks the trade
   site for its list of items.
3. Reading the name from the tooltip: a price only while the mouse is on the item.

## How it works

After each load of prices (`NinjaPrices.Loaded`) `NewItems` takes what is priced and not in the
catalogue, has the pictures fetched by the store of item pictures (`IconStore`: poe.ninja's and the
game's picture server only, each picture once, kept as PNG) and hands them to the recognition
(`Pipeline.Learn`). Nothing else is stored: before the prices are there, nothing is priced anyway,
and at the next start the pictures are on the disk.

- **Uniques**: art path and size in cells stand in the address
  (`/gen/image/<base64 of [25,14,{"f":"2DItems/…","w":2,"h":2}]>/…`). Left out, and named once in the log:
  without art path or size; with the picture of an ordinary item (`/Basetypes/`, or a larger item
  whose path does not say "Unique"), as every rare on that base would get its price. Today that
  is one: Caged Mammoth, drawn as plain Titan Mitts.
- **All others**: one cell. poe.ninja's files are 1.64 times the game's pictures, with the edge
  filled up to a multiple of four at the right and below (108 px hold 105); the filling is cut off,
  with it the scores fall from .92 to .62. Art larger than a cell can be an item of one cell or of
  several (Origin Core one, Breachlord Sac four), so both sizes are compared.
- **One picture for two items**: the file name is the game's art name (all 647 that can be
  compared). A new item with the art of a known one gets that one's `Image`, so that both count as
  one picture and neither gets a price, as before for Elysium and Requiem. Omens drawn alike in
  different colours join their shape group (`OmenGroups`) by the same name.
- **An open inventory** is read again at its next follow (a second at most). An open Ritual window
  shows them when it is opened anew or a cell changes.

## Parts

| File | What |
|---|---|
| `Core/Market/NewItems.cs` (new) | what is new, what is left out, trimming, handing over |
| `Core/Recognizer.cs` | `Add`: more items while running; looks running meanwhile keep the old list |
| `Core/Pipeline.cs` | `Learn`: recognition, omen groups and rarity corners together |
| `Core/InventoryItems.cs`, `Core/Windows/InventoryGameWindow.cs` | take the grown catalogue, read again |
| `Core/Market/PriceBook.cs`, `PriceSource.cs` | addresses of the uniques' pictures; `Loaded` |
| `App/Program.cs` | connects the two; `--render` does the same |

## Checks

`tests/Poe2Pricer.Tests/NewItemsTests.cs`, without the network, on the inventory with two uniques and
a catalogue that lacks them. By hand: today's 19 items added to the real catalogue, all saved
inventories told as before.
