using System;
using System.Collections.Generic;

namespace ScrapGo.Battle
{
    // Pure action scheduling. All actors are alive and unsealed in this experiment.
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
        private readonly struct Step
        {
            public readonly char Color;
            public readonly ActionKind Kind;
            public readonly bool Weak;
            public Step(char color, ActionKind kind, bool weak = false)
            {
                Color = color;
                Kind = kind;
                Weak = weak;
            }
        }

        // A normal input is a hand index, not a color or caller-supplied weakness flag.
        // One special consumes two adjacent slots. The caller cannot skip preparation.
        private static Step[] Expand(Hand hand, string plan)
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
                    steps[used++] = new Step(hand.Normal[index], ActionKind.Strike, counts[index] == 2);
                }
                else if (c >= 'X' && c <= 'Z')
                {
                    int index = c - 'X';
                    char color = hand.Specials[index];
                    if (used + 2 > Slots || color == '-' || (specials & (1 << index)) != 0)
                        throw new ArgumentException("Invalid special");
                    specials |= 1 << index;
                    steps[used++] = new Step(color, ActionKind.Prepare);
                    steps[used++] = new Step(color, ActionKind.Release);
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
            int streak = 0;
            Seat last = Seat.Both;
            for (int i = 0; i < Slots; i++)
            {
                var x = left[i];
                var y = right[i];
                var winner = Compare(x.Color, y.Color);
                if (winner == Seat.Both)
                {
                    bool castA = x.Kind == ActionKind.Release;
                    bool castB = y.Kind == ActionKind.Release;
                    if (castA) output.Add(new BattleAction(i, Seat.A, ActionKind.Release));
                    if (castB) output.Add(new BattleAction(i, Seat.B, ActionKind.Release));
                    if (!castA && !castB) output.Add(new BattleAction(i, Seat.Both, ActionKind.Draw));
                    last = Seat.Both;
                    streak = 0;
                    continue;
                }
                var first = winner == Seat.A ? x : y;
                var second = winner == Seat.A ? y : x;
                var loser = winner == Seat.A ? Seat.B : Seat.A;
                output.Add(new BattleAction(i, winner, first.Kind, first.Weak));
                if (second.Kind == ActionKind.Release)
                    output.Add(new BattleAction(i, loser, ActionKind.Release));
                streak = last == winner ? streak + 1 : 1;
                last = winner;
                if (streak >= 3 && first.Kind != ActionKind.Prepare)
                {
                    output.Add(new BattleAction(i, winner, ActionKind.Extra));
                    streak = 0;
                }
            }
            return output.ToArray();
        }
    }
}
