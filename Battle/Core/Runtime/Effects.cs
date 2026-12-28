using System;
using System.Collections.Generic;
using System.Linq;
using static ScrapGo.Battle.BattleRules;
using static ScrapGo.Battle.EffectKind;

namespace ScrapGo.Battle
{
    internal sealed partial class Resolution
    {
        private readonly List<int> callPath = new List<int>();
        private int operations;

        private InvalidOperationException Limit(string message) =>
            new InvalidOperationException(message + " at slot " + slot + " in powers " + string.Join(" -> ", callPath));

        // Active skills, specials and triggered powers all use the same ordered list.
        private void Cast(Unit owner, Unit selected, Power power, char specialColor, int charge = 1)
        {
            int parent = powerId, parentIndex = effectIndex;
            callPath.Add(power.Id);
            if (callPath.Count > 16) throw Limit("Trigger depth");
            powerId = power.Id;
            var effects = power.AtCharge(charge);
            for (int i = 0; i < effects.Count; i++)
            {
                effectIndex = i;
                var e = effects[i];
                // One use of an attack buff covers the whole damage function, including AoE.
                var used = new List<Status>();
                foreach (var target in Targets(owner, selected, e.Target))
                {
                    if (++operations > 4096) throw Limit("Effect budget");
                    if (!target.Alive || (e.Tag != 0 && !target.Definition.Tags.Contains(e.Tag))) continue;
                    if (e.Conditions.Count > 0 && !Matches(target.ActiveTraits(true), e.Conditions)) continue;
                    if (e.Kind == RemoveStatus)
                    {
                        Dispel(owner, target, e);
                        continue;
                    }
                    int chance = e.Chance;
                    if (e.Kind == InstantDeath)
                    {
                        chance = DeathChance(owner, target, e);
                        Log(EventKind.DeathCheck, owner, target, chance, e.Chance);
                    }
                    else if (e.Persistent && e.Negative && chance > 0)
                        chance = UseShield(target, DebuffImmunity) ? 0 :
                            Math.Clamp(chance - Modifier(target, DebuffResist, null), 0, Scale);
                    else if (e.Persistent && chance > 0 && chance < Scale)
                        chance = Math.Clamp(chance + Modifier(target, StrengthUp, null), 0, Scale);
                    if (chance == 0 || (chance < Scale && Roll(StreamId.Effect, Scale) >= chance))
                    {
                        Log(EventKind.Failed, owner, target, chance);
                        continue;
                    }
                    if (e.Persistent)
                    {
                        var status = new Status(state.NextStatus++, owner.Id, power, i, charge);
                        target.Buffs.Add(status);
                        Log(EventKind.Applied, owner, target, e.Value, (int)e.Kind, status.Id);
                        continue;
                    }
                    switch (e.Kind)
                    {
                        case ImmediateHurt:
                        case IgnoreDefenseHurt:
                            Strike(owner, target, specialColor, e.Value, specialColor != '-', false, false, used,
                                e.Kind == IgnoreDefenseHurt);
                            break;
                        case ForceInstantDeath:
                            Hurt(owner, target, target.Hp);
                            break;
                        case InstantDeath:
                            LoseHealth(owner, target, target.Hp, false);
                            break;
                        case HPRecovery:
                            Heal(owner, target, e.Value);
                            break;
                        case NPCharge:
                            ChangeNp(owner, target, e.Value);
                            break;
                        case StarGen2:
                            ChangeStars(owner, target, e.Value);
                            break;
                        case BuffRemoval:
                        case DebuffCleanse:
                            foreach (var b in target.Buffs.ToArray())
                                if (!b.Effect.Locked && b.Effect.Negative == (e.Kind == DebuffCleanse))
                                    Remove(target, b, EventKind.Removed, owner);
                            break;
                        default:
                            ExtendedEffect(owner, target, e, specialColor, used);
                            break;
                    }
                }
                foreach (var buff in used) Consume(owner, buff);
            }
            callPath.RemoveAt(callPath.Count - 1);
            powerId = parent;
            effectIndex = parentIndex;
        }

