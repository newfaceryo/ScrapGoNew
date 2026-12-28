"""Translate the supported Atlas Nice function subset to ScrapGo effects, offline."""

TARGETS = {"self": "Self", "ptOne": "Ally", "ptAll": "Allies", "enemy": "Enemy", "enemyAll": "Enemies"}
# Multipliers in Nice are per mille. NP changes already use hundredths of a percent.
INSTANT = {"gainNp": ("NPCharge", 1), "lossNp": ("NPCharge", -1),
           "gainHp": ("HPRecovery", 1), "gainStar": ("StarGen2", 1),
           "lossStar": ("StarGen2", -1), "damageNp": ("ImmediateHurt", 10),
           "damageNpPierce": ("IgnoreDefenseHurt", 10)}
STATES = {"upAtk": ("Attack", 10), "downAtk": ("Attack", -10),
          "upDefence": ("Defense", 10), "downDefence": ("Defense", -10),
          "upNpdamage": ("NPDamage", 10), "downNpdamage": ("NPDamage", -10),
          "upDropnp": ("NPGain", 10), "upTolerance": ("DebuffResist", 10),
          "downTolerance": ("DebuffResist", -10), "guts": ("Guts", 1),
          "donotAct": ("Stun", 0), "donotNoble": ("NPSeal", 0), "donotSkill": ("SkillSeal", 0),
          "regainHp": ("HPRegeneration", 1), "regainStar": ("StarPerTurn", 1),
          "regainNp": ("NPChargePerTurn", 1), "upCriticaldamage": ("CriticalDamage", 10),
          "downCriticaldamage": ("CriticalDamage", -10), "avoidance": ("Evade", 0),
          "invincible": ("Invincible", 0), "breakAvoidance": ("IgnoreEvade", 0),
          "upStarweight": ("CriticalStarGather", 10), "downStarweight": ("CriticalStarGather", -10)}


def require(ok, error):
    if not ok:
        raise ValueError(error)


def integer(value, lo, hi, field):
    require(type(value) is int and lo <= value <= hi, f"{field} outside {lo}..{hi}: {value!r}")
    return value


def simple(record, fields):
    for key in fields:
        require(not record.get(key), f"unsupported {key}")


def convert_function(f, level, oc):
    require(f.get("funcTargetTeam") in ("player", "playerAndEnemy"), "unsupported or missing funcTargetTeam")
    target = f.get("funcTargetType")
    require(target in TARGETS, f"unsupported funcTargetType {target}")
    simple(f, ("functvals", "overWriteTvalsList", "funcquestTvals", "script", "funcGroup", "traitVals"))
    kind = f["funcType"]
    require(kind in INSTANT or kind == "addState", f"unsupported funcType {kind}")
    rows = f.get("svals" + str(oc)) if oc > 1 else None
    if not rows:
        require(oc == 1 or not any(f.get(f"svals{i}") for i in range(2, 6)), "missing requested OC row")
        rows = f["svals"]
    require(isinstance(rows, list) and 1 <= level <= len(rows), "missing requested level")
    v = rows[level - 1]
    extra = set(v) - {"Value", "Rate", "Count", "Turn"}
    require(not extra, f"unsupported svals fields: {sorted(extra)}")
    chance = integer(v.get("Rate", 1000), 0, 1000, "Rate") * 10
    effect = {"target": TARGETS[target], "chance": chance}
    if kind == "addState":
        require(len(f["buffs"]) == 1, "addState expects one buff")
        buff = f["buffs"][0]
        simple(buff, ("script", "originalScript", "ckSelfIndv", "ckOpIndv", "buffGroup"))
        name = buff["type"]
        require(name in STATES, f"unsupported buff type {name}")
        op, multiplier = STATES[name]
        for src, dest in (("Count", "uses"), ("Turn", "turns")):
            n = integer(v.get(src, -1), -1, 99, src)
            require(n != 0, f"ambiguous zero {src}")
            if n > 0:
                effect[dest] = n
    else:
        simple(f, ("buffs",))
        require(all(v.get(k, -1) == -1 for k in ("Count", "Turn")), "duration on instant effect")
        op, multiplier = INSTANT[kind]
    raw = v.get("Value", 0 if multiplier == 0 else None)
    effect.update(kind=op, value=integer(raw, 0, 1000000, "Value") * multiplier)
    return effect


def convert_record(record, level=1, oc=1):
    integer(level, 1, 10, "level")
    integer(oc, 1, 5, "oc")
    simple(record, ("script", "groupOverwrites", "extraPassive", "skillAdd"))
    cooldown = record.get("coolDown")
    if cooldown is not None:
        require(isinstance(cooldown, list) and len(cooldown) >= level, "missing cooldown level")
    effects = []
    for i, f in enumerate(record["functions"]):
        try:
            effects.append(convert_function(f, level, oc))
        except (TypeError, KeyError, ValueError) as error:
            raise ValueError(f"functions[{i}] {error}") from error
    require(effects, "no functions")
    return {"id": record["id"], "cooldown": cooldown[level - 1] if cooldown is not None else 0,
            "effects": effects}
