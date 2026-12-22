# Only search if a group matches

Status: approved in conversation on 2026-12-22 (tablets; waystones added by the user the same
day, their rule for property minimums and several profiles is the builder's call).

## Why

The trade site allows only a few requests per ten seconds. Hovering a tablet or waystone with
nothing the profile asks for spends one search and one fetch on a price nobody needs, and the
answer misleads: with none of the profile's mods on it, the item is asked for as itself.

## What

- A tickbox "Only search if a group matches" at the top of the Mods section of the Tablets and
  Waystones tabs. Saved per profile (`onlyMatching`), off by default: nothing changes until it is
  ticked.
- Ticked, a tooltip is priced only when the item fits at least one group: every mod of an "and"
  group, any mod of an "or" group. A row's minimum value counts, less the tolerance. "not" groups
  neither count as a match nor prevent one.
- Waystones: reaching one of the profile's property minimums (item rarity, pack size, monster
  rarity, effectiveness, drop chance), less the tolerance, is a match too. Tier, revives and
  corrupted are not: nearly every waystone would match by them. With several profiles, only the
  profiles that want the waystone are chosen from; it is skipped when none does.
- A profile with nothing that could match (no "and" or "or" row, no property minimum) ignores the
  tickbox. An item without any profile is asked for as before.
- Skipped: no request, a grey `✗` where the price would stand, the reason in the status line.
  The tooltip is read again every second, so a mod the first reading missed still gets its price.
- `Alt+D` asks all the same. "Refresh price" and the search text do not change; there the groups
  still hold all together.

## Approaches

1. Tickbox per profile (picked): sits where the groups are, existing profiles keep working.
2. Always skip, no tickbox: changes how existing profiles behave.
3. One switch for the whole tab: has to decide about tablet kinds without a profile.

## How

| File | Change |
|---|---|
| `Core/Market/GroupMatch.cs` (new) | `bool? AnyMatches(groups, has)`: null when there is no "and"/"or" row to check |
| `Core/Tablets/TabletProfile.cs` | `OnlyMatching`, `Wants(reading, tolerance)` |
| `Core/Waystones/WaystoneProfile.cs` | the same; `Choose` passes over profiles that do not want the item |
| `Core/Windows/TooltipGameWindow.cs` | skipped: no question, mark `✗`, status text |
| `Ui/ViewModels/*`, `Ui/Views/MainWindow.xaml` | the tickbox in both tabs |
| `Core/Languages/Strings*.resx`, `README.md` | texts in three languages, the mark |

Tests: `tests/Poe2Pricer.Tests` (`dotnet test tests/Poe2Pricer.Tests`). `OnlyMatchingTests.cs`
holds the scenarios as text: the groups of a profile, the lines of an item, and whether the trade
site gets a request. The site is a stand-in that counts; nothing goes over the network.
