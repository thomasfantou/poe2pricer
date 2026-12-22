# Gear tiers

Status: approved and built on 2026-12-22; still to be checked in the game (see "Constraints": three
screenshots). Follows
`2026-12-22-mod-tiers-design.md` (S and A on tablets and waystones) and
`2026-12-22-price-history-design.md`.

## Why

A single mod can make a piece of gear worth a lot to a crafter: T1 or T2 increased Physical Damage on
a magic bow, T1 on a rare one. The user wants to see that at once, without a trip to the trade site:
"every time any object has a stat from the S tier, it is definitely something to highlight in gold".

## Goals

- Alt held over a magic or rare piece of gear: a gold border with an S or a green one with an A is
  around each mod worth it, as on tablets.
- What counts depends on the item type, the mod, its tier in the game (T1 is best) and on whether the
  item is magic or rare.
- A list comes with the program. The player can change all of it in the window.

## Not goals

- No price for gear and no request to the trade site, ever, from this feature.
- No judging of combinations ("good life and two resistances") and none for the player's own build.
- No jewels, flasks, charms, belts, rings, shields or foci in the shipped list. Belts, rings, shields
  and foci can be filled in by the player; the first three kinds are not covered at all.
- Not for unique, normal or unidentified items, and not for loot lying on the ground (the inventory
  must be open, as for tablets).
- English game client only.

## What would make it a failure

- Marks on so many items that nobody looks any more.
- A wrong mark because something was misread. Not sure means no mark.
- Hovering gear without Alt getting slower than today, or tablet and waystone prices changing.

## What the player sees

```
        TYRANNICAL GEMINI BOW OF THE VAMPIRE        <- title bar; ✗ or ? at its right end
                 BOW: ITEM LEVEL 80
PREFIX
   S [ 162(155-169)% INCREASED PHYSICAL DAMAGE ]  T2
SUFFIX
        LEECHES 9.85(9-9.9)% OF PHYSICAL ...      T1
```

- Without Alt: nothing, as today.
- With Alt: the marks, drawn like those on tablets (`Label.Stat`, `LabelLayer.DrawStat`).
- No mark on the item: a grey `✗` at the right end of the title bar, so that "read, nothing in it" and
  "still reading" look different. It is the sign tablets have, but there only with the live price on;
  for gear always while Alt is held.
- `?` instead of `✗` if after all readings a line may hide something: a mod on the list whose tier is
  not certain, or a line that is no known mod at all. A known mod that is not on the list never makes
  a `?`, whatever its range: a crafted mod must not put one on half the player's items.
- Alt released: all of it goes.
- The switch "highlight tiers" in the settings (`Settings.HighlightTiers`, on by default) covers gear
  too. The live price setting has no influence. The "Stash" switch of the automatic scan has to be on,
  as for tablets.

In the window a tab "Gear", built like the Tablets tab: the item type on top, below it every mod that
type can roll, each with four choices. "S from T2" means T2 or better.

```
Item type [ Bow            v ]                       [ Reset ] [ Clear ]
                                        Magic             Rare
                                      S from  A from    S from  A from
#% increased Physical Damage          [T2 v]  [T3 v]    [T1 v]  [ - v]    T1 170-179, T2 155-169, T3 135-154 ...
Adds # to # Physical Damage           [T2 v]  [T3 v]    [T1 v]  [ - v]    T1 26-39 to 44-66 ...
#% increased Attack Speed             [ - v]  [ - v]    [ - v]  [ - v]    T1 17-19 ...
```

## The shipped list

The pattern, decided with the user: **magic T1 and T2 are S, T3 is A; rare T1 is S, the rest nothing.**
It comes from asking prices of bows with % physical on 2026-12-22 (uncorrupted, instant buyout, 20
offers each; 1 divine = 299 exalted):

| | cheapest 10 | 41st to 50th |
|---|---|---|
| magic T2 | 4 to 5 div | 7 div |
| magic T3 | 97 to 183 ex | about 1 div |
| rare T1 | 11 to 299 ex | 3 div |
| rare T2 | 1 to 5 ex | 5 ex |

One mod on one item type: for the other mods the pattern is assumed.

