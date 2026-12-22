# Prices in the Inventory Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Currency, stackables and uniques in the inventory show the price of one, by themselves.

**Architecture:** One more `IGameWindow` in `GameWindows.Standard`, using the Ritual window's `Recognizer` on the inventory's 12×5 grid. Names come from a strict rule (`InventoryItems`), the place from a quick look (`InventoryPlace`). The window holds a waystone's or tablet's tooltip as `StashGameWindow` does.

**Tech Stack:** C# / .NET 10, OpenCvSharp, WPF.

**Spec:** `docs/superpowers/specs/2026-12-22-inventory-prices-design.md`

## Global Constraints

- No price rather than a wrong one; no `?` mark in the inventory.
- Price of one, not of the stack.
- New code in new files; upstream files get single lines only.
- Uncommitted work of another session is in the tree ("Only search if a group matches"): do not change it, do not commit. Commits only when the user asks.
- The user's overlay runs from `src/Poe2Pricer.App/bin/Release`: build with `--artifacts-path` outside the repository.
- No test project in the repository: tests are a console program outside it, run on saved pictures; it prints each check and exits 1 when one fails.

## Review Focus

- An item is swapped for one with the same picture and another tier in the same cell: the new price, not the old one (Task 3).
- A tooltip opens over priced items: their prices go, and come back when it closes (Task 3).
- The inventory opens with a tooltip already standing over it: nothing is misread; what was covered is read once it is free (Task 3).
- A special stash tab opens while the inventory is shown: the inventory gives way (Task 3).
- The "Stash" switch is off: waystone and tablet tooltips stay unpriced (Task 3).

### Task 1: Where the inventory is

**Files:** Create `src/Poe2Pricer.Core/InventoryPlace.cs`; modify `src/Poe2Pricer.Core/Pipeline.cs` (one property, created and disposed with the others).

**Interfaces:**
- Produces: `public sealed class InventoryPlace(string uiDirectory) : IDisposable`; `FavoursGrid? Locate(Mat bgr)` — the 12×5 grid (`Bounds` 842×351, `CellSize` 70.18, `Mode` KeyboardMouse) or null; `Box LookArea(FavoursGrid grid)` — the statues, figures and grid. `Pipeline.Place`.

- [x] Test: on every saved inventory picture the grid is within 2 px of `InventoryPanel.Locate` + (14, 693); on the loading, town and Ritual pictures null; median time under 15 ms.
- [x] Implement: the keyboard pieces of `Tuning.Inventory.Pieces`, each looked for only around right edge − 879, top 94 (± 24, ± 6); two that agree within 3 px and score at least `PieceFrom`. (Added while building: two pieces from below the grid, which an item's tooltip never covers.)
- [x] Run: all pass.

### Task 2: Which item it is

**Files:** Create `src/Poe2Pricer.Core/InventoryItems.cs`.

**Interfaces:**
- Produces: `public sealed class InventoryItems(Catalog catalog)`; `InventoryItem? Read(Mat bgr, ItemMatch item)`; `public sealed record InventoryItem(string Name, Box Bounds, int Column, int Row, int Columns, int Rows, int? Tier)`; `static int? TierMark(Mat bgr, Box cell)` — 1, 2, 3 or null when unclear.

- [x] Test: names on the labelled cells of the saved pictures (list in the test program); no name for the gear parts at .51–.66; `TierMark` right on the 14 tiered slots of the currency tab, twice; waystones and tablets give null.
- [x] Implement the table of the spec. Unclear mark: longest stroke of 6–9 px, or 1 or more than 3 strokes.
- [x] Run: all pass.

### Task 3: The window

**Files:** Create `src/Poe2Pricer.Core/Windows/InventoryGameWindow.cs`; modify `Windows/GameWindows.cs` (`AutoSwitch.Inventory`, `All`, `Standard`), `Settings.cs` (`AutoInventory` = true, `AutoAny`).

**Interfaces:**
- Consumes: `Pipeline.Place`, `InventoryItems.Read`, `InventoryItems.TierMark`, `CellMemory`, `TooltipGameWindow.LookAsync(hosted: true)`.
- Produces: `public sealed class InventoryGameWindow(Pipeline pipeline, IReadOnlyList<IGameWindow> before, TooltipGameWindow? tooltips) : IGameWindow`, profile name "Inventory".

- [x] Test, on pictures made from the saved ones: closed panel → `Glance.Gone`; item removed → its label goes; Exalted replaced by Greater Exalted → the new name; area darkened to a fifth → labels there go, back when bright; first look with a darkened area → read once free; a frame with a stash tab → `FollowAsync` null; unchanged frame → `Glance.Unchanged`.
- [x] Implement. Glance: panel, then cells that changed (look, colour, tier mark) are read again on the same picture and the labels drawn anew. Follow: gives way to a window of `before` that is ticked and there; reads cells never seen, once no popup lies on them; the tooltip.
- [x] Run: all pass; first look and glance times printed.

### Task 4: Switch, texts, guide

**Files:** Modify `src/Poe2Pricer.Ui/Views/MainWindow.xaml` (third row, second checkbox column), `src/Poe2Pricer.Core/Languages/Strings.resx`, `.de.resx`, `.ru.resx` (`SwitchInventory`, `InventoryStatus`), `README.md`.

- [x] Test: `poe2pricer --render-settings` shows the tickbox uncut; `--render` on a saved inventory picture draws the prices at the right items, looked at by eye against poe.ninja's names; `--render` on the currency tab, the Ritual board and a waystone tooltip as before the change.
- [x] Release build of the solution without warnings.
