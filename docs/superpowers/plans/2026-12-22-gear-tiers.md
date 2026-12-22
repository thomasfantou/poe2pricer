# Gear tiers: implementation plan

**Goal:** Alt held over magic or rare gear puts a gold S or a green A beside each mod worth it.

**Architecture:** A table of every mod with its roll ranges, made from the game's data and built in. A
parser that turns the lines of up to three text recognitions of one picture into rows, each with a mod
and a tier that is certain or not. A tooltip of its own (`GearTooltip.Open`) that the inventory and
stash windows hold like a waystone's.

**Tech stack:** C#/.NET 10, WPF, OpenCvSharp, Windows OCR, xunit; Python for the generator.

**Spec:** `docs/superpowers/specs/2026-12-22-gear-tiers-design.md`. Worked through in the session that
wrote it, on `main`, a commit per task.

## Global constraints

- No request to the trade site, no network in tests.
- Not certain means no mark. Tablets and waystones behave exactly as before.
- English client only; needs `Settings.HighlightTiers`, not `LiveTradePrice`.
- Check builds with `--artifacts-path` outside the repository (the overlay runs from `bin`).

## Review focus

- The same text twice on one item (plain and hybrid % physical): told apart by row, not by text.
- Key hints ("ALT Inspect") lying over the left of a row: the row still counts, their words do not.
- A row nobody could read between two read ones: `?`, not `✗`.
- Alt pressed, released and pressed again on the same item; another item under the mouse with Alt held.
- A digit misread in a mod without a range: no mark from one reading.

## Tasks

### 1. The table

- Create `tools/gear_mods.py` → `data/gear/mods.json`: `{game, classes: [{id, name, attack, bases, mods:
  [{kind, text, tiers: [{level, rolls: [[lo, hi], …]}]}]}], known: [text]}`. T1 first. `text` has `#` for each
  number, `\n` between the lines of a hybrid. `known`: every line any gear mod can have, dropped or not.
- Create `src/Poe2Pricer.Core/Gear/GearMods.cs`: `GearClass(Id, Name, Attack, Bases, Mods)`,
  `GearMod(Kind, Text, Tiers)`, `GearMods.Classes`, `GearMods.OfTitle(string title) -> (GearClass, string Base)?`
  (longest base name in the title), `GearMods.IsKnown(key)`.
- Tests `GearModsTests`: bow % physical T1 170-179, T2 155-169, T3 135-154; boots 35/30/25; the base in
  "Tyrannical Gemini Bow of the Vampire", "Siphoning Wand", none in "Waystone (Tier 15)"; within a class
  text and rolls name one tier only.

### 2. The list

- Create `data/gear/tiers.json` (spec, "The shipped list") and `src/Poe2Pricer.Core/Gear/GearTiers.cs`:
  `GearRule(Kind, Text, MagicS, MagicA, RareS, RareA)` (int?: from this tier or better),
  `GearClassTiers(Class, Rules)`, `GearRule.Mark(bool rare, int tier) -> ModTier?`,
  `GearTiers.Shipped(classId)`; `GearSettings { Tiers }.RulesOf(classId)`; `Settings.Gear`.
- Tests `GearTiersTests`: every rule names a mod of its class; the spec's table row by row; settings
  round trip, only differing classes kept.

### 3. Reading

- Create `src/Poe2Pricer.Core/Gear/GearReading.cs`: `GearReading.TypeLine(string) -> int? itemLevel` (null: Alt
  not held); `GearReading.Of(GearClass, IReadOnlyList<IReadOnlyList<OcrLine>> readings, Box tooltip, double popup)
  -> GearRow[]`; `GearRow(Box, GearMod?, int? Tier, string Value, bool Certain, bool Known)`.
- Certain: a range of the table with the value in it, once; without a range, two readings agree; two
  readings that contradict each other: not certain.
- Tests `GearReadingTests` with the lines the recognition gave for the user's boots and wand, plus written
  ones for each line of "Review focus"; and the two pictures themselves, cut to the tooltip.

### 4. In the game windows

- `IOpenTooltip : IOpenWindow { void Drop(); int Misses }` in `GameWindows.cs`; `TooltipGameWindow.Open` and the
  new `GearTooltip.Open` (`src/Poe2Pricer.Core/Windows/GearTooltip.cs`) implement it; inventory and stash
  hold that instead of `TooltipGameWindow.Open` and pass a tooltip's `Glance.Reread` on.
- `OccluderDetector.TooltipsOver` gives the style of the bar as well; gear only for "magic" and "rare".
- Glance: the look of the type line changed → `Reread`. Follow: type line by OCR; with Alt one to three
  readings. Labels: `Label.Stat` beside the rows, `✗` or `?` at the title when nothing is marked.
- Tests `GearTooltipTests`: marks, `✗`, `?`, nothing without Alt, corrupted magic, switch off, no request.

### 5. History

- `PriceHistory.Add(GearItem …)`: a line of its own kind, once per run, only with a mark.

### 6. The tab

- `GearViewModel`, `GearRowViewModel` (four choices), `Views/GearTiers.xaml`, tab "Gear", texts in en, de, ru.
- Tests `GearTabTests`: shown as shipped, changed and saved, reset, only differences stored.

### 7. Finish

- README; pictures of the marks and of the tab looked at; all tests; review by a fresh reader; the
  overlay rebuilt. Open until the user's screenshots are there: magic items, mods with two numbers, quality.

## Changed after the review

A fresh reader found 14 faults, all in the new gear code, all put right. What differs from the tasks above:

- Task 3: `GearReading.Of` also takes the middle of the tooltip, a look for writing in the colour of a mod
  (a last row nobody read) and the digit reader (a number left out). A line counts only when it was read
  whole. Rows are found by their distance from each other, so that stray text between them does no harm.
- Task 4: a magic item is marked only after all its readings; an item crafted on with Alt held is read
  again; a reading that was cut off is begun again; an item type line nobody could read is asked for again
  instead of being taken for "no Alt".
- Task 5: written when the item is read to the end or goes, so that the line has all its marks.