| Item type | Mod | Marks |
|---|---|---|
| Every attack weapon, one- and two-handed, bows, crossbows, traps | #% increased Physical Damage | pattern |
| | Adds # to # Physical Damage | pattern |
| | + to Level of all Melee, Projectile or Trap Skills, whichever it rolls | pattern |
| | the hybrid of % Physical Damage and Accuracy | A: magic T1 and T2, rare T1 |
| Spears | + to Accuracy Rating | pattern |
| Bows | chance to fire an additional Projectile | pattern |
| Wands, staves | #% more Spell Damage | pattern |
| | + to Level of all Spell, Fire, Cold, Lightning, Chaos or Physical Spell Skills | pattern; on wands T3 of "all Spell Skills" (+1) nothing |
| Sceptres | #% increased Spirit; Allies in your Presence deal #% increased Damage; + to Level of all Minion Skills | pattern |
| Boots | #% increased Movement Speed | pattern |
| Amulets | + to Spirit | pattern |
| | + to Level of all Melee, Projectile, Spell, Minion or Trap Skills | pattern, but T3 (+1) nothing |
| Body armour | + to Spirit | A: magic T1 and T2, rare T1 |
| Gloves | + to Level of all Melee Skills; #% increased Attack Speed | A: T1 |
| Helmets | + to Level of all Minion Skills | A: T1 |
| Quivers | chance to fire an additional Projectile | A: T1 |

