using System;
using System.Collections.Generic;
using System.Linq;
using ScrapGo.Battle;
using ScrapGo.Protocol;
using static ScrapGo.Battle.EffectKind;
using static ScrapGo.Battle.Target;
using static ScrapGo.Probe.Example;

namespace ScrapGo.Probe
{
    internal static class LaplaceCases
    {
        private static readonly int[] Deck = Enumerable.Range(0, 15).ToArray();
        private const string Normal = "001122", Release = "X0123";

        // All reference inputs enter via a normal skill or a real two-slot release.
        private static BattleState Start(Effect[] skill = null, Power special = null, int hp = 10000,
            int np = 10000, int tag = 2, int deathRate = 10000)
        {
            var noop = new[] { new Effect(NPCharge, Self, 0) };
            var powers = new[] { special ?? new Power(1, 0, new Effect(ImmediateHurt, Enemy, 10000)),
                new Power(2, 3, skill ?? noop), new Power(3, 3, noop), new Power(4, 3, noop) };
            var lineup = Enumerable.Range(1, 6).Select(i => new Fighter(i, hp, 10000, "GBBRR", 'R', 1,
                new[] { 2, 3, 4 }, tag == 0 ? Array.Empty<int>() : new[] { tag }, deathRate));
            return new BattleState(new BattleRules(powers, lineup.ToArray()), 123, np, Deck);
        }

        private static RoundResult Skill(params Effect[] skill) =>
            BattleEngine.Resolve(Start(skill), Normal + "/110", Normal);
        private static BattleEvent One(RoundResult result, EventKind kind, int power = 2) =>
            result.Events.Single(e => e.PowerId == power && e.Kind == kind);
        private static void Equal(string group, int[] row, int value) =>
            Check(value == row.Last(), group + " [" + string.Join(",", row) + "] got " + value);

        private static Power Stages(params int[] levels) => new Power(1, levels.Select(amount =>
            new[] { new Effect(NPCharge, Self, amount), new Effect(NPDamage, Self, amount, turns: 3) }).ToArray());

        private static void ChargeAndTraits()
        {
            var special = Stages(110, 220, 110, 440, 110);
            foreach (var x in LaplaceReference.Charge)
            {
                var boost = x[1] == 0 ? null : new[] { new Effect(OverchargeUp, Self, x[1], turns: 3, uses: 1) };
                var start = Start(boost, special, np: x[0]);
                var result = BattleEngine.Resolve(start, Release + (boost == null ? "" : "/110"), Normal);
                var oc = One(result, EventKind.Overcharge, 1);
                Check(oc.Source == 1 && oc.Slot == 1 && oc.Value == x[2] && oc.Detail == x[0], "Release OC");
                Check(result.Events.Any(e => e.PowerId == 1 && e.Kind == EventKind.Np &&
                    e.Value == -x[0] && e.Detail == 0), "NP payment");
                var actor = result.Next.Get(1);
                var status = actor.Statuses.Single();
                Check(status.Charge == x[2] && status.Turns == 2 && !actor.Has(OverchargeUp), "Lost OC binding");
                Equal("OC row", x, status.Effect.Value);
                Equal("OC refund", x, result.Events.Single(e => e.PowerId == 1 && e.Kind == EventKind.Np &&
                    e.EffectIndex == 0).Detail);
            }
            foreach (var x in LaplaceReference.Traits)
            {
                var effects = new List<Effect>();
                if (x[1] > 0) effects.Add(new Effect(Defense, Self, 100, turns: 2, traits: new[] { x[1] }));
                effects.Add(new Effect(NPCharge, Self, 1, conditions: x.Skip(2).Take(2).Where(t => t != 0).ToArray()));
                var result = BattleEngine.Resolve(Start(effects.ToArray(), tag: x[0]), Normal + "/110", Normal);
                Equal("signed traits", x, result.Events.Count(e => e.PowerId == 2 && e.Kind == EventKind.Np));
            }
        }

