"""Validate a complete fixed match pack. Generate one identical C# table for both hosts."""
import argparse
from pathlib import Path
import json

from nice import COUNT_NP, FILTERED_STATES, SCOPES, convert_record, integer, require, trait_ids

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "Content/Pilot.json"
OUTPUT = ROOT / "Battle/Core/Runtime/Pilot.g.cs"
OVERLAY = ROOT / "Content/Laplace.json"
OVERLAY_OUTPUT = OUTPUT.with_name("LaplacePilot.g.cs")
PERIODIC = set("HPRegeneration NPChargePerTurn StarPerTurn Poison Burn Curse".split())
STATES = PERIODIC | set("Attack Defense BusterPerformance ArtsCorrection QuickCorrection NPDamage NPGain "
                        "DebuffResist Guts NPSeal Stun Trigger SkillSeal DebuffImmunity StrengthUp "
                        "ArtsPerformance QuickPerformance BusterCorrection CriticalDamage CriticalStarGather "
                        "StarDrop Evade Invincible IgnoreEvade DamageReceivedMinus DamageDealtPlus HPRecoveryGain".split())
INSTANT = set("ImmediateHurt HPRecovery NPCharge StarGen2 DebuffCleanse BuffRemoval "
              "ForceInstantDeath IgnoreDefenseHurt".split())
# Keep the legacy audit on its original whitelist. A similar name does not imply identical units.
ALL_STATES = STATES | set("OverchargeUp RemovalResist RemovalGrant DeathResist DeathGrant DeathImmune HealGrant "
                          "AddTrait SuppressTrait StateGrant StateResist StateImmune".split())
SPECIFIC = {"TraitDamage", "StatusDamage"}
BONUS_DAMAGE = SPECIFIC | {"LowHpDamage", "HighHpDamage", "TraitCountDamage"}
ADJUST = {"ChangeBuffTurns", "ChangeBuffUses"}
LOSS = {"HpLoss", "SafeHpLoss", "PercentHpLoss", "SafePercentHpLoss"}
ALL_INSTANT = INSTANT | BONUS_DAMAGE | ADJUST | LOSS | COUNT_NP | {
    "SafeDamage", "SkillCooldown", "NPScale", "PercentHeal", "InstantDeath", "RemoveStatus", "NPPerStar"}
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


def state_rule_code(rule, kind):
    keys(rule, "group stackTrait maxStacks selfTraits opponentTraits")
    require(kind in ALL_STATES, "state rule on instant effect")
    group = integer(rule.get("group", 0), 0, 2147483647, "group")
    trait = integer(rule.get("stackTrait", 0), 0, 2147483647, "stackTrait")
    limit = integer(rule.get("maxStacks", 0), 0, 1000000, "maxStacks")
    require(bool(trait) == bool(limit), "incomplete stack limit")
    args = [f"{key}: {value}" for key, value in (("group", group), ("stackTrait", trait), ("maxStacks", limit)) if value]
    for name in ("selfTraits", "opponentTraits"):
        ids = trait_ids(rule.get(name, []))
        if ids:
            require(kind in FILTERED_STATES, "unsupported modifier filter")
            args.append(name + ": new int[] { " + ", ".join(map(str, ids)) + " }")
    require(args, "empty state rule")
    return "new StateRule(" + ", ".join(args) + ")"