Where it comes from: NeverSink's PoE2 filter 1.0.1a (MIT), its seven rules "Identified mods:
recombinator mods", which name T1 only. Its names for the skill levels on wands, staves and sceptres
are from before 1.0 and match nothing today; the mods still exist under other names, so the list goes
by the mod, not by its name. Not in NeverSink, therefore at most A: the last four rows and the hybrid
(the hybrid is the user's wish). Not in NeverSink but S all the same: one-handed weapons and flat
physical outside spears, and the other skill levels on amulets, because they are the same mods as
those it lists.

Corrupted items: a magic one gets no mark, it cannot be crafted on; a rare one is marked as usual, it
can be worth much as it is (the boots on the user's screenshot: T1 movement speed, 7 div asked).

## How a tier is known

**By the roll range, not by the label.** With Alt held the game writes the range after the value,
"89(74-89)%". Measured with the program's own text recognition on two of the user's screenshots
(3440x1440 stream):

- The labels "T1" at the right edge are read almost never, also when their column is read by itself at
  2 to 5 times the size: nothing at all.
- The mod lines with their ranges are read without a fault on the newer screenshot (18.11.2026).
- In the game's mod table (repoe-fork.github.io/poe2, game version 1.0.0.5.3) the text of a mod and its
  range name exactly one tier within an item type: all 5,185 tiers of 31 types, no exception. A mod
  that does not roll ("35% increased Movement Speed") is told by its value.
- Looked up there, all 10 lines of the two screenshots that exist in 1.0 give the tier the game shows.
- For the mods on the list one line of a hybrid is enough to tell it from the plain mod.

**When a tier is certain.** With a range: the range is one the table has for that mod and the value lies
within it; one reading is enough, the numbers vouch for each other. Without one ("35% increased Movement
Speed", "+3 to Level of all Projectile Skills"): two readings agree on the number, since a misread digit
would be another tier and nothing would show it. And only a line that was read whole counts, see "Found
while building". A mark comes only when the tier is certain,
and goes if a later reading contradicts it. (`ModRows.Merged` keeps the first value for good; gear needs
its own rule.)

A range the table does not have (crafted mods, a mod changed by a patch) gives no mark. The table holds
the texts of all mods gear can carry, also those that no longer drop, so that such a line is known as a
mod.

What else the screenshots show, and the builder has to respect:

- The line below the title says "BOOTS: ITEM LEVEL 84" with Alt and "BOOTS" without. That is how to
  tell that Alt is held; the keyboard need not be watched.
- **Reading that line alone tells whether Alt is held and costs about 10 ms** (7 to 16 ms on five
  screenshots; the first reading of a run 80 ms). Today a tooltip that is no waystone's or tablet's is
  put aside by the look of its title (`TooltipGameWindow.Rejected`); gear needs this look at the type
  line at every scan instead, and the full reading only once Alt is held.
- The title bar stays at the same place when Alt goes down. The mean colour `Rejected` compares does not
  stay exactly equal on a video stream (27.86 and 27.51 for the same boots), so on GeForce NOW it
  probably recognises little. Worth a measurement before "not slower than today" is claimed.
- The right end of the title bar is not always found over the open inventory: the wand's box came out
  797 px wide without Alt and 1587 px with it. The text is centred, so the middle of the title gives the
  width.
- The item type comes from the base name in the title ("Siphoning Wand"), which the mod table's source
  lists with its type; for a magic item the base name stands inside the title.
- Mods begin at the mark "PREFIX" or "SUFFIX"; what stands above is implicit. A hybrid is two lines.
- Magic or rare: `OccluderDetector` knows the style of the title bar it found, `TooltipsOver` drops it.
- An older screenshot (3.6.2026) has keywords underlined with dots, and there the recognition loses
  the underlined words. The newer one has plain lines. If dots are still possible, those lines stay
  unread and the item shows `?`.
- One reading takes 0.15 to 0.65 s. Tablets show nothing before all three are done; a rare item shows
  each mark as soon as its tier is certain, a magic one only after all three: "Corrupted" takes its
  marks away, and a single reading may lose that word.
- Not known: what an amulet or ring with catalyst quality shows, and whether quality changes the printed
  range. Until a screenshot tells, such a line is uncertain like any other whose range is not in the
  table.

**Found while building**

- The recognition leaves words out, some of them in every reading: without "Cold", "+3 to Level of all
  Cold Spell Skills" is another mod. The tooltip's text is centred, so a line that is off the middle or
  has a wide gap is not whole and does not count.
- What it leaves out most is a number with its range at the start of a line ("175(170-179)%"). That is
  read by the pictures of the game's digits the program has for other windows (`NumberGlyphs`). Seen on
  lines put together from the game's own digits, not yet on a real item.
- An orb used on an item with Alt held changes the mods and not the title. The lines are compared once
  a second and read again when they changed.
- "Requires: Level 64" can stand right below the item type and is close to "Item Level": one misread
  letter is allowed there, not more.

## Approaches

| | For | Against |
|---|---|---|
| **Own list, tier from the roll range (chosen)** | every item type, our cutoffs for magic and rare, editable | the mod table has to be made anew after a patch that changes mods |
| NeverSink's rules loaded at every start | updates itself | in the year to December 2026 these rules changed once, they name T1 only, nothing for most armour, and outdated names |
| Reading the label "T1" | no table needed | cannot be read reliably, see above |

The user first asked for the sync with NeverSink and chose the own list after seeing how rarely it
changes.

## Data

- `data/gear/mods.json`, built into the program: per item type its base names and every prefix and
  suffix that can roll there with the values of each tier. Made by `tools/gear_mods.py` from the mod
  table above; the file names the game version.
- `data/gear/tiers.json`, built in: the shipped list.
- What the player changes goes to `settings.json` under `gear`, only where it differs, so that a better
  shipped list reaches everyone who changed nothing.
- History (`history.jsonl`): one line for every item with a mark, once per run, written when it is read
  to the end or when the mouse leaves it before that: item "gear", type, base, name, magic or rare, item
  level, each mod with its values as printed ("26 to 44", "9.85"), its tier in the game and its mark. No
  price. A record of its own: `PricedItem` has whole numbers and no place for the rest.
- A mod line whose range the table does not have is said in the log, so that a patch gets noticed.

## Constraints

- Tests never use the network. The user's screenshots serve as test pictures, cut to the tooltip:
  `C:\Users\Koko\Videos\Captures\Path of Exile 2 on GeForce NOW …`, boots `03_06_2026 19_05_57` without
  and `19_06_11` with Alt, wand `18_11_2026 16_42_04` without and `16_42_05` with Alt.
- **Before the reading is called done: three new screenshots from the user with Alt held**, a magic
  weapon with % physical, a rare weapon with flat physical or the hybrid, and an amulet, with quality if
  there is one. Both items at hand are from before 1.0 and neither shows a magic item or a mod with two
  numbers. The table, the list, the tab and the rules can be built before they arrive.
- Tablets and waystones behave exactly as before.
- The user's overlay runs from the normal build folder: check builds go elsewhere.

## Left to the builder

Names and layout of the classes, how a held Alt is noticed cheaply, how the drop-downs look, how
differences are stored, the wording in the three languages of the window.
