"""Local ScrapDog compatibility audit. Only an explicitly requested private pack is written."""
from collections import Counter
import argparse
import json
from pathlib import Path

from build_rules import ROOT, INSTANT, STATES, ZERO, effect_code, no_duplicates, render
from nice import require, integer

PILOT = (9, 22, 25, 30, 31, 52)
TARGETS = ("Self", "Ally", "Allies", "Enemy", "Enemies")
TRIGGERS = {"TriggerSkillOnBeforeCardAttack": "BeforeAttack", "TriggerSkillOnRevive": "Revived",
            "TriggerSkillOnMainEnd": "MainEnd"}


def read_tables(directory):
    def load(name, key, field):
        text = (directory / f"{name}.json").read_text(encoding="utf-8-sig")
        rows = json.loads(text, object_pairs_hook=no_duplicates)[key]
        mapped = {r[field]: r for r in rows}
        require(len(rows) == len(mapped), f"duplicate {field} in {name}")
        return mapped
    return (load("MergedHeroConfigs", "heroes", "heroId"),
            load("MergedSkillConfigs", "skills", "skillId"),
            load("MergeNoblePhantasmConfigs", "noblePhantasms", "heroId"))


def dependencies(tables, ids):
    heroes, skills, specials = tables
    roots = sorted({key for i in ids for key in heroes[i]["skills"]})
    powers = {key: skills[key] for key in roots}
    # Separate generated special IDs from the old skill ID namespace.
    for i in ids:
        key = 900000 + i
        require(key not in powers, "special ID collision")
        powers[key] = specials[i]
    children = set()
    pending = list(powers.values())
    while pending:
        source = pending.pop()
        for e in source["effects"]:
            if not e["buffTypeString"].startswith("TriggerSkillOn"):
                continue
            key = e["fixValue"]
            if key not in powers:
                powers[key] = skills[key]
                pending.append(skills[key])
                children.add(key)
    return powers, len(roots), len(children)


def leveled(e, name, fallback, level):
    values = e[name]
    return values[min(level, len(values)) - 1] if values else e[fallback]


def translate(e, level):
    name = e["buffTypeString"]
    kind = "Trigger" if name in TRIGGERS else {"StarGen": "StarGen2"}.get(name, name)
    require(kind in INSTANT | STATES, f"unknown effect {name}")
    target = TARGETS[integer(e["targetType"], 0, 4, "targetType")]
    value = leveled(e, "stepValues", "fixValue", level)
    chance = leveled(e, "stepPercents", "percent", level)
    # Legacy probability fields above 100% have not been validated as Nice-style overcap rates.
    integer(chance or 10000, 0, 10000, "chance")
    require(not e["isReversePositive"], "polarity reversal")
    tags = e["conditionTags"]
    require(len(tags) <= 1 and e["effectTagRelation"] == 0, "complex tags")
    effect = dict(kind=kind, target=target, value=value, chance=chance or 10000)
    if tags:
        effect["tag"] = integer(tags[0], 1, 1000000, "tag")
    if kind in STATES:
        # The old runtime reads numeric turns/counts even when the label says Immediate.
        effect.update(turns=e["durationRound"], uses=e["duration"], locked=e["cannotRemove"])
    if kind in ZERO:
        effect["value"] = 0
    if kind == "Trigger":
        effect["when"] = TRIGGERS[name]
    if e["param1"]:
        require(name == "TriggerSkillOnBeforeCardAttack" and e["param1"] in {"R", "G", "B"}, "parameter expression")
        effect["color"] = e["param1"]
    effect_code(effect)
    return effect


def compile_pack(tables, ids, level, np_level):
    heroes = tables[0]
    records, _, _ = dependencies(tables, ids)
    powers = []
    for key, record in records.items():
        try:
            effects = [translate(e, np_level if "npId" in record else level) for e in record["effects"]]
            powers.append(dict(id=key, cooldown=record.get("cooldown", 0), effects=effects))
        except ValueError as error:
            raise ValueError(f"legacy power {key}: {error}") from error
    fighters = []
    def color(index):
        return "RBG"[integer(index, 0, 2, "card color")]
    for i in ids:
        h = heroes[i]
        fighters.append(dict(id=i, hp=h["hp"], attack=h["atk"], special=900000 + i,
                             color=color(tables[2][i]["npCardType"]), tags=h["tags"], skills=h["skills"],
                             cards="".join(color(h[f"cardType{j}"]) for j in range(5))))
    pack = dict(format="scrapgo-v1", fighters=fighters, powers=powers)
    render(pack)
    return pack


def audit(tables, ids, level, np_level):
    records, roots, children = dependencies(tables, ids)
    names, missing, reasons = Counter(), Counter(), Counter()
    for obj in records.values():
        for e in obj["effects"]:
            name = e["buffTypeString"]
            names[name] += 1
            try:
                translate(e, np_level if "npId" in obj else level)
            except ValueError as exc:
                missing[name] += 1
                reasons[str(exc)] += 1
    total = sum(names.values())
    print(f"{len(ids)} fighters, {roots} skills, {children} children, {len(ids)} specials")
    print(f"  {total - sum(missing.values())}/{total} rows map individually, {len(names)} source types")
    if missing:
        print("  Unmapped rows:", ", ".join(f"{s}={n}" for s, n in missing.most_common()))
        print("  Exceptions:", {k: n for k, n in reasons.items() if not k.startswith("unknown effect")})
    print("  Counts measure field compatibility only, not behavioral equivalence.")


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("directory", type=Path, help="path to Configs/MergedConfigs")
    ap.add_argument("--level", type=int, default=10, choices=range(1, 11))
    ap.add_argument("--np-level", type=int, default=1, choices=range(1, 6))
    ap.add_argument("--emit-pilot", action="store_true", help="save numeric input under ignored Content/Private")
    args = ap.parse_args()
    tables = read_tables(args.directory)
    audit(tables, range(1, 60), args.level, args.np_level)
    audit(tables, PILOT, args.level, args.np_level)
    pack = compile_pack(tables, PILOT, args.level, args.np_level)
    print(f"PASS pilot compiles at skill level {args.level}, NP level {args.np_level}")
    if args.emit_pilot:
        output = ROOT / "Content/Private" / f"legacy-{args.level}-{args.np_level}.json"
        output.parent.mkdir(parents=True, exist_ok=True)
        with output.open("x", encoding="utf-8") as stream:
            json.dump(pack, stream, indent=2)
        print(output)


if __name__ == "__main__":
    main()
