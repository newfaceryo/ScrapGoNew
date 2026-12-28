using System;
using System.Collections.Generic;

namespace ScrapGo.Battle
{
    // Both the schedule fixtures and the stateful engine use this slot ordering.
    public enum Seat { Both, A, B }
    public enum ActionKind { Draw, Strike, Prepare, Release, Extra }

    public readonly struct BattleAction
    {
        public readonly int Slot;
        public readonly Seat Actor;
        public readonly ActionKind Kind;
        public readonly bool Weak;
        public BattleAction(int slot, Seat actor, ActionKind kind, bool weak = false)
        {
            Slot = slot;
            Actor = actor;
            Kind = kind;
            Weak = weak;
        }
    }

    public sealed class Hand
    {
        public readonly string Normal; // five R, G, B entries in deal order
        public readonly string Specials; // available colors for X, Y, Z. '-' means unavailable
        public Hand(string normal, string specials)
        {
            if (normal == null || normal.Length != 5 || specials == null || specials.Length != 3)
                throw new ArgumentException("Wrong hand size");
            foreach (char c in normal) if ("RGB".IndexOf(c) < 0) throw new ArgumentException("Invalid card");
            foreach (char c in specials) if ("RGB-".IndexOf(c) < 0) throw new ArgumentException("Invalid special");
            Normal = normal;
            Specials = specials;
        }
    }

    public static class Clash
    {
        public const int Slots = 6;
        internal readonly struct Step
        {
            public readonly char Color;
            public readonly ActionKind Kind;
            public readonly int Index;
            public readonly bool Weak;
            public Step(char color, ActionKind kind, int index, bool weak = false)
            {
                Color = color;
                Kind = kind;
                Index = index;
                Weak = weak;
            }
        }

        // A normal input is a hand index, not a color or caller-supplied weakness flag.
        // One special consumes two adjacent slots. The caller cannot skip preparation.
        internal static Step[] Expand(Hand hand, string plan)
        {
            if (plan == null || plan.Length < 3 || plan.Length > Slots)
                throw new ArgumentException("Bad plan length");
            var steps = new Step[Slots];
            int used = 0;
            var counts = new int[5];
            int specials = 0;
            foreach (char c in plan)
            {
                if (used >= Slots) throw new ArgumentException("Too many slots");
                if (c >= '0' && c <= '4')
                {
                    int index = c - '0';
                    if (++counts[index] > 2) throw new ArgumentException("Third use of a card");
                    steps[used++] = new Step(hand.Normal[index], ActionKind.Strike, index, counts[index] == 2);
                }
                else if (c >= 'X' && c <= 'Z')
                {
                    int index = c - 'X';
                    char color = hand.Specials[index];
                    if (used + 2 > Slots || color == '-' || (specials & (1 << index)) != 0)
                        throw new ArgumentException("Invalid special");
                    specials |= 1 << index;
                    steps[used++] = new Step(color, ActionKind.Prepare, index);
                    steps[used++] = new Step(color, ActionKind.Release, index);
                }
                else throw new ArgumentException("Unknown card");
            }
            if (used != Slots) throw new ArgumentException("Incomplete plan");
            return steps;
        }

        public static void Validate(Hand hand, string plan) => Expand(hand, plan);

        public static Seat Compare(char a, char b)
        {
            if ("RGB".IndexOf(a) < 0 || "RGB".IndexOf(b) < 0) throw new ArgumentException("Unknown color");
            if (a == b) return Seat.Both;
            return (a == 'R' && b == 'G') || (a == 'G' && b == 'B') || (a == 'B' && b == 'R')
                ? Seat.A : Seat.B;
        }

        public static BattleAction[] Resolve(Hand a, Hand b, string planA, string planB)
        {
            var left = Expand(a, planA);
            var right = Expand(b, planB);
            var output = new List<BattleAction>(Slots + 2);
            var streak = new Streak();
            for (int i = 0; i < Slots; i++)
            {
                var x = left[i];
                var y = right[i];
                streak.Schedule(i, x, y, Compare(x.Color, y.Color), output.Add);
            }
            return output.ToArray();
        }

        internal sealed class Streak
        {
            private int streak;
            private Seat last;

            // Emit one candidate at a time. Its effects may invalidate the next one.
            internal void Schedule(int i, Step x, Step y, Seat winner, Action<BattleAction> emit)
            {
                if (winner == Seat.Both)
                {
                    bool castA = x.Kind == ActionKind.Release;
                    bool castB = y.Kind == ActionKind.Release;
                    if (castA) emit(new BattleAction(i, Seat.A, ActionKind.Release));
                    if (castB) emit(new BattleAction(i, Seat.B, ActionKind.Release));
                    if (!castA && !castB) emit(new BattleAction(i, Seat.Both, ActionKind.Draw));
                    last = Seat.Both;
                    streak = 0;
                    return;
                }
                var first = winner == Seat.A ? x : y;
                var second = winner == Seat.A ? y : x;
                var loser = winner == Seat.A ? Seat.B : Seat.A;
                emit(new BattleAction(i, winner, first.Kind, first.Weak));
                if (second.Kind == ActionKind.Release)
                    emit(new BattleAction(i, loser, ActionKind.Release));
                streak = last == winner ? streak + 1 : 1;
                last = winner;
                if (streak >= 3 && first.Kind != ActionKind.Prepare)
                {
                    emit(new BattleAction(i, winner, ActionKind.Extra));
                    streak = 0;
                }
            }
        }
    }
}
