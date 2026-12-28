using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using ScrapGo.Battle;
using ScrapGo.Protocol;
using static ScrapGo.Battle.EffectKind;
using static ScrapGo.Battle.Target;
using static ScrapGo.Probe.Example;
using static ScrapGo.Probe.BattleCases;

namespace ScrapGo.Probe
{
    internal static class InvariantCases
    {
        private static void Inputs()
        {
            var choice = Sample(skill: new[] { new Effect(Attack, Ally, 100, turns: 2) });
            string original = choice.Canonical();
            foreach (string plan in new[] { "11Y22/110", "11Y22/114", "11Y22/117", "11Y22/111/111",
                     "11Y22/1", "11Y22//111", "11Y22/121", "11Y22/411", "11Y22/1a1", "11Y22/111 ",
                     "11Y22/١١١", "11Y22/１１１", "11Y22/1-1", "11Y22/", "11Y22/011" })
                Refuse(() => BattleEngine.Resolve(choice, plan, "XY22"), plan);
            Refuse(() => BattleEngine.Resolve(choice, "11Y22/111", "XY22/111"), "invalid B plan after A");
            Refuse(() => BattleEngine.Validate(Sample(np: 9999), Seat.A, "11Y22"), "NP below cost");
            Refuse(() => BattleEngine.Validate(choice, Seat.Both, "11Y22"), "both seats");
            Refuse(() => Sample(deck: new int[15]), "duplicate deck");
            Refuse(() => Sample(skill: new[] { new Effect(Trigger, Self, 99, turns: 1, when: Timing.Revived) }), "child");
            Refuse(() => new Effect((EffectKind)999, Self), "unknown effect");
            Refuse(() => new Effect(Guts, Self, 1, turns: 1), "unlimited guts");
            Refuse(() => new Effect(NPSeal, Self, uses: 1), "control using counts");
            Refuse(() => new Effect(Attack, Self, 1), "undefined lifetime");
            Refuse(() => new Effect(NPCharge, Self, 1, chance: 10001), "overflow chance");
            Check(choice.Canonical() == original, "Failed validation changed source");

            var second = BattleEngine.Resolve(choice, "11Y22/112", "XY22").Next;
            Check(second.Get(1).Cooldowns[0] == 2 && second.Get(2).Statuses.Single().Source == 1,
                "Cooldown or status identity");
            Refuse(() => BattleEngine.Validate(second, Seat.A, "012340/111"), "cooldown");
            var third = BattleEngine.Resolve(second, "012340", "012340").Next;
            var fourth = BattleEngine.Resolve(third, "012340", "012340").Next;
            BattleEngine.Validate(fourth, Seat.A, "012340/111");
            Check(second.Get(2).Statuses.Count == 1 && !third.Get(2).Has(Attack), "Snapshot alias");

            var bad = Sample(skill: new[] { new Effect(Trigger, Self, 3, turns: 1, when: Timing.AfterDamage) },
                child: new[] { new Effect(ImmediateHurt, Self, 100) });
            string before = bad.Canonical();
            bool bounded = false;
            try { BattleEngine.Resolve(bad, "11Y22/110", "XY22"); }
            catch (InvalidOperationException ex) { bounded = ex.Message.Contains("Trigger depth") && ex.Message.Contains("3 -> 3"); }
            Check(bounded && bad.Canonical() == before, "Runaway recursion or partial mutation");
        }

        private static void Positions()
        {
            var a = Sample(hp: 1, fragile: 4);
            var r = BattleEngine.Resolve(a, "001122", "001122");
            Check(!r.Next.Get(4).Alive && r.Next.B.Cards.All(c => c.Owner != 4) &&
                r.Events.Any(e => e.Slot == 1 && e.Reason == BlockedBy.Dead), "Card ownership after death");
            var win = BattleEngine.Resolve(Sample(hp: 1, fragile: 0), "002233", "002233");
            Check(win.Next.Result == Outcome.Draw && !win.Next.A.Alive && !win.Next.B.Alive, "Double knockout");
            var extra = BattleEngine.Resolve(Sample(), "221144", "002211");
            Check(extra.Events.Count(e => e.Action?.Kind == ActionKind.Extra && e.Kind == EventKind.Action && e.Slot == 2) == 1,
                "Stateful streak");

            var match = new Duel(Sample());
            var positions = new List<int>();
            for (int i = 1; i <= BattleRules.MaxRounds; i++)
            {
                var state = match.State;
                Check(state.Round == i, "Round number");
                var shared = state.A.Cards.Select(c => c.DeckPosition);
                Check(shared.SequenceEqual(state.B.Cards.Select(c => c.DeckPosition)), "Different dealing positions");
                positions.AddRange(shared);
                if (i % 3 == 0)
                {
                    Check(positions.OrderBy(p => p).SequenceEqual(Enumerable.Range(0, 15)), "Repeated deal");
                    positions.Clear();
                }
                match = match.Play("012340", "012340");
            }
            Check(match.State.Result == Outcome.Draw && match.Finished, "Round limit");
            bool rejected = false;
            try { match.Play("012340", "012340"); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "Advanced finished match");
        }

