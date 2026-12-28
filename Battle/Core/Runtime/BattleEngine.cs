using System;
using System.Collections.Generic;
using System.Linq;
using static ScrapGo.Battle.BattleRules;
using static ScrapGo.Battle.EffectKind;

namespace ScrapGo.Battle
{
    public static class BattleEngine
    {
        public static void Validate(BattleState state, Seat side, string plan) => _ = new Plan(state, side, plan);

        public static RoundResult Resolve(BattleState state, string planA, string planB)
        {
            // Parse both on the same snapshot. All execution, including RNG, uses a private copy.
            var left = new Plan(state, Seat.A, planA);
            var right = new Plan(state, Seat.B, planB);
            return new Resolution(state.Copy()).Run(left, right);
        }
    }

    internal sealed partial class Resolution
    {
        private readonly BattleState state;
        private readonly List<BattleEvent> events = new List<BattleEvent>();
        private readonly int[,] stars = new int[3, 5];
        private readonly int round;
        private int slot = -1, cardId, powerId, effectIndex = -1;

        internal Resolution(BattleState state)
        {
            this.state = state;
            round = state.Round;
        }

        private void Log(EventKind kind, Unit from = null, Unit to = null, int value = 0, int detail = 0,
            int instance = 0, BlockedBy reason = BlockedBy.None, BattleAction? action = null)
        {
            if (events.Count >= 4096) throw Limit("Event budget");
            events.Add(new BattleEvent(state.NextEvent++, round, slot, kind, from?.Id ?? 0, to?.Id ?? 0,
                powerId, effectIndex, instance, value, detail, cardId, reason, action));
        }

        private int Roll(StreamId stream, int bound)
        {
            int value = state.Next(stream, bound);
            Log(EventKind.Roll, value: value, detail: (int)stream, instance: state.Cursor(stream));
            return value;
        }

        private static BlockedBy CanAct(Unit u, ActionKind kind = ActionKind.Strike)
        {
            if (!u.Alive) return BlockedBy.Dead;
            if (u.Has(Stun)) return BlockedBy.Stunned;
            if ((kind == ActionKind.Prepare || kind == ActionKind.Release) && u.Has(NPSeal)) return BlockedBy.Sealed;
            if (kind == ActionKind.Release && u.Np < Scale) return BlockedBy.LowNp;
            return BlockedBy.None;
        }

        internal RoundResult Run(Plan left, Plan right)
        {
            for (int i = 0; i < Math.Max(left.Skills.Count, right.Skills.Count); i++)
            {
                if (i < left.Skills.Count) Skill(left.Skills[i]);
                if (i < right.Skills.Count) Skill(right.Skills[i]);
            }
            Allocate(state.A);
            Allocate(state.B);
            var streak = new Clash.Streak();
            for (slot = 0; slot < Clash.Slots && state.A.Alive && state.B.Alive; slot++)
            {
                var x = left.Steps[slot];
                var y = right.Steps[slot];
                Unit a = Owner(state.A, x), b = Owner(state.B, y);
                var ax = CanAct(a, x.Kind);
                var by = CanAct(b, y.Kind);
                if (ax != BlockedBy.None && by != BlockedBy.None)
                {
                    Block(a, b, x, ax);
                    Block(b, a, y, by);
                    streak = new Clash.Streak();
                    continue;
                }
                Seat winner = ax != BlockedBy.None ? Seat.B : by != BlockedBy.None ? Seat.A : Clash.Compare(x.Color, y.Color);
                // A losing release is still a candidate. It must be checked AFTER the winner acts.
                if (ax != BlockedBy.None && x.Kind != ActionKind.Release) Block(a, b, x, ax);
                if (by != BlockedBy.None && y.Kind != ActionKind.Release) Block(b, a, y, by);
                streak.Schedule(slot, x, y, winner, action =>
                {
                    if (action.Kind == ActionKind.Draw) Draw(a, b, action);
                    else if (action.Actor == Seat.A) Act(a, b, x, action);
                    else Act(b, a, y, action);
                });
            }
            Finish();
            return new RoundResult(state, events);
        }

        private Unit Owner(Team side, Clash.Step step) => step.Kind == ActionKind.Strike ?
            state.Get(side.Cards[step.Index].Owner) : side.Members[step.Index];

        private void Block(Unit from, Unit to, Clash.Step step, BlockedBy why)
        {
            cardId = step.Kind == ActionKind.Strike ? state.Team(from.Side).Cards[step.Index].Id : 0;
            Log(EventKind.Blocked, from, to, reason: why, action: new BattleAction(slot, from.Side, step.Kind, step.Weak));
            cardId = 0;
        }

        private void Skill(Plan.Cast cast)
        {
            Unit owner = state.Get(cast.Owner);
            Unit target = cast.Selected == 0 ? owner : state.Get(cast.Selected);
            var power = state.Rules.Get(owner.Definition.Skills[cast.Index]);
            powerId = power.Id;
            BlockedBy why = CanAct(owner);
            if (why == BlockedBy.None && owner.Has(SkillSeal)) why = BlockedBy.Sealed;
            if (why == BlockedBy.None && !target.Alive) why = BlockedBy.NoTarget;
            if (why == BlockedBy.None && owner.Timers[cast.Index] > 0) why = BlockedBy.Cooldown;
            if (why != BlockedBy.None)
                Log(EventKind.Blocked, owner, target, reason: why);
            else
            {
                owner.Timers[cast.Index] = power.Cooldown;
                Log(EventKind.Skill, owner, target, power.Cooldown);
                Cast(owner, target, power, '-');
            }
            powerId = 0;
        }