        private static void Resources()
        {
            foreach (var x in LaplaceReference.Cooldown)
            {
                var result = Skill(new Effect(SkillCooldown, Self, x[0], skillSlot: x[1]));
                var timers = new[] { 3, 0, 0 };
                foreach (var e in result.Events.Where(e => e.Kind == EventKind.CooldownChanged))
                    timers[e.Instance - 1] = e.Detail;
                Check(timers.SequenceEqual(x.Skip(2)), "Cooldown slot or clamp");
                Check(result.Next.Get(1).Cooldowns.SequenceEqual(timers.Select(n => Math.Max(0, n - 1))), "CD end phase");
            }
            foreach (var x in LaplaceReference.Np)
            {
                var start = Start(new[] { new Effect(NPScale, Self, 10 * x[1]) }, np: x[0]);
                Equal("NP", x, One(BattleEngine.Resolve(start, Normal + "/110", Normal), EventKind.Np).Detail);
            }
            foreach (var x in LaplaceReference.Healing)
            {
                var start = Start(new[] { new Effect(SafeHpLoss, Self, x[0]),
                    new Effect(HealGrant, Self, x[2] * 10, turns: 2),
                    new Effect(HPRecoveryGain, Self, x[3] * 10, turns: 2),
                    new Effect(PercentHeal, Self, x[1] * 10) }, hp: x[0]);
                Equal("healing", x, One(BattleEngine.Resolve(start, Normal + "/110", Normal), EventKind.Heal).Detail);
            }
            foreach (var x in LaplaceReference.Loss)
            {
                var kind = x[0] == 0 ? (x[1] == 0 ? HpLoss : SafeHpLoss) :
                    (x[1] == 0 ? PercentHpLoss : SafePercentHpLoss);
                var start = Start(new[] { new Effect(kind, Self, x[2] * (x[0] == 0 ? 1 : 10)) }, hp: 5001);
                Equal("HP loss", x, One(BattleEngine.Resolve(start, Normal + "/110", Normal), EventKind.HpLost).Detail);
            }
        }

        private static void StatusChanges()
        {
            foreach (var x in LaplaceReference.Duration)
            {
                var kind = x[0] == 1 ? ChangeBuffTurns : ChangeBuffUses;
                var result = Skill(new Effect(NPDamage, Self, 1, turns: 3, uses: 3, locked: true, traits: new[] { 100 }),
                    new Effect(kind, Self, x[1], traits: new[] { 100, -101 }, force: x[2] == 1, ignoreLocked: x[3] == 1));
                var change = result.Events.SingleOrDefault(e => e.Kind is EventKind.TurnsChanged or EventKind.UsesChanged);
                Check((change == null) == (x[3] == 1), "Ignoring an irremovable buff");
                Equal("buff turn/count", x, change?.Detail ?? 3);
                var actual = result.Next.Get(1).Statuses.SingleOrDefault();
                int after = x[0] == 1 ? Math.Max(0, x[4] - 1) : x[4];
                Check((actual == null) == (after == 0) && (actual == null ||
                    (x[0] == 1 ? actual.Turns : actual.Uses) == after), "Expired status survived");
            }
            foreach (var x in LaplaceReference.Dispel)
            {
                var result = Skill(
                    new Effect(Defense, Self, 10, turns: 2, traits: new[] { 100 }),
                    new Effect(Defense, Self, 20, turns: 2, traits: new[] { 100, 101 }),
                    new Effect(Defense, Self, 30, turns: 2, traits: new[] { 100 }, locked: true),
                    new Effect(Defense, Self, 40, turns: 2, traits: new[] { 100 }),
                    new Effect(RemovalGrant, Self, x[2] * 10, turns: 2),
                    new Effect(RemovalResist, Self, x[3] * 10, turns: 2),
                    new Effect(RemoveStatus, Self, x[0], traits: new[] { 100, -101 }, force: x[1] == 1));
                var removed = result.Events.Where(e => e.Kind == EventKind.Removed).Select(e => e.Instance);
                Check(removed.SequenceEqual(x.Skip(4)), "Dispel order " + string.Join(",", x));
            }
            foreach (var x in LaplaceReference.Death)
            {
                var start = Start(new[] {
                    new Effect(DeathGrant, Self, x[2] * 10, turns: 2),
                    new Effect(DeathResist, Self, x[3] * 10, turns: 2),
                    new Effect(DeathResist, Self, -x[4] * 10, turns: 2),
                    new Effect(InstantDeath, Self, chance: x[0] * 10, ignoreDeathRate: x[5] == 1)
                }, deathRate: x[1] * 10);
                var result = BattleEngine.Resolve(start, Normal + "/110", Normal);
                var chance = One(result, EventKind.DeathCheck).Value;
                Check(chance == x[6] * 10, "Death chance " + string.Join(",", x) + " got " + chance);
                var roll = result.Events.SingleOrDefault(e => e.Kind == EventKind.Roll && e.PowerId == 2);
                Check((roll != null) == (chance > 0 && chance < 10000), "Death random stream consumption");
                Check(result.Events.Any(e => e.PowerId == 2 && e.Kind == EventKind.Died) ==
                      (chance == 10000 || (roll != null && chance > roll.Value)), "Death result");
            }
        }

