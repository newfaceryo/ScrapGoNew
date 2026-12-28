using System;
using System.Linq;
using System.Text;

namespace ScrapGo.Battle
{
    // Deterministic opponent for local practice and cross-runtime conformance checks.
    // The selector only reads the public position. It never receives the other plan.
    public static class Practice
    {
        public const uint Seed = 20250525;
        public static BattleState Start(uint seed = Seed) => new BattleState(LaplacePilot.Create(), seed);
        public static BattleState StartM2(uint seed = Seed) => new BattleState(Pilot.Create(), seed);

        public static string Choose(BattleState state, Seat side) => ChooseWithPattern(state, side, side);

        // Let balance tests vary the recommendation pattern without changing seat or battle rules.
        public static string ChooseWithPattern(BattleState state, Seat side, Seat pattern)
        {
            if (pattern != Seat.A && pattern != Seat.B) throw new ArgumentOutOfRangeException(nameof(pattern));
            if (state.Result != Outcome.Ongoing) throw new InvalidOperationException("Match finished");
            var team = state.Team(side);
            var foes = state.Team(side == Seat.A ? Seat.B : Seat.A);
            int round = state.Round;
            var plan = new StringBuilder();
            int start = (round + (int)pattern) % 5;
            var specials = team.Hand.Specials;
            int special = Enumerable.Range(0, 3).Select(n => (n + round - 1) % 3)
                .FirstOrDefault(i => specials[i] != '-');
            bool cast = specials[special] != '-';
            int count = cast ? 4 : 6;
            for (int i = 0; i < count; i++)
            {
                if (cast && i == (round + (int)pattern) % 4) plan.Append((char)('X' + special));
                plan.Append((char)('0' + (start + (pattern == Seat.A ? 2 : 3) * i) % 5));
            }
            foreach (var u in team.Members)
            {
                if (!u.Alive || u.Has(EffectKind.Stun) || u.Has(EffectKind.SkillSeal)) continue;
                for (int j = 0; j < u.Cooldowns.Count; j++)
                {
                    int index = (round - 1 + j) % u.Cooldowns.Count;
                    if (u.Cooldowns[index] != 0) continue;
                    var power = state.Rules.Get(u.Definition.Skills[index]);
                    int id = power.Selection switch
                    {
                        Target.Enemy => foes.Members.Where(m => m.Alive).OrderByDescending(m => m.Np).First().Id,
                        Target.Ally => team.Members.Where(m => m.Alive).OrderBy(m => m.Hp).First().Id,
                        _ => 0
                    };
                    plan.Append('/').Append((char)('1' + u.Position)).Append((char)('1' + index)).Append((char)('0' + id));
                    break;
                }
            }
            return plan.ToString();
        }
    }
}
