"""Use original, numeric fixtures only. Never reads a network service or private game files."""
from copy import deepcopy
import json
from pathlib import Path
import sys
import unittest

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "Tools/Content"))
from audit_nice import audit
from build_rules import OVERLAY, SOURCE, effect_code, load, nice_rows, no_duplicates, render, render_overlay
from legacy import translate
from nice import INSTANT, STATES, convert_record, convert_function


def function(kind, value, target="self", buff=None):
    return dict(funcType=kind, funcTargetType=target, funcTargetTeam="player",
                svals=[dict(Value=value)], buffs=[] if not buff else [dict(type=buff)])


class PackChecks(unittest.TestCase):
    def setUp(self):
        self.pack = json.loads(SOURCE.read_text(encoding="utf-8"), object_pairs_hook=no_duplicates)

    def test_levels_and_units(self):
        p = self.pack["powers"][0]
        record = convert_record(p["nice"], p["level"])
        self.assertEqual(record["cooldown"], 3)
        self.assertEqual(record["effects"], [
            dict(kind="Attack", target="Allies", value=1500, turns=2, chance=10000),
            dict(kind="StarGen2", target="Self", value=5, chance=10000)])
        f = function("damageNp", 1250, "enemyAll")
        f["svals2"] = [dict(Value=1780, Rate=820)]
        self.assertEqual(convert_function(f, 1, 2),
                         dict(kind="ImmediateHurt", target="Enemies", value=17800, chance=8200))
        for kind, amount, expected in [("gainNp", 1200, 1200), ("lossNp", 35, -35),
                                       ("gainHp", 200, 200), ("lossStar", 4, -4)]:
            self.assertEqual(convert_function(function(kind, amount), 1, 1)["value"], expected)
        f = function("addState", 55, "enemy", "downDefence")
        f["svals"][0].update(Turn=3, Count=1)
        e = convert_function(f, 1, 1)
        self.assertEqual(e["value"], -550)
        self.assertIn("uses: 1", effect_code(e))

    def test_unhandled_conditions_fail_closed(self):
        f = function("gainHp", 100)
        for update in [dict(funcTargetTeam="enemy"), dict(funcTargetType="ptRandom"),
                       dict(funcType="custom"), dict(functvals=[123]), dict(script={"Choice": 1}),
                       dict(svals=[dict(Value=20, ActSet=1)]), dict(svals=[dict(Value=1, Rate=1001)]),
                       dict(svals=[dict(Value=True)]), dict(svals=[])]:
            with self.subTest(update=update), self.assertRaises(ValueError):
                convert_function({**f, **update}, 1, 1)
        f = function("addState", 100, "ptAll", "upAtk")
        f["buffs"][0]["ckSelfIndv"] = [55]
        with self.assertRaisesRegex(ValueError, "ckSelfIndv"):
            convert_function(f, 1, 1)

    def test_order_and_validation(self):
        reverse = deepcopy(self.pack)
        reverse["powers"].reverse()
        self.assertEqual(render(self.pack), render(reverse))
        with self.assertRaisesRegex(ValueError, "duplicate"):
            json.loads('{"id":1,"id":2}', object_pairs_hook=no_duplicates)
        for extra in [dict(id=11, cooldown=0, effects=[dict(kind="NPCharge", target="Self", value=15)]),
                      dict(id=77, cooldown=1, effects=[dict(kind="Trigger", when="MainEnd", turns=1,
                                                         value=999, target="Self")]),
                      dict(id=78, cooldown=1, effects=[dict(kind="Guts", turns=1, value=50, target="Self")]),
                      dict(id=79, cooldown=1, effects=[dict(kind="Typo", target="Self")])]:
            pack = deepcopy(self.pack)
            pack["powers"].append(extra)
            with self.assertRaises(ValueError):
                render(pack)

    def test_legacy_levels_tags_and_references(self):
        e = dict(buffTypeString="Attack", targetType=2, stepValues=[450, 740], stepPercents=[0, 3500],
                 conditionTags=[2], effectTagRelation=0, duration=0, durationRound=2,
                 isReversePositive=False, cannotRemove=True, param1="")
        self.assertEqual(translate(e, 10), dict(kind="Attack", target="Allies", value=740, turns=2,
                                               uses=0, chance=3500, locked=True, tag=2))
        self.assertEqual(translate(e, 1)["chance"], 10000)
        e.update(buffTypeString="TriggerSkillOnBeforeCardAttack", param1="G",
                 fixValue=42, stepValues=[], conditionTags=[])
        trigger = translate(e, 1)
        self.assertEqual((trigger["when"], trigger["color"], trigger["value"]), ("BeforeAttack", "G", 42))
        for update in [dict(param1="G && condition"), dict(targetType=7), dict(conditionTags=[1, 2]),
                       dict(isReversePositive=True), dict(buffTypeString="None"), dict(buffTypeString="InstantDeath")]:
            with self.assertRaises(ValueError):
                translate({**e, **update}, 1)