        private static void Damage()
        {
            int Hit(BattleState state, bool useSkill = false) => One(BattleEngine.Resolve(state,
                Release + (useSkill ? "/110" : ""), Normal), EventKind.Damage, 1).Value;
            foreach (var x in LaplaceReference.Specific)
                Equal("trait bonus", x, Hit(Start(special: new Power(1, 0,
                    new Effect(TraitDamage, Enemy, 10000, traits: new[] { x[1] }, bonus: 14500)), tag: x[0])));
            foreach (var x in LaplaceReference.Ratio)
            {
                var cost = x[0] == 10000 ? null : new[] { new Effect(SafeHpLoss, Self, 10000 - x[0]) };
                var special = new Power(1, 0, new Effect(x[1] == 1 ? LowHpDamage : HighHpDamage,
                    Enemy, 10000, bonus: 12000));
                Equal("HP ratio", x, Hit(Start(cost, special), cost != null) - 1000);
            }
            foreach (var x in LaplaceReference.Safe)
                Equal("safe damage", x, Hit(Start(hp: x[0], special: new Power(1, 0, new Effect(SafeDamage, Enemy, 10000)))));
        }

        private static Effect[] Marks(int suppress, Effect next = null)
        {
            var effects = new List<Effect>
            {
                new Effect(Defense, Self, 0, turns: 2, traits: new[] { 100 }),
                new Effect(Defense, Self, 0, turns: 2, traits: new[] { 100, 101 }, locked: true),
                new Effect(AddTrait, Self, 2, turns: 2)
            };
            if (suppress == 1) effects.Add(new Effect(SuppressTrait, Self, 2, turns: 2));
            if (next != null) effects.Add(next);
            return effects.ToArray();
        }

        private static void Counting()
        {
            foreach (var x in LaplaceReference.CountNp)
            {
                var kind = new[] { NPPerBuff, NPPerTrait, NPPerTarget }[x[1]];
                var skill = Marks(x[0], new Effect(kind, Self, 123, traits: new[] { 2, 100 },
                    count: new CountRule((CountScope)x[2])));
                var left = BattleEngine.Resolve(Start(skill), Normal + "/110", Normal);
                var right = BattleEngine.Resolve(Start(skill), Normal, Normal + "/110");
                Equal("count NP A", x, One(left, EventKind.Np).Value);
                Equal("count NP B", x, One(right, EventKind.Np).Value);
            }
            foreach (var x in LaplaceReference.CountDamage)
            {
                var scope = x[1] == 0 ? CountScope.Source : CountScope.Recipient;
                var special = new Power(1, 0, new Effect(TraitCountDamage, Enemy, 10000,
                    traits: new[] { 2, 100 }, bonus: 1500, ignoreLocked: x[3] == 1,
                    count: new CountRule(scope, x[2], 11000)));
                var result = BattleEngine.Resolve(Start(Marks(x[0]), special), Release + "/110", Normal);
                Equal("damage count", x, One(result, EventKind.Damage, 1).Value);
            }
            foreach (var x in LaplaceReference.TraitSource)
            {
                var special = new Power(1, 0, new Effect(x[1] == 1 ? StatusDamage : TraitDamage, Enemy,
                    10000, traits: new[] { x[2] }, bonus: 14500));
                var result = BattleEngine.Resolve(Start(Marks(x[0]), special), Normal + "/110", Release);
                Equal("trait source", x, One(result, EventKind.Damage, 1).Value);
                Check(result.Next.Get(1).Traits.Count() == (x[0] == 1 ? 0 : 2), "Granted or suppressed trait");
            }
            foreach (var x in LaplaceReference.StarNp)
            {
                var result = Skill(new Effect(StarGen2, Self, x[0]),
                    new Effect(NPPerStar, Self, 50, count: new CountRule(CountScope.Recipient, 12)));
                Equal("star NP", x, One(result, EventKind.Np).Value);
            }
            var next = Skill(new Effect(SuppressTrait, Self, 2, turns: 1),
                new Effect(NPCharge, Self, 9999, conditions: new[] { 2 }));
            Check(!next.Events.Any(e => e.PowerId == 2 && e.Kind == EventKind.Np) &&
                next.Next.Get(1).Traits.Single() == 2, "Suppressed trait failed to return on expiry");
        }

