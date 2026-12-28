#if !UNITY_WEBGL || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using UnityEngine;

namespace ScrapGo.Client
{
    public sealed partial class MatchTable
    {
        private LocalPeer pending;
        private List<(IPAddress Address, string Name)> addresses;
        private int addressIndex;
        private bool joining;
        private string invitation, lobbyNotice;

        private void OpenLobby()
        {
            lobby = true;
            joining = false;
            invitation = "";
            RefreshAddresses();
        }

        private void RefreshAddresses()
        {
            lobbyNotice = "";
            addressIndex = 0;
            try { addresses = LanInvite.Interfaces(); }
            catch (Exception)
            {
                addresses = new List<(IPAddress, string)> { (IPAddress.Loopback, "本机自测") };
                lobbyNotice = "暂时无法读取本机网卡，可以刷新或选择本机自测。";
            }
        }

        private void CloseLobby()
        {
            pending?.Dispose();
            pending = null;
            invitation = lobbyNotice = "";
            lobby = false;
            dirty = true;
        }

        private void UpdateLobby()
        {
            if (!checking && Input.GetKeyDown(KeyCode.Escape)) { CloseLobby(); return; }
            if (pending != null)
            {
                if (pending.Failure != null)
                {
                    lobbyNotice = pending.Failure;
                    pending.Dispose();
                    pending = null;
                    dirty = true;
                }
                else if (pending.Started)
                {
                    peer = pending;
                    pending = null;
                    CloseLobby();
                    StartMatch(peer.Side, peer.Invite.Number);
                }
                return;
            }
            if (checking || !joining) return;
            if (Input.GetKeyDown(KeyCode.V) && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)))
                PasteInvite();
            else foreach (var c in Input.inputString)
            {
                if (c == '\n' || c == '\r') { StartInvite(); break; }
                EditInvite(c);
            }
        }

        private void EditInvite(char c)
        {
            if (c == '\b') invitation = invitation.Length > 0 ? invitation.Substring(0, invitation.Length - 1) : "";
            else if (invitation.Length < 40 && ("0123456789. ".IndexOf(c) >= 0)) invitation += c;
            lobbyNotice = "";
            dirty = true;
        }

        private void PasteInvite()
        {
            if (LanInvite.TryParse(GUIUtility.systemCopyBuffer, out var room))
            {
                invitation = room.ToString();
                lobbyNotice = "";
            }
            else lobbyNotice = "剪贴板里没有完整的邀请。请复制地址、端口和 8 位房间号。";
            dirty = true;
        }

        private void StartInvite()
        {
            lobbyNotice = "";
            dirty = true;
            try
            {
                if (!joining) pending = LocalPeer.Host(addresses[addressIndex].Address);
                else if (LanInvite.TryParse(invitation, out var room)) pending = LocalPeer.Join(room);
                else lobbyNotice = "请检查局域网地址、端口和 8 位房间号，每项用空格隔开。";
            }
            catch (SocketException e)
            {
                lobbyNotice = e.SocketErrorCode == SocketError.AddressAlreadyInUse ?
                    "端口已占用，请重新开房。" : "当前地址不可用，请刷新并检查网络连接。";
            }
        }

        private void ShowLobby()
        {
            Box(0, 0, 1440, 900, new Color(0, 0, 0, .78f));
            Box(218, 132, 1004, 636, Surface, 14);
            Label(264, 163, 420, 52, "局域网对战", 30, Paper, true);
            Label(264, 222, 910, 34, "两台电脑连入同一可信网络，使用相同版本。无需登录或连接外网。", 18, Dim);
            if (Button(1036, 166, 136, 44, "返回练习", true, modal: true)) { CloseLobby(); return; }
            Box(264, 274, 908, 1, Border);
            if (pending != null) WaitingForInvite();
            else
            {
                if (Button(264, 300, 215, 51, "发起邀请", true, selected: !joining, modal: true))
                { joining = false; lobbyNotice = ""; }
                if (Button(490, 300, 215, 51, "加入房间", true, selected: joining, modal: true))
                { joining = true; lobbyNotice = ""; }
                if (joining) JoinFields();
                else HostFields();
            }
            if (lobbyNotice.Length != 0) Label(264, 596, 905, 46, lobbyNotice, 17, Gold, true);
        }

        private void HostFields()
        {
            var (ip, name) = addresses[addressIndex];
            bool local = IPAddress.IsLoopback(ip);
            if (name.Length > 32) name = name.Substring(0, 31) + "…";
            Label(265, 377, 902, 37, "本机地址    " + (addressIndex + 1) + " / " + addresses.Count +
                (local ? "" : "      网卡    " + name), 17, Dim, true);
            Box(264, 423, 610, 74, Background, 8);
            Label(286, 423, 344, 74, ip.ToString(), 27, Paper, true);
            Label(625, 423, 225, 74, local ? "本机自测" : "局域网", 18, local ? Gold : Mint, true, TextAnchor.MiddleRight);
            if (Button(888, 423, 135, 74, "切换地址", addresses.Count > 1, modal: true))
                addressIndex = (addressIndex + 1) % addresses.Count;
            if (Button(1037, 423, 135, 74, "刷新", true, modal: true)) RefreshAddresses();
            Label(265, 521, 904, 40, local ?
                (addresses.Count == 1 ? "未找到可用的局域网地址。请连接 Wi-Fi 或网线后点「刷新」，也可先在本机双开。" :
                "此地址只允许同机双开。要邀请其他电脑，请选择与对方同一网络的地址。") :
                "创建后把邀请交给好友。仅在所选地址等待连接，对方加入或取消后停止监听。", 18, Paper);
            Label(265, 660, 608, 54, "连接成功后将结束当前练习。取消邀请可保留原出牌。", 17, Dim);
            if (Button(902, 654, 270, 62, local ? "创建自测房间" : "创建房间", true, primary: true, modal: true))
                StartInvite();
        }

        private void JoinFields()
        {
            Label(265, 374, 900, 42, "依次输入地址、端口和 8 位房间号，用空格分隔。也可以按 Ctrl + V 粘贴。", 17, Dim);
            Box(264, 423, 742, 66, Background, 8);
            Label(282, 423, 700, 66, invitation.Length == 0 ? "示例    192.168.1.5  52518  12345678" : invitation + " |",
                23, invitation.Length == 0 ? Dim : Paper, true);
            if (Button(1018, 423, 154, 66, "粘贴邀请", true, modal: true)) PasteInvite();
            const string keys = "1234567890.";
            for (int i = 0; i < keys.Length; i++)
                if (Button(264 + 65 * i, 508, 57, 61, keys[i].ToString(), true, modal: true, size: 22)) EditInvite(keys[i]);
            if (Button(979, 508, 92, 61, "空格", true, modal: true)) EditInvite(' ');
            if (Button(1080, 508, 92, 61, "退格", true, modal: true)) EditInvite('\b');
            if (Button(264, 654, 150, 62, "清空", invitation.Length > 0, modal: true)) invitation = lobbyNotice = "";
            if (Button(902, 654, 270, 62, "加入对局", invitation.Length > 0, primary: true, modal: true)) StartInvite();
        }

        private void WaitingForInvite()
        {
            var room = pending.Invite;
            Label(264, 304, 920, 55, joining ? "正在连接房主" : "等待好友加入", 25, Mint, true);
            if (!joining) Label(844, 304, 322, 55, "邀请有效期    " + ClockText(pending.SecondsLeft),
                19, Gold, true, TextAnchor.MiddleRight);
            Label(264, 374, 902, 39, "地址  /  端口  /  房间号", 17, Dim, true);
            Box(264, 423, 908, 90, Background, 8);
            Label(288, 423, 860, 90, room.ToString(), 31, Paper, true);
            Label(264, 534, 907, 43, joining ? "正在核对房间号和战斗规则，连接成功后会自动进入对局。" :
                (IPAddress.IsLoopback(room.Address) ? "本机自测用。请在这台电脑再开一个窗口，点「局域网」和「加入房间」输入整行邀请。" :
                "好友点「局域网」进入「加入房间」，粘贴或手输上面整行邀请。"), 18, Paper);
            if (!joining && Button(902, 654, 270, 62, "复制邀请", true, primary: true, modal: true))
            {
                GUIUtility.systemCopyBuffer = room.ToString();
                lobbyNotice = "已复制邀请。请只分享给一起对战的好友。";
            }
            if (Button(264, 654, 180, 62, joining ? "取消连接" : "取消邀请", true, modal: true))
            {
                pending.Dispose();
                pending = null;
                lobbyNotice = "";
            }
        }
    }
}
#endif
