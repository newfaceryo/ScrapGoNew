using System.Collections.Generic;
using System.Linq;
using ScrapGo.Battle;
using UnityEngine;

namespace ScrapGo.Client
{
    public sealed partial class MatchTable
    {
        private void Report()
        {
            Box(36, 288, 1368, 474, Surface, 10);
            bool past = viewedRound < match.Index;
            string title = past ? "战报回看" : !match.Finished ? "本轮战报" : match.State.Result == Outcome.Draw ? "平局" :
                (match.State.Result == Outcome.A) == (side == Seat.A) ? "我方获胜" : "对手获胜";
            Label(60, 300, 209, 53, title, 26, past ? Mint : match.Finished ? Gold : Paper, true);
            Label(276, 300, 603, 53, "第 " + viewedRound + " / " + match.Index + " 轮       核对码  " +
                VisiblePosition.Digest.Substring(0, 12), 17, Dim);
            if (Button(908, 303, 137, 43, "前一轮", viewedRound > 1)) ViewRound(viewedRound - 1);
            if (Button(1057, 303, 137, 43, "后一轮", past)) ViewRound(viewedRound + 1);
            if (Button(1206, 303, 174, 43, details ? "六格概览" : "详细事件", true)) details = !details;
            Box(60, 359, 1320, 1, Border);
            if (details) DetailPage();
            else Overview();
            Label(36, 775, 1350, 42, !string.IsNullOrEmpty(notice) ? notice : tip ??
                (past ? "上方显示所选回合结束后的队伍状态。" + (Online && !match.Finished ? "回看期间对局继续计时。" : "") :
                "结算已确认。可查看之前的回合，双方同一轮的核对码应当一致。"), 17, Dim);
            if (past)
            {
                if (Button(1148, 827, 256, 53, "返回最新战报", true, primary: true)) ViewRound(match.Index);
            }
            else if (match.Finished)
            {
                if (Button(1148, 827, 256, 53, Online ? "返回练习" : "再来一局", true, primary: true)) NewPractice();
            }
            else if (Button(1148, 827, 256, 53, "下一回合", !locked, primary: true)) PlanTurn();
        }

        private void DetailPage()
        {
            const int perPage = 18;
            int total = Mathf.Max(1, (lines.Length + perPage - 1) / perPage);
            for (int i = 0; i < perPage && i + page * perPage < lines.Length; i++)
            {
                float x = 61 + (i / 9) * 670, y = 374 + (i % 9) * 41;
                Label(x, y, 639, 37, lines[page * perPage + i], 17, Paper);
            }
            Box(704, 378, 1, 361, Border);
            if (Button(36, 827, 132, 53, "上一页", page > 0)) page--;
            Label(166, 827, 130, 53, (page + 1) + " / " + total, 18, Paper, true, TextAnchor.MiddleCenter);
            if (Button(294, 827, 132, 53, "下一页", page + 1 < total)) page++;
        }

        private static List<(string label, char color)> Reveal(Team team, string text)
        {
            var result = new List<(string, char)>();
            var seen = new HashSet<char>();
            foreach (char token in text.Split('/')[0])
            {
                if (token >= 'X')
                {
                    Unit u = team.Members[token - 'X'];
                    result.Add((NameOf(u.Id) + "  准备", u.Definition.SpecialColor));
                    result.Add((NameOf(u.Id) + "  释放", u.Definition.SpecialColor));
                }
                else
                {
                    var c = team.Cards[token - '0'];
                    result.Add((NameOf(c.Owner) + (seen.Add(token) ? "  普攻" : "  弱化"), c.Color));
                }
            }
            return result;
        }

        private void Overview()
        {
            var before = history[viewedRound - 1].State;
            var a = Reveal(before.A, VisiblePosition.PlanA);
            var b = Reveal(before.B, VisiblePosition.PlanB);
            Label(65, 370, 96, 35, "格号", 16, Dim);
            Label(150, 370, 210, 35, "A 方出牌", 16, Mint, true);
            Label(360, 370, 210, 35, "B 方出牌", 16, Coral, true);
            Label(581, 370, 760, 35, "行动顺序", 16, Dim);
            for (int i = 0; i < 6; i++)
            {
                float y = 410 + 56 * i;
                if (i % 2 == 0) Box(58, y, 1324, 51, Muted, 5);
                Label(73, y, 80, 51, "0" + (i + 1), 17, Dim, true);
                Label(150, y, 200, 51, HueName(a[i].color) + "  " + a[i].label, 18, Hue(a[i].color), true);
                Label(360, y, 200, 51, HueName(b[i].color) + "  " + b[i].label, 18, Hue(b[i].color), true);
                var actions = new List<string>();
                foreach (var e in VisiblePosition.Last.Events.Where(ev => ev.Slot == i))
                {
                    if (e.Kind == EventKind.Action)
                        actions.Add(e.Action.Value.Kind == ActionKind.Draw ? "平局" : NameOf(e.Source) + ActionName(e.Action.Value));
                    else if (e.Kind == EventKind.Blocked) actions.Add(NameOf(e.Source) + Why(e.Reason));
                    else if (e.Kind == EventKind.Overcharge) actions.Add("OC" + e.Value);
                    else if (e.Kind == EventKind.TraitBonus || e.Kind == EventKind.CountBonus) actions.Add("特攻");
                    else if ((e.Kind == EventKind.Damage || e.Kind == EventKind.HpLost) && e.Value > 1)
                        actions.Add(NameOf(e.Target) + " -" + e.Value);
                    else if (e.Kind == EventKind.Revived) actions.Add(NameOf(e.Target) + "复活");
                }
                string row = actions.Count == 0 ? "双方胜负已定，本格未执行" : string.Join("  ·  ", actions);
                if (row.Length > 47) row = row.Substring(0, 44) + "…";
                Label(581, y, 787, 51, row, 17, Paper);
            }
        }
    }
}