        private IEnumerable<Unit> Targets(Unit owner, Unit selected, Target type)
        {
            if (type == Target.Self) { yield return owner; yield break; }
            bool allies = type == Target.Ally || type == Target.Allies;
            var team = allies ? state.Team(owner.Side) : owner.Side == Seat.A ? state.B : state.A;
            if (type == Target.Ally || type == Target.Enemy)
            {
                if (selected?.Side == team.Side) yield return selected;
                else if (allies) yield return owner;
                else
                {
                    var first = team.Members.FirstOrDefault(u => u.Alive);
                    if (first != null) yield return first;
                }
            }
            else foreach (var u in team.Members) yield return u;
        }

        private void Trigger(Unit owner, Timing when, Unit other, char color = '-')
        {
            foreach (var b in owner.Buffs.ToArray())
                if (b.Effect.When == when && (b.Effect.Color == '-' || b.Effect.Color == color))
                    Fire(owner, b, other);
        }

        private void Fire(Unit owner, Status status, Unit other)
        {
            if (!owner.Alive || !owner.Buffs.Contains(status)) return;
            if (status.Effect.Periodic)
            {
                Tick(owner, status);
                return;
            }
            Log(EventKind.Triggered, owner, other, status.Effect.Value, (int)status.Effect.When, status.Id);
            // Consume BEFORE invoking the child. A one-shot listener cannot call itself twice.
            Consume(owner, status);
            Cast(owner, other, state.Rules.Get(status.Effect.Value), '-');
        }

        private void Tick(Unit owner, Status status)
        {
            var source = state.Get(status.Source);
            int parent = powerId, parentIndex = effectIndex;
            powerId = status.PowerId;
            effectIndex = status.EffectIndex;
            var e = status.Effect;
            Log(EventKind.Triggered, source, owner, e.Value, (int)Timing.MainEnd, status.Id);
            Consume(owner, status);
            switch (e.Kind)
            {
                case HPRegeneration: Heal(source, owner, e.Value); break;
                case NPChargePerTurn: ChangeNp(source, owner, e.Value); break;
                case StarPerTurn: ChangeStars(source, owner, e.Value); break;
                case Poison:
                case Burn:
                case Curse: Hurt(source, owner, Math.Min(e.Value, owner.Hp)); break;
                default: throw new InvalidOperationException("Unexpected periodic effect");
            }
            powerId = parent;
            effectIndex = parentIndex;
        }

        private void Heal(Unit source, Unit target, int baseAmount)
        {
            long amount = source.Has(HealGrant)
                ? HealAmount(source, target, baseAmount, 1)
                : ScaleBy(baseAmount, Scale + Modifier(target, HPRecoveryGain, null));
            ApplyHeal(source, target, amount);
        }

        private void ApplyHeal(Unit source, Unit target, long amount)
        {
            int delta = (int)Math.Min(target.Definition.MaxHp - target.Hp, amount);
            target.Hp += delta;
            Log(EventKind.Heal, source, target, delta, target.Hp);
        }

        private void Remove(Unit target, Status b, EventKind kind, Unit source = null)
        {
            if (target.Buffs.Remove(b))
                Log(kind, source ?? state.Get(b.Source), target, b.Effect.Value, (int)b.Effect.Kind, b.Id);
        }

        private void Consume(Unit u, Status b)
        {
            if (b.Uses == 0 || !u.Buffs.Contains(b)) return;
            b.Uses--;
            Log(EventKind.Consumed, state.Get(b.Source), u, b.Uses, (int)b.Effect.Kind, b.Id);
            if (b.Uses == 0) Remove(u, b, EventKind.Expired);
        }

        private int Modifier(Unit u, EffectKind type, List<Status> used)
        {
            long result = 0;
            foreach (var b in u.Buffs.ToArray())
            {
                if (b.Effect.Kind != type) continue;
                result += b.Effect.Value;
                if (used == null) Consume(u, b);
                else if (b.Uses > 0 && !used.Contains(b)) used.Add(b);
            }
            return (int)Math.Clamp(result, -50000L, 50000L);
        }

        private static long ScaleBy(long value, int multiplier) =>
            checked(value * Math.Clamp(multiplier, 0, 100000)) / Scale;