        private static void StateApplication()
        {
            var resistance = new StateRule(opponentTraits: new[] { 200 });
            var grant = new StateRule(selfTraits: new[] { 200 });
            foreach (var x in LaplaceReference.StateChance)
            {
                var effects = new List<Effect>
                {
                    new Effect(StateGrant, Self, x[1] * 10, turns: 2, stateRule: grant),
                    new Effect(StateResist, Enemy, x[2] * 10, turns: 2, stateRule: resistance)
                };
                if (x[3] == 1) effects.Add(new Effect(StateImmune, Enemy, uses: 1, stateRule: resistance));
                effects.Add(new Effect(Attack, Enemy, -1000, turns: 2, chance: x[0] * 10,
                    traits: new[] { 200 }, force: x[4] == 1));
                var result = BattleEngine.Resolve(Start(effects.ToArray()), Normal + "/114", Normal);
                int chance = result.Events.SingleOrDefault(e => e.Kind == EventKind.StateCheck)?.Value ?? x[0] * 10;
                Check(chance == x[5] * 10, "State chance " + string.Join(",", x));
                var roll = result.Events.SingleOrDefault(e => e.PowerId == 2 && e.Kind == EventKind.Roll);
                Check(result.Next.Get(4).Has(Attack) == (chance == 10000 || (roll != null && roll.Value < chance)),
                    "State success check");
                Check(result.Next.Get(4).Has(StateImmune) == (x[3] == 1 && x[4] == 1), "Force consumed immunity");
            }
            foreach (var x in LaplaceReference.Stack)
            {
                var rule = x[0] == 0 && x[1] == 0 ? null : new StateRule(x[0], x[1] == 0 ? 0 : 100, x[1]);
                var result = Skill(
                    new Effect(Defense, Self, 200, turns: 2, traits: new[] { 100 }, stateRule: new StateRule(group: 4)),
                    new Effect(Attack, Self, 300, turns: 2, traits: new[] { 100, 101 }),
                    new Effect(NPDamage, Self, 400, turns: 2, stateRule: rule, force: true));
                Equal("registration limit", x, result.Next.Get(1).Has(NPDamage) ? 1 : 0);
            }
            var multi = Skill(
                new Effect(StateGrant, Self, 10000, uses: 1, stateRule: grant),
                new Effect(Defense, Allies, 100, turns: 2, traits: new[] { 100 }),
                new Effect(Attack, Allies, 200, turns: 2, chance: 0, traits: new[] { 200 }));
            Check(multi.Next.A.Members.All(u => u.Has(Defense) && u.Has(Attack) && !u.Has(StateGrant)),
                "A grant charge must cover all recipients of the same function");
            var filtered = Skill(
                new Effect(StateImmune, Self, uses: 1, stateRule: new StateRule(
                    selfTraits: new[] { 100 }, opponentTraits: new[] { 200, -201 })),
                new Effect(Attack, Self, 50, turns: 2, traits: new[] { 200 }),
                new Effect(Defense, Self, 50, turns: 2, traits: new[] { 100 }),
                new Effect(NPDamage, Self, 50, turns: 2, traits: new[] { 200, 201 }),
                new Effect(NPGain, Self, 50, turns: 2, traits: new[] { 200 }));
            var actor = filtered.Next.Get(1);
            Check(actor.Has(Attack) && actor.Has(Defense) && actor.Has(NPDamage) &&
                !actor.Has(NPGain) && !actor.Has(StateImmune), "Registration and use-time filters mixed");
        }

