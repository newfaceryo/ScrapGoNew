using System;
using System.Collections.Generic;
using System.Linq;
using ScrapGo.Battle;
using ScrapGo.Protocol;
using UnityEngine;

namespace ScrapGo.Client
{
    public sealed partial class MatchTable : MonoBehaviour
    {
        private Duel match;
        // Index zero is the opening position. Browsing never replaces the live match.
        private readonly List<Duel> history = new List<Duel>();
        private int viewedRound;
        private Duel VisiblePosition => showingReport ? history[viewedRound] : match;
        private Draft draft;
        private Seat side;
        private bool showingReport, locked, help, details;
        private int page;
        private string notice, tip;
        private string[] lines;
        private uint seed = Practice.Seed;
#if !UNITY_WEBGL || UNITY_EDITOR
        private LocalPeer peer;
        private int secondsLeft = -1;
        private static string ClockText(int seconds) => (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
        private bool lobby;
        private bool LanGame => peer?.Invite != null;
        private bool Online => peer != null;
        private bool Ready => peer == null || peer.Ready(match);
#else
        private const bool lobby = false, LanGame = false;
        private const bool Online = false;
        private const bool Ready = true;
#endif
        private bool Editing => !locked && !showingReport && Ready && !help && !lobby;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            Application.runInBackground = true;
            SetUpCanvas();
            var families = new[] { "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "Arial" };
            face = Font.CreateDynamicFontFromOSFont(families, 20);
            StartMatch(Seat.A, seed);
            StartCheckIfRequested();
        }

        private void StartMatch(Seat local, uint dealSeed)
        {
            side = local;
            seed = dealSeed;
            match = new Duel(Practice.Start(seed));
            history.Clear();
            history.Add(match);
            viewedRound = 0;
            notice = "";
            PlanTurn();
        }

        private void PlanTurn()
        {
            dirty = true;
            locked = showingReport = details = help = false;
            draft = new Draft(match.State, side);
            page = 0;
        }

        private void NewPractice()
        {
            Disconnect();
            StartMatch(Seat.A, seed == uint.MaxValue ? 1u : seed + 1);
        }

        private void Connect(bool first)
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            Disconnect();
            try
            {
                peer = new LocalPeer(first);
                StartMatch(peer.Side, Practice.Seed);
            }
            catch (Exception e)
            {
                notice = "连接失败，请检查是否已经开房。";
                Debug.LogWarning(e.Message);
            }
#endif
        }

        private void Update()
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            if (lobby) UpdateLobby();
            int remaining = pending != null && !joining ? pending.SecondsLeft :
                peer != null && peer.Ready(match) ? peer.SecondsLeft : -1;
            if (remaining != secondsLeft)
            {
                secondsLeft = remaining;
                dirty = true;
            }
            if (peer == null) return;
            if (peer.TryRead(out var next)) Confirm(next);
            if (peer.Failure != null && !match.Finished && string.IsNullOrEmpty(notice))
            {
                notice = peer.Failure;
                dirty = true;
                locked = true;
            }
#endif
        }