        private bool UseShield(Unit u, EffectKind kind)
        {
            var shield = u.Buffs.FirstOrDefault(s => s.Effect.Kind == kind);
            if (shield == null) return false;
            Consume(u, shield);
            return true;
        }

        private bool Avoided(Unit a, Unit b, List<Status> used)
        {
            if (UseShield(b, Invincible)) return true;
            if (!b.Has(Evade)) return false;
            if (!a.Has(IgnoreEvade)) return UseShield(b, Evade);
            Modifier(a, IgnoreEvade, used);
            return false;
        }

        private void Strike(Unit a, Unit b, char color, int rate, bool special, bool weak, bool critical,
            List<Status> used = null, bool pierce = false, int correction = Scale, bool safe = false)
        {
            if (Avoided(a, b, used)) { Hurt(a, b, 0); return; }
            int defense = Modifier(b, Defense, null);
            int attack = Modifier(a, Attack, used) - (pierce ? Math.Min(0, defense) : defense);
            int performance = color switch
            {
                'R' => Modifier(a, BusterPerformance, used) + Modifier(b, BusterCorrection, null),
                'B' => Modifier(a, ArtsPerformance, used) + Modifier(b, ArtsCorrection, null),
                'G' => Modifier(a, QuickPerformance, used) + Modifier(b, QuickCorrection, null),
                _ => 0
            };
            long amount = weak ? ScaleBy(a.Definition.Attack, 7000) : a.Definition.Attack;
            amount = ScaleBy(amount, 1000);
            amount = ScaleBy(amount, rate);
            amount = ScaleBy(amount, Scale + attack);
            amount = ScaleBy(amount, Scale + performance);
            if (special) amount = ScaleBy(amount, Scale + Modifier(a, NPDamage, used));
            if (critical) amount = ScaleBy(amount * 2, Scale + Modifier(a, CriticalDamage, used));
            if (correction != Scale) amount = checked(amount * correction) / Scale;
            amount = Math.Max(0L, amount + Modifier(a, DamageDealtPlus, used) - Modifier(b, DamageReceivedMinus, null));
            if (amount > 0 && color != '-' && !special)
            {
                int gain = color == 'B' ? 1000 : color == 'G' ? 500 : 300;
                ChangeNp(a, a, (int)ScaleBy(gain, Scale + Modifier(a, NPGain, used)));
                if (!weak)
                {
                    int scaled = (color == 'G' ? 3 : 1) * Math.Max(0, Scale + Modifier(a, StarDrop, used));
                    int extra = scaled % Scale > 0 && Roll(StreamId.Critical, Scale) < scaled % Scale ? 1 : 0;
                    ChangeStars(a, a, scaled / Scale + extra);
                }
            }
            Hurt(a, b, (int)Math.Min(b.Hp - (safe ? 1 : 0), amount));
        }

        private void Hurt(Unit a, Unit b, int amount)
        {
            if (!b.Alive) return;
            b.Hp -= amount;
            Log(EventKind.Damage, a, b, amount, b.Hp);
            if (amount == 0) return;
            if (b.Alive)
            {
                Trigger(b, Timing.AfterDamage, a);
                return;
            }
            OnDeath(a, b);
        }

        private void OnDeath(Unit a, Unit b)
        {
            Log(EventKind.Died, a, b);
            var guts = b.Buffs.FirstOrDefault(s => s.Effect.Kind == Guts);
            if (guts == null) return;
            Consume(b, guts);
            b.Hp = Math.Min(b.Definition.MaxHp, guts.Effect.Value);
            Log(EventKind.Revived, state.Get(guts.Source), b, b.Hp, instance: guts.Id);
            Trigger(b, Timing.Revived, a);
        }

        private void ChangeNp(Unit source, Unit target, int amount)
        {
            if (!target.Alive) return;
            int previous = target.Np;
            target.Np = Math.Clamp(previous + amount, 0, MaxNp);
            Log(EventKind.Np, source, target, target.Np - previous, target.Np);
        }

        private void ChangeStars(Unit source, Unit target, int amount)
        {
            var team = state.Team(target.Side);
            int previous = team.Stars;
            team.Stars = Math.Clamp(previous + amount, 0, 50);
            Log(EventKind.Stars, source, target, team.Stars - previous, team.Stars);
        }
    }
}
