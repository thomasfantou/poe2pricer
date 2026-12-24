# French: the program window and the game

## Intent

The user asked for French support, for both the program window and the game client. One switch does
both: "if the language on app is set to french, then it tries to read french from the game too".

There will be no French screenshots. The user plays through GeForce NOW and cannot take them, and
said: "we can try without testing, based on how the other language pack were done". So French is
built from published texts of the game and by the German pattern, and is **not seen live** until
somebody plays with it.

## Goals

- French in the language list of the program window, with every text translated.
- With French chosen, the program reads in French what it reads in German today: remnant list, item
  and omen tooltips, waystone and tablet tooltips with their prices and S/A marks, island rumours.
  The stash search text is written in French.
- Gear marks (hold `Alt`) in French. They are English only today, German included.
- The help guide in French.

## Non-goals

- German gear marks, or a separate setting for the game's language.
- French text recognition of Windows. The English one stays, as for German.
- French names in logs and diagnostics, or in the community's rumour ratings.
- French pictures of the program window in the guide. French shows the English ones.

## Must not happen

- English, German or Russian behave differently than before.
- A wrong price, mark or rumour rating because of a French misreading. What is not read for certain
  stays without one, as today.
- The README claims that French was checked in the game.

## Settled while building (a reviewer's questions)

- **French first, English too.** With the window in French every text is compared with its French and
  its English wording, German left out. So a French window with an English game keeps working, but for
  the stash search text, which is French. Without French in the window nothing French is compared, and
  no accents are taken off, so English and German read as before.
- **Titles with `Alt` held.** The program notes that waystone and tablet titles are English in every
  client while `Alt` is held. Gear titles are taken in both languages, so it does not matter whether
  the same holds for gear.
- **The end of a waystone tooltip** is no guess any more: any line that names the "Dispositif
  cartographique" ends it.
- **Gear's list of known lines** is French too: an ordinary item would show `?` instead of `✗`.
- **Joining**: our data files hold no mod ids. The script finds the English line in RePoE's mods and
  takes the French of the same mod; of several, that of the mod with the same stat, then the
  commonest. Three lines come from RePoE's stat texts and are written in the script.
- **250 characters** are not guaranteed in any language; the window says when a text is too long.
- **`œ` as `oe`** in `WaystoneMods.KeyOf` for all languages: no English or German text has the letter.

## Constraints

- No request to pathofexile.com. The trade ids are in the data files already.
- Tests never use the network.
- The current branch, no worktree. Other sessions work in this folder: check `git status` first.

## Approaches

1. **French in files of its own**, keyed by the English text. Easier to merge new versions of the
   original program, but a second way of doing the same thing beside German.
2. **The German way**: `fr` beside `de` in the shared data files, a French case beside each German
   one. Proven, but it touches files that the original program also changes.

Taken: 2. The user said to go by how the other language packs were done. A generator script (below)
adds the French texts, so after a merge conflict in a data file: take the original's file and run
the script again.

## Which language the game is read in

`GameConfig` decides it today from the game's settings file on this PC. With GeForce NOW that file
is not the streamed game's: the one here is from February 2026 and names no language, so the program
always assumes English.

New rule, in one place (`GameConfig.Language` and `FoundAndClientLanguage`):

- Window in French: the game is read in French, whatever the file says.
- Any other window language: as before, from the file. A file that says `fr` now counts as French.

It takes effect at once when the language is switched, for the search text in the Waystones and
Tablets tabs too. The warning "game language not read" does not appear for French.

Consequence: a French window with an English game gets a French stash search text, which finds nothing
there.

## Where the French texts come from

| Texts | Source |
|---|---|
| item names (`data/names/fr.json`) | RePoE, `French/base_items`, `French/uniques`, joined by id |
| waystone, tablet and gear mods | RePoE, `French/mods`, joined by mod id |
| runes: names and effects | RePoE, `French/mods` (`ExpeditionMonsterModRune…`) |
| islands | RePoE, `French/world_areas` |
| the 20 rumours | poe2db.tw/fr/Waystones ("Rumeurs de l'île: …") |
| tooltip labels | Exiled Exchange 2 (MIT), `renderer/public/data/fr/client_strings.js` |

