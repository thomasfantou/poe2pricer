# Mod tiers

Status: asked for by the user on 2026-12-22, built the same day. Follows
`2026-12-22-only-search-matching-design.md`.

## Why

The trade site allows about six searches a minute over any longer time. Most mods add nothing to
an item's price, and a profile for each of eight kinds of tablet is work. A rating of the mods
does both: it says which items are worth a request, and what to ask for.

## What

- A section "Mod tiers" in the Tablets tab (per kind) and the Waystones tab (for every profile):
  each mod in S, in A or in neither.
- At a tooltip: an item with at least one mod in a tier is searched for with those it has (its own
  values less the tolerance), and nothing else of it; a tablet also with its uses left, a waystone
  with its tier and whether it is corrupted. An item with none shows `✗` and costs no request.
  S and A count alike there; the difference is for the reader.
- Each letter can have a value it counts from ("≥"; empty: any roll), and a mod can be in both, e.g.
  S from 3 and A from 1: the best one reached is its tier. Below both it is as if it were in none: no
  mark, no request. A number that was not read counts as reaching the lowest. The value decides only
  whether the mod counts; what is asked for stays the item's own value less the tolerance. The
  totals of a waystone keep their minimums. "an additional …" is read as 1.
- At the lines of the tooltip: a border in the colour of the tier with the letter before it (first a
  bar at the left; the user asked for the border on 2026-12-22), for a waystone's total that reaches
  its minimum the border alone (`Settings.HighlightTiers`, on by default). The
  places come from the text recognition that reads the tooltip anyway
  (`TooltipGameWindow.PlacesOf`), so no request and no live price is needed. The tooltip's text is
  centred: a line whose leading number was not read begins as far left of the middle as it reaches
  to the right.
- Most rolls make little difference: on 220 rolls of dear tablets high ones were no more frequent
  than low ones. So the shipped tiers have one value only, where the market shows it (Breach, below).
- Where no mod is in a tier, the profile's groups decide as before. The search text and "Refresh
  price" always come from the groups. `Alt+D` asks for the whole item.
- A waystone counts by its totals: each of its mods adds a fixed bonus to one of item rarity, pack
  size, monster rarity, monster effectiveness, and to the drop chance (all of 110 waystones on the
  trade site added up). So the Waystones tab has a minimum for each total, reached as it stands (no
  tolerance); one reached is enough, and only those reached are searched for. Mods can be put in a
  tier beside them; none is by default.
- The program ships tiers and minimums (`data/tiers/defaults.json`). What the
  player changes is kept in `settings.json` (`tablets.tiers`, `waystones.tiers`,
  `waystones.minimums`), only where it
  differs, so that better defaults reach everyone who changed nothing.
- The defaults come from guides first and prices second: the best mods (extra Ritual rerolls) sell
  so far above 1 divine that a sample of tablets around that price never shows them. Asked for of
  the offers saved on 2026-12-22, at 1 divine or more (Delirium 2.5) and of the 30 cheapest:

  | Kind | dear | cheap |
  |---|---|---|
  | Abyss | 36 of 40 | 5 of 30 |
  | Delirium | 39 of 40 | 2 of 30 |
  | Expedition | 24 of 40 | 1 of 30 |
  | Irradiated | 35 of 40 | 4 of 30 |
  | Ritual | 31 of 40 | 0 of 30 |
  | Breach | 27 of 40 | 0 of 30 |
  | Overseer | 30 of 40 | 3 of 30 |
  | Temple | 5 of 40 | 0 of 30 |
  | Waystones, tier 15 | 33 of 40 | 0 of 30 |

  The minimums were chosen on the same offers, so somewhat worse is to be expected.
- What tells S from A best is the cheapest price of a tablet with the mod, beside the cheapest of its
  kind (11 ex for these three, 2026-12-22): S sells by itself, A is only frequent on dear ones.

  | Kind | Mod | cheapest ten, ex |
  |---|---|---|
  | Temple | additional Crystal | 205 to 238 |
  | Temple | additional random Modifier | 54 |
  | Overseer | additional Rogue Exile | 108 to 151 |
  | Overseer | additional random Modifier | 86 to 108 |
  | Overseer | additional Azmeri Spirits | 11, 22, 22, 22, then 108 to 130 |
  | Overseer | Quantity of Items dropped by Map Bosses; Effectiveness | 11 |
  | Breach | 2 additional Rare Monsters when Stabilised | 54 to 76 |
  | Breach | the same with any roll; Hiveblood; Wombgifts | 11 |

  A mod that counts something can be worth little at 1 and a lot at 2, so the Breach one is S from 2
  and A at 1: at 1 it starts at the price of any Breach Tablet, as Hiveblood and Wombgifts do, but
  4 of the 40 dear tablets had it and none of the 30 cheap ones (Hiveblood 12, Wombgifts 10, also
  none). The other kinds were not measured this way.
- The program sends at most 25 requests at once and then 1.5 a minute, searches and fetches
  together, and none while the site refuses one of either kind. The first limit, 25 in five
  minutes, was too loose: the site refused the 38th request within six and a half minutes. Its three
  refusals of 2026-12-22 fit some 27 at once and 1.7 more a minute, whatever it states for each kind.

## How

| File | Change |
|---|---|
| `Core/Market/ModTiers.cs` (new) | the tiers and the shipped ones |
| `Core/Market/RequestBudget.cs` (new), `TradeClient` | the limit on all requests together |
| `TabletSettings.For`, `WaystoneSettings.TierProfile` | what an item is asked for with by its tiers |
| `Ui/ViewModels/TierListViewModel.cs`, `Ui/Views/TierList.xaml` (new) | the section, used by both tabs |
| `tests/Poe2Pricer.Tests/ModTierTests.cs`, `ModTierTabTests.cs` (new) | scenarios as text; the tabs and the file |
| `TooltipGameWindow`, `Label.Stat`, `LabelLayer.DrawStat` | the marks beside the lines |
| `tests/Poe2Pricer.Tests/HighlightTests.cs` (new) | the marks, with lines and places as the text recognition gives them |
| `tests/Poe2Pricer.Tests/TradeLimitTests.cs` (new) | the limit on all requests, with a clock that jumps |
