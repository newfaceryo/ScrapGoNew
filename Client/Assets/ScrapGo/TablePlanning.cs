using System.Collections.Generic;
using System.Linq;
using ScrapGo.Battle;
using UnityEngine;

namespace ScrapGo.Client
{
    public sealed partial class MatchTable
    {
        private void Skills()
        {
            Box(36, 288, 630, 243, Surface, 10);
            Label(56, 302, 230, 37, "前置技能", 22, Paper, true);
            Label(259, 304, 388, 32, "按选择顺序交替施放  ·  再点取消", 16, Dim, false, TextAnchor.MiddleRight);
            for (int i = 0; i < 3; i++)
            {
                Unit u = draft.Team.Members[i];
                float y = 349 + 54 * i;
                Label(57, y, 72, 44, NameOf(u.Id), 18, u.Alive ? Paper : Dim, true);
                for (int j = 0; j < u.Definition.Skills.Count; j++)
                {
                    float x = 132 + 174 * j;
                    string key = Draft.Key(u, j);
                    int order = draft.Order(key), selected = draft.Chosen(key);
                    bool pending = draft.Pending == key;
                    var power = match.State.Rules.Get(u.Definition.Skills[j]);
                    string prefix = pending ? "选目标 " : order == 0 ? "" : order + "  ";
                    string suffix = u.Cooldowns[j] > 0 ? "  " + u.Cooldowns[j] + "轮" : selected > 0 ? " / " + NameOf(selected) : "";
                    if (Button(x, y, 165, 44, prefix + PowerName(power.Id) + suffix, Editing && draft.Usable(u, j),
                        selected: pending || order > 0, size: 16)) draft.Skill(u, j);
                    if (new Rect(x, y, 165, 44).Contains(pointer))
                        tip = PowerHint(power);
                }
            }
        }

        private void Sequence()
        {
            Box(686, 288, 718, 243, Surface, 10);
            Label(706, 302, 250, 37, "行动序列", 22, Paper, true);
            Label(1000, 302, 382, 37, "红克绿   /   绿克蓝   /   蓝克红", 17, Dim, true, TextAnchor.MiddleRight);
            var slots = new List<(char c, bool second)>();
            var seen = new HashSet<char>();
            foreach (char c in draft.Cards)
            {
                slots.Add((c, !seen.Add(c)));
                if (c >= 'X') slots.Add((c, true));
            }
            for (int i = 0; i < 6; i++)
            {
                float x = 706 + i * 114;
                bool full = i < slots.Count;
                var entry = full ? slots[i] : ('-', false);
                bool special = entry.Item1 >= 'X';
                int index = entry.Item1 - (special ? 'X' : '0');
                char color = !full ? '-' : special ? draft.Hand.Specials[index] : draft.Hand.Normal[index];
                Color ink = full ? Hue(color) : Dim;
                Box(x, 351, 104, 115, full ? Color.Lerp(Background, ink, .13f) : Muted, 7);
                if (full) Box(x + 10, 351, 84, 3, ink);
                Label(x + 11, 359, 80, 25, "0" + (i + 1), 15, Dim, true);
                if (!full)
                {
                    Label(x, 381, 104, 52, "+", 26, i == slots.Count ? Mint : Border, false, TextAnchor.MiddleCenter);
                    continue;
                }
                int id = special ? draft.Team.Members[index].Id : draft.Team.Cards[index].Owner;
                Label(x, 382, 104, 39, NameOf(id), 20, ink, true, TextAnchor.MiddleCenter);
                string type = special ? (entry.Item2 ? "释放" : "准备") : entry.Item2 ? "弱化 70%" : "普攻";
                Label(x, 425, 104, 28, type, 16, Paper, false, TextAnchor.MiddleCenter);
            }
            string status = locked ? "已锁定，正在等待对方揭晓" :
                !Ready ? (side == Seat.A ? "已开房，另一窗口点击「加入对局」" : "正在连接同机对手") :
                draft.Pending != null ? (draft.Selection == Target.Ally ? "点击上方高亮的我方队员" : "点击上方高亮的对方队员") :
                draft.CanLock ? "六格已排满，可以锁定出牌" : "从下方选牌填满六格，宝具自动占相邻两格";
            if (!string.IsNullOrEmpty(notice)) status = notice;
            Label(706, 478, 677, 36, status, 17, draft.Pending != null || notice != "" ? Gold : Mint, true);
        }