        private void Allocate(Team team)
        {
            if (team.Stars == 0) return;
            var weights = new int[5];
            foreach (var unit in team.Members)
            {
                if (!team.Cards.Any(c => c.Owner == unit.Id)) continue;
                int weight = Math.Max(1, Scale + Modifier(unit, CriticalStarGather, null));
                for (int i = 0; i < 5; i++)
                    if (team.Cards[i].Owner == unit.Id) weights[i] = weight;
            }
            // Preserve the unweighted stream when the pack has no relative gather bonus.
            if (weights.All(w => w == weights[0]))
                for (int i = 0; i < weights.Length; i++) weights[i] = 1;
            while (team.Stars > 0)
            {
                int roll = Roll(StreamId.Critical, weights.Sum());
                int i = 0;
                while (roll >= weights[i]) roll -= weights[i++];
                if (++stars[(int)team.Side, i] == 10) weights[i] = 0;
                team.Stars--;
            }
            for (int i = 0; i < 5; i++)
            {
                int count = stars[(int)team.Side, i];
                if (count == 0) continue;
                cardId = team.Cards[i].Id;
                var owner = state.Get(team.Cards[i].Owner);
                Log(EventKind.Stars, owner, owner, -count);
            }
            cardId = 0;
        }

        private void Draw(Unit a, Unit b, BattleAction action)
        {
            Log(EventKind.Action, a, b, action: action);
            bool hitB = !Avoided(a, b, null), hitA = !Avoided(b, a, null);
            Hurt(a, b, hitB ? 1 : 0);
            Hurt(b, a, hitA ? 1 : 0);
            ChangeNp(a, a, 100);
            ChangeNp(b, b, 100);
            ChangeStars(a, a, 1);
            ChangeStars(b, b, 1);
        }

        private void Act(Unit from, Unit defender, Clash.Step step, BattleAction action)
        {
            var kind = action.Kind;
            bool release = kind == ActionKind.Release;
            bool extra = kind == ActionKind.Extra;
            char color = extra ? '-' : step.Color;
            var to = defender.Alive ? defender : state.Team(defender.Side).Members.FirstOrDefault(u => u.Alive);
            var why = CanAct(from, kind);
            if (why == BlockedBy.None && to == null) why = BlockedBy.NoTarget;
            cardId = kind == ActionKind.Strike ? state.Team(from.Side).Cards[step.Index].Id : 0;
            if (why == BlockedBy.None && kind != ActionKind.Prepare)
            {
                Trigger(from, Timing.BeforeAttack, to, color);
                why = CanAct(from, kind);
                if (why == BlockedBy.None && !to.Alive) why = BlockedBy.NoTarget;
            }
            if (why != BlockedBy.None)
                Log(EventKind.Blocked, from, to, reason: why, action: action);
            else
            {
                if (release) powerId = from.Definition.Special;
                Log(EventKind.Action, from, to, action: action);
                if (release)
                {
                    var power = state.Rules.Get(powerId);
                    int charge = from.Overcharge;
                    Modifier(from, OverchargeUp, null);
                    if (state.Rules.Extended) Log(EventKind.Overcharge, from, to, charge, from.Np);
                    ChangeNp(from, from, -from.Np);
                    Cast(from, to, power, color, charge);
                    powerId = 0;
                }
                else if (kind != ActionKind.Prepare)
                {
                    int count = extra || action.Weak ? 0 : stars[(int)from.Side, step.Index];
                    bool critical = count == 10 || (count > 0 && Roll(StreamId.Critical, 10) < count);
                    if (critical) Log(EventKind.Critical, from, to, count);
                    Strike(from, to, color, extra ? 15000 : Scale, false, action.Weak, critical);
                }
            }
            cardId = 0;
        }

        private void Finish()
        {
            slot = Clash.Slots;
            // Capture all listeners together. A new listener cannot fire earlier just because
            // its owner has a later seat in the same end phase.
            var units = state.A.Members.Concat(state.B.Members).ToArray();
            int firstNew = state.NextStatus;
            var pending = units.SelectMany(u => u.Buffs.Where(s => s.Effect.When == Timing.MainEnd || s.Effect.Periodic)
                .Select(s => (owner: u, status: s))).ToArray();
            foreach (var item in pending) Fire(item.owner, item.status, null);
            foreach (var u in units)
            {
                foreach (var status in u.Buffs.ToArray())
                    if (status.Id < firstNew && status.Turns > 0 && --status.Turns == 0)
                        Remove(u, status, EventKind.Expired);
                for (int j = 0; j < u.Timers.Length; j++)
                    if (u.Timers[j] > 0) u.Timers[j]--;
            }
            state.Result = !state.A.Alive ? (state.B.Alive ? Outcome.B : Outcome.Draw) :
                !state.B.Alive ? Outcome.A : round >= MaxRounds ? Outcome.Draw : Outcome.Ongoing;
            if (state.Result == Outcome.Ongoing)
            {
                state.Round++;
                state.Deal(Roll);
            }
            Log(EventKind.End, value: (int)state.Result);
        }
    }
}