        private static void Interruptions()
        {
            var staged = Stages(111, 222, 333, 444, 555);
            var boost = new Effect(OverchargeUp, Self, 1, turns: 3, uses: 1);
            var rules = Start(new[] { boost }, staged).Rules.ReplacePowers(
                new Power(3, 3, new Effect(NPCharge, Enemy, -1)),
                new Power(4, 3, new Effect(SkillCooldown, Enemy, 2, skillSlot: 1)));
            foreach (bool swap in new[] { false, true })
            {
                int actor = swap ? 4 : 1;
                RoundResult Play(int np)
                {
                    var state = new BattleState(rules, 123, np, Deck);
                    string plan = Release + "/110", counter = Normal + "/12" + actor;
                    return BattleEngine.Resolve(state, swap ? counter : plan, swap ? plan : counter);
                }
                var low = Play(10000);
                Check(low.Events.Any(e => e.Action?.Kind == ActionKind.Release && e.Kind == EventKind.Blocked &&
                    e.Source == actor && e.Reason == BlockedBy.LowNp), "Drained special released");
                var waiting = low.Next.Get(actor);
                Check(waiting.Has(OverchargeUp) && waiting.Statuses.Single().Uses == 1 &&
                    !low.Events.Any(e => e.Kind == EventKind.Overcharge), "Cancelled release consumed boost");
                var actual = One(Play(20000), EventKind.Overcharge, 1);
                Check(actual.Source == actor && actual.Detail == 19999 && actual.Value == 2, "Snapshot OC used at release");
            }
            var delayed = BattleEngine.Resolve(new BattleState(rules, 123, firstDeck: Deck),
                Normal + "/134", Normal + "/110");
            Check(delayed.Events.Any(e => e.Source == 4 && e.Kind == EventKind.Blocked &&
                e.Reason == BlockedBy.Cooldown) && delayed.Next.Get(4).Cooldowns[0] == 1 &&
                !delayed.Next.Get(4).Has(OverchargeUp), "Delayed planned skill still executed");

            // A release in the same slot can drain the next caster before their second legality check.
            var drainSpecial = new Power(1, 0, new Effect(NPScale, Enemy, -5000));
            var clash = BattleEngine.Resolve(Start(new[] { boost }, drainSpecial), Release, Release + "/110");
            Check(clash.Events.Count(e => e.Kind == EventKind.Overcharge) == 1 && clash.Next.Get(4).Has(OverchargeUp) &&
                clash.Events.Any(e => e.Slot == 1 && e.Source == 4 && e.Reason == BlockedBy.LowNp),
                "Second release skipped recheck");

            var shield = new Effect(DeathImmune, Self, turns: 3, uses: 1);
            var guts = new Effect(Guts, Self, 321, turns: 3, uses: 1);
            var result = Skill(shield, guts, new Effect(InstantDeath, Self, chance: 30000),
                new Effect(InstantDeath, Self, chance: 30000));
            Check(result.Events.Where(e => e.Kind == EventKind.DeathCheck).Select(e => e.Value)
                .SequenceEqual(new[] { 0, 10000 }) && One(result, EventKind.Revived).Value == 321, "Immunity and guts");
            var forced = Skill(shield, guts, new Effect(ForceInstantDeath, Self));
            Check(One(forced, EventKind.Revived).Value == 321 && forced.Next.Get(1).Has(DeathImmune),
                "Forced death consumed immunity");
            var bypass = Skill(new Effect(Invincible, Self, turns: 2, uses: 1),
                new Effect(Trigger, Self, 3, turns: 2, uses: 1, when: Timing.AfterDamage),
                new Effect(SafeHpLoss, Self, 10));
            Check(!bypass.Events.Any(e => e.Slot == -1 && e.Kind == EventKind.Triggered) &&
                One(bypass, EventKind.HpLost).Value == 10 && bypass.Events.Any(e =>
                    e.Slot == 0 && e.Kind == EventKind.Expired && e.Detail == (int)Invincible) &&
                bypass.Events.Any(e => e.Slot == 0 && e.Target == 1 && e.Kind == EventKind.Damage && e.Value == 0),
                "HP cost acted like an attack");
        }

