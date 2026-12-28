using System;
using System.Collections.Generic;
using ScrapGo.Battle;

namespace ScrapGo.Protocol
{
    // An advance is tentative until both ends have checked its digest. Previous positions
    // are immutable, so a timeout or a bad acknowledgement cannot change a confirmed turn.
    public abstract class Match
    {
        public readonly string Digest;
        public readonly int Index;
        public abstract bool Finished { get; }
        public abstract void Validate(Seat side, string input);
        public abstract Match Advance(string a, string b);

        protected Match(string digest, int index)
        {
            Digest = digest;
            Index = index;
        }
    }

    public sealed class Duel : Match
    {
        public readonly BattleState State;
        public readonly RoundResult Last;
        public readonly string PlanA, PlanB;
        public override bool Finished => State.Result != Outcome.Ongoing;

        public Duel(BattleState state)
            : base(Session.Hash("duel-v1|" + state.Rules.Canonical + "|" + state.Canonical()), 0)
        {
            State = state;
        }

        private Duel(Duel before, string a, string b, RoundResult result)
            : base(Session.Hash(FormattableString.Invariant(
                $"turn|{before.Digest}|{before.Index}|{a}|{b}|{result.Canonical()}")), before.Index + 1)
        {
            State = result.Next;
            Last = result;
            PlanA = a;
            PlanB = b;
        }

        public override void Validate(Seat side, string input) => BattleEngine.Validate(State, side, input);
        public Duel Play(string a, string b) => new Duel(this, a, b, BattleEngine.Resolve(State, a, b));
        public override Match Advance(string a, string b) => Play(a, b);
    }

    public sealed class Schedule : Match
    {
        private readonly IReadOnlyList<RoundSetup> rounds;
        public override bool Finished => Index >= rounds.Count;

        public Schedule(IReadOnlyList<RoundSetup> rounds) : this(rounds, Session.Start(rounds), 0) { }

        private Schedule(IReadOnlyList<RoundSetup> rounds, string digest, int index) : base(digest, index)
        {
            this.rounds = rounds;
        }

        public override void Validate(Seat side, string input)
        {
            if (side != Seat.A && side != Seat.B) throw new ArgumentException("Unknown side");
            Clash.Validate(side == Seat.A ? rounds[Index].A : rounds[Index].B, input);
        }

        public override Match Advance(string a, string b) =>
            new Schedule(rounds, Session.Advance(Digest, Index, rounds[Index], a, b), Index + 1);
    }
}