Checked on 2026-12-24: 1,302 of the 1,323 catalogue names have a French one, all 34 waystone stats
and all 8 kinds of tablet are there, and all 20 rumours. Of 2,684 gear mods, 2,681 have the same
numbers in the same order as in English; the other three are not to be relied on. A name without
French keeps its English one.

Labels: `Niveau des monstres`, `Résurrections disponibles`, `Rareté des objets`, `Taille des
Groupes`, `Rareté des Monstres`, `Efficacité des Monstres`, `Chances de trouver des Pierres de
téléportation`, `Corrompu`, `Non identifié`, `Reflété`, `Sanctifié`, `Objet fissuré`, `Niveau de
l'objet`, `Préfixe`, `Suffixe`, `Pierre de téléportation (Palier #)`, `# utilisations restantes`
(`1 utilisation restante`), `À utiliser dans votre Dispositif cartographique …`.

**Not found, so guessed and marked as a guess in the code:** the remnant list's "unique belt" and
"random currency" rows. If the guess is wrong, such a row shows `?`.

New script `tools/french_texts.py`: downloads the sources (or takes a folder with them), writes
`data/names/fr.json` and `data/gear/fr.json`, and adds `fr` to the waystone, tablet and rune files. It
names every text without French and changes nothing else in the files.

## The program window

- `Strings.fr.resx` with all 328 texts, placeholders kept. `fr` in `Texts.Languages`, a French flag
  in `MainWindow.xaml`.
- French counts 0 and 1 as singular ("0 objet", "1 objet", "2 objets"). `CountForm` gets that rule.
- Longer French words must not be cut off: the window is drawn in French with `--render-settings`
  and looked at.

## Reading the game

Every place with a German case gets a French one: `GameLanguage`, `WaystoneMods`, `WaystoneTooltip`,
`SearchRegex`, `TabletMods`, `TabletSearch`, `TabletTooltip`, `TooltipGameWindow`, `Labels`,
`RumourTexts`, `RumourLineArt`, `Program`, `ProfileTabViewModel`, `TabletsViewModel`.

What differs from German:

- **Accents.** French has far more. The comparisons in `PriceBook`, `TitleReader` and `GearMods` get
  the folding `WaystoneMods.KeyOf` has: accents off, and `œ` as `oe`, only with the window in French.
- **Tablet titles.** "Tablette de Brèche", "Tablette d'Abysse", "Tablette du Superviseur",
  "Tablette irradiée": the kind stands after the word, with or without de/du/d'.
- **Gear titles.** French base names have to be found inside a magic item's name, in French word
  order.

**Gear marks**: the French wording becomes a second text of each mod. Item type, tiers and ranges
stay; the rules of the Gear tab stay stored by the English text. The tab shows the mods in the
language of the game, as the other tabs do.

**Rumours**: drawn in Caveat Bold, as for German. That is a guess: the English handwriting font is
another one, and which one the French client uses is not known. If it is wrong, rumours show `?` and
never a wrong rating, because outside English they are only compared as pictures.

## The help guide

`data/guide/README.html` gets French texts beside the German and Russian ones, and a button in its
language switcher. The French guide says that reading the French game has not been checked live.
README and CHANGELOG say the same.

## Tests

Without screenshots the tests show that the texts fit together, not that the program reads the real
game.

- Every English window text has a French one with the same placeholders; counts of 0, 1 and 2.
- Language rule: French window, any file: French. Other window languages: as before.
- French tooltips written as text (waystone, tablet, gear), with accents lost as the recognition
  loses them, give the same reading as their English counterparts.
- Every French mod line is matched to its own mod and to no other.
- The French search text matches its own lines and no others.
- Gear tooltips drawn as pictures in French, read with the real text recognition, as the English
  ones are (`DrawnTooltip`).
- All existing tests stay green.

## Order

Each step works by itself and is committed by itself.

1. Window in French and the language rule
2. Remnant list, waystone and tablet tooltips, search text
3. Gear marks
4. Rumours
5. Help guide, README, CHANGELOG

## Left to the builder

The French wording of the window, names of fields and helpers, and how the tests are split up.
