using System;
using System.Collections.Generic;
using System.Text;

namespace ScrapGo.Battle
{
    public enum EventKind
    {
        Skill, Action, Blocked, Damage, Heal, Np, Stars, Applied, Consumed, Expired, Removed,
        Triggered, Died, Revived, Failed, Critical, Roll, End,
        Overcharge, TraitBonus, CooldownChanged, TurnsChanged, UsesChanged, HpLost, DeathCheck, CountBonus, StateCheck
    }

    public enum BlockedBy { None, Dead, Stunned, Sealed, LowNp, NoTarget, Cooldown }

    public sealed class BattleEvent
    {
        // Pre-planning skills use slot -1. End-of-round processing uses slot 6.
        // A zero unit ID denotes a system action. For a Roll, Instance holds the stream
        // cursor, Detail the stream ID and Value the bounded result. CooldownChanged uses
        // Instance for the one-based skill slot. Otherwise Instance identifies a status or is zero.
        public readonly int Sequence, Round, Slot, Source, Target, PowerId, EffectIndex, Instance, Value, Detail, CardId;
        public readonly EventKind Kind;
        public readonly BlockedBy Reason;
        public readonly BattleAction? Action;

        internal BattleEvent(int sequence, int round, int slot, EventKind kind, int source, int target,
            int power, int index, int instance, int value, int detail, int card, BlockedBy reason, BattleAction? action)
        {
            Sequence = sequence;
            Round = round;
            Slot = slot;
            Kind = kind;
            Source = source;
            Target = target;
            PowerId = power;
            EffectIndex = index;
            Instance = instance;
            Value = value;
            Detail = detail;
            CardId = card;
            Reason = reason;
            Action = action;
        }

        internal void Append(StringBuilder s)
        {
            s.Append(FormattableString.Invariant($"|{Sequence},{Round},{Slot},{(int)Kind},{Source},{Target},{PowerId},{EffectIndex}"));
            s.Append(FormattableString.Invariant($",{Instance},{Value},{Detail},{CardId},{(int)Reason}"));
            if (Action is BattleAction a)
                s.Append(FormattableString.Invariant($",{(int)a.Actor},{(int)a.Kind},{(a.Weak ? 1 : 0)}"));
        }
    }

    public sealed class RoundResult
    {
        public readonly BattleState Next;
        public readonly IReadOnlyList<BattleEvent> Events;

        internal RoundResult(BattleState next, List<BattleEvent> events)
        {
            Next = next;
            Events = events.AsReadOnly();
        }

        public string Canonical()
        {
            var s = new StringBuilder(Next.Canonical()).Append("|events");
            foreach (var e in Events) e.Append(s);
            return s.ToString();
        }
    }
}
