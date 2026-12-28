using System;
using System.Collections.Generic;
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
        ImmediateHurt = 100, HPRecovery, NPCharge, StarGen2, DebuffCleanse, BuffRemoval,
        ForceInstantDeath, IgnoreDefenseHurt
    }

    public enum Target { Self, Ally, Allies, Enemy, Enemies }
    public enum Timing { None, BeforeAttack, Revived, MainEnd, AfterDamage }

    // Percentages are basis points. NP uses hundredths of a bar percent (10000 = one bar).
    public sealed class Effect
    {
        public readonly EffectKind Kind;
        public readonly Target Target;
        public readonly int Value, Turns, Uses, Chance, Tag;
        public readonly Timing When;
        public readonly char Color;
        public readonly bool Locked;
        public bool Persistent => Kind < EffectKind.ImmediateHurt;
        public bool Periodic => Kind >= EffectKind.HPRegeneration && Kind <= EffectKind.Curse;
        public bool Negative => Kind switch
        {
            EffectKind.Stun or EffectKind.NPSeal or EffectKind.SkillSeal or
            EffectKind.Poison or EffectKind.Burn or EffectKind.Curse => true,
            EffectKind.ArtsCorrection or EffectKind.QuickCorrection or EffectKind.BusterCorrection => Value > 0,
            _ => Value < 0
        };

        public Effect(EffectKind kind, Target target, int value = 0, int turns = 0, int uses = 0,
            int chance = 10000, Timing when = Timing.None, char color = '-', bool locked = false, int tag = 0)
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
            if (!Enum.IsDefined(typeof(EffectKind), kind) || !Enum.IsDefined(typeof(Target), target) ||
                !Enum.IsDefined(typeof(Timing), when) || turns < 0 || turns > 99 || uses < 0 || uses > 99 ||
                chance < 0 || chance > 10000 || value < -1000000 || value > 1000000 || tag < 0 ||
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

        internal string Canonical() => FormattableString.Invariant(
            $"{(int)Kind},{(int)Target},{Value},{Turns},{Uses},{Chance},{(int)When},{Color},{(Locked ? 1 : 0)},{Tag}");
    }

    public sealed class Power
    {
        public readonly int Id, Cooldown;
        public readonly IReadOnlyList<Effect> Effects;
        public readonly Target Selection;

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
        public readonly int Id, MaxHp, Attack, Special;
        public readonly string Cards;
        public readonly char SpecialColor;
        public readonly IReadOnlyList<int> Skills, Tags;

        public Fighter(int id, int maxHp, int attack, string cards, char specialColor, int special,
            int[] skills, params int[] tags)
        {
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
            var s = new StringBuilder(Version);
            foreach (var p in powers.Values.OrderBy(p => p.Id))
            {
                s.Append(FormattableString.Invariant($"|p{p.Id},{p.Cooldown}"));
                foreach (var e in p.Effects)
                {
                    if (e.Kind == EffectKind.Trigger) Get(e.Value);
                    s.Append('/').Append(e.Canonical());
                }
            }
            foreach (var f in Lineup)
            {
                Get(f.Special);
                s.Append(FormattableString.Invariant($"|u{f.Id},{f.MaxHp},{f.Attack},{f.Cards},{f.SpecialColor},{f.Special}"));
                foreach (int id in f.Skills) s.Append(FormattableString.Invariant($"/s{Get(id).Id}"));
                foreach (int tag in f.Tags) s.Append(FormattableString.Invariant($"/t{tag}"));
            }
            Canonical = s.ToString();
        }

        public Power Get(int id) => powers.TryGetValue(id, out var p) ? p :
            throw new ArgumentException("Unknown power " + id);
    }
}
