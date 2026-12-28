using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ScrapGo.Battle;
using ScrapGo.Protocol;

namespace ScrapGo.Probe
{
    internal static class Showcase
    {
        internal static string Choose(Match match, Seat side) => Practice.Choose(((Duel)match).State, side);

        internal static string Play(Match match, Seat side)
        {
            var duel = (Duel)match;
            var team = duel.State.Team(side);
            var hand = team.Hand;
            string suggested = Choose(duel, side);
            Print(duel.State);
            Console.WriteLine($"You are {side}. Hand " + string.Join(" ", team.Cards.Select((c, i) => $"{i}={c.Color}@{c.Owner}")) +
                $" | X/Y/Z={hand.Specials}");
            foreach (var unit in team.Members.Where(m => m.Alive))
            {
                for (int i = 0; i < unit.Cooldowns.Count; i++)
                {
                    var p = duel.State.Rules.Get(unit.Definition.Skills[i]);
                    string target = p.Selection == Target.Self ? "0" : p.Selection == Target.Ally ? "ally" : "enemy";
                    Console.WriteLine($"  /{unit.Position+1}{i+1}{target} CD {unit.Cooldowns[i]} " +
                        string.Join(" ", p.Effects.Select(e => $"{e.Kind}({e.Value},{e.Target})")));
                }
            }
            Console.WriteLine("Fill six slots. 0-4 twice max, X/Y/Z cost two slots. Optional /unit-skill-target triples.");
            while (true)
            {
                Console.Write($"Enter plan or press Return for [{suggested}] > ");
                string text = Console.ReadLine() ?? throw new EndOfStreamException("Input closed");
                if (text.Length == 0) return suggested;
                try { match.Validate(side, text); return text; }
                catch (ArgumentException error) { Console.WriteLine(error.Message); }
            }
        }

        private static void Print(BattleState state)
        {
            foreach (var t in new[] { state.A, state.B })
                Console.WriteLine($"{t.Side}  " + string.Join("  ", t.Members.Select(u =>
                    $"#{u.Id} HP {u.Hp} NP {u.Np / 100}%")) + $"  stars {t.Stars}");
        }

        internal static void Report(Match match)
        {
            var d = (Duel)match;
            Console.WriteLine($"Round {d.Index}  {d.PlanA} vs {d.PlanB}");
            Console.WriteLine("  " + string.Join("  ", d.Last.Events.Where(e => e.Kind == EventKind.Action ||
                e.Kind == EventKind.Blocked || e.Kind == EventKind.Revived || e.Kind == EventKind.Died ||
                e.Kind == EventKind.Overcharge || e.Kind == EventKind.TraitBonus).Select(e =>
                    e.Kind == EventKind.Action ? Session.Encode(e.Action.Value) :
                    e.Kind == EventKind.Overcharge ? $"#{e.Source}:OC{e.Value}" :
                    e.Kind == EventKind.TraitBonus ? $"#{e.Target}:Trait({e.Detail})x{e.Value}/10000" :
                    e.Kind == EventKind.Blocked ? $"#{e.Source}:{e.Reason}" : $"#{e.Target}:{e.Kind}")));
            Print(d.State);
            Console.WriteLine($"  {d.Digest.Substring(0, 12)}  {d.State.Result}");
        }

        internal static string Run(string mode, string path, uint seed = Practice.Seed)
        {
            if (mode == "replay") return Replay.VerifyPractice(File.ReadLines(path), Report).Digest;
            var d = new Duel(Practice.Start(seed));
            var records = new List<string> { Replay.Header(d, seed) };
            while (!d.Finished)
            {
                string a = mode == "play" ? Play(d, Seat.A) : Choose(d, Seat.A);
                d = d.Play(a, Choose(d, Seat.B));
                records.Add(Replay.Entry(d));
                if (mode != "arena") Report(d);
            }
            if (path != null)
            {
                using var output = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write),
                    new UTF8Encoding(false));
                foreach (string line in records) output.WriteLine(line);
            }
            return d.Digest;
        }
    }
}
