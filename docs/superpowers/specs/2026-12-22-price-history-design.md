# Price history

Status: approved by the user on 2026-12-22, built the same day. Follows `2026-12-22-mod-tiers-design.md`.

## Why

After a gaming session the user wants the searches looked through: a mod in S or A whose items keep
coming back cheap is in the wrong tier. `log.txt` cannot answer that. The two commits that brought
the tiers (7ea2377, 82f8da6) changed no log line, so no tier is ever written; a search is logged with
the number of its mods, not which; lines have a time but no date; and past 2 MB the log is put aside
at the start, with one older copy kept.

## What

- A file of its own, `%LOCALAPPDATA%\poe2pricer\history.jsonl`, one line of JSON per item priced.
- A line is written when the trade site has answered for a tablet or waystone, with a price or with
  no listing. Not when nothing was asked (no mod in a tier, the request limit, a refusal) or when
  the question was cancelled.
- In a line: date and time, league, tablet or waystone, kind or tier, name, uses left or corrupted,
  every mod read with its value and the tier it had at that moment (S, A or none), for a waystone the
  totals and which reached their minimum, the price in divine, the rate to exalted, the number of
  listings.
- `Alt+D` is written too and marked as such. It is the only way an item without any S or A gets a
  price, so a dear one there points to a mod that is missing from the tiers.
- The same item with the same values is written once per run, however often it is hovered; again
  only when it had no listing before and has a price now, or when a tier was changed.
- Items are asked for by themselves only with the live price on (`Settings.LiveTradePrice`, off by
  default). With it off, `Alt+D` alone fills the file.
- Past 10 MB the file is put aside at the start like the log (`LogFile.PutAside`), one older copy
  kept.

An item is searched for with all its S and A mods together, so the price belongs to the combination.
A review goes first by items with a single such mod.

## Not

- No report in the program: Claude reads the file when asked.
- No line for items marked `✗`: they have no price.
- Nothing is sent anywhere, no additional request, no seller names.
- Gear: later, in the same file, without a price (its marks ask for nothing).

## Approaches

| | For | Against |
|---|---|---|
| More detail in `log.txt` | fewest changes | no date, put aside at 2 MB, prose that has to be parsed |
| **A file of its own (chosen)** | dated, lasts for months, easy to add up | one more file |
| Keep the site's whole answers | everything is there | about 30 KB an item, seller names, still no tiers |

## How

| File | Change |
|---|---|
| `Core/Market/PriceHistory.cs` (new) | the line, writing it, once per item and run |
| `TooltipGameWindow` | writes it where the answer to a question arrives |
| `GameWindows.Standard`, `Program.cs` | hand over the folder; without one nothing is written (tests, `--render`) |
| `tests/Poe2Pricer.Tests/PriceHistoryTests.cs` (new) | with `FakeTradeSite`, in a temporary folder |

A file that cannot be written must not cost the price: the line is dropped and the log says so once.
