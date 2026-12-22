# War Spoils Implementation Plan

> **For agentic workers:** the user asked for it to be built in the same session (inline). Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Prices on the uniques of the War Spoils window, beside the inventory's.

**Architecture:** An own `IGameWindow` with its own locator and item reader, put beside the inventory by `StashBesideInventory`. Every cell is remembered as it was read (`CellMemory`) to tell what a tooltip covers.

**Tech Stack:** C# / .NET 10, OpenCvSharp, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-22-war-spoils-design.md`

## Global Constraints

- Limits as in the inventory: score at least .75, lead at least .20. No price rather than a wrong one.
- Tests never use the network. No request to the trade site.
- Another session changes `InventoryGameWindow`, `StashGameWindow`, `Tuning` and others at the same time: do not touch those; own numbers stand in the own files.

## Review Focus

- A tooltip over some items: their labels go, and come back with it; the others stay.
- The window opens under a tooltip: what lay under it is read once it is free.
- An item is taken: its label goes, the others stay.
- War Spoils closes, the inventory stays open: its prices go on alone.
- Another screen (the inventory alone): the window is not found.

### Task 1: Find the window and read its uniques

**Files:** create `data/ui/spoils-plate-left.png`, `spoils-plate-right.png`, `spoils-close.png`, `src/Poe2Pricer.Core/SpoilsPlace.cs`, `src/Poe2Pricer.Core/SpoilsItems.cs`, `tests/Poe2Pricer.Tests/SpoilsTests.cs`, `tests/Poe2Pricer.Tests/pictures/war-spoils.png`; modify `Recognizer.cs`, `Pipeline.cs`.

**Interfaces:**
- `Candidate[] Recognizer.Compare(Mat bgr, Box place, int columns, int rows, Func<CatalogItem, bool> wanted, IReadOnlyList<(double X, double Y, double Radius)> hidden)`
- `FavoursGrid? SpoilsPlace.Locate(Mat bgr)`, `Box SpoilsPlace.LookArea(FavoursGrid grid)`, `SpoilsPlace.Columns` = `SpoilsPlace.Rows` = 12; `Pipeline.Spoils`
- `InventoryItem[] SpoilsItems.Read(Mat bgr, FavoursGrid grid, Func<int, bool> free)` (`free`: may this cell be read)

- [x] Tests: the grid is found at its place (±2 px) and not on `inventory-uniques.png`; the six uniques with name, column, row and size; with the cells of one covered, the other five.
- [x] They fail; implement; they pass.

### Task 2: The window, its labels and the inventory beside it

**Files:** create `src/Poe2Pricer.Core/Windows/SpoilsGameWindow.cs`; modify `CellMemory.cs`, `Windows/StashBesideInventory.cs`, `Windows/GameWindows.cs` (`AutoSwitch.Spoils`, last in `All`; `Standard`), `Settings.cs` (`AutoSpoils` = true, `AutoAny`).

- [x] Tests: every line of the review focus; both windows' prices together through `GameWindows.Standard`; nothing with the switch off.
- [x] They fail; implement; they pass.

### Task 3: Tickbox, texts, guide

**Files:** modify `MainWindow.xaml` (third row, second column), `Strings.resx`, `.de.resx`, `.ru.resx` (`SwitchSpoils`, `SpoilsStatus`), `README.md`.

- [x] `--render-settings` shows the tickbox, `--render` the prices on the screenshot.
- [x] All tests pass; commit without the other session's changes.
