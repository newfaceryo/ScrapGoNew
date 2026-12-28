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
    internal static class BattleCases
    {
        private const string Left = "11Y22", Right = "XY22";
        private static readonly int[] Deck = { 0, 1, 9, 11, 4, 2, 3, 5, 6, 7, 8, 10, 12, 13, 14 };

        internal static BattleState Sample(int hp = 1000, int fragile = 4, Effect[] skill = null, Effect[] child = null,
            Effect[] special = null, int np = 10000, int[] deck = null, int attack = 1000, int cooldown = 3)
        {
            var powers = new List<Power> { new Power(1, 0, special ?? new[] { new Effect(ImmediateHurt, Enemy, 20000) }) };
            if (skill != null) powers.Add(new Power(2, cooldown, skill));
            if (child != null) powers.Add(new Power(3, 0, child));
            var lineup = Enumerable.Range(1, 6).Select(i => new Fighter(i, i == fragile || fragile == 0 ? hp : 1000,
                attack, "GBBRR", 'R', 1, skill == null ? Array.Empty<int>() : new[] { 2 }, i % 2 + 1));
            return new BattleState(new BattleRules(powers, lineup.ToArray()), 123, np, deck ?? Deck);
        }

        internal static void Refuse(Action run, string message)
        {
            try { run(); }
            catch (ArgumentException) { return; }
            throw new InvalidOperationException("Accepted invalid " + message);
        }

        private static bool Released(RoundResult result, int actor, int slot = 1) =>
            result.Events.Any(e => e.Kind == EventKind.Action && e.Action?.Kind == ActionKind.Release &&
                e.Slot == slot && e.Source == actor);

        private static bool Cancelled(RoundResult result, int actor, BlockedBy why, int slot = 1) =>
            result.Events.Any(e => e.Kind == EventKind.Blocked && e.Action?.Kind == ActionKind.Release &&
                e.Slot == slot && e.Source == actor && e.Reason == why);

        private static void MayReplay()
        {
            var start = Sample();
            Check(start.A.Hand.Normal == "GBRBR" && start.B.Hand.Normal == "GBRBR", "Deck mapping");
            var unchanged = start.Canonical();
            var r = BattleEngine.Resolve(start, Left, Right);
            Check(start.Canonical() == unchanged && start.Get(4).Hp == 1000, "Input mutated");
            Check(BattleEngine.Resolve(start, Left, Right).Canonical() == r.Canonical(), "Retry changed result");
            string actual = string.Join(",", r.Events.Where(e => e.Kind == EventKind.Action).Select(e => Session.Encode(e.Action.Value)));
            Check(actual == Cases[0].Expected, "May event order " + actual);
            Check(r.Events.Where(e => e.Kind == EventKind.Damage && e.Target == 4 && e.Slot < 2)
                .Select(e => e.Value).SequenceEqual(new[] { 100, 70 }), "Weak ratio");
            Check(!r.Events.Any(e => e.Slot == 1 && e.Source == 1 && e.Kind == EventKind.Stars), "Weak generated stars");
            Check(r.Next.Get(4).Np == 0 && r.Next.Get(1).Hp == 800, "Losing special never paid or hit");
            Check(r.Next.Get(2).Hp == 797 && r.Next.Get(2).Np == 200 && r.Next.Get(3).Hp == 1000,
                "Ordinary tie applied to wrong owner");
            Check(r.Next.A.Stars == 4 && r.Next.B.Stars == 3, "Stars not independent");
            Check(r.Events.Select(e => e.Sequence).SequenceEqual(Enumerable.Range(1, r.Events.Count)), "Event sequence");
            Check(Released(BattleEngine.Resolve(Sample(hp: 171), Left, Right), 4), "1 HP must allow release");
            var dead = BattleEngine.Resolve(Sample(hp: 170), Left, Right);
            Check(Cancelled(dead, 4, BlockedBy.Dead) && !Released(dead, 4), "Dead loser cast");
            Check(!dead.Events.Any(e => e.Source == 4 && e.Kind == EventKind.Np && e.Value < 0), "Dead caster paid NP");
            var tie = BattleEngine.Resolve(Sample(hp: 200, fragile: 5), Left, Right);
            Check(Released(tie, 2, 3) && Cancelled(tie, 5, BlockedBy.Dead, 3), "Second tie release ignored death");
            var tieSeal = BattleEngine.Resolve(Sample(special: new[] { new Effect(NPSeal, Enemy, turns: 1) }), Left, Right);
            Check(Released(tieSeal, 2, 3) && Cancelled(tieSeal, 5, BlockedBy.Sealed, 3), "Second tie release ignored seal");

            foreach (var pair in new[] { (NPSeal, BlockedBy.Sealed), (Stun, BlockedBy.Stunned), (NPCharge, BlockedBy.LowNp) })
            {
                var e = pair.Item1 == NPCharge ? new Effect(NPCharge, Enemy, -1) : new Effect(pair.Item1, Enemy, turns: 1);
                var denied = BattleEngine.Resolve(Sample(skill: new[] { e }), Left + "/114", Right);
                Check(Cancelled(denied, 4, pair.Item2) && !Released(denied, 4), "Missed cancellation " + pair.Item1);
                Check(denied.Next.Get(4).Np >= 9999, "Cancelled special spent resource");
            }
        }

        private static void Triggers(bool swap)
        {
            int owner = swap ? 1 : 4, enemy = swap ? 4 : 1;
            RoundResult Run(BattleState start, string one, string two) =>
                swap ? BattleEngine.Resolve(start, two, one) : BattleEngine.Resolve(start, one, two);
            var revive = Sample(170, owner, new[] {
                new Effect(Guts, Self, 111, turns: 3, uses: 1),
                new Effect(Trigger, Self, 3, turns: 3, uses: 1, when: Timing.Revived)
            }, new[] { new Effect(HPRecovery, Self, 10), new Effect(NPSeal, Self, turns: 1) });
            var result = Run(revive, Left, Right + "/110");
            Check(result.Next.Get(owner).Hp == 121 && Cancelled(result, owner, BlockedBy.Sealed), "Revive chain didn't finish before recheck");
            var path = result.Events.Where(e => e.Slot == 1 &&
                new[] { EventKind.Died, EventKind.Revived, EventKind.Triggered, EventKind.Heal, EventKind.Applied, EventKind.Blocked }.Contains(e.Kind))
                .Select(e => e.Kind);
            Check(path.SequenceEqual(new[] { EventKind.Died, EventKind.Revived, EventKind.Triggered,
                EventKind.Heal, EventKind.Applied, EventKind.Blocked }), "Revive order " + swap);
            Check(!result.Next.Get(owner).Statuses.Any(), "Expired statuses retained");
            result = Run(Sample(170, owner, new[] { new Effect(Guts, Self, 100, uses: 1) }),
                Left, Right + "/110");
            Check(Released(result, owner), "Revived actor didn't release");

            var before = Sample(skill: new[] {
                new Effect(Trigger, Self, 3, turns: 2, uses: 1, when: Timing.BeforeAttack, color: 'G')
            }, child: new[] { new Effect(QuickCorrection, Enemy, 2000, turns: 1) });
            result = Run(before, "110022", "001122/110");
            Check(result.Events.Count(e => e.Kind == EventKind.Triggered && e.Source == owner) == 1, "Before-attack count");
            Check(result.Events.Any(e => e.Kind == EventKind.Damage && e.Source == owner && e.Target == enemy &&
                e.Slot == 0 && e.Value == 120), "Green trigger too late or wrong target");
            result = Run(before, "220011", "110022/110");
            Check(!result.Events.Any(e => e.Kind == EventKind.Triggered && e.Slot < 2), "Green trigger fired on blue");

            var end = Sample(skill: new[] { new Effect(Trigger, Self, 3, turns: 1, when: Timing.MainEnd) },
                child: new[] { new Effect(Guts, Self, 88, uses: 1), new Effect(ForceInstantDeath, Self),
                    new Effect(NPCharge, Self, 8000) });
            result = Run(end, "112233", "112233/110");
            var u = result.Next.Get(owner);
            Check(u.Hp == 88 && u.Np == 18200 && u.Statuses.Count == 0, "End trigger order or consumption");
            Check(result.Events.Single(e => e.Kind == EventKind.Revived).Slot == 6, "Unexpected revival phase");
        }

        internal static void Run()
        {
            MayReplay();
            Triggers(false);
            Triggers(true);
        }
    }
}
