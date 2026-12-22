# Stash Tab Total Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A plate left of the "Stash" title says what everything in the open special stash tab is worth together.

**Architecture:** A new reader (`StackDigits`) reads the count at the top left of a slot with pictures of the game's digits. A new static class (`StashTotal`) carries counts over what a tooltip hides, adds up, and makes the label. `StashGameWindow` calls both and hands the label over as a mark (`Picture.Marks`), so the labels of the slots stay as they are.

**Tech Stack:** C# / .NET 10, OpenCvSharp, xunit.

**Spec:** docs/superpowers/specs/2026-12-22-stash-tab-total-design.md

## Global Constraints

- New code in new files; the files another session is changing (`StashGameWindow.cs`, `Tuning.cs`, `Pipeline.cs`, `README.md`) get as few changed lines as possible.
- No request to any site; tests never use the network. Nothing is saved.
- Coordinates and measures in px at 1440 high, as everywhere in Core.
- Keyboard and mouse layout, standard UI Text Size. Elsewhere: no plate, or `≥`.
- Build and test outside the repository folder: `--artifacts-path <scratch>`, started from the scratch folder (global.json names an SDK that is not installed).

## Review Focus

- The mouse rests on an item and its tooltip hides filled slots: the total must not drop. (Task 2, 3)
- An item is taken out while its own tooltip is open: the total must go down. (Task 3)
- A digit is dropped over bright art ("17" as "1"): `≥`, never the smaller number as if certain. (Task 1)
- Another tab is opened: no count of the tab before is carried over. (Task 3)
- Prices are not loaded, or nothing in the tab has one: no plate instead of "0". (Task 2)

---

### Task 1: Read the count of a slot

**Files:**
- Create: `src/Poe2Pricer.Core/StackDigits.cs`, `data/ui/stack/0.png` … `9.png`
- Create: `tests/Poe2Pricer.Tests/pictures/stash-orbs.png`, `stash-orbs-sharp.png` (the stash alone, cut from two saved captures as the program scales them)
- Test: `tests/Poe2Pricer.Tests/StackDigitsTests.cs`

**Interfaces:**
- Produces: `sealed class StackDigits(string uiDirectory)`, `int? Read(Mat bgr, Box slot)`: the count, or null when it is not certain.

- [x] Cut the digits (white glyph, black outline, everything else masked out by alpha 0) from the capture of the streamed game with a throwaway program outside the repository.
- [x] Test `Every_count_of_the_tab_is_read`: all 38 filled slots of both pictures equal the counts read off by eye.
- [x] Test `A_digit_off_the_line_spoils_the_number`: the second digit of "47" moved off the line gives null, not 4.
- [x] Test `An_empty_slot_has_no_count`: null.
- [x] Run, see them fail; implement; run, see them pass.
- [x] Measure beyond the fixtures (throwaway): numbers of one to four digits put together from the other capture's digits on other item art; wanted: no wrong number.

### Task 2: Add up

**Files:**
- Create: `src/Poe2Pricer.Core/Market/StashTotal.cs`
- Modify: `src/Poe2Pricer.Core/StashTab.cs` (`StashSlot` gets `int? Count = null` and `double Around = 0`, the brightness of the ground around it)
- Test: `tests/Poe2Pricer.Tests/StashTotalTests.cs`

**Interfaces:**
- Consumes: `StashSlot`, `PriceBook.Find`, `Price.TextIn/UnitIn`, `Labels.TierOf`.
- Produces: `static StashSlot[] Carry(StashSlot[] before, StashSlot[] now)`; `static Label? Of(IEnumerable<StashSlot> slots, StashTabWindow tab, PriceBook prices, string unit)`.

- [x] Tests for `Of`: 3 × 2 div + 10 × 0.5 div gives "11.00 div", arrow "Tab"; an unread count counts as one and gives "Tab ≥"; an item without a price adds nothing; below one divine in the user's unit; null for a book without prices, for nothing priced, and for the controller layout.
- [x] Tests for `Carry`: a covered slot keeps count and name; a slot that vanished keeps everything when hidden and is empty when not; a visible slot takes the new count; `before` empty changes nothing.
- [x] Run, see them fail; implement; run, see them pass.

### Task 3: Show it with the tab

**Files:**
- Modify: `src/Poe2Pricer.Core/Windows/StashGameWindow.cs`, `README.md`
- Test: `tests/Poe2Pricer.Tests/StashTabTotalTests.cs`

**Interfaces:**
- Consumes: everything above. Counts are read in `LookAsync` and `FollowAsync`; `FollowAsync` carries from its own slots only when the tab is the same kind and layout.

- [x] Tests on the saved tab with every item at one divine: the total equals the sum of the counts; it stays the same with a tooltip-like dark plate over some slots; it goes down when a slot is emptied; another tab carries nothing over; beside the inventory the plate is still there.
- [x] Run, see them fail; implement; run, see them pass.
- [x] Render the real captures with the program's `--render` and look at the plate; measure the time the counts take.
- [x] One sentence in the README's "Special stash tabs" entry. Run all tests.
