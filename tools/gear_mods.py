#!/usr/bin/env python3
"""Build data/gear/mods.json: every item type with its bases, its mods and the rolls of each tier.

The gear marks need the tier of a mod, and the tier label at the right edge of the tooltip cannot be
read reliably. With Alt held the game prints the range of the roll, "89(74-89)%", and within an item
type the text and the range name one tier only; this table is what they are looked up in.

Source: RePoE's export of the game files, https://repoe-fork.github.io/poe2/

  - base_items.min.json: released bases with their item class and tags,
  - mods.min.json: prefixes and suffixes of the domain "item" with their text, level and
    spawn weights. The first weight whose tag the base has decides, as in the game,
  - item_classes.json: the names of the item classes.

Essence-only mods have no tier among the others and are left out of the types; their lines are in
"known", like those of every other mod gear can carry: such a line is a mod and no misreading.

  tools/gear_mods.py --version <game version> [--work <folder with the three files>]

Without --work the files are downloaded. Run it anew after a patch that changes mods.
"""
import argparse
import json
import os
import re
import sys
import urllib.request
from collections import defaultdict

SOURCE = "https://repoe-fork.github.io/poe2/"
FILES = ["base_items.min.json", "mods.min.json", "item_classes.json"]
TARGET = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "data", "gear", "mods.json")
# Item classes gear marks are for, in the order of the window's list.
CLASSES = ["Bow", "Crossbow", "Spear", "Warstaff", "Talisman", "Two Hand Mace", "Two Hand Sword", "Two Hand Axe",
           "One Hand Mace", "One Hand Sword", "One Hand Axe", "Flail", "Claw", "Dagger", "TrapTool",
           "Wand", "Staff", "Sceptre",
           "Amulet", "Ring", "Belt",
           "Boots", "Gloves", "Helmet", "Body Armour",
           "Quiver", "Focus", "Buckler", "Targe", "CrestShield", "TowerShield"]
# (domain, generation type) of the mods whose lines count as known.
KNOWN = {("item", "prefix"), ("item", "suffix"), ("item", "corrupted"), ("desecrated", "prefix"),
         ("desecrated", "suffix"), ("crafted", "prefix"), ("crafted", "suffix")}

# Names that are no base of their own: placeholders of the game's makers, and "Ring", which stands in
# every ring's name.
PLACEHOLDER = re.compile(r"^\[DNT|^Ring$|^Energy Blade$")

MARKUP = re.compile(r"\[(?:[^|\]]*\|)?([^\]]*)\]")
NUMBER = re.compile(r"\((-?[\d.]+)[-–](-?[\d.]+)\)|(\d+(?:\.\d+)?)")


def number(text):
    value = float(text)
    return int(value) if value == int(value) else value


def parse(text):
    """'(43-55)% increased [Evasion|Evasion]' → ('#% increased Evasion', [[43, 55]])"""
    rolls = []

    def take(match):
        low, high = (match[1], match[2]) if match[1] else (match[3], match[3])
        rolls.append(sorted([number(low), number(high)]))
        return "#"

    return NUMBER.sub(take, MARKUP.sub(r"\1", text)), rolls


def spawns(mod, tags):
    for weight in mod["spawn_weights"]:
        if weight["tag"] in tags:
            return weight["weight"] > 0
    return False


def load(work, name):
    if work:
        with open(os.path.join(work, name), encoding="utf-8") as f:
            return json.load(f)
    request = urllib.request.Request(SOURCE + name, headers={"User-Agent": "poe2pricer-tools (local)"})
    with urllib.request.urlopen(request) as response:
        return json.load(response)


def main():
    arguments = argparse.ArgumentParser()
    arguments.add_argument("--version", required=True, help="the game version the export is of")
    arguments.add_argument("--work", help="folder with the three files; downloaded without it")
    options = arguments.parse_args()
    items, mods, names = (load(options.work, name) for name in FILES)

    bases, tags = defaultdict(set), defaultdict(set)
    for item in items.values():
        if item.get("release_state") == "released" and item.get("domain") == "item":
            if not PLACEHOLDER.match(item["name"]):
                bases[item["item_class"]].add(item["name"])
            tags[item["item_class"]].add(tuple(item["tags"]))
    missing = [c for c in CLASSES if not bases[c]]
    if missing:
        sys.exit(f"no bases for {missing}: were the item classes renamed?")

    rollable = [m for m in mods.values()
                if m["domain"] == "item" and m["generation_type"] in ("prefix", "suffix") and m.get("text") and not m.get("is_essence_only")]
    classes = []
    for item_class in CLASSES:
        families = defaultdict(list)
        for mod in rollable:
            if any(spawns(mod, t) for t in tags[item_class]):
                text, rolls = parse(mod["text"])
                families[(mod["generation_type"], text)].append((mod["required_level"], rolls, tuple(mod["groups"])))
        entries, seen = [], {}
        for (kind, text), tiers in sorted(families.items()):
            if len({groups for _, _, groups in tiers}) > 1:
                sys.exit(f"{item_class}: two mods with the text {text!r}, the tiers cannot be told apart")
            tiers.sort(key=lambda t: -t[0])
            for place, (_, rolls, _) in enumerate(tiers, 1):
                other = seen.setdefault((text.lower(), json.dumps(rolls)), (kind, place))
                if other != (kind, place):
                    sys.exit(f"{item_class}: {text!r} {rolls} is tier {place} and tier {other[1]}")
            entries.append({"kind": kind, "text": text, "tiers": [{"level": level, "rolls": rolls} for level, rolls, _ in tiers]})
        classes.append({"id": item_class, "name": names[item_class]["name"], "bases": sorted(bases[item_class]), "mods": entries})

    known = sorted({line for m in mods.values() if (m["domain"], m["generation_type"]) in KNOWN and m.get("text")
                    for line in parse(m["text"])[0].split("\n")})

    # One mod a line: a new version of the game then shows as a readable difference.
    def compact(value):
        return json.dumps(value, ensure_ascii=False, separators=(",", ":"))

    os.makedirs(os.path.dirname(TARGET), exist_ok=True)
    with open(TARGET, "w", encoding="utf-8", newline="\n") as f:
        f.write('{\n"source":' + compact("RePoE (repoe-fork.github.io/poe2), tools/gear_mods.py") + ',\n"game":' + compact(options.version) + ',\n"classes":[\n')
        f.write(",\n".join('{"id":%s,"name":%s,"bases":%s,"mods":[\n%s\n]}' % (compact(c["id"]), compact(c["name"]), compact(c["bases"]), ",\n".join(compact(m) for m in c["mods"])) for c in classes))
        f.write('\n],\n"known":[\n' + ",\n".join(compact(k) for k in known) + "\n]\n}\n")
    print(f"{len(classes)} item types, {sum(len(c['bases']) for c in classes)} bases, {sum(len(c['mods']) for c in classes)} mods, "
          f"{sum(len(m['tiers']) for c in classes for m in c['mods'])} tiers, {len(known)} known lines: {TARGET}")


if __name__ == "__main__":
    main()
