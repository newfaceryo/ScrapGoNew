using System;
using System.Collections.Generic;
using System.Linq;
using ScrapGo.Battle;

namespace ScrapGo.Client
{
    // UI intent only. BattleEngine remains the authority when the plan is locked.
    public sealed class Draft
    {
        private readonly List<string> inputs = new List<string>();
        public readonly BattleState State;
        public readonly Seat Side;
        public readonly Team Team;
        public readonly Hand Hand;
        public string Cards => string.Concat(inputs.Where(t => t.Length == 1));
        public string Text => Cards + string.Concat(inputs.Where(t => t.Length == 3).Select(t => "/" + t));
        public int Slots => Cards.Sum(c => c >= 'X' ? 2 : 1);
        public string Pending { get; private set; }
        public Target Selection { get; private set; }
        public bool CanLock => Pending == null && Slots == Clash.Slots;
        public bool CanUndo => Pending != null || inputs.Count > 0;

        public Draft(BattleState state, Seat side)
        {
            State = state;
            Side = side;
            Team = state.Team(side);
            Hand = Team.Hand;
        }

        public bool Available(char card)
        {
            if (Pending != null) return false;
            int count = Cards.Count(c => c == card);
            if (card >= '0' && card <= '4') return count < 2 && Slots < Clash.Slots;
            return card >= 'X' && card <= 'Z' && Hand.Specials[card - 'X'] != '-' && count == 0 && Slots <= 4;
        }

        public void Pick(char card)
        {
            if (Available(card)) inputs.Add(card.ToString());
        }

        public void Clear()
        {
            inputs.Clear();
            Pending = null;
        }

        public void Undo()
        {
            if (Pending != null) Pending = null;
            else if (inputs.Count != 0) inputs.RemoveAt(inputs.Count - 1);
        }

        public void Suggest()
        {
            Clear();
            var fields = Practice.Choose(State, Side).Split('/');
            foreach (var c in fields[0]) inputs.Add(c.ToString());
            inputs.AddRange(fields.Skip(1));
        }

        public static string Key(Unit unit, int index) =>
            new string(new[] { (char)('1' + unit.Position), (char)('1' + index) });

        public int Order(string key) => inputs.Where(t => t.Length == 3).ToList()
            .FindIndex(t => t.StartsWith(key, StringComparison.Ordinal)) + 1;

        public int Chosen(string key) => inputs.FirstOrDefault(t => t.StartsWith(key, StringComparison.Ordinal)
            && t.Length == 3)?[2] - '0' ?? 0;

        public bool Usable(Unit unit, int index) => unit.Side == Side && unit.Alive && index >= 0 &&
            index < unit.Cooldowns.Count && !unit.Has(EffectKind.SkillSeal) && !unit.Has(EffectKind.Stun) &&
            unit.Cooldowns[index] == 0;

        public void Skill(Unit unit, int index)
        {
            if (!Usable(unit, index)) return;
            string key = Key(unit, index);
            bool cancel = Pending == key;
            Pending = null;
            if (cancel || inputs.RemoveAll(t => t.Length == 3 && t.StartsWith(key, StringComparison.Ordinal)) != 0) return;
            Selection = State.Rules.Get(unit.Definition.Skills[index]).Selection;
            if (Selection == Target.Self) inputs.Add(key + "0");
            else Pending = key;
        }

        public bool CanTarget(Unit unit) =>
            Pending != null && unit.Alive && (unit.Side == Side) == (Selection == Target.Ally);

        public void Select(Unit unit)
        {
            if (!CanTarget(unit)) return;
            inputs.Add(Pending + (char)('0' + unit.Id));
            Pending = null;
        }
    }
}
