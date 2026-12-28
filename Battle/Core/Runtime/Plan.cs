using System;
using System.Collections.Generic;

namespace ScrapGo.Battle
{
    // Wire format: six expanded slots followed by optional /position-skill-target triples.
    // Example: 11Y22/110/224 selects B1 (unit 4) for A2's second skill.
    internal sealed class Plan
    {
        internal readonly struct Cast
        {
            public readonly int Owner, Index, Selected;
            public Cast(int owner, int index, int selected)
            {
                Owner = owner;
                Index = index;
                Selected = selected;
            }
        }

        internal readonly List<Cast> Skills = new List<Cast>();
        internal readonly Clash.Step[] Steps;

        internal Plan(BattleState state, Seat side, string text)
        {
            if (state.Result != Outcome.Ongoing) throw new InvalidOperationException("Match finished");
            if (text == null || text.Length > 42) throw new ArgumentException("Invalid plan length");
            var team = state.Team(side);
            var tokens = text.Split('/');
            Steps = Clash.Expand(team.Hand, tokens[0]);
            int seen = 0;
            for (int i = 1; i < tokens.Length; i++)
            {
                string t = tokens[i];
                if (t.Length != 3 || t[0] < '1' || t[0] > '3' || t[1] < '1' || t[1] > '3' ||
                    t[2] < '0' || t[2] > '6') throw new ArgumentException("Expected /<owner 1-3><skill 1-3><target 0-6>");
                int position = t[0] - '1', index = t[1] - '1', selected = t[2] - '0';
                var owner = team.Members[position];
                int bit = 1 << (position * 3 + index);
                if ((seen & bit) != 0 || !owner.Alive || owner.Has(EffectKind.Stun) || owner.Has(EffectKind.SkillSeal) ||
                    index >= owner.Cooldowns.Count || owner.Cooldowns[index] != 0)
                    throw new ArgumentException("Unavailable or repeated skill");
                seen |= bit;
                var p = state.Rules.Get(owner.Definition.Skills[index]);
                if (!ValidTarget(state, side, p, selected)) throw new ArgumentException("Illegal skill target");
                Skills.Add(new Cast(owner.Id, index, selected));
            }
        }

        private static bool ValidTarget(BattleState state, Seat side, Power p, int id)
        {
            if (p.Selection == Target.Self) return id == 0;
            if (id == 0) return false;
            var unit = state.Get(id);
            return unit.Alive && (unit.Side == side) == (p.Selection == Target.Ally);
        }
    }
}
