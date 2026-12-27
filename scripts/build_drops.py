"""Rebuilds src/Rarity/Data/drops.json from two public datasets.

  python scripts/build_drops.py <FFXIVGachaSpreadsheet folder> <ffxiv-datamining folder>

Get them with:
  git clone --depth 1 https://github.com/Infiziert90/FFXIVGachaSpreadsheet
  git clone --depth 1 https://github.com/xivapi/ffxiv-datamining

Drop rates are counts of real chests logged by players (XIVStats, MIT licence).
The game tables are only used to tell which items are collectable and how many people share a chest.
"""
import collections
import csv
import json
import math
import pathlib
import subprocess
import sys

CONTENT_TYPES = {2: "Dungeon", 4: "Trial", 5: "Raid", 37: "Chaotic raid"}
KINDS = {1322: "Mount", 853: "Minion", 3357: "Card", 25183: "Roll", 20086: "Other", 2633: "Other", 1013: "Other", 37312: "Other", 29459: "Other"}
PARTY = {"2": 4, "3": 8, "4": 8}
ENOUGH = 1500
DIFFERENT = 3.0  # standard deviations before two patches count as having different rates


def sheet(folder, name):
    csv.field_size_limit(10**9)
    with open(folder / "csv" / "en" / f"{name}.csv", encoding="utf-8-sig") as handle:
        return {int(row["#"]): row for row in csv.DictReader(handle) if row["#"].isdigit()}


def patch_key(patch):
    major, _, minor = patch.partition(".")
    return int(major), int(minor.ljust(2, "0"))


def chest_rate(chests, item, shared):
    """Copies of the item one party can expect per clear in one patch, and the clears behind that number."""
    with_item = [(chest["Records"], sum(r["Amount"] for r in chest["Rewards"] if r["Id"] == item)) for chest in chests]
    if shared:
        # Alliance raids log one chest per alliance, and you can only roll on your own.
        relevant = [entry for entry in with_item if entry[1]]
        return sum(amount for _, amount in relevant), sum(records for records, _ in relevant)
    return sum(amount for _, amount in with_item), max(records for records, _ in with_item)


def recent_rate(by_patch):
    """Newest patch first, adding older patches only while they agree with it."""
    amount = clears = 0
    oldest = newest = None
    for patch in sorted(by_patch, key=patch_key, reverse=True):
        a, n = by_patch[patch]
        if n == 0:
            continue
        if clears:
            p, q = amount / clears, a / n
            pooled = (amount + a) / (clears + n)
            spread = math.sqrt(max(pooled * (1 - min(pooled, 1)), 1e-9) * (1 / clears + 1 / n))
            if clears >= ENOUGH or abs(p - q) / spread > DIFFERENT:
                break
        amount, clears, oldest, newest = amount + a, clears + n, patch, newest or patch
    return amount / clears, clears, oldest, newest


def main(stats_folder, game_folder):
    stats, game = pathlib.Path(stats_folder), pathlib.Path(game_folder)
    items, actions, duties = sheet(game, "Item"), sheet(game, "ItemAction"), sheet(game, "ContentFinderCondition")

    def kind(item_id):
        row = items.get(item_id)
        if row is None:
            return None
        if row["Name"].startswith("Faded Copy of"):
            return "Roll"
        action = actions.get(int(row["ItemAction"]))
        return KINDS.get(int(action["Action"])) if action else None

    result = []
    with open(stats / "website/static/data/ChestDropsV2.json", encoding="utf-8") as handle:
        categories = json.load(handle)
    for category in categories:
        if category["Id"] not in CONTENT_TYPES:
            continue
        for duty in (d for e in category["Expansions"] for h in e["Headers"] for d in h["Duties"]):
            members = duties[duty["Id"]]["ContentMemberType"]
            shared = members == "4" or category["Id"] == 37
            found = {r["Id"] for chests in duty["Chests"].values() for c in chests for r in c["Rewards"] if kind(r["Id"])}
            drops = []
            for item in sorted(found):
                by_patch = {}
                for patch, chests in duty["Chests"].items():
                    by_patch[patch] = chest_rate(chests, item, shared)
                rate, clears, oldest, newest = recent_rate(by_patch)
                if rate == 0:
                    # Removed from the loot, or too rare to have shown up lately: use everything logged.
                    total, clears = sum(a for a, _ in by_patch.values()), sum(n for _, n in by_patch.values())
                    rate, oldest = total / clears, min(by_patch, key=patch_key)
                drops.append({"item": item, "kind": kind(item), "name": items[item]["Name"], "rate": round(rate, 4), "clears": clears, "since": oldest})
            if drops:
                result.append({"duty": duty["Id"], "name": duty["Name"], "type": CONTENT_TYPES[category["Id"]], "party": PARTY.get(members, 8), "drops": drops})

    stamp = subprocess.run(["git", "-C", str(stats), "log", "-1", "--format=%cs"], capture_output=True, text=True, check=True).stdout.strip()
    result.sort(key=lambda d: d["duty"])
    out = pathlib.Path(__file__).resolve().parent.parent / "src/Rarity/Data/drops.json"
    with open(out, "w", encoding="utf-8", newline="\n") as handle:
        handle.write('{"updated":' + json.dumps(stamp) + ',"duties":[\n')
        handle.write(",\n".join(json.dumps(d, ensure_ascii=False, separators=(",", ":")) for d in result))
        handle.write("\n]}\n")
    counts = collections.Counter(drop["kind"] for d in result for drop in d["drops"])
    print(f"{len(result)} duties, {sum(counts.values())} drops {dict(counts)}, data from {stamp}")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(sys.argv[1], sys.argv[2])
