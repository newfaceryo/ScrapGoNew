"""Translate the supported Atlas Nice function subset to ScrapGo effects, offline."""

TARGETS = {"self": "Self", "ptOne": "Ally", "ptAll": "Allies", "enemy": "Enemy", "enemyAll": "Enemies"}
# Multipliers in Nice are per mille. NP changes already use hundredths of a percent.
INSTANT = {"gainNp": ("NPCharge", 1), "lossNp": ("NPCharge", -1),
           "gainHp": ("HPRecovery", 1), "gainStar": ("StarGen2", 1),
           "lossStar": ("StarGen2", -1), "damageNp": ("ImmediateHurt", 10),
           "damageNpPierce": ("IgnoreDefenseHurt", 10),
           "damageNpIndividual": ("TraitDamage", 10), "damageNpSafe": ("SafeDamage", 10),
           "damageNpStateIndividualFix": ("StatusDamage", 10), "damageNpIndividualSum": ("TraitCountDamage", 10),
           "damageNpHpratioLow": ("LowHpDamage", 10), "damageNpHpratioHigh": ("HighHpDamage", 10),
           "gainMultiplyNp": ("NPScale", 10), "lossMultiplyNp": ("NPScale", -10),
           "gainNpBuffIndividualSum": ("NPPerBuff", 1), "gainNpIndividualSum": ("NPPerTrait", 1),
           "gainNpTargetSum": ("NPPerTarget", 1), "gainNpCriticalstarSum": ("NPPerStar", 1),
           "gainHpPer": ("PercentHeal", 10), "lossHp": ("HpLoss", 1), "lossHpSafe": ("SafeHpLoss", 1),
           "lossHpPer": ("PercentHpLoss", 10), "lossHpPerSafe": ("SafePercentHpLoss", 10),
           "shortenSkill": ("SkillCooldown", -1), "extendSkill": ("SkillCooldown", 1),
           "shortenBuffturn": ("ChangeBuffTurns", -1), "extendBuffturn": ("ChangeBuffTurns", 1),
           "shortenBuffcount": ("ChangeBuffUses", -1), "extendBuffcount": ("ChangeBuffUses", 1),
           "instantDeath": ("InstantDeath", 0), "forceInstantDeath": ("ForceInstantDeath", 0),
           "subState": ("RemoveStatus", 1)}
STATES = {"upAtk": ("Attack", 10), "downAtk": ("Attack", -10),
          "upDefence": ("Defense", 10), "downDefence": ("Defense", -10),
          "upNpdamage": ("NPDamage", 10), "downNpdamage": ("NPDamage", -10),
          "upDropnp": ("NPGain", 10), "upTolerance": ("StateResist", 10),
          "downTolerance": ("StateResist", -10), "guts": ("Guts", 1),
          "upGrantstate": ("StateGrant", 10), "downGrantstate": ("StateGrant", -10),
          "avoidState": ("StateImmune", 0),
          "donotAct": ("Stun", 0), "donotNoble": ("NPSeal", 0), "donotSkill": ("SkillSeal", 0),
          "regainHp": ("HPRegeneration", 1), "regainStar": ("StarPerTurn", 1),
          "regainNp": ("NPChargePerTurn", 1), "upCriticaldamage": ("CriticalDamage", 10),
          "downCriticaldamage": ("CriticalDamage", -10), "avoidance": ("Evade", 0),
          "invincible": ("Invincible", 0), "breakAvoidance": ("IgnoreEvade", 0),
          "upStarweight": ("CriticalStarGather", 10), "downStarweight": ("CriticalStarGather", -10),
          "upChagetd": ("OverchargeUp", 1),
          "addIndividuality": ("AddTrait", 1), "subIndividuality": ("SuppressTrait", 1),
          "upToleranceSubstate": ("RemovalResist", 10), "downToleranceSubstate": ("RemovalResist", -10),
          "upGrantSubstate": ("RemovalGrant", 10), "downGrantSubstate": ("RemovalGrant", -10),
          "avoidInstantdeath": ("DeathImmune", 0),
          "upResistInstantdeath": ("DeathResist", 10), "upNonresistInstantdeath": ("DeathResist", -10),
          "upGrantInstantdeath": ("DeathGrant", 10), "downGrantInstantdeath": ("DeathGrant", -10),
          "upGainHp": ("HPRecoveryGain", 10), "downGainHp": ("HPRecoveryGain", -10),
          "upGivegainHp": ("HealGrant", 10), "downGivegainHp": ("HealGrant", -10)}