def effect_code(e):
    keys(e, "kind target value turns uses chance when color locked tag traits conditions bonus skillSlot "
            "force ignoreLocked ignoreDeathRate scope limit baseMultiplier stateRule")
    kind, target = e["kind"], e["target"]
    require(kind in ALL_STATES | ALL_INSTANT and target in TARGETS, f"unsupported effect or target {kind}/{target}")
    value = integer(e.get("value", 0), -1000000, 1000000, "value")
    turns = integer(e.get("turns", 0), 0, 99, "turns")
    uses = integer(e.get("uses", 0), 0, 99, "uses")
    full_rate = kind in ALL_STATES | {"InstantDeath", "RemoveStatus"}
    chance = integer(e.get("chance", 10000), 0, 1000000 if full_rate else 10000, "chance")
    tag = integer(e.get("tag", 0), 0, 1000000, "tag")
    when, color, locked = e.get("when", "None"), e.get("color", "-"), e.get("locked", False)
    require(type(locked) is bool and (not locked or kind in ALL_STATES), "invalid locked")
    require((kind in ALL_STATES) == (turns + uses > 0), f"invalid duration for {kind}")
    require(kind not in ZERO | {"DeathImmune", "InstantDeath", "StateImmune"} or value == 0, f"unexpected value for {kind}")
    require(kind not in PERIODIC | BONUS_DAMAGE | LOSS | COUNT_NP | {
            "ImmediateHurt", "IgnoreDefenseHurt", "HPRecovery", "Guts", "Trigger", "PercentHeal", "SafeDamage",
            "AddTrait", "SuppressTrait", "NPPerStar"}
            or value > 0, "positive value required")
    bonus = integer(e.get("bonus", 0), 0, 1000000, "bonus")
    slot = integer(e.get("skillSlot", 0), 0, 3, "skillSlot")
    traits = trait_ids(e.get("traits", []), signed=kind not in ALL_STATES)
    conditions = trait_ids(e.get("conditions", []))
    require(not traits or kind in ALL_STATES | ADJUST | SPECIFIC | COUNT_NP | {"TraitCountDamage", "RemoveStatus"},
            "unexpected traits")
    require(kind not in SPECIFIC or len(traits) == 1, "expected one damage trait")
    require(kind not in COUNT_NP | {"TraitCountDamage"} or traits, "missing count filter")
    scope = e.get("scope", "Recipient")
    limit = integer(e.get("limit", 0), 0, 1000000, "limit")
    base = integer(e.get("baseMultiplier", 0), 0, 1000000, "baseMultiplier")
    require(scope == "Recipient" or (scope in SCOPES and kind in {"NPPerTrait", "NPPerTarget"}) or
            (scope == "Source" and kind == "TraitCountDamage"), "invalid count scope")
    require(not limit or kind in {"NPPerStar", "TraitCountDamage"}, "unexpected count limit")
    require(not base or kind == "TraitCountDamage", "unexpected base multiplier")
    require(not bonus or kind in BONUS_DAMAGE, "unexpected bonus")
    require(not slot or kind == "SkillCooldown", "unexpected skillSlot")
    require(kind != "SkillCooldown" or abs(value) <= 999, "invalid cooldown change")
    require(kind != "OverchargeUp" or 1 <= value <= 5, "invalid overcharge")
    require(kind not in ADJUST or (traits and 1 <= abs(value) <= 999), "invalid buff change")
    require(kind != "Guts" or uses > 0, "Guts must have uses")
    require(kind not in {"Stun", "NPSeal", "SkillSeal", "AddTrait", "SuppressTrait"} or uses == 0,
            "control and trait statuses use turns only")
    require(when in {"BeforeAttack", "Revived", "MainEnd", "AfterDamage", "None"} and
            (when != "None") == (kind == "Trigger"), "invalid timing")
    require(color == "-" or (when == "BeforeAttack" and color in {"R", "G", "B"}), "invalid trigger color")
    args = [f"EffectKind.{kind}", f"Target.{target}", str(value)]
    for name, arg, default in (("turns", turns, 0), ("uses", uses, 0), ("chance", chance, 10000),
                              ("when", f"Timing.{when}", "Timing.None"), ("color", f"'{color}'", "'-'"),
                              ("locked", str(locked).lower(), "false"), ("tag", tag, 0),
                              ("bonus", bonus, 0), ("skillSlot", slot, 0)):
        if arg != default:
            args.append(f"{name}: {arg}")
    for name, ids in (("traits", traits), ("conditions", conditions)):
        if ids:
            args.append(name + ": new int[] { " + ", ".join(map(str, ids)) + " }")
    if scope != "Recipient" or limit or base:
        args.append(f"count: new CountRule(CountScope.{scope}, {limit}, {base})")
    if "stateRule" in e:
        args.append("stateRule: " + state_rule_code(e["stateRule"], kind))
    for key, allowed in (("force", ALL_STATES | ADJUST | {"RemoveStatus"}), ("ignoreLocked", ADJUST | {"TraitCountDamage"}),
                         ("ignoreDeathRate", {"InstantDeath"})):
        flag = e.get(key, False)
        require(type(flag) is bool and (not flag or kind in allowed), f"invalid {key}")
        if flag:
            args.append(f"{key}: true")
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
        keys(f, "id hp attack cards color special skills tags deathRate")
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
        if "deathRate" in f:
            rate = integer(f["deathRate"], 0, 10000, "deathRate")
            tags = ", new int[] { " + tags[2:] + f" }}, {rate}"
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