class NiceChecks(unittest.TestCase):
    def test_function_catalogue(self):
        for name, (kind, factor) in INSTANT.items():
            with self.subTest(name=name):
                f = function(name, 125 if factor else 0)
                v = f["svals"][0]
                if kind in {"TraitDamage", "StatusDamage"}:
                    v.update(Target=-21, Correction=1200)
                elif kind == "TraitCountDamage":
                    v.update(Target=2, TargetList=[2, 5], Value2=1000, Correction=200, ParamAddMaxCount=7)
                elif kind in {"LowHpDamage", "HighHpDamage"}:
                    v.update(Target=1200)
                elif kind in {"ChangeBuffTurns", "ChangeBuffUses"}:
                    v.update(TargetList=[33, -35])
                elif kind == "RemoveStatus":
                    v.update(Value2=0)
                elif kind in {"NPPerTrait", "NPPerBuff", "NPPerTarget"}:
                    f["traitVals"] = [{"id": 3}]
                e = convert_function(f, 1, 1)
                self.assertEqual((e["kind"], e["value"]), (kind, 125 * factor))
                self.assertIn("EffectKind." + kind, effect_code(e))

    def test_buff_catalogue(self):
        for name, (kind, multiplier) in STATES.items():
            with self.subTest(name=name):
                f = function("addState", 1, "ptAll", name)
                f["svals"][0].update(Turn=2, Count=1 if name in {"guts", "upChagetd"} else -1, UnSubState=1)
                f["buffs"][0]["vals"] = [{"id": 7}, {"id": 4}, {"id": 7}]
                f["functvals"] = [{"id": 11}, {"id": -23}]
                f["funcTargetTeam"] = "all"
                e = convert_function(f, 1, 1)
                self.assertEqual((e["kind"], e["value"], e["locked"]), (kind, multiplier, True))
                self.assertEqual(e["traits"], [4, 7])
                self.assertEqual(e["conditions"], [-23, 11])
                self.assertIn("locked: true", effect_code(e))

    def test_oc_is_per_function_per_level(self):
        f = function("gainNp", 100)
        f["svals"].append(dict(Value=110))
        f["svals2"] = [dict(Value=200), dict(Value=220)]
        f["svals3"] = None
        f["svals4"] = [dict(Value=400), dict(Value=440)]
        constant = {**function("gainStar", 1), "svals": [dict(Value=1), dict(Value=9)]}
        source = dict(id=12345678, functions=[f, constant])
        rows = nice_rows(source, 2)
        self.assertEqual([[e["value"] for e in p["effects"]] for p in rows],
                         [[x, 9] for x in (110, 220, 110, 440, 110)])
        f["svals5"] = [dict(Value=50)]
        with self.assertRaisesRegex(ValueError, r"OC5 functions\[0\] missing requested level"):
            nice_rows(source, 2)
        with self.assertRaisesRegex(ValueError, "OC on a skill"):
            nice_rows({**source, "coolDown": [2, 1]}, 2)

    def test_limits_flags_rates_and_units(self):
        def convert(name, **kwargs):
            f = function(name, 0)
            f["svals"] = [kwargs]
            e = convert_function(f, 1, 1)
            effect_code(e)
            return e
        self.assertEqual(convert("subState")["value"], 0)
        self.assertEqual(convert("subState", Value=0, Value2=2)["value"], -2)
        self.assertEqual(convert("subState", Value=1, Value2=4)["value"], 4)
        self.assertTrue(convert("subState", ForceSubState=0)["force"])
        self.assertEqual(convert("instantDeath", Rate=2500, IgnoreDeathRate=1),
                         dict(target="Self", chance=25000, value=0, kind="InstantDeath", ignoreDeathRate=True))
        self.assertEqual(convert("shortenSkill", Value=2, Value2=3)["skillSlot"], 3)
        e = convert("shortenBuffturn", Value=2, TargetList=[45, -11], AllowRemoveBuff=0, IgnoreIndivUnreleaseable=1)
        self.assertEqual((e["value"], e["force"], e["ignoreLocked"]), (-2, True, True))
        e = convert("damageNpIndividualSum", Target=1, TargetList=[22], Value=3000, Value2=900,
                    Correction=150, ParamAddMaxCount=5, IgnoreIndivUnreleaseable=1)
        self.assertEqual((e["scope"], e["bonus"], e["baseMultiplier"], e["limit"]), ("Recipient", 1500, 9000, 5))
        self.assertIn("new CountRule(CountScope.Recipient, 5, 9000)", effect_code(e))
        for name, args in [
                ("damageNpIndividual", dict(Value=1, Target=0, Correction=1)),
                ("subState", dict(Value=1)), ("subState", dict(Value=0, Value2=0)),
                ("forceInstantDeath", dict(Rate=350)), ("shortenSkill", dict(Value=1, Value2=4)),
                ("instantDeath", dict(IgnoreDeathRate=True)), ("extendBuffcount", dict(Value=1, TargetList=[])),
                ("extendBuffturn", dict(Value=1, TargetList=[{"id": 2}])),
                ("gainNpIndividualSum", dict(Value=1)), ("gainHpPer", dict(Value=100001))]:
            with self.subTest(name=name), self.assertRaises(ValueError):
                convert(name, **args)

    def test_overlay_identifiers_and_targets(self):
        base, overlay = load(SOURCE), load(OVERLAY)
        expected = render_overlay(base, overlay)
        self.assertEqual(expected, render_overlay(base, {**overlay, "powers": list(reversed(overlay["powers"]))}))
        self.assertEqual(expected.count("new Effect[][]"), 6)
        # Remapping a large source id does not import descriptive fields or change the base table.
        remapped = deepcopy(overlay)
        first = remapped["powers"][0]
        first["replace"] = first["nice"]["id"]
        first["nice"].update(id=987654321, name="DO_NOT_EMIT", icon="local")
        self.assertEqual(render_overlay(base, remapped), expected)
        for edit in (dict(replace=14), dict(replace=90), dict(replace=25),
                     dict(replace=22), dict(level=11), dict(oc=1)):
            broken = deepcopy(overlay)
            broken["powers"][0].update(edit)
            with self.subTest(edit=edit), self.assertRaises(ValueError):
                render_overlay(base, broken)
        self.assertEqual(base, load(SOURCE))
        self.assertIn("new int[] { 1 }, 5200", render({**base, "fighters": [
            {**base["fighters"][0], "deathRate": 5200}, *base["fighters"][1:]]}))

    def test_reject_bad_metadata(self):
        for update in (dict(followerVals=[{"Value": 12}]), dict(funcquestTvals=[{"id": 5}]),
                       dict(functvals=[{"id": False}]), dict(functvals=[{"id": -2147483648}]),
                       dict(traitVals=[{"id": 2}]), dict(svals=[dict(Value=1, UnSubState=1)])):
            with self.subTest(update=update), self.assertRaises(ValueError):
                convert_function({**function("gainHp", 1), **update}, 1, 1)
        for edit in (dict(vals=[{"id": -1}]), dict(maxRate=500), dict(ckOpIndv=[{"id": 1}])):
            f = function("addState", 150, "self", "upAtk")
            f["buffs"][0].update(edit)
            with self.subTest(edit=edit), self.assertRaises(ValueError):
                convert_function(f, 1, 1)
        for extra in (dict(force=1), dict(ignoreDeathRate=True), dict(scope="Allies"),
                      dict(limit=2), dict(baseMultiplier=5000), dict(conditions=[1] * 65)):
            with self.subTest(extra=extra), self.assertRaises(ValueError):
                effect_code(dict(kind="Defense", target="Self", turns=2, value=100, **extra))

    def test_audit_does_not_treat_partial_support_as_playable(self):
        supported = dict(id=1, functions=[function("gainNp", 10)], name="DO_NOT_EMIT")
        both = dict(id=2, coolDown=[3], functions=[function("gainHp", 10, "ptOne"), function("lossNp", 5, "enemy")])
        mixed = dict(id=3, coolDown=[2], functions=[function("missingOp", 1), function("gainNp", 300)])
        result = audit(dict(skills=[mixed, both], noblePhantasms=[supported]))
        with self.assertRaisesRegex(ValueError, "cannot select an ally"):
            nice_rows(dict(id=4, functions=[function("gainHp", 10, "ptOne")]), 1)
        self.assertEqual((result["accepted"], result["records"], result["mapped"], result["functions"]),
                         (1, 3, 4, 5))
        self.assertNotIn("DO_NOT_EMIT", json.dumps(result))
        self.assertIn("two different target selections", str(result["failures"]))
        self.assertIn("unsupported funcType missingOp", str(result["failures"]))
        self.assertEqual(audit(supported)["accepted"], 1)
        self.assertEqual(audit([supported], level=2)["accepted"], 0)
        overlay = load(OVERLAY)
        overlay["powers"].append(overlay["powers"][0])
        self.assertIn("duplicate replacement", str(audit(overlay)["failures"]))

    def test_activation_filters_groups_and_stack_limits(self):
        f = function("addState", 250, "ptAll", "upTolerance")
        f["buffs"][0].update(buffGroup=32, ckOpIndv=[dict(id=200), dict(id=-201)])
        v = f["svals"][0]
        v.update(Turn=3, Rate=1500, ForceAddState=0, SameBuffLimitNum=2, SameBuffLimitTargetIndividuality=9)
        effect = convert_function(f, 1, 1)
        self.assertEqual(effect["chance"], 15000)
        self.assertTrue(effect["force"])
        self.assertEqual(effect["stateRule"], dict(group=32, opponentTraits=[-201, 200], maxStacks=2, stackTrait=9))
        self.assertIn("new StateRule(group: 32", effect_code(effect))
        del v["SameBuffLimitNum"]
        with self.assertRaisesRegex(ValueError, "stack limit"):
            convert_function(f, 1, 1)
        for options in (dict(group=0), dict(maxStacks=2), dict(group=-1), dict(selfTraits=[100])):
            with self.subTest(options=options), self.assertRaises(ValueError):
                effect_code(dict(kind="Attack", target="Self", value=10, turns=2, stateRule=options))


if __name__ == "__main__":
    unittest.main()
