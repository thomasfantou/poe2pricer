#!/usr/bin/env python3
"""Add the texts of the French client to the data files.

Source: RePoE's export of the game files, https://repoe-fork.github.io/poe2/ and its folder French/.
An English and a French entry belong together by their id; which entry a line of our files comes from
is told by the English text.

  - data/names/fr.json: English name -> French name of every base item and unique,
  - data/waystones/mods.json, data/tablets/mods.json: "fr" beside "de" at every line, and "fr" and
    "implicitFr" at every kind of tablet,
  - data/runes/runes.json: "fr" in the names and effects,
  - data/gear/fr.json: the lines of data/gear/mods.json in French, "known" ones too, and the names of
    the item types.

  tools/french_texts.py [--work <folder with the files, English ones in it, French ones in French/>]

Without --work the files are downloaded. Nothing else in the data files is changed, so after taking a
new version of one of them from the original program, or after a patch, run it again. A line without a
French text is named at the end and stays without one: the program then goes by the English.
"""
import argparse
import json
import os
import re
import sys
import urllib.request
from collections import Counter, defaultdict

SOURCE = "https://repoe-fork.github.io/poe2/"
FILES = ["base_items.min.json", "uniques.min.json", "mods.min.json", "item_classes.min.json"]
DATA = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "data")

# Lines RePoE's mods have in another form only (the singular, or not at all): from its folder
# French/stat_translations, by their stat. The first one stands on two rows in the game.
STATED = {
    "Monsters take #% reduced Extra Damage from Critical Hits":
        "Les monstres ont #% de Réduction des Dégâts supplémentaires découlant de Touches critiques qu'ils subissent",
    "Expeditions contain # Additional Bosses encased in ice in Map":
        "Dans la Carte, les Expéditions contiennent # Boss supplémentaires piégés dans la glace",
    "Wombgifts have #% chance to drop one Level higher in Map":
        "Dans la Carte, les Dons de la matrice ont #% de chances d'être cédés avec +1 niveau",
}

MARKUP = re.compile(r"\[(?:[^|\]]*\|)?([^\]]*)\]")
NUMBER = re.compile(r"\(-?\d+(?:[.,]\d+)?[-–—]-?\d+(?:[.,]\d+)?\)|\d+(?:[.,]\d+)?|#")
PLACEHOLDER = re.compile(r"^\[(?:DNT|UNUSED)|\{0\}|^WIP$")


def load(work, name, french=False):
    if work:
        with open(os.path.join(work, *(["French"] if french else []), name), encoding="utf-8") as f:
            return json.load(f)
    url = SOURCE + ("French/" if french else "") + name
    with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "Python"}), timeout=120) as answer:
        return json.load(answer)


def clean(text):
    """Without the links' markup; every no-break space a plain one."""
    return re.sub(r"[ \u00a0\u202f]+", " ", MARKUP.sub(r"\1", text)).strip()


def key(line):
    """What two English lines are compared by: their letters and where a number stands."""
    return re.sub(r"[^a-z#]", "", NUMBER.sub("#", line).lower())


def as_template(english, french):
    """The French line with "#" where the English one has it; None if the numbers do not go together.
    Numbers that do not roll stay ("up to 100%")."""
    wanted, there = NUMBER.findall(english), NUMBER.findall(french)
    if len(wanted) != len(there):
        return None
    for ours, theirs in zip(wanted, there):
        if ours != "#" and ours.replace(",", ".") != theirs.replace(",", "."):
            return None
    numbers = iter(wanted)
    return NUMBER.sub(lambda m: "#" if next(numbers) == "#" else m.group(), french)


class Lines:
    """Every line of a mod in both languages, found by the English one."""

    def __init__(self, english, french):
        self.by_key = defaultdict(list)
        self.by_stat = defaultdict(list)
        for name, mod in english.items():
            ours, theirs = mod.get("text"), (french.get(name) or {}).get("text")
            if not ours or not theirs:
                continue
            stats = {s["id"] for s in mod.get("stats", [])}
            ours, theirs = ours.split("\n"), theirs.split("\n")
            if len(ours) != len(theirs):
                continue
            for a, b in zip(map(clean, ours), map(clean, theirs)):
                self.by_key[key(a)].append((b, stats))
                if len(ours) == 1:
                    for stat in stats:
                        self.by_stat[stat].append((a, b))

    def french(self, line, stat=None):
        """The French of a line of ours. Of several, that of a mod with the stat, then the commonest."""
        if line in STATED:
            return STATED[line]
        found = self.by_key.get(key(line), [])
        if stat and any(stat in stats for _, stats in found):
            found = [f for f in found if stat in f[1]]
        fitting = Counter(t for t in (as_template(line, text) for text, _ in found) if t)
        return fitting.most_common(1)[0][0] if fitting else None


