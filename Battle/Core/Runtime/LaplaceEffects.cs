using System;
using System.Collections.Generic;
using System.Linq;
using static ScrapGo.Battle.BattleRules;
using static ScrapGo.Battle.EffectKind;

namespace ScrapGo.Battle
{
    // Behavioural port of the selected Laplace functions listed in Docs/Laplace.md.
    // Translate player-side counts and durations to ScrapGo's two teams and simultaneous rounds.
    internal sealed partial class Resolution
    {
        // Positive traits are alternatives. A matching exclusion vetoes the result.
        private static bool Matches(IEnumerable<int> actual, IReadOnlyList<int> filter)
        {
            if (filter.Count == 0) return true;
            bool any = false, positive = !filter.Any(id => id > 0);
            foreach (int id in actual)
            {
                any = true;
                if (filter.Contains(-id)) return false;
                positive |= filter.Contains(id);
            }
            return any && positive;
        }

        private static bool Applies(Status status, Unit source, Unit target, Effect attempted, bool grant)
        {
            var rule = status.Effect.StateRule;
            if (rule == null || !rule.Filtered) return true;
            var giver = source.ActiveTraits(false, attempted.Traits);
            var receiver = target.ActiveTraits(true);
            return Matches(grant ? giver : receiver, rule.SelfTraits) &&
                   Matches(grant ? receiver : giver, rule.OpponentTraits);
        }

        private int StatusModifier(Unit source, Unit target, Effect e, EffectKind kind, List<Status> used)
        {
            bool grant = kind is StateGrant or RemovalGrant;
            var unit = grant ? source : target;
            if (!unit.Has(kind)) return 0;
            return Modifier(unit, kind, used, b => Applies(b, source, target, e, grant));
        }

        private int StatusChance(Unit source, Unit target, Effect e, List<Status> used)
        {
            var rule = e.StateRule;
            if (rule != null)
            {
                if (rule.Group != 0 && target.Buffs.Any(b => b.Effect.StateRule?.Group == rule.Group)) return 0;
                if (rule.MaxStacks > 0 && target.Buffs.Count(b => b.Effect.Traits.Contains(rule.StackTrait))
                    >= rule.MaxStacks) return 0;
            }
            if (e.Force) return Scale;
            var shield = target.Buffs.FirstOrDefault(b => b.Effect.Kind == StateImmune &&
                Applies(b, source, target, e, false));
            if (shield != null)
            {
                Consume(target, shield);
                return 0;
            }
            int chance = e.Chance;
            // Preserve M2's negative-only immunity and target-side success modifier for native effects.
            if (e.Negative && chance > 0)
            {
                if (UseShield(target, DebuffImmunity)) return 0;
                chance -= Modifier(target, DebuffResist, null);
            }
            else if (chance > 0 && chance < Scale)
                chance += Modifier(target, StrengthUp, null);
            chance -= StatusModifier(source, target, e, StateResist, null);
            chance += StatusModifier(source, target, e, StateGrant, used);
            return Math.Clamp(chance, 0, Scale);
        }

        private void Dispel(Unit owner, Unit target, Effect effect, List<Status> grants)
        {
            // Positive limit removes oldest first, negative newest first. Zero has no limit.
            var candidates = target.Buffs.ToArray();
            int removed = 0;
            var resists = new List<Status>();
            foreach (var buff in effect.Value > 0 ? candidates : candidates.Reverse())
            {
                if (!Matches(buff.Effect.Traits, effect.Traits) || (buff.Effect.Locked && !effect.Force)) continue;
                if (!effect.Force)
                {
                    int chance = Math.Clamp(effect.Chance + StatusModifier(owner, target, effect, RemovalGrant, grants)
                        - StatusModifier(owner, target, effect, RemovalResist, resists), 0, Scale);
                    if (chance == 0 || (chance < Scale && Roll(StreamId.Effect, Scale) >= chance))
                    {
                        Log(EventKind.Failed, owner, target, chance, instance: buff.Id);
                        continue;
                    }
                }
                Remove(target, buff, EventKind.Removed, owner);
                if (++removed == Math.Abs(effect.Value)) break;
            }
            foreach (var b in resists) Consume(target, b);
        }

        private void AdjustBuffs(Unit owner, Unit target, Effect e)
        {
            bool turns = e.Kind == ChangeBuffTurns;
            foreach (var buff in target.Buffs.ToArray())
            {
                if ((buff.Effect.Locked && e.IgnoreLocked) || !Matches(buff.Effect.Traits, e.Traits)) continue;
                int before = turns ? buff.Turns : buff.Uses;
                if (before == 0) continue; // A dimension without a limit stays unlimited.
                int after = Math.Max(e.Force ? 0 : 1, before + e.Value);
                if (turns) buff.Turns = after;
                else buff.Uses = after;
                Log(turns ? EventKind.TurnsChanged : EventKind.UsesChanged, owner, target, after - before, after, buff.Id);
                if (after == 0) Remove(target, buff, EventKind.Expired, owner);
            }
        }

        private void AdjustSkills(Unit owner, Unit target, Effect e)
        {
            for (int i = 0; i < target.Timers.Length; i++)
            {
                if (e.SkillSlot != 0 && e.SkillSlot != i + 1) continue;
                int before = target.Timers[i];
                int after = Math.Clamp(before + e.Value, 0, 999);
                target.Timers[i] = after;
                Log(EventKind.CooldownChanged, owner, target, after - before, after, i + 1);
            }
        }