        private void HandRow()
        {
            Label(36, 548, 790, 42, "本轮手牌", 23, Paper, true);
            Label(167, 550, 635, 40, "同一张最多用两次，第二次不能暴击", 17, Dim);
            Label(885, 548, 188, 42, "宝具", 23, Gold, true);
            Label(965, 550, 440, 40, "NP 满 100% 可选，OC 以释放时为准", 17, Dim);
            for (int i = 0; i < 5; i++) CardButton(36 + i * 164, 153, (char)('0' + i), i, false);
            for (int i = 0; i < 3; i++) CardButton(885 + i * 176, 167, (char)('X' + i), i, true);
        }

        private void CardButton(float x, float width, char token, int i, bool special)
        {
            var u = special ? draft.Team.Members[i] : draft.State.Get(draft.Team.Cards[i].Owner);
            char color = special ? u.Definition.SpecialColor : draft.Hand.Normal[i];
            Color hue = Hue(color);
            bool available = draft.Available(token);
            bool enabled = Editing && available;
            int count = draft.Cards.Count(c => c == token);
            var r = new Rect(x, 599, width, 151);
            bool hover = r.Contains(pointer);
            if (enabled && Hit(r)) draft.Pick(token);
            if (hover) tip = special ? PowerHint(match.State.Rules.Get(u.Definition.Special), u.Overcharge) :
                NameOf(u.Id) + "的" + HueName(color) + "牌   /   首次正常攻击，重复选择按基础攻击力的 70% 结算，不产星、不暴击。";
            Color ink = available ? hue : Color.Lerp(hue, Background, .5f);
            Box(x, 599, width, 151, enabled && hover ? Paper : special && available ? Gold : Border, 9);
            Box(x + 2, 601, width - 4, 147, Color.Lerp(Muted, ink, enabled && hover ? .25f : available ? .12f : .035f), 8);
            Label(x + 14, 610, width - 28, 27, NameOf(u.Id), 18, available ? Paper : Dim, true);
            Label(x + width - 54, 610, 39, 27, HueName(color), 17, ink, true, TextAnchor.MiddleRight);
            Mark(x + width / 2, 667, color, ink);
            string footer = special ? count > 0 ? "已排入" : !u.Alive ? "已退场" : u.Np < BattleRules.Scale ?
                "NP " + u.Np / 100 + "%" : draft.Hand.Specials[i] == '-' ? "不可用" :
                PowerName(u.Definition.Special) + "  OC" + u.Overcharge :
                count == 0 ? "普攻" : count == 1 ? "再用 70%" : "已用完";
            Label(x, 704, width, 33, footer, 17, available ? (special ? Gold : Paper) : Dim,
                true, TextAnchor.MiddleCenter);
        }

        private void Controls()
        {
            Box(36, 777, 1368, 1, Border);
            Label(36, 787, 1357, 35, tip ?? "对手看不到你的选择。锁定前可以更改牌序和技能，或使用推荐排法。",
                17, tip == null ? Dim : Gold);
            if (Button(36, 830, 112, 50, "撤回", Editing && draft.CanUndo)) draft.Undo();
            if (Button(160, 830, 112, 50, "清空", Editing && draft.CanUndo)) draft.Clear();
            if (Button(994, 830, 148, 50, "推荐排法", Editing)) draft.Suggest();
            if (Button(1156, 830, 248, 50, locked ? "已锁定" : "锁定出牌    " + draft.Slots + " / 6",
                Editing && draft.CanLock, primary: true)) Commit();
        }

        private void Instructions()
        {
            Box(0, 0, 1440, 900, new Color(0, 0, 0, .76f));
            Box(212, 160, 1016, 562, Surface, 12);
            Label(258, 194, 850, 50, "六格对决   /   玩法说明", 29, Mint, true);
            string[] hints = {
                "双方同时暗选。红胜绿、绿胜蓝、蓝胜红。普通平局双方各扣 1 HP，并获得 NP 和暴击星。",
                "普通牌最多使用两次。第二次按 70% 基础攻击力结算，不能暴击、不产星。三连胜可追加攻击。",
                "宝具需 100% NP，占准备和释放两格。即使比色输了，只要先手攻击后仍能行动，依然可以释放。",
                "宝具每满 100% NP 获得 1 档 OC，技能也能加档，最高 5 档。释放时消耗全部 NP，战报显示实际档位。",
                "先点技能，按高亮选择目标。双方技能交替结算，A 先手。技能按钮上的轮数表示剩余冷却。",
                "点「推荐排法」可自动选择技能和卡牌。锁定后看本轮战报。全灭的一方输，第 30 轮仍未决则平局。",
                "两台电脑点「局域网」分享邀请。同机双开也可点「同机开房」和「加入对局」。断线需重新开房。"
            };
            for (int i = 0; i < hints.Length; i++)
                Label(260, 255 + i * 50, 930, 48, hints[i], 18, Paper);
            if (Button(597, 626, 245, 54, "回到对局", true, primary: true, modal: true)) help = false;
        }
    }
}
