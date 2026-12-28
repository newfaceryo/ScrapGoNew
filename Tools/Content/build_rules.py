"""Validate a complete fixed match pack. Generate one identical C# table for both hosts."""
import argparse
from pathlib import Path
import json

from nice import convert_record, integer, require

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "Content/Pilot.json"
OUTPUT = ROOT / "Battle/Core/Runtime/Pilot.g.cs"
PERIODIC = set("HPRegeneration NPChargePerTurn StarPerTurn Poison Burn Curse".split())
STATES = PERIODIC | set("Attack Defense BusterPerformance ArtsCorrection QuickCorrection NPDamage NPGain "
                        "DebuffResist Guts NPSeal Stun Trigger SkillSeal DebuffImmunity StrengthUp "
                        "ArtsPerformance QuickPerformance BusterCorrection CriticalDamage CriticalStarGather "
                        "StarDrop Evade Invincible IgnoreEvade DamageReceivedMinus DamageDealtPlus HPRecoveryGain".split())
INSTANT = set("ImmediateHurt HPRecovery NPCharge StarGen2 DebuffCleanse BuffRemoval "
              "ForceInstantDeath IgnoreDefenseHurt".split())
TARGETS = {"Self", "Ally", "Allies", "Enemy", "Enemies"}
ZERO = set("Stun NPSeal SkillSeal ForceInstantDeath BuffRemoval DebuffCleanse Evade Invincible "
           "IgnoreEvade DebuffImmunity".split())


def keys(obj, allowed):
    require(isinstance(obj, dict), "expected object")
    unknown = set(obj) - set(allowed.split())
    require(not unknown, f"unknown keys {sorted(unknown)}")


def no_duplicates(pairs):
    obj = dict(pairs)
    require(len(obj) == len(pairs), "duplicate JSON key")
    return obj


def identifier(value):
    return integer(value, 1, 1000000, "ID")


def effect_code(e):
    keys(e, "kind target value turns uses chance when color locked tag")
    kind, target = e["kind"], e["target"]
    require(kind in STATES | INSTANT and target in TARGETS, f"unsupported effect or target {kind}/{target}")
    value = integer(e.get("value", 0), -1000000, 1000000, "value")
    turns = integer(e.get("turns", 0), 0, 99, "turns")
    uses = integer(e.get("uses", 0), 0, 99, "uses")
    chance = integer(e.get("chance", 10000), 0, 10000, "chance")
    tag = integer(e.get("tag", 0), 0, 1000000, "tag")
    when, color, locked = e.get("when", "None"), e.get("color", "-"), e.get("locked", False)
    require(type(locked) is bool and (not locked or kind in STATES), "invalid locked")
    require((kind in STATES) == (turns + uses > 0), f"invalid duration for {kind}")
    require(kind not in ZERO or value == 0, f"unexpected value for {kind}")
    require(kind not in PERIODIC | {"ImmediateHurt", "IgnoreDefenseHurt", "HPRecovery", "Guts", "Trigger"}
            or value > 0, "positive value required")
    require(kind != "Guts" or uses > 0, "Guts must have uses")
    require(kind not in {"Stun", "NPSeal", "SkillSeal"} or uses == 0, "control statuses use turns only")
    require(when in {"BeforeAttack", "Revived", "MainEnd", "AfterDamage", "None"} and
            (when != "None") == (kind == "Trigger"), "invalid timing")
    require(color == "-" or (when == "BeforeAttack" and color in {"R", "G", "B"}), "invalid trigger color")
    args = [f"EffectKind.{kind}", f"Target.{target}", str(value)]
    for name, arg, default in (("turns", turns, 0), ("uses", uses, 0), ("chance", chance, 10000),
                              ("when", f"Timing.{when}", "Timing.None"), ("color", f"'{color}'", "'-'"),
                              ("locked", str(locked).lower(), "false"), ("tag", tag, 0)):
        if arg != default:
            args.append(f"{name}: {arg}")
    return "new Effect(" + ", ".join(args) + ")"


