using System;
using System.Collections.Generic;
using System.Globalization;
using ScrapGo.Battle;
using static ScrapGo.Protocol.Session;

namespace ScrapGo.Protocol
{
    // A replay holds public inputs and check points only. Never export commitment salts.
    public static class Replay
    {
        public static string Header(Duel start, uint seed) =>
            FormattableString.Invariant($"SGR1 {seed} {start.Digest}");

        public static string Entry(Duel turn) =>
            FormattableString.Invariant($"{turn.Index} {turn.PlanA} {turn.PlanB} {turn.Digest}");

        public static Duel Verify(IEnumerable<string> records, Func<uint, BattleState> create,
            Action<Duel> show = null)
            => VerifyCore(records, create, null, show);

        // Only the known practice presets are eligible. Never retry a failed turn under different rules.
        public static Duel VerifyPractice(IEnumerable<string> records, Action<Duel> show = null)
            => VerifyCore(records, Practice.Start, Practice.StartM2, show);

        private static Duel VerifyCore(IEnumerable<string> records, Func<uint, BattleState> create,
            Func<uint, BattleState> previous, Action<Duel> show)
        {
            using var input = records.GetEnumerator();
            Require(input.MoveNext(), "Missing replay header");
            var header = input.Current.Split(' ');
            Require(header.Length == 3 && header[0] == "SGR1", "Unsupported replay format");
            uint seed = uint.Parse(header[1], NumberStyles.None, CultureInfo.InvariantCulture);
            var match = new Duel(create(seed));
            if (previous != null && input.Current != Header(match, seed)) match = new Duel(previous(seed));
            Require(input.Current == Header(match, seed), "Wrong replay rules or initial state");
            while (input.MoveNext())
            {
                Require(!match.Finished && input.Current.Length <= 160, "Extra or oversized record");
                var fields = input.Current.Split(' ');
                Require(fields.Length == 4, "Bad turn record");
                var next = match.Play(fields[1], fields[2]);
                Require(input.Current == Entry(next), "Replay mismatch at turn " + next.Index);
                match = next;
                show?.Invoke(next);
            }
            Require(match.Finished, "Replay ended before match finished");
            return match;
        }
    }
}