        private static void Binding()
        {
            var tags = new[] { 3, 1, 3 };
            var tagged = new Effect(Defense, Self, 100, turns: 2, traits: tags);
            tags[0] = 9;
            Check(tagged.Traits.SequenceEqual(new[] { 1, 3 }), "Mutable or unsorted effect traits");
            var r = Start(new[] { tagged }, Stages(1, 2, 3, 4, 5)).Rules;
            Check(r.Extended && r.Canonical.StartsWith(BattleRules.ExtendedVersion, StringComparison.Ordinal),
                "Version not updated");
            Check(r.Canonical != r.ReplacePowers(Stages(1, 2, 3, 4, 6)).Canonical, "OC5 not bound");
            Check(r.Canonical != r.ReplacePowers(new Power(2, 3,
                new Effect(Defense, Self, 100, turns: 2, traits: new[] { 1, 2 }))).Canonical, "Traits not bound");
            Check(Start(deathRate: 3000).Rules.Canonical != Start(deathRate: 3001).Rules.Canonical, "Death rate not bound");
            BattleCases.Refuse(() => r.ReplacePowers(new Power(987, 0, tagged)), "unknown power replacement");
            BattleCases.Refuse(() => r.ReplacePowers(r.Get(1), r.Get(1)), "duplicate power replacement");
            BattleCases.Refuse(() => r.Get(1).AtCharge(0), "OC zero");
            BattleCases.Refuse(() => r.Get(1).AtCharge(6), "OC six");
            BattleCases.Refuse(() => new Power(1, new[] { new[] { tagged } }), "incomplete OC rows");
            var rows = Enumerable.Range(1, 5).Select(i => new[] { tagged }).ToArray();
            BattleCases.Refuse(() => r.ReplacePowers(new Power(2, rows)), "OC rows for a skill");
            rows[3] = new[] { new Effect(Defense, Enemy, 100, turns: 2) };
            BattleCases.Refuse(() => new Power(1, rows), "OC changed targets");
            BattleCases.Refuse(() => new Effect(Defense, Self, 100, turns: 1, traits: new[] { -3 }), "negative metadata");
            BattleCases.Refuse(() => new Effect(Attack, Self, 100, turns: 1, conditions: new[] { 0 }), "zero condition");
            BattleCases.Refuse(() => new Effect(TraitDamage, Enemy, 5000), "missing trait");
            BattleCases.Refuse(() => new Effect(ChangeBuffUses, Self, -1), "unfiltered count change");
            BattleCases.Refuse(() => new Effect(SkillCooldown, Self, 1, skillSlot: 4), "invalid skill slot");
            BattleCases.Refuse(() => new Effect(NPCharge, Self, 1, force: true), "invalid force");
            BattleCases.Refuse(() => new StateRule(stackTrait: 10), "missing stack limit");
            BattleCases.Refuse(() => new Effect(Attack, Self, 10, turns: 1,
                stateRule: new StateRule(selfTraits: new[] { 100 })), "unsupported activation filter");
        }

        private static void Baselines()
        {
            var m2 = new Duel(Practice.StartM2());
            var v2 = new Duel(Practice.Start());
            Check(!m2.State.Rules.Extended && v2.State.Rules.Extended && m2.Digest != v2.Digest, "Rules mismatch");
            var records = new List<string> { Replay.Header(m2, Practice.Seed) };
            while (!m2.Finished)
            {
                m2 = m2.Play(Practice.Choose(m2.State, Seat.A), Practice.Choose(m2.State, Seat.B));
                records.Add(Replay.Entry(m2));
            }
            Check(m2.Index == 14 && m2.Digest == "0E3F141ED8E8B218F1A1BCD77128D7978A8B4732438BE2A7ABC045AEEDEB1E12" &&
                Replay.VerifyPractice(records).Digest == m2.Digest, "M2 replay drift");
            var manual = v2.Play("X0123/110/331", Practice.Choose(v2.State, Seat.B));
            Check(manual.Last.Events.Any(e => e.Kind == EventKind.Overcharge && e.Source == 1 && e.Slot == 1 &&
                    e.Value == 3 && e.Detail == 13800) &&
                manual.Last.Events.Any(e => e.Kind == EventKind.TraitBonus && e.Source == 1 && e.Slot == 1 &&
                    e.Value == 14000), "Selected ally and self OC boosts did not stack on release");
            v2 = v2.Play(Practice.Choose(v2.State, Seat.A), Practice.Choose(v2.State, Seat.B));
            Check(v2.Last.Events.Any(e => e.Kind == EventKind.Overcharge && e.Source == 1 && e.Slot == 3 && e.Value == 2) &&
                v2.Last.Events.Any(e => e.Kind == EventKind.TraitBonus && e.Source == 1 && e.Value == 13000) &&
                v2.Last.Events.Any(e => e.Kind == EventKind.Damage && e.Source == 1 && e.Target == 4 && e.Slot == 3 &&
                    e.Value == 2470),
                "Practice no longer exercises OC2 and conditional damage");
        }

        internal static void Run()
        {
            ChargeAndTraits();
            Resources();
            StatusChanges();
            Damage();
            Counting();
            StateApplication();
            Interruptions();
            Binding();
            Baselines();
        }
    }
}