SCOPES = ("Recipient", "Allies", "Enemies", "Everyone", "Others")
COUNT_NP = {"NPPerBuff", "NPPerTrait", "NPPerTarget"}
FILTERED_STATES = {"StateGrant", "StateResist", "StateImmune", "RemovalGrant", "RemovalResist"}
EXTRA_FIELDS = {
    "addState": {"UnSubState", "ForceAddState", "SameBuffLimitNum", "SameBuffLimitTargetIndividuality"},
    "TraitDamage": {"Target", "Correction"},
    "StatusDamage": {"Target", "Correction"},
    "TraitCountDamage": {"Target", "TargetList", "Correction", "Value2", "ParamAddMaxCount", "IgnoreIndivUnreleaseable"},
    "NPPerTrait": {"Value2"}, "NPPerTarget": {"Value2"}, "NPPerStar": {"Value2"},
    "HighHpDamage": {"Target"}, "LowHpDamage": {"Target"},
    "SkillCooldown": {"Value2"},
    "RemoveStatus": {"Value2", "ForceSubState"},
    "InstantDeath": {"IgnoreDeathRate"},
    "ChangeBuffTurns": {"TargetList", "AllowRemoveBuff", "IgnoreIndivUnreleaseable"},
    "ChangeBuffUses": {"TargetList", "AllowRemoveBuff", "IgnoreIndivUnreleaseable"},
}


def require(ok, error):
    if not ok:
        raise ValueError(error)


def integer(value, lo, hi, field):
    require(type(value) is int and lo <= value <= hi, f"{field} outside {lo}..{hi}: {value!r}")
    return value


def simple(record, fields):
    require(isinstance(record, dict), "expected object")
    for key in fields:
        require(not record.get(key), f"unsupported {key}")


def trait_ids(values, *, objects=False, signed=True):
    require(isinstance(values, list) and len(values) <= 64, "expected at most 64 traits")
    if objects:
        require(all(isinstance(t, dict) and "id" in t for t in values), "expected NiceTrait objects")
        values = [t["id"] for t in values]
    for value in values:
        integer(value, -2147483647 if signed else 1, 2147483647, "trait")
        require(value != 0, "zero trait")
    return sorted(set(values))


def flag(v, key, *, presence=False):
    if key not in v:
        return False
    val = integer(v[key], 0, 1, key)
    return presence or val == 1


def state_rules(buff, v, op):
    group = integer(buff.get("buffGroup", 0), 0, 2147483647, "buffGroup")
    rules = {"group": group} if group else {}
    if "SameBuffLimitNum" in v or "SameBuffLimitTargetIndividuality" in v:
        rules["stackTrait"] = integer(v.get("SameBuffLimitTargetIndividuality"), 1, 2147483647, "stack trait")
        rules["maxStacks"] = integer(v.get("SameBuffLimitNum"), 1, 1000000, "stack limit")
    for src, dest in (("ckSelfIndv", "selfTraits"), ("ckOpIndv", "opponentTraits")):
        if op not in FILTERED_STATES:
            simple(buff, (src,))
        ids = trait_ids(buff.get(src, []), objects=True)
        if ids:
            rules[dest] = ids
    return rules