def write(path, value, indent=1, end="\n"):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(json.dumps(value, indent=indent, ensure_ascii=False) + end)


def read(*path):
    with open(os.path.join(DATA, *path), encoding="utf-8") as f:
        return json.load(f)


def beside(entry, after, name, value):
    """The entry with a field right behind another one."""
    entry.pop(name, None)
    if value is None:
        return
    items = list(entry.items())
    entry.clear()
    for k, v in items:
        entry[k] = v
        if k == after:
            entry[name] = value


def plain(markup):
    """A rune's text without its markup, line by line (tools/rune_data.py)."""
    s = re.sub(r"<<[^>]*>>", "", markup)
    for _ in range(6):
        s = re.sub(r"<[^<>{}]*>\{([^{}]*)\}", r"\1", s)
    return [clean(line) for line in s.splitlines() if clean(line)]


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--work")
    work = ap.parse_args().work
    english = {n: load(work, n) for n in FILES}
    french = {n: load(work, n, french=True) for n in FILES}
    missing = []

    names = {}
    for file in FILES[:2]:
        for name, item in english[file].items():
            ours, theirs = item.get("name"), (french[file].get(name) or {}).get("name")
            if ours and theirs and not PLACEHOLDER.search(ours) and not PLACEHOLDER.search(theirs):
                names.setdefault(clean(ours), clean(theirs))
    with open(os.path.join(DATA, "names", "fr.json"), "w", encoding="utf-8", newline="\n") as f:
        f.write(json.dumps(dict(sorted((a, b) for a, b in names.items() if a != b)), indent=2, ensure_ascii=False) + "\n")

    mods, theirs = english["mods.min.json"], french["mods.min.json"]
    lines = Lines(mods, theirs)

    def of(line, stat, where):
        text = lines.french(line, stat)
        if text is None:
            missing.append(f"{where}: {line}" + "".join(f"\n    of the same stat: {a} | {b}" for a, b in sorted(set(lines.by_stat.get(stat, [])))[:3]))
        return text

    for file in ("waystones", "tablets"):
        data = read(file, "mods.json")
        for mod in data["mods"]:
            for line in mod["lines"]:
                beside(line, "de", "fr", of(line["text"], line["stat"], file))
        for kind in data.get("kinds", []):
            beside(kind, "de", "fr", names.get(kind["name"]))
            texts = [of(line, None, kind["name"]) for line in kind["implicit"]]
            beside(kind, "implicitDe", "implicitFr", texts if all(texts) else None)
        write(os.path.join(DATA, file, "mods.json"), data)

    runes = read("runes", "runes.json")
    for rune in runes["runes"]:
        said = [plain(theirs[name]["name"]) for name, mod in mods.items()
                if name.startswith("ExpeditionMonsterModRune") and name in theirs and plain(mod.get("name") or "")[:1] == [rune["name"]["en"]]
                and plain(mod["name"])[1:] == rune["effect"]["en"]]
        if not said:
            missing.append(f"rune: {rune['name']['en']}")
            continue
        beside(rune["name"], "de", "fr", said[0][0])
        beside(rune["effect"], "de", "fr", said[0][1:])
    write(os.path.join(DATA, "runes", "runes.json"), runes, end="")

    gear = read("gear", "mods.json")
    texts = {}
    for text in sorted({m["text"] for c in gear["classes"] for m in c["mods"]}):
        said = [of(line, None, "gear") for line in text.split("\n")]
        if all(said):
            texts[text] = "\n".join(said)
    known = {line: lines.french(line) for line in gear["known"]}
    missing += [f"known on gear: {line}" for line, text in known.items() if text is None]
    classes = french["item_classes.min.json"]
    write(os.path.join(DATA, "gear", "fr.json"), {
        "source": "RePoE (repoe-fork.github.io/poe2), tools/french_texts.py",
        "classes": {c["id"]: clean(classes[c["id"]]["name"]) for c in gear["classes"] if c["id"] in classes},
        "mods": texts,
        "known": sorted({text for text in known.values() if text}),
    })

    print(f"{len(names)} names, {len(texts)} gear mods, {len(runes['runes'])} runes")
    if missing:
        print(f"{len(missing)} without French:", *missing, sep="\n  ", file=sys.stderr)


if __name__ == "__main__":
    main()
