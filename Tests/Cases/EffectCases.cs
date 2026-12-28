using System;
using System.Linq;
using ScrapGo.Battle;
using static ScrapGo.Battle.EffectKind;
using static ScrapGo.Battle.Target;
using static ScrapGo.Probe.Example;
using static ScrapGo.Probe.BattleCases;

namespace ScrapGo.Probe
{
    internal static class EffectCases
    {
        private static RoundResult Cast(Effect[] effects, string suffix = "/110", string enemy = "XY22") =>
            BattleEngine.Resolve(Sample(skill: effects), "11Y22" + suffix, enemy);

        private static int Hit(RoundResult r, int slot, int source = 1) =>
            r.Events.Single(e => e.Kind == EventKind.Damage && e.Slot == slot && e.Source == source).Value;

        internal static void Run()
        {
            var r = Cast(new[] {
                new Effect(Attack, Self, 2000, uses: 1), new Effect(Defense, Enemy, 500, uses: 1),
                new Effect(ArtsPerformance, Self, 1000, uses: 1), new Effect(ArtsCorrection, Enemy, 900, uses: 1),
                new Effect(DamageDealtPlus, Self, 10, uses: 1), new Effect(DamageReceivedMinus, Enemy, 3, turns: 2),
                new Effect(NPGain, Self, 5000, uses: 1)
            }, "/114");
            Check(Hit(r, 0) == 143 && Hit(r, 1) == 67, "Attack, resistance, flat modifiers or use count");
            Check(r.Next.Get(1).Np == 12500 && r.Next.Get(4).Statuses.Single().Turns == 1, "NP gain and duration");

            r = Cast(new[] { new Effect(NPDamage, Self, 5000, turns: 2),
                new Effect(BusterPerformance, Self, 2000, turns: 1) }, "/210");
            Check(Hit(r, 3, 2) == 360, "Red special multiplier");
            var aoe = Sample(skill: new[] { new Effect(Attack, Self, 5000, uses: 1) },
                special: new[] { new Effect(ImmediateHurt, Enemies, 20000) });
            r = BattleEngine.Resolve(aoe, "11Y22/210", "XY22");
            Check(r.Events.Where(e => e.Slot == 3 && e.Source == 2 && e.Kind == EventKind.Damage)
                .Select(e => e.Value).SequenceEqual(new[] { 300, 300, 300 }), "Shared charge consumed per AoE target");

            r = Cast(new[] { new Effect(NPCharge, Self, 50000), new Effect(StarGen2, Self, 60),
                new Effect(CriticalDamage, Self, 5000, turns: 1) });
            Check(Hit(r, 0) == 300 && Hit(r, 1) == 70 && r.Next.Get(1).Np == BattleRules.MaxNp, "Critical and NP bounds");
            Check(r.Events.Count(e => e.Kind == EventKind.Critical) == 1 &&
                r.Events.Where(e => e.Kind == EventKind.Stars && e.Value < 0).Sum(e => e.Value) == -50, "Star cap/weak crit");
            r = Cast(new[] { new Effect(StarDrop, Self, 10000, turns: 1) });
            Check(r.Next.A.Stars == 5, "Star generation multiplier");
            r = Cast(new[] { new Effect(StarGen2, Self, 10), new Effect(CriticalStarGather, Self, 30000, turns: 1) });
            Check(r.Events.Where(e => e.Kind == EventKind.Stars && e.Value < 0).Sum(e => e.Value) == -10,
                "Weighted star distribution lost resources");

            r = Cast(new[] { new Effect(Attack, Self, 500, turns: 3, locked: true),
                new Effect(Attack, Self, 10000, turns: 3), new Effect(Defense, Self, -1000, turns: 2),
                new Effect(BuffRemoval, Self), new Effect(DebuffCleanse, Self) });
            Check(Hit(r, 0) == 105 && r.Next.Get(1).Statuses.Single().Effect.Locked &&
                r.Events.Count(e => e.Kind == EventKind.Removed) == 2, "Buff polarity/removability");
            r = Cast(new[] { new Effect(DebuffResist, Enemy, 10000, turns: 1),
                new Effect(NPSeal, Enemy, turns: 1), new Effect(Stun, Enemy, turns: 1, chance: 0) }, "/114");
            Check(r.Events.Count(e => e.Kind == EventKind.Failed) == 2 && r.Next.Cursor(StreamId.Effect) == 0,
                "Guaranteed misses or unnecessary draw");
            r = Cast(new[] { new Effect(DebuffImmunity, Enemy, uses: 1),
                new Effect(Stun, Enemy, turns: 1), new Effect(NPSeal, Enemy, turns: 1) }, "/114");
            Check(r.Events.Count(e => e.Kind == EventKind.Failed) == 1 &&
                r.Events.Any(e => e.Reason == BlockedBy.Sealed), "Immunity charges");
            r = Cast(new[] { new Effect(StrengthUp, Self, 5000, turns: 1),
                new Effect(Attack, Self, 5000, turns: 1, chance: 5000) });
            Check(Hit(r, 0) == 150 && r.Next.Cursor(StreamId.Effect) == 0, "Buff success adjustment");
            r = Cast(new[] { new Effect(SkillSeal, Enemy, turns: 1) }, "/114", "XY22/111");
            Check(r.Events.Any(e => e.Slot == -1 && e.Source == 4 && e.Reason == BlockedBy.Sealed) &&
                r.Next.Get(4).Cooldowns[0] == 0, "Skill not revalidated before cast");

            r = Cast(new[] { new Effect(Evade, Enemy, uses: 1) }, "/114");
            Check(Hit(r, 0) == 0 && Hit(r, 1) == 70, "Evade");
            r = Cast(new[] { new Effect(IgnoreEvade, Self, turns: 1), new Effect(Evade, Enemy, turns: 1),
                new Effect(Invincible, Enemy, uses: 1) }, "/114");
            Check(Hit(r, 0) == 0 && Hit(r, 1) == 70, "Invincible has priority over ignore evade");
            r = Cast(new[] { new Effect(Defense, Enemy, 9000, turns: 1),
                new Effect(IgnoreDefenseHurt, Enemy, 10000) }, "/114");
            Check(Hit(r, -1) == 100 && Hit(r, 0) == 10, "Pierce changed later damage");

            r = Cast(new[] { new Effect(HPRecoveryGain, Self, 2000, turns: 2),
                new Effect(HPRegeneration, Self, 100, turns: 1), new Effect(StarPerTurn, Self, 6, turns: 3),
                new Effect(NPChargePerTurn, Self, 500, turns: 1), new Effect(Curse, Self, 11, turns: 1),
                new Effect(Poison, Self, 12, turns: 1), new Effect(Burn, Self, 13, turns: 1) });
            Check(r.Next.Get(1).Hp == 884 && r.Next.Get(1).Np == 12500 && r.Next.A.Stars == 10, "End tick order");
            r = Cast(new[] { new Effect(Attack, Allies, 1000, turns: 2, tag: 2) });
            Check(r.Next.Get(1).Has(Attack) && !r.Next.Get(2).Has(Attack) && r.Next.Get(3).Has(Attack),
                "Target condition");
            r = BattleEngine.Resolve(Sample(skill: new[] { new Effect(Trigger, Self, 3, turns: 1, when: Timing.MainEnd) },
                child: new[] { new Effect(Attack, Self, 5000, turns: 1) }), "11Y22/110", "XY22");
            Check(r.Next.Get(1).Statuses.Single().Turns == 1, "New end-phase buff immediately expired");
            var next = BattleEngine.Resolve(r.Next, "012340", "012340");
            Check(!next.Next.Get(1).Has(Attack), "Buff did not expire on following turn");
        }
    }
}