        private int DeathChance(Unit source, Unit target, Effect e)
        {
            if (UseShield(target, DeathImmune)) return 0;
            int baseRate = e.IgnoreDeathRate ? Scale : target.Definition.DeathRate;
            int factor = Scale + Modifier(source, DeathGrant, null) - Modifier(target, DeathResist, null);
            // Round once to Laplace's per-mille resolution. PvP uses the shared random stream.
            long rate = (long)e.Chance * baseRate * factor / ((long)Scale * Scale * 10);
            return (int)Math.Clamp(rate, 0L, 1000L) * 10;
        }

        private long HealAmount(Unit source, Unit target, long numerator, int denominator)
        {
            int given = Math.Max(0, Scale + Modifier(source, HealGrant, null));
            int received = Math.Max(0, Scale + Modifier(target, HPRecoveryGain, null));
            // Preserve the fractional base heal until both modifiers have been applied.
            return (long)((decimal)numerator * given * received / ((long)denominator * Scale * Scale));
        }

        // Direct HP cost/loss bypasses shields and on-hit triggers but still allows revival.
        private void LoseHealth(Unit source, Unit target, long amount, bool safe)
        {
            int loss = (int)Math.Min(amount, target.Hp - (safe ? 1 : 0));
            target.Hp -= loss;
            Log(EventKind.HpLost, source, target, loss, target.Hp);
            if (!target.Alive) OnDeath(source, target);
        }

        private IEnumerable<Unit> CountTargets(Unit recipient, CountScope scope)
        {
            if (scope == CountScope.Recipient) { yield return recipient; yield break; }
            foreach (var u in state.A.Members.Concat(state.B.Members))
            {
                if (!u.Alive || (scope == CountScope.Allies && u.Side != recipient.Side) ||
                    (scope == CountScope.Enemies && u.Side == recipient.Side) ||
                    (scope == CountScope.Others && u == recipient)) continue;
                yield return u;
            }
        }

        private static int BuffCount(Unit u, Effect e) => u.Buffs.Count(b =>
            !(e.IgnoreLocked && b.Effect.Locked) && Matches(b.Effect.Traits, e.Traits));

        // Laplace countAnyTraits tests each individual entry. This differs from a signed
        // recipient filter, where one matching exclusion vetoes the entire recipient.
        private static int TraitCount(Unit u, Effect e) => BuffCount(u, e) + u.Traits.Count(t =>
            e.Traits.Any(id => id == t || (id < 0 && -id != t)));

        private int ResourceCount(Unit owner, Unit target, Effect e)
        {
            if (e.Kind == NPPerBuff) return BuffCount(target, e);
            if (e.Kind == NPPerStar)
                return Math.Min(state.Team(owner.Side).Stars, e.Count.Limit == 0 ? 50 : e.Count.Limit);
            var actors = CountTargets(target, e.Count.Scope);
            return e.Kind == NPPerTarget ? actors.Count(u => Matches(u.ActiveTraits(true), e.Traits)) :
                actors.Sum(u => TraitCount(u, e));
        }

        private void ExtendedEffect(Unit owner, Unit target, Effect e, char color, List<Status> used)
        {
            switch (e.Kind)
            {
                case ChangeBuffTurns:
                case ChangeBuffUses:
                    AdjustBuffs(owner, target, e);
                    break;
                case SkillCooldown:
                    AdjustSkills(owner, target, e);
                    break;
                case NPScale:
                    ChangeNp(owner, target, (int)((long)target.Np * e.Value / Scale));
                    break;
                case NPPerBuff:
                case NPPerTrait:
                case NPPerTarget:
                case NPPerStar:
                    int units = ResourceCount(owner, target, e);
                    if (units > 0 || e.Kind == NPPerStar)
                        ChangeNp(owner, target, (int)Math.Min(MaxNp, (long)units * e.Value));
                    break;
                case PercentHeal:
                    ApplyHeal(owner, target, HealAmount(owner, target, (long)target.Definition.MaxHp * e.Value, Scale));
                    break;
                case HpLoss:
                case SafeHpLoss:
                case PercentHpLoss:
                case SafePercentHpLoss:
                    long loss = e.Kind is PercentHpLoss or SafePercentHpLoss ?
                        (long)target.Definition.MaxHp * e.Value / Scale : e.Value;
                    LoseHealth(owner, target, loss, e.Kind is SafeHpLoss or SafePercentHpLoss);
                    break;
                case TraitDamage:
                case StatusDamage:
                case TraitCountDamage:
                case LowHpDamage:
                case HighHpDamage:
                case SafeDamage:
                    int rate = e.Value, correction = Scale;
                    if ((e.Kind == TraitDamage && Matches(target.Traits, e.Traits)) ||
                        (e.Kind == StatusDamage && Matches(target.BuffTraits, e.Traits)))
                    {
                        correction = e.Bonus;
                        Log(EventKind.TraitBonus, owner, target, correction, e.Traits[0]);
                    }
                    if (e.Kind == TraitCountDamage)
                    {
                        int count = TraitCount(e.Count.Scope == CountScope.Source ? owner : target, e);
                        if (e.Count.Limit > 0) count = Math.Min(count, e.Count.Limit);
                        if (count > 0)
                        {
                            correction = (int)Math.Min(int.MaxValue, e.Count.BaseMultiplier + (long)count * e.Bonus);
                            Log(EventKind.CountBonus, owner, target, correction, count);
                        }
                    }
                    if (e.Kind is LowHpDamage or HighHpDamage)
                    {
                        int hp = e.Kind == HighHpDamage ? owner.Hp : owner.Definition.MaxHp - owner.Hp;
                        rate += (int)((long)hp * e.Bonus / owner.Definition.MaxHp / 10) * 10;
                    }
                    Strike(owner, target, color, rate, color != '-', false, false, used,
                        correction: correction, safe: e.Kind == SafeDamage);
                    break;
                default: throw new InvalidOperationException("Unknown effect " + e.Kind);
            }
        }
    }
}