def convert_function(f, level, oc):
    integer(level, 1, 10, "level")
    integer(oc, 1, 5, "oc")
    simple(f, ("overWriteTvalsList", "funcquestTvals", "script", "funcGroup", "followerVals"))
    require(f.get("funcTargetTeam") in ("player", "playerAndEnemy", "all"), "unsupported or missing funcTargetTeam")
    target = f.get("funcTargetType")
    require(target in TARGETS, f"unsupported funcTargetType {target}")
    kind = f["funcType"]
    require(kind in INSTANT or kind == "addState", f"unsupported funcType {kind}")
    # Laplace's getDataVals falls back per function to the first row, never to the previous OC.
    rows = f.get("svals" + str(oc)) if oc > 1 else None
    if rows is None:
        rows = f["svals"]
    require(isinstance(rows, list) and 1 <= level <= len(rows), "missing requested level")
    v = rows[level - 1]
    require(isinstance(v, dict), "expected svals object")
    op, multiplier = INSTANT.get(kind, ("addState", 0))
    if op not in COUNT_NP | {"RemoveStatus"}:
        simple(f, ("traitVals",))
    extra = set(v) - {"Value", "Rate", "Count", "Turn"} - EXTRA_FIELDS.get(op, set())
    require(not extra, f"unsupported svals fields: {sorted(extra)}")
    full_rate = op in {"addState", "InstantDeath", "RemoveStatus"}
    chance = integer(v.get("Rate", 1000), 0, 100000 if full_rate else 1000, "Rate") * 10
    effect = {"target": TARGETS[target], "chance": chance}
    conditions = trait_ids(f.get("functvals", []), objects=True)
    if conditions:
        effect["conditions"] = conditions
    if kind == "addState":
        require(isinstance(f["buffs"], list) and len(f["buffs"]) == 1, "addState expects one buff")
        buff = f["buffs"][0]
        simple(buff, ("script", "originalScript", "maxRate"))
        name = buff["type"]
        require(name in STATES, f"unsupported buff type {name}")
        op, multiplier = STATES[name]
        rules = state_rules(buff, v, op)
        if rules:
            effect["stateRule"] = rules
        if flag(v, "ForceAddState", presence=True):
            effect["force"] = True
        traits = trait_ids(buff.get("vals", []), objects=True, signed=False)
        if traits:
            effect["traits"] = traits
        if flag(v, "UnSubState"):
            effect["locked"] = True
        for src, dest in (("Count", "uses"), ("Turn", "turns")):
            n = integer(v.get(src, -1), -1, 99, src)
            require(n != 0, f"ambiguous zero {src}")
            if n > 0:
                effect[dest] = n
    else:
        simple(f, ("buffs",))
        require(all(v.get(k, -1) == -1 for k in ("Count", "Turn")), "duration on instant effect")
    if op in {"TraitDamage", "StatusDamage"}:
        effect["traits"] = trait_ids([v.get("Target")])
        effect["bonus"] = integer(v.get("Correction"), 0, 100000, "Correction") * 10
    elif op == "TraitCountDamage":
        side = integer(v.get("Target"), 0, 2, "Target")
        effect["scope"] = "Recipient" if side == 1 else "Source"
        effect["traits"] = trait_ids(v.get("TargetList"))
        require(effect["traits"], "missing TargetList")
        effect["baseMultiplier"] = integer(v.get("Value2"), 0, 100000, "Value2") * 10
        effect["bonus"] = integer(v.get("Correction"), 0, 100000, "Correction") * 10
        effect["limit"] = integer(v.get("ParamAddMaxCount", 0), 0, 1000000, "ParamAddMaxCount")
        effect["ignoreLocked"] = flag(v, "IgnoreIndivUnreleaseable")
    elif op in COUNT_NP:
        effect["traits"] = trait_ids(f.get("traitVals"), objects=True)
        require(effect["traits"], "empty NP count filter")
        effect["scope"] = SCOPES[integer(v.get("Value2", 0), 0, 4, "Value2")]
    elif op == "NPPerStar" and "Value2" in v:
        effect["limit"] = integer(v["Value2"], 1, 1000000, "Value2")
    elif op in {"LowHpDamage", "HighHpDamage"}:
        effect["bonus"] = integer(v.get("Target"), 0, 100000, "Target") * 10
    elif op == "SkillCooldown":
        effect["skillSlot"] = integer(v.get("Value2", 0), 0, 3, "Value2")
    elif op == "InstantDeath":
        effect["ignoreDeathRate"] = flag(v, "IgnoreDeathRate")
    elif op == "ForceInstantDeath":
        require(chance == 10000, "forced death cannot specify probability")
    elif op == "RemoveStatus":
        effect["traits"] = trait_ids(f.get("traitVals", []), objects=True)
        effect["force"] = flag(v, "ForceSubState", presence=True)
        # Only paired limits have a defined bound. No limits means newest first, all matches.
        oldest = integer(v.get("Value", 0), 0, 1000000, "Value")
        newest = integer(v.get("Value2", 0), 0, 1000000, "Value2")
        if "Value2" in v:
            require("Value" in v and oldest + newest > 0, "ambiguous subState limit")
        else:
            require(oldest == 0, "unbounded oldest-first subState is unsupported")
        effect.update(kind=op, value=max(oldest, newest) if oldest else -newest)
        return effect
    elif op in {"ChangeBuffTurns", "ChangeBuffUses"}:
        effect["traits"] = trait_ids(v.get("TargetList"))
        require(effect["traits"], "missing TargetList")
        effect["force"] = flag(v, "AllowRemoveBuff", presence=True)
        effect["ignoreLocked"] = flag(v, "IgnoreIndivUnreleaseable")
    raw = v.get("Value", 0 if multiplier == 0 else None)
    value = integer(raw, 0, 1000000, "Value") * multiplier
    effect.update(kind=op, value=integer(value, -1000000, 1000000, "scaled Value"))
    return effect


def convert_record(record, level=1, oc=1):
    integer(level, 1, 10, "level")
    integer(oc, 1, 5, "oc")
    simple(record, ("script", "groupOverwrites", "extraPassive", "skillAdd"))
    cooldown = record.get("coolDown")
    if cooldown is not None:
        require(isinstance(cooldown, list) and len(cooldown) >= level, "missing cooldown level")
        integer(cooldown[level - 1], 0, 99, "cooldown")
    require(isinstance(record["functions"], list) and len(record["functions"]) <= 32, "expected up to 32 functions")
    effects = []
    for i, f in enumerate(record["functions"]):
        try:
            effects.append(convert_function(f, level, oc))
        except (TypeError, KeyError, ValueError) as error:
            raise ValueError(f"functions[{i}] {error}") from error
    require(effects, "no functions")
    return {"id": record["id"], "cooldown": cooldown[level - 1] if cooldown is not None else 0,
            "effects": effects}