def power_data(p):
    if "nice" in p:
        keys(p, "nice level oc")
        return convert_record(p["nice"], p.get("level", 1), p.get("oc", 1))
    keys(p, "id cooldown effects")
    return p


def render(data):
    keys(data, "format fighters powers")
    require(data["format"] == "scrapgo-v1", "unsupported pack version")
    powers = {}
    refs = set()
    for index, raw in enumerate(data["powers"]):
        try:
            p = power_data(raw)
            key = identifier(p["id"])
            require(key not in powers, f"duplicate power {key}")
            cooldown = integer(p["cooldown"], 0, 99, "cooldown")
            effects = p["effects"]
            require(1 <= len(effects) <= 32, "expected 1..32 effects")
            lines = []
            choices = set()
            for i, e in enumerate(effects):
                try:
                    lines.append(effect_code(e))
                except (ValueError, TypeError, KeyError) as error:
                    raise ValueError(f"effects[{i}] {error}") from error
                if e["kind"] == "Trigger":
                    refs.add(e["value"])
                if e["target"] in {"Enemy", "Ally"}:
                    choices.add(e["target"])
            require(len(choices) < 2, "two different target selections")
            powers[key] = f"new Power({key}, {cooldown},\n                " + ",\n                ".join(lines) + ")"
        except (ValueError, TypeError, KeyError) as error:
            raise ValueError(f"powers[{index}] {error}") from error

    fighters = []
    require(len(data["fighters"]) == 6, "expected six fighters")
    for f in data["fighters"]:
        keys(f, "id hp attack cards color special skills tags")
        fid, special = identifier(f["id"]), identifier(f["special"])
        hp = integer(f["hp"], 1, 1000000, "hp")
        attack = integer(f["attack"], 1, 100000, "attack")
        cards, color = f["cards"], f["color"]
        require(isinstance(cards, str) and len(cards) == 5 and set(cards) <= set("RGB") and
                color in {"R", "G", "B"}, "invalid colors")
        skills = [identifier(s) for s in f["skills"]]
        require(len(skills) == len(set(skills)) <= 3, "invalid skills")
        refs.update([special, *skills])
        tags = "".join(f", {identifier(t)}" for t in sorted(set(f.get("tags", []))))
        ids = ", ".join(map(str, skills))
        fighters.append(f"""new Fighter({fid}, {hp}, {attack}, "{cards}", '{color}', {special}, new int[] {{ {ids} }}{tags})""")
    require(refs <= powers.keys(), f"unknown powers {sorted(refs - powers.keys())}")
    lines = [powers[k] for k in sorted(powers)]
    return """// Generated by Tools/Content/build_rules.py. Edit the source JSON.
namespace ScrapGo.Battle
{
    public static class Pilot
    {
        public static BattleRules Create() => new BattleRules(new Power[]
        {
            """ + ",\n            ".join(lines) + """
        },
            """ + ",\n            ".join(fighters) + """);
    }
}
"""


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--check", action="store_true")
    ap.add_argument("--source", type=Path, default=SOURCE)
    ap.add_argument("--out", type=Path)
    args = ap.parse_args()
    if args.source != SOURCE and not args.out:
        ap.error("external packs require --out")
    dest = args.out or OUTPUT
    try:
        data = json.loads(args.source.read_text(encoding="utf-8-sig"), object_pairs_hook=no_duplicates)
        code = render(data)
    except (TypeError, ValueError, KeyError, OSError) as error:
        ap.error(str(error))
    if args.check:
        if not dest.is_file() or dest.read_text(encoding="utf-8") != code:
            ap.error("stale generated file, run python -B Tools/Content/build_rules.py")
    else:
        dest.parent.mkdir(exist_ok=True, parents=True)
        dest.write_text(code, encoding="utf-8", newline="\n")
    print(f"PASS content ({len(data['fighters'])} fighters, {len(data['powers'])} powers)")


if __name__ == "__main__":
    main()
