using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ScrapGo.Battle
{
    public enum Outcome { Ongoing, A, B, Draw }
    public enum StreamId { Deal, Critical, Effect }

    internal sealed class Dice
    {
        // Xorshift32 v1. For simulation only. Protocol secrets use the OS generator.
        internal uint State;
        internal int Cursor;

        internal Dice(uint seed) { State = seed == 0 ? 1u : seed; }
        internal Dice Copy() => (Dice)MemberwiseClone();

        internal int Next(int bound)
        {
            // The non-zero stream contains 1..uint.MaxValue. Reject the incomplete tail.
            uint limit = uint.MaxValue - uint.MaxValue % (uint)bound;
            do
            {
                State ^= State << 13;
                State ^= State >> 17;
                State ^= State << 5;
                Cursor++;
            } while (State > limit);
            return (int)((State - 1) % (uint)bound);
        }
    }

    public sealed class Status
    {
        public readonly int Id, Source, PowerId, EffectIndex, Charge;
        public readonly Effect Effect;
        public int Turns { get; internal set; }
        public int Uses { get; internal set; }

        internal Status(int id, int source, Power power, int index, int charge)
        {
            Id = id;
            Source = source;
            PowerId = power.Id;
            EffectIndex = index;
            Charge = power.HasStages ? charge : 1;
            Effect = power.AtCharge(Charge)[index];
            Turns = Effect.Turns;
            Uses = Effect.Uses;
        }

        internal Status Copy() => (Status)MemberwiseClone();
    }

    public sealed class Unit
    {
        public readonly int Id;
        public readonly Fighter Definition;
        public Seat Side => Id < 4 ? Seat.A : Seat.B;
        public int Position => (Id - 1) % 3;
        public int Hp { get; internal set; }
        public int Np { get; internal set; }
        public bool Alive => Hp > 0;
        // This preview never consumes buff uses. Re-evaluate after skills, immediately before release.
        public int Overcharge => Math.Clamp(Np / BattleRules.Scale +
            Buffs.Where(b => b.Effect.Kind == EffectKind.OverchargeUp).Sum(b => b.Effect.Value), 1, 5);
        public IEnumerable<int> Traits => ActiveTraits(false);
        internal IEnumerable<int> BuffTraits => Buffs.SelectMany(b => b.Effect.Traits);

        // Duplicate granted traits matter for count-based effects. Suppression has final priority.
        internal IEnumerable<int> ActiveTraits(bool includeBuffs, IEnumerable<int> extra = null)
        {
            var suppress = Buffs.Where(b => b.Effect.Kind == EffectKind.SuppressTrait)
                .Select(b => b.Effect.Value).ToArray();
            var traits = Definition.Tags.Concat(Buffs.Where(b => b.Effect.Kind == EffectKind.AddTrait)
                .Select(b => b.Effect.Value));
            if (includeBuffs) traits = traits.Concat(BuffTraits);
            if (extra != null) traits = traits.Concat(extra);
            return traits.Where(t => !suppress.Contains(t));
        }
        public readonly IReadOnlyList<Status> Statuses;
        public readonly IReadOnlyList<int> Cooldowns;
        internal readonly List<Status> Buffs;
        internal readonly int[] Timers;

        internal Unit(int id, Fighter definition, int np, Unit previous = null)
        {
            Id = id;
            Definition = definition;
            Hp = previous?.Hp ?? definition.MaxHp;
            Np = np;
            Buffs = previous?.Buffs.Select(s => s.Copy()).ToList() ?? new List<Status>();
            Timers = previous?.Timers.ToArray() ?? new int[definition.Skills.Count];
            Statuses = Buffs.AsReadOnly();
            Cooldowns = Array.AsReadOnly(Timers);
        }

        internal Unit Copy() => new Unit(Id, Definition, Np, this);
        public bool Has(EffectKind kind) => Buffs.Any(s => s.Effect.Kind == kind);
    }

    public readonly struct Card
    {
        public readonly int Id, DeckPosition, Owner;
        public readonly char Color;

        internal Card(int id, int dealt, Unit unit, char color)
        {
            Id = id;
            DeckPosition = dealt;
            Owner = unit.Id;
            Color = color;
        }
    }

    public sealed class Team
    {
        public readonly Seat Side;
        public readonly IReadOnlyList<Unit> Members;
        public int Stars { get; internal set; }
        public bool Alive => Members.Any(u => u.Alive);
        public IReadOnlyList<Card> Cards { get; internal set; } = Array.Empty<Card>();
        public Hand Hand => new Hand(new string(Cards.Select(c => c.Color).ToArray()),
            new string(Members.Select(u => CanSelectSpecial(u) ? u.Definition.SpecialColor : '-').ToArray()));

        private static bool CanSelectSpecial(Unit u) =>
            u.Alive && u.Np >= BattleRules.Scale && !u.Has(EffectKind.Stun) && !u.Has(EffectKind.NPSeal);

        internal Team(Seat side, IEnumerable<Unit> members)
        {
            Side = side;
            Members = Array.AsReadOnly(members.ToArray());
        }

        internal Team Copy() => new Team(Side, Members.Select(u => u.Copy())) { Stars = Stars, Cards = Cards };

        internal void Deal(int[] deck, int offset, int round)
        {
            var cards = new Card[5];
            for (int i = 0; i < cards.Length; i++)
            {
                int position = deck[offset + i];
                var unit = Members[position / 5];
                // Only reassign at deal time. A casualty never hands off already locked cards.
                if (!unit.Alive) unit = Members.First(m => m.Alive);
                int id = (round - 1) * 10 + (Side == Seat.A ? 1 : 6) + i;
                cards[i] = new Card(id, position, unit, unit.Definition.Cards[position % 5]);
            }
            Cards = Array.AsReadOnly(cards);
        }
    }

    // No mutable simulation data is shared between snapshots, rooms or retries.
    public sealed class BattleState
    {
        public readonly BattleRules Rules;
        public readonly Team A, B;
        public int Round { get; internal set; } = 1;
        public Outcome Result { get; internal set; }
        internal int NextEvent = 1, NextStatus = 1;
        private readonly Dice[] dice;
        private readonly int[] deck;
        private int offset;

        public BattleState(BattleRules rules, uint seed, int initialNp = BattleRules.Scale, int[] firstDeck = null)
        {
            Rules = rules ?? throw new ArgumentNullException(nameof(rules));
            if (initialNp < 0 || initialNp > BattleRules.MaxNp || seed == 0)
                throw new ArgumentException("Invalid initial resources or seed");
            var units = rules.Lineup.Select((f, i) => new Unit(i + 1, f, initialNp)).ToArray();
            A = new Team(Seat.A, units.Take(3));
            B = new Team(Seat.B, units.Skip(3));
            dice = new[] { new Dice(seed), new Dice(seed ^ 0x9E3779B9u), new Dice(seed ^ 0x85EBCA6Bu) };
            deck = new int[15];
            if (firstDeck != null)
            {
                if (!firstDeck.OrderBy(i => i).SequenceEqual(Enumerable.Range(0, 15)))
                    throw new ArgumentException("Invalid deck");
                firstDeck.CopyTo(deck, 0);
            }
            else offset = deck.Length;
            Deal(null);
        }

        private BattleState(BattleState source)
        {
            Rules = source.Rules;
            A = source.A.Copy();
            B = source.B.Copy();
            Round = source.Round;
            Result = source.Result;
            NextEvent = source.NextEvent;
            NextStatus = source.NextStatus;
            deck = source.deck.ToArray();
            offset = source.offset;
            dice = source.dice.Select(d => d.Copy()).ToArray();
        }

        internal BattleState Copy() => new BattleState(this);
        public Team Team(Seat side) => side == Seat.A ? A : side == Seat.B ? B :
            throw new ArgumentException("Expected A or B");
        public Unit Get(int id) => id >= 1 && id <= 6 ? (id < 4 ? A : B).Members[(id - 1) % 3] :
            throw new ArgumentException("Invalid unit id");
        public int Cursor(StreamId stream) => dice[(int)stream].Cursor;
        internal int Next(StreamId stream, int bound) => dice[(int)stream].Next(bound);

        internal void Deal(Func<StreamId, int, int> roll)
        {
            if (offset == deck.Length)
            {
                for (int i = 0; i < deck.Length; i++) deck[i] = i;
                for (int i = deck.Length - 1; i > 0; i--)
                {
                    int j = (roll ?? Next)(StreamId.Deal, i + 1);
                    (deck[i], deck[j]) = (deck[j], deck[i]);
                }
                offset = 0;
            }
            A.Deal(deck, offset, Round);
            B.Deal(deck, offset, Round);
            offset += 5;
        }

        public string Canonical()
        {
            var s = new StringBuilder(FormattableString.Invariant(
                $"{Round}|{(int)Result}|{NextEvent}|{NextStatus}|{offset}|"));
            foreach (int pos in deck) s.Append((char)('a' + pos));
            foreach (var d in dice) s.Append(FormattableString.Invariant($"|r{d.State},{d.Cursor}"));
            foreach (var t in new[] { A, B })
            {
                s.Append(FormattableString.Invariant($"|s{t.Stars}"));
                foreach (var c in t.Cards) s.Append(FormattableString.Invariant($"/{c.Id},{c.DeckPosition},{c.Owner},{c.Color}"));
                foreach (var u in t.Members)
                {
                    s.Append(FormattableString.Invariant($"|u{u.Id},{u.Hp},{u.Np}"));
                    foreach (var cd in u.Timers) s.Append('/').Append(cd.ToString(CultureInfo.InvariantCulture));
                    foreach (var b in u.Buffs)
                    {
                        s.Append(FormattableString.Invariant($"/b{b.Id},{b.Source},{b.PowerId},{b.EffectIndex},{b.Turns},{b.Uses}"));
                        if (b.Charge > 1) s.Append('c').Append((char)('0' + b.Charge));
                    }
                }
            }
            return s.ToString();
        }
    }
}
