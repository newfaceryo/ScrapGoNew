"""Use original, numeric fixtures only. Never reads a network service or private game files."""
from copy import deepcopy
import json
from pathlib import Path
import sys
import unittest

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "Tools/Content"))
from build_rules import SOURCE, effect_code, no_duplicates, render
from legacy import translate
from nice import convert_record, convert_function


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
                       dict(isReversePositive=True), dict(buffTypeString="None")]:
            with self.assertRaises(ValueError):
                translate({**e, **update}, 1)


if __name__ == "__main__":
    unittest.main()