        private void Disconnect()
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            CloseLobby();
            peer?.Dispose();
            peer = null;
#endif
        }

        private void OnDestroy()
        {
            Disconnect();
            foreach (var sprite in corners.Values)
            {
                Destroy(sprite.texture);
                Destroy(sprite);
            }
            if (face != null) Destroy(face);
        }

        private void Commit()
        {
            if (!Editing || !draft.CanLock) return;
            string input = draft.Text;
            match.Validate(side, input);
#if !UNITY_WEBGL || UNITY_EDITOR
            if (peer != null)
            {
                locked = peer.Submit(match, input);
                return;
            }
#endif
            Confirm(match.Play(input, Practice.Choose(match.State, Seat.B)));
        }

        private void Confirm(Duel next)
        {
            match = next;
            history.Add(next);
            locked = false;
            showingReport = true;
            help = false;
            ViewRound(next.Index);
        }

        private void ViewRound(int index)
        {
            viewedRound = index;
            lines = history[index].Last.Events.Select(Describe).Where(s => s != null).ToArray();
            page = 0;
            dirty = true;
        }

        private void Header()
        {
            for (int n = 0; n < 3; n++) Slash(42 + n * 13, 24, 8, 34, 23, n == 2 ? Gold : Mint);
            Label(94, 16, 205, 48, "SCRAPGO", 31, Paper, true);
            Box(282, 26, 1, 28, Border);
            Label(301, 21, 195, 37, Online ? (LanGame ? "邀请对战  /  " : "本机直连  /  ") + side : "人机练习", 19, Mint, true);
            bool past = showingReport && viewedRound < match.Index;
            Label(505, 19, 400, 42, (past ? "回看  " : "回合  ") +
                (showingReport ? viewedRound : match.State.Round).ToString("00") +
                "  /  " + (past ? match.Index : BattleRules.MaxRounds), 22, Paper, true, TextAnchor.MiddleCenter);
            if (Online)
            {
#if !UNITY_WEBGL || UNITY_EDITOR
                if (secondsLeft >= 0 && !match.Finished && !locked)
                    Label(826, 19, 196, 42, (showingReport ? "下轮选牌  " : "选牌  ") + ClockText(secondsLeft),
                        18, secondsLeft <= 30 ? Coral : Gold, true, TextAnchor.MiddleCenter);
#endif
                if (Button(1033, 17, 237, 46, "返回练习", true)) NewPractice();
            }
            else
            {
#if !UNITY_WEBGL || UNITY_EDITOR
                if (Button(910, 17, 114, 46, "局域网", true, selected: true)) OpenLobby();
                if (Button(1033, 17, 114, 46, "同机开房", true)) Connect(true);
                if (Button(1156, 17, 114, 46, "加入对局", true)) Connect(false);
#endif
            }
            if (Button(1280, 17, 124, 46, "玩法说明", true)) help = true;
            Box(36, 77, 1368, 1, Border);
        }

        private void Roster(Team team, float x, Color accent)
        {
            bool mine = side == team.Side;
            Label(x, 85, 340, 34, (mine ? "我方" : "对手") + "   /   " + team.Side, 20, accent, true);
            Label(x + 480, 85, 190, 34, "暴击星   " + team.Stars.ToString("00"), 18, Gold, true, TextAnchor.MiddleRight);
            for (int i = 0; i < 3; i++)
            {
                Unit u = team.Members[i];
                float left = x + i * 228;
                bool selectable = Editing && draft.CanTarget(u);
                var rect = new Rect(left, 126, 218, 143);
                bool hover = rect.Contains(pointer);
                if (selectable && Hit(rect)) draft.Select(u);
                Box(left, 126, 218, 143, selectable ? (hover ? Paper : Gold) : Border, 8);
                Box(left + 2, 128, 214, 139, u.Alive ? Surface : Muted, 7);
                Box(left + 15, 142, 5, 21, u.Alive ? accent : Dim, 2);
                Label(left + 28, 135, 58, 34, NameOf(u.Id), 22, u.Alive ? Paper : Dim, true);
                var traits = u.Traits.Distinct().ToArray();
                if (u.Alive && traits.Length > 0)
                    Label(left + 85, 137, 65, 30, "特性 " + traits[0] + (traits.Length > 1 ? "+" : ""), 15, Dim);
                Label(left + 151, 137, 52, 30, selectable ? "选目标" : u.Alive ? team.Side + (i + 1).ToString() : "退场",
                    16, selectable ? Gold : Dim, true, TextAnchor.MiddleRight);
                Meter(left + 15, 174, "HP", u.Hp, u.Definition.MaxHp, accent, false);
                Meter(left + 15, 201, "NP", u.Np, BattleRules.Scale, Gold, true);
                int visible = 0;
                string strips = "";
                foreach (var status in u.Statuses)
                {
                    string label = StatusName(status.Effect);
                    if (visible >= 3 || strips.Length + label.Length > 10) break;
                    strips += (visible == 0 ? "" : "  ") + label;
                    visible++;
                }
                if (u.Statuses.Count > visible) strips += "  +" + (u.Statuses.Count - visible);
                if (strips.Length == 0) strips = u.Alive ? "状态正常" : "已失去行动能力";
                Label(left + 15, 231, 192, 29, strips, 15, u.Statuses.Count > 0 ? Gold : Dim);
                if (hover && u.Alive)
                    tip = NameOf(u.Id) + "  /  特性 " + (traits.Length == 0 ? "无" : string.Join("、", traits)) +
                        "  /  当前OC" + u.Overcharge + "     " + string.Join("  ", u.Statuses.Select(s =>
                            StatusName(s.Effect) + (s.Turns > 0 ? " " + s.Turns + "轮" : "") +
                            (s.Uses > 0 ? " " + s.Uses + "次" : "") + (s.Charge > 1 ? " OC" + s.Charge : "")));
            }
        }

        private void Meter(float x, float y, string name, int value, int max, Color accent, bool np)
        {
            Label(x, y, 33, 24, name, 14, Dim, true);
            Box(x + 32, y + 9, 92, 7, Background, 3);
            float amount = Mathf.Min(1, value / (float)max) * 92;
            if (amount > 0) Box(x + 32, y + 9, amount, 7, accent, 3);
            Label(x + 124, y, 64, 24, np ? value / 100 + "%" : value.ToString(),
                16, np && value >= max ? Gold : Paper, true, TextAnchor.MiddleRight);
        }
    }
}