        internal static Duel Simulate(uint seed, Action<Duel> inspect = null, BattleRules rules = null,
            bool swapPatterns = false)
        {
            var match = new Duel(rules == null ? Practice.Start(seed) : new BattleState(rules, seed));
            int last = 0;
            while (!match.Finished)
            {
                var before = match.State;
                match = match.Play(Practice.ChooseWithPattern(before, Seat.A, swapPatterns ? Seat.B : Seat.A),
                                   Practice.ChooseWithPattern(before, Seat.B, swapPatterns ? Seat.A : Seat.B));
                inspect?.Invoke(match);
                foreach (var e in match.Last.Events)
                    Check(e.Sequence == ++last && e.Round == match.Index, "Missing or reordered event");
                foreach (var t in new[] { match.State.A, match.State.B })
                {
                    Check(t.Stars >= 0 && t.Stars <= 50, "Star bounds");
                    foreach (var u in t.Members)
                    {
                        Check(u.Hp >= 0 && u.Hp <= u.Definition.MaxHp && u.Np >= 0 &&
                            u.Np <= BattleRules.MaxNp && u.Cooldowns.All(cd => cd >= 0 && cd <= 999), "Resource bounds");
                        Check(u.Statuses.All(s => s.Uses >= 0 && s.Turns >= 0 && s.Uses + s.Turns > 0 &&
                            ReferenceEquals(s.Effect, before.Rules.Get(s.PowerId).AtCharge(s.Charge)[s.EffectIndex])),
                            "Expired status or incorrect OC row on board");
                    }
                }
                foreach (StreamId stream in Enum.GetValues(typeof(StreamId)))
                {
                    int cursor = before.Cursor(stream);
                    foreach (var e in match.Last.Events.Where(e => e.Kind == EventKind.Roll && e.Detail == (int)stream))
                    {
                        Check(e.Instance > cursor, "RNG cursor did not advance");
                        cursor = e.Instance;
                    }
                    Check(cursor == match.State.Cursor(stream), "Unlogged randomness");
                }
            }
            return match;
        }

        internal static string Sweep(int count, BattleRules rules = null, bool swapPatterns = false)
        {
            if (count < 1 || count > 10000) throw new ArgumentOutOfRangeException(nameof(count));
            int rounds = 0, wonA = 0, wonB = 0, releases = 0, charged = 0, bonuses = 0;
            var results = new List<string>();
            void Inspect(Duel turn)
            {
                foreach (var e in turn.Last.Events)
                {
                    if (e.Kind == EventKind.Action && e.Action?.Kind == ActionKind.Release) releases++;
                    if (e.Kind == EventKind.Overcharge)
                    {
                        Check(e.Value >= 1 && e.Value <= 5 && e.Detail >= BattleRules.Scale &&
                            e.Detail <= BattleRules.MaxNp, "Invalid OC release");
                        if (e.Value > 1) charged++;
                    }
                    if (e.Kind is EventKind.TraitBonus or EventKind.CountBonus) bonuses++;
                }
            }
            for (uint seed = 1; seed <= count; seed++)
            {
                Duel match;
                try { match = Simulate(seed, Inspect, rules, swapPatterns); }
                catch (Exception e) { throw new InvalidOperationException("Seed " + seed + " failed: " + e.Message, e); }
                results.Add(match.Digest);
                rounds += match.Index;
                if (match.State.Result == Outcome.A) wonA++;
                if (match.State.Result == Outcome.B) wonB++;
            }
            return FormattableString.Invariant(
                $"seeds={count} rounds={rounds} A={wonA} B={wonB} draws={count-wonA-wonB} NP={releases} OC2+={charged} trait={bonuses} ") +
                Session.Hash(string.Join("|", results));
        }

        internal static void Run()
        {
            var roster = LaplacePilot.Create();
            Check(roster.SwapTeams().Canonical != roster.Canonical &&
                roster.SwapTeams().SwapTeams().Canonical == roster.Canonical, "Team swap not reversible");
            Check(Simulate(Practice.Seed, rules: roster).Digest !=
                Simulate(Practice.Seed, rules: roster, swapPatterns: true).Digest, "Pattern swap had no effect");
            Inputs();
            Positions();
            var baseline = new Duel(Sample());
            Check(baseline.Digest != new Duel(Sample(attack: 999)).Digest, "Rules not bound");
            Check(baseline.Digest != new Duel(Sample(np: 1)).Digest, "Resources not bound");
            Check(new Duel(Practice.Start(1)).Digest != new Duel(Practice.Start(2)).Digest, "Seed not bound");
            var seeds = new uint[] { 1, 2, 3, 4, Practice.Seed, uint.MaxValue };
            var expected = seeds.Select(s => Simulate(s).Digest).ToArray();
            var actual = new string[seeds.Length * 2];
            Parallel.For(0, actual.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 },
                i => actual[i] = Simulate(seeds[i % seeds.Length]).Digest);
            Check(actual.SequenceEqual(expected.Concat(expected)), "Interleaved rooms diverged");
            var original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
                Check(Simulate(Practice.Seed).Digest == expected[4], "Culture-dependent encoding");
            }
            finally { CultureInfo.CurrentCulture = original; }
        }
    }
}