def nice_rows(record, level):
    """Validate every runtime-selectable row before exposing any part of a power."""
    require(isinstance(record, dict), "expected Nice record")
    integer(record["id"], 1, 2147483647, "Nice id")
    special = record.get("coolDown") is None
    functions = record["functions"]
    require(isinstance(functions, list) and all(isinstance(f, dict) for f in functions), "invalid functions")
    if not special:
        require(all(f.get("svals" + str(n)) is None for f in functions for n in range(2, 6)), "OC on a skill")
    rows = []
    for oc in range(1, 6 if special else 2):
        try:
            power = convert_record(record, level, oc)
            effects = power["effects"]
            choices = {e["target"] for e in effects} & {"Enemy", "Ally"}
            require(len(choices) < 2, "two different target selections")
            require(not special or "Ally" not in choices, "a special cannot select an ally in the six-slot plan")
            for index, effect in enumerate(effects):
                try:
                    effect_code(effect)
                except (TypeError, ValueError, KeyError) as error:
                    raise ValueError(f"functions[{index}] {error}") from error
            rows.append(power)
        except (KeyError, TypeError, ValueError) as error:
            raise ValueError(f"OC{oc} {error}") from error
    return rows


def render_overlay(base, data):
    """Compile an id-addressed Nice overlay without mutating the M2 replay table."""
    keys(data, "format powers")
    require(data["format"] == "laplace-v1", "unsupported overlay version")
    skills = {key for f in base["fighters"] for key in f["skills"]}
    specials = {f["special"] for f in base["fighters"]}
    powers = {}
    require(isinstance(data["powers"], list) and data["powers"], "empty overlay")
    for index, item in enumerate(data["powers"]):
        try:
            keys(item, "nice level replace")
            record = item["nice"]
            require(isinstance(record, dict), "expected Nice record")
            key = identifier(item.get("replace", record["id"]))
            require(key in skills ^ specials, f"not an unambiguous skill or special {key}")
            require(key not in powers, f"duplicate replacement {key}")
            special = key in specials
            require(special == (record.get("coolDown") is None), f"wrong kind of replacement {key}")
            powers_by_oc = nice_rows(record, item.get("level", 1))
            rows = [",\n                    ".join(map(effect_code, p["effects"])) for p in powers_by_oc]
            if special and len(set(rows)) > 1:
                arrays = ["new Effect[] {\n                    " + row + " }" for row in rows]
                code = "new Effect[][] {\n                " + ",\n                ".join(arrays) + " }"
            else:
                code = str(powers_by_oc[0]["cooldown"]) + ",\n                    " + rows[0]
            powers[key] = f"new Power({key}, {code})"
        except (TypeError, KeyError, ValueError) as error:
            raise ValueError(f"overlay[{index}] {error}") from error
    return """// Generated by Tools/Content/build_rules.py. Edit the source JSON.
namespace ScrapGo.Battle
{
    public static class LaplacePilot
    {
        public static BattleRules Create() => Pilot.Create().ReplacePowers(
            """ + ",\n            ".join(powers[k] for k in sorted(powers)) + """);
    }
}
"""


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"), object_pairs_hook=no_duplicates)


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--check", action="store_true")
    ap.add_argument("--source", type=Path, default=SOURCE)
    ap.add_argument("--overlay", type=Path, help="compile a Nice overlay against Pilot (requires --out)")
    ap.add_argument("--out", type=Path)
    args = ap.parse_args()
    if args.overlay and args.source != SOURCE:
        ap.error("--overlay and --source are mutually exclusive")
    if (args.source != SOURCE or args.overlay) and not args.out:
        ap.error("external packs require --out")
    try:
        data = load(args.source)
        outputs = []
        if not args.overlay:
            outputs.append((args.out or OUTPUT, render(data)))
        if args.overlay or not args.out:
            overlay = load(args.overlay or OVERLAY)
            outputs.append((args.out or OVERLAY_OUTPUT, render_overlay(data, overlay)))
    except (TypeError, ValueError, KeyError, OSError) as error:
        ap.error(str(error))
    for dest, code in outputs:
        if args.check:
            if not dest.is_file() or dest.read_text(encoding="utf-8") != code:
                ap.error(f"stale {dest.name}, run python -B Tools/Content/build_rules.py")
        else:
            dest.parent.mkdir(exist_ok=True, parents=True)
            dest.write_text(code, encoding="utf-8", newline="\n")
    print("PASS content", ", ".join(dest.name for dest, _ in outputs))


if __name__ == "__main__":
    main()
