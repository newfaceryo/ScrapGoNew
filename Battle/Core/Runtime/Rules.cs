using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ScrapGo.Battle
{
    public enum EffectKind
    {
        Attack, Defense, BusterPerformance, ArtsCorrection, QuickCorrection, NPDamage, NPGain,
        DebuffResist, Guts, NPSeal, Stun, Trigger, SkillSeal, DebuffImmunity, StrengthUp,
        ArtsPerformance, QuickPerformance, BusterCorrection, CriticalDamage, CriticalStarGather,
        StarDrop, Evade, Invincible, IgnoreEvade, DamageReceivedMinus, DamageDealtPlus, HPRecoveryGain,
        HPRegeneration, NPChargePerTurn, StarPerTurn, Poison, Burn, Curse,
        OverchargeUp, RemovalResist, RemovalGrant, DeathResist, DeathGrant, DeathImmune, HealGrant,
        AddTrait, SuppressTrait, StateGrant, StateResist, StateImmune,
        ImmediateHurt = 100, HPRecovery, NPCharge, StarGen2, DebuffCleanse, BuffRemoval,
        ForceInstantDeath, IgnoreDefenseHurt,
        TraitDamage, LowHpDamage, HighHpDamage, SafeDamage, SkillCooldown, NPScale,
        PercentHeal, HpLoss, SafeHpLoss, PercentHpLoss, SafePercentHpLoss, InstantDeath,
        RemoveStatus, ChangeBuffTurns, ChangeBuffUses, StatusDamage, TraitCountDamage,
        NPPerBuff, NPPerTrait, NPPerTarget, NPPerStar
    }

    public enum Target { Self, Ally, Allies, Enemy, Enemies }
    public enum Timing { None, BeforeAttack, Revived, MainEnd, AfterDamage }
    public enum CountScope { Recipient, Allies, Enemies, Everyone, Others, Source }

    // The group and stack cap constrain registration. Filters constrain subsequent modifier use.
    public sealed class StateRule
    {
        public readonly int Group, StackTrait, MaxStacks;
        public readonly IReadOnlyList<int> SelfTraits, OpponentTraits;
        internal bool Filtered => SelfTraits.Count != 0 || OpponentTraits.Count != 0;

        public StateRule(int group = 0, int stackTrait = 0, int maxStacks = 0,
            int[] selfTraits = null, int[] opponentTraits = null)
        {
            Group = group;
            StackTrait = stackTrait;
            MaxStacks = maxStacks;
            SelfTraits = Effect.Freeze(selfTraits);
            OpponentTraits = Effect.Freeze(opponentTraits);
            if (group < 0 || stackTrait < 0 || maxStacks < 0 || maxStacks > 1000000 ||
                (stackTrait == 0) != (maxStacks == 0) || (group == 0 && maxStacks == 0 && !Filtered))
                throw new ArgumentException("Invalid state rule");
        }
    }

    public readonly struct CountRule
    {
        public readonly CountScope Scope;
        public readonly int Limit, BaseMultiplier;

        public CountRule(CountScope scope, int limit = 0, int baseMultiplier = 0)
        {
            if (!Enum.IsDefined(typeof(CountScope), scope) || limit < 0 || limit > 1000000 ||
                baseMultiplier < 0 || baseMultiplier > 1000000) throw new ArgumentException("Invalid count rule");
            Scope = scope;
            Limit = limit;
            BaseMultiplier = baseMultiplier;
        }
    }

    // Percentages are basis points. NP uses hundredths of a bar percent (10000 = one bar).
    public sealed class Effect
    {
        public readonly EffectKind Kind;
        public readonly Target Target;
        public readonly int Value, Turns, Uses, Chance, Tag;
        public readonly Timing When;
        public readonly char Color;
        public readonly bool Locked;
        // Traits describe a status, or select statuses for a dispel/duration change.
        // Conditions select recipients, independent of a conditional damage bonus.
        public readonly IReadOnlyList<int> Traits, Conditions;
        public readonly int Bonus, SkillSlot;
        public readonly CountRule Count;
        public readonly StateRule StateRule;
        public readonly bool Force, IgnoreLocked, IgnoreDeathRate;
        public bool Persistent => Kind < EffectKind.ImmediateHurt;
        public bool Periodic => Kind >= EffectKind.HPRegeneration && Kind <= EffectKind.Curse;
        public bool Negative => Kind switch
        {
            EffectKind.Stun or EffectKind.NPSeal or EffectKind.SkillSeal or
            EffectKind.Poison or EffectKind.Burn or EffectKind.Curse or EffectKind.HpLoss or
            EffectKind.SafeHpLoss or EffectKind.PercentHpLoss or EffectKind.SafePercentHpLoss or EffectKind.SuppressTrait => true,
            EffectKind.ArtsCorrection or EffectKind.QuickCorrection or EffectKind.BusterCorrection => Value > 0,
            _ => Value < 0
        };

        public Effect(EffectKind kind, Target target, int value = 0, int turns = 0, int uses = 0,
            int chance = 10000, Timing when = Timing.None, char color = '-', bool locked = false, int tag = 0,
            int[] traits = null, int[] conditions = null, int bonus = 0, int skillSlot = 0,
            bool force = false, bool ignoreLocked = false, bool ignoreDeathRate = false, CountRule count = default,
            StateRule stateRule = null)
        {
            Kind = kind;
            Target = target;
            Value = value;
            Turns = turns;
            Uses = uses;
            Chance = chance;
            When = when;
            Color = color;
            Locked = locked;
            Tag = tag;
            Traits = Freeze(traits);
            Conditions = Freeze(conditions);
            Bonus = bonus;
            SkillSlot = skillSlot;
            Force = force;
            IgnoreLocked = ignoreLocked;
            IgnoreDeathRate = ignoreDeathRate;
            Count = count;
            StateRule = stateRule;
            if (stateRule != null && (!Persistent || (stateRule.Filtered &&
                kind is not (EffectKind.StateGrant or EffectKind.StateResist or EffectKind.StateImmune
                    or EffectKind.RemovalGrant or EffectKind.RemovalResist))))
                throw new ArgumentException("Unsupported state rule: " + kind);
            bool adjust = kind is EffectKind.ChangeBuffTurns or EffectKind.ChangeBuffUses;
            bool specific = kind is EffectKind.TraitDamage or EffectKind.StatusDamage;
            bool scales = kind == EffectKind.TraitCountDamage;
            bool bonusDamage = specific || scales || kind is EffectKind.LowHpDamage or EffectKind.HighHpDamage;
            bool perUnit = kind is EffectKind.NPPerTrait or EffectKind.NPPerTarget;
            bool counted = scales || perUnit || kind == EffectKind.NPPerBuff;
            if ((count.Scope == CountScope.Source && !scales) ||
                (count.Scope != CountScope.Recipient && count.Scope != CountScope.Source && !perUnit) ||
                (count.Limit != 0 && !scales && kind != EffectKind.NPPerStar) ||
                (count.BaseMultiplier != 0 && !scales) || (counted && Traits.Count == 0) ||
                ((counted || kind == EffectKind.NPPerStar) && value <= 0) ||
                ((kind is EffectKind.AddTrait or EffectKind.SuppressTrait) && (value < 1 || uses != 0)))
                throw new ArgumentException("Invalid trait/count rule: " + kind);
            if (bonus < 0 || bonus > 1000000 || (!bonusDamage && bonus != 0) ||
                (specific && Traits.Count != 1) ||
                (Traits.Count > 0 && !Persistent && !adjust && !specific && !counted && kind != EffectKind.RemoveStatus) ||
                (Persistent && Traits.Any(t => t < 0)) ||
                (adjust && (Traits.Count == 0 || value == 0 || Math.Abs((long)value) > 999)) ||
                (force && !Persistent && !adjust && kind != EffectKind.RemoveStatus) ||
                (ignoreDeathRate && kind != EffectKind.InstantDeath) ||
                (ignoreLocked && !adjust && !scales) || skillSlot < 0 || skillSlot > 3 ||
                (skillSlot != 0 && kind != EffectKind.SkillCooldown) ||
                (kind == EffectKind.SkillCooldown && Math.Abs((long)value) > 999) ||
                (kind == EffectKind.OverchargeUp && (value < 1 || value > 5)) ||
                ((bonusDamage || kind is EffectKind.SafeDamage or EffectKind.PercentHeal or EffectKind.HpLoss
                    or EffectKind.SafeHpLoss or EffectKind.PercentHpLoss or EffectKind.SafePercentHpLoss) && value <= 0) ||
                ((kind is EffectKind.DeathImmune or EffectKind.InstantDeath or EffectKind.StateImmune) && value != 0))
                throw new ArgumentException("Invalid effect parameters: " + kind);
            if (!Enum.IsDefined(typeof(EffectKind), kind) || !Enum.IsDefined(typeof(Target), target) ||
                !Enum.IsDefined(typeof(Timing), when) || turns < 0 || turns > 99 || uses < 0 || uses > 99 ||
                chance < 0 || chance > (Persistent || kind is EffectKind.InstantDeath or EffectKind.RemoveStatus ? 1000000 : 10000) ||
                value < -1000000 || value > 1000000 || tag < 0 ||
                Persistent != (turns + uses > 0) || (locked && !Persistent) ||
                (kind == EffectKind.Trigger) != (when != Timing.None) ||
                (color != '-' && (when != Timing.BeforeAttack || "RGB".IndexOf(color) < 0)) ||
                (kind == EffectKind.Guts && (uses == 0 || value <= 0)) ||
                ((kind is EffectKind.Stun or EffectKind.NPSeal or EffectKind.SkillSeal) && uses > 0) ||
                ((Periodic || kind is EffectKind.HPRecovery or EffectKind.ImmediateHurt or EffectKind.Trigger
                    or EffectKind.IgnoreDefenseHurt) && value <= 0) ||
                ((kind is EffectKind.Stun or EffectKind.NPSeal or EffectKind.SkillSeal or EffectKind.ForceInstantDeath
                    or EffectKind.BuffRemoval or EffectKind.DebuffCleanse or EffectKind.Evade or EffectKind.Invincible
                    or EffectKind.IgnoreEvade or EffectKind.DebuffImmunity) && value != 0))
                throw new ArgumentException("Invalid effect: " + kind);
        }

        internal static IReadOnlyList<int> Freeze(int[] values)
        {
            if (values == null) return Array.Empty<int>();
            if (values.Length > 64 || values.Any(t => t == 0 || t == int.MinValue))
                throw new ArgumentException("Invalid traits");
            return Array.AsReadOnly(values.Distinct().OrderBy(t => t).ToArray());
        }

        internal bool Extended => Kind > EffectKind.IgnoreDefenseHurt ||
            (Kind > EffectKind.Curse && Persistent) || Traits.Count > 0 || Conditions.Count > 0 ||
            StateRule != null || Chance > BattleRules.Scale || Force;

        internal string Canonical()
        {
            string key = FormattableString.Invariant(
                $"{(int)Kind},{(int)Target},{Value},{Turns},{Uses},{Chance},{(int)When},{Color},{(Locked ? 1 : 0)},{Tag}");
            if (!Extended) return key;
            string List(IReadOnlyList<int> ids) => string.Join(",", ids.Select(x => x.ToString(CultureInfo.InvariantCulture)));
            key += FormattableString.Invariant(
                $":{Bonus},{SkillSlot},{(Force ? 1 : 0)},{(IgnoreLocked ? 1 : 0)},{(IgnoreDeathRate ? 1 : 0)}:{List(Traits)}:{List(Conditions)}");
            if (Count.Scope != CountScope.Recipient || Count.Limit != 0 || Count.BaseMultiplier != 0)
                key += FormattableString.Invariant($":{(int)Count.Scope},{Count.Limit},{Count.BaseMultiplier}");
            if (StateRule != null)
                key += FormattableString.Invariant(
                    $":g{StateRule.Group},{StateRule.StackTrait},{StateRule.MaxStacks}:{List(StateRule.SelfTraits)}:{List(StateRule.OpponentTraits)}");
            return key;
        }
    }

    public sealed class Power
    {
        public readonly int Id, Cooldown;
        public readonly IReadOnlyList<Effect> Effects;
        public readonly Target Selection;
        private readonly IReadOnlyList<Effect>[] stages;
        public bool HasStages => stages != null;

        // Missing OC rows fall back to the first row per function in the content compiler.
        public IReadOnlyList<Effect> AtCharge(int stage)
        {
            if (stage < 1 || stage > 5) throw new ArgumentOutOfRangeException(nameof(stage));
            return stages == null ? Effects : stages[stage - 1];
        }

        public Power(int id, Effect[][] rows) : this(id, 0,
            rows != null && rows.Length == 5 ? rows[0] : throw new ArgumentException("Expected five OC rows"))
        {
            stages = new IReadOnlyList<Effect>[5];
            stages[0] = Effects;
            for (int i = 1; i < stages.Length; i++)
            {
                var row = new Power(id, 0, rows[i]);
                if (row.Effects.Count != Effects.Count || row.Effects.Where((e, j) =>
                    e.Kind != Effects[j].Kind || e.Target != Effects[j].Target).Any())
                    throw new ArgumentException("OC cannot change the function list");
                stages[i] = row.Effects;
            }
        }

        public Power(int id, int cooldown, params Effect[] effects)
        {
            if (id < 1 || cooldown < 0 || cooldown > 99 || effects == null || effects.Length == 0 ||
                effects.Length > 32 || effects.Any(e => e == null))
                throw new ArgumentException("Invalid power");
            Id = id;
            Cooldown = cooldown;
            Effects = Array.AsReadOnly((Effect[])effects.Clone());
            foreach (var e in Effects)
            {
                if (e.Target != Target.Enemy && e.Target != Target.Ally) continue;
                if (Selection != Target.Self && Selection != e.Target)
                    throw new ArgumentException("A power cannot select two different targets");
                Selection = e.Target;
            }
        }
    }

    public sealed class Fighter
    {
        public readonly int Id, MaxHp, Attack, Special, DeathRate;
        public readonly string Cards;
        public readonly char SpecialColor;
        public readonly IReadOnlyList<int> Skills, Tags;

        public Fighter(int id, int maxHp, int attack, string cards, char specialColor, int special,
            int[] skills, params int[] tags)
            : this(id, maxHp, attack, cards, specialColor, special, skills, tags, BattleRules.Scale) { }

        public Fighter(int id, int maxHp, int attack, string cards, char specialColor, int special,
            int[] skills, int[] tags, int deathRate)
        {
            if (deathRate < 0 || deathRate > BattleRules.Scale) throw new ArgumentException("Invalid death rate");
            DeathRate = deathRate;
            if (id < 1 || maxHp < 1 || maxHp > 1000000 || attack < 1 || attack > 100000 ||
                cards == null || cards.Length != 5 || cards.Any(c => "RGB".IndexOf(c) < 0) ||
                "RGB".IndexOf(specialColor) < 0 || skills == null || skills.Length > 3 ||
                skills.Distinct().Count() != skills.Length || tags == null || tags.Any(t => t <= 0))
                throw new ArgumentException("Invalid fighter");
            Id = id;
            MaxHp = maxHp;
            Attack = attack;
            Cards = cards;
            SpecialColor = specialColor;
            Special = special;
            Skills = Array.AsReadOnly((int[])skills.Clone());
            Tags = Array.AsReadOnly(tags.Distinct().OrderBy(t => t).ToArray());
        }
    }

    public sealed class BattleRules
    {
        public const string Version = "scrapgo-battle-v1";
        public const string ExtendedVersion = "scrapgo-battle-v2";
        public readonly bool Extended;
        public const int Scale = 10000, MaxNp = 30000, MaxRounds = 30;
        public readonly IReadOnlyList<Fighter> Lineup;
        public readonly string Canonical;
        private readonly Dictionary<int, Power> powers = new Dictionary<int, Power>();

        public BattleRules(IEnumerable<Power> definitions, params Fighter[] lineup)
        {
            if (lineup == null || lineup.Length != 6 || lineup.Any(f => f == null))
                throw new ArgumentException("Expected A1-A3 then B1-B3");
            Lineup = Array.AsReadOnly((Fighter[])lineup.Clone());
            foreach (var power in definitions) powers.Add(power.Id, power);
            Extended = Lineup.Any(f => f.DeathRate != Scale) ||
                powers.Values.Any(p => p.HasStages || p.Effects.Any(e => e.Extended));
            var s = new StringBuilder(Extended ? ExtendedVersion : Version);
            foreach (var p in powers.Values.OrderBy(p => p.Id))
            {
                s.Append(FormattableString.Invariant($"|p{p.Id},{p.Cooldown}"));
                for (int stage = 1; stage <= (p.HasStages ? 5 : 1); stage++)
                {
                    if (stage > 1) s.Append("/oc").Append((char)('0' + stage));
                    foreach (var e in p.AtCharge(stage))
                    {
                        if (e.Kind == EffectKind.Trigger && Get(e.Value).HasStages)
                            throw new ArgumentException("OC rows require a special");
                        s.Append('/').Append(e.Canonical());
                    }
                }
            }
            foreach (var f in Lineup)
            {
                Get(f.Special);
                s.Append(FormattableString.Invariant($"|u{f.Id},{f.MaxHp},{f.Attack},{f.Cards},{f.SpecialColor},{f.Special}"));
                foreach (int id in f.Skills)
                {
                    if (Get(id).HasStages) throw new ArgumentException("OC rows require a special");
                    s.Append(FormattableString.Invariant($"/s{id}"));
                }
                foreach (int tag in f.Tags) s.Append(FormattableString.Invariant($"/t{tag}"));
                if (f.DeathRate != Scale) s.Append(FormattableString.Invariant($"/d{f.DeathRate}"));
            }
            Canonical = s.ToString();
        }

        public Power Get(int id) => powers.TryGetValue(id, out var p) ? p :
            throw new ArgumentException("Unknown power " + id);

        public BattleRules SwapTeams() => new BattleRules(powers.Values,
            Lineup.Skip(3).Concat(Lineup.Take(3)).ToArray());

        public BattleRules ReplacePowers(params Power[] replacements)
        {
            var updated = new Dictionary<int, Power>(powers);
            foreach (var p in replacements.ToDictionary(p => p.Id).Values)
                updated[Get(p.Id).Id] = p;
            return new BattleRules(updated.Values, Lineup.ToArray());
        }
    }
}
