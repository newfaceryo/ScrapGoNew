using System;
using System.Collections;
using System.IO;
using System.Linq;
using ScrapGo.Battle;
using ScrapGo.Protocol;
using UnityEngine;

namespace ScrapGo.Client
{
    public sealed partial class MatchTable
    {
        private void StartCheckIfRequested()
        {
#if UNITY_STANDALONE && !UNITY_EDITOR
            var args = Environment.GetCommandLineArgs();
            if (args.Contains("-scrapgoCheck")) StartCoroutine(CheckPlayer(false, false, !args.Contains("-nographics")));
            else if (args.Contains("-scrapgoPeerA")) StartCoroutine(CheckPlayer(true, true, false));
            else if (args.Contains("-scrapgoPeerB")) StartCoroutine(CheckPlayer(true, false, false));
            else if (args.Contains("-scrapgoInviteA")) StartCoroutine(CheckPlayer(true, true, false, "host"));
            else if (args.Contains("-scrapgoInviteB"))
            {
                int index = Array.IndexOf(args, "-scrapgoInviteB");
                if (index + 2 >= args.Length ||
                    !LanInvite.TryParse("127.0.0.1 " + args[index+1] + " " + args[index+2], out var testRoom))
                    Application.Quit(3);
                else StartCoroutine(CheckPlayer(true, false, false, testRoom.ToString()));
            }
#endif
        }

        // Exercise the same hit testing as normal play, without moving the desktop pointer.
        private void Tap(float x, float y)
        {
            var screen = new Vector2((x - 720) * scale + width / 2f, height / 2f - (y - 450) * scale);
            pointer = pressedAt = ToBoard(screen);
            released = true;
            DrawBoard();
            if (released) throw new InvalidOperationException("Missing button at " + pointer);
            DrawBoard();
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        // Only the loopback option may be used by automated checks, even with multiple NICs.
        private void SelectSelfTest()
        {
            Tap(967, 40);
            Tap(1100, 460);
            for (int i = 0; i < addresses.Count && !System.Net.IPAddress.IsLoopback(addresses[addressIndex].Address); i++)
                Tap(950, 460);
            if (!System.Net.IPAddress.IsLoopback(addresses[addressIndex].Address)) throw new InvalidOperationException("No loopback");
        }

        private void TypeInvitation(string text)
        {
            foreach (char c in text)
            {
                int key = "1234567890.".IndexOf(c);
                if (c == ' ') Tap(1024, 537);
                else if (key >= 0) Tap(292 + key * 65, 537);
                else throw new InvalidOperationException("Unexpected invite character");
            }
            if (text != invitation) throw new InvalidOperationException("Keypad input mismatch");
        }

        private void CheckLobby()
        {
            SelectSelfTest();
            Debug.Log("SCRAPGO_INTERFACE_COUNT " + (addresses.Count - 1));
            Screenshot("host");
            Tap(1010, 684);
            if (pending == null || pending.Invite == null) throw new InvalidOperationException("No invitation");
            Screenshot("invite");
            string sample = pending.Invite.ToString();
            Tap(350, 687);
            if (pending != null || !lobby) throw new InvalidOperationException("Cancel invite failed");
            Tap(600, 320);
            Tap(290, 540);
            Tap(1030, 682);
            if (pending != null || lobbyNotice.Length == 0) throw new InvalidOperationException("Incomplete invite");
            Tap(1124, 540);
            TypeInvitation(sample);
            Screenshot("join");
            Tap(330, 681);
            Tap(1106, 181);
            if (lobby || Online || draft.Text != "0X/122") throw new InvalidOperationException("Draft lost on cancel");
        }
#endif

        private IEnumerator CheckPlayer(bool linked, bool first, bool capture, string inviteCheck = null)
        {
            checking = true;
            Application.logMessageReceived += (_, __, type) =>
            {
                if (type == LogType.Exception || type == LogType.Assert) Application.Quit(4);
            };
            yield return null;
            if (linked && inviteCheck == null) Connect(first);
#if !UNITY_WEBGL || UNITY_EDITOR
            if (inviteCheck != null)
            {
                Resize(1280, 800);
                if (first) SelectSelfTest();
                else
                {
                    Tap(967, 40);
                    Tap(600, 320);
                    // Try a wrong number at the correct port, then retry without reopening the host.
                    string wrong = inviteCheck.Substring(0, inviteCheck.Length - 1) + (inviteCheck.EndsWith("0") ? "1" : "0");
                    TypeInvitation(wrong);
                    Tap(1010, 684);
                    float retry = Time.realtimeSinceStartup + 12;
                    while (pending != null && Time.realtimeSinceStartup < retry) yield return null;
                    if (!lobby || Online || !lobbyNotice.Contains("房间号不符"))
                        throw new InvalidOperationException("Incorrect invitation was not rejected");
                    Tap(330, 681);
                    TypeInvitation(inviteCheck);
                }
                Tap(1010, 684);
                if (pending == null) throw new InvalidOperationException("Invite setup failed");
                if (first) Debug.Log("SCRAPGO_TEST_ROOM " + pending.Invite.Port + " " + pending.Invite.Number);
                float until = Time.realtimeSinceStartup + 55;
                while (lobby && pending != null && Time.realtimeSinceStartup < until) yield return null;
                if (!LanGame || side != (first ? Seat.A : Seat.B) || seed != peer.Invite.Number)
                    throw new InvalidOperationException("Invitation handshake failed " + lobbyNotice);
            }
#endif
            if (capture)
            {
                Resize(Screen.width, Screen.height);
                tableCamera.enabled = false;
                Tap(1340, 39);
                Screenshot("help");
                Tap(680, 648);
                Tap(110, 655);
                Tap(110, 655);
                Tap(90, 855);
                Tap(935, 650);
                Tap(375, 370);
                Tap(350, 166);
                if (draft.Slots != 3 || draft.Text != "0X/122")
                    throw new InvalidOperationException("Draft interaction mismatch");
#if !UNITY_WEBGL || UNITY_EDITOR
                CheckLobby();
#endif
                Tap(200, 850);
                if (draft.Slots != 0 || draft.CanUndo) throw new InvalidOperationException("Draft did not clear");
                Screenshot("deal");
                pointer = new Vector2(946, 666);
                Screenshot("special");
                if (tip == null || !tip.Contains("当前OC1") || !tip.Contains("特性2"))
                    throw new InvalidOperationException("Missing special preview");
            }
            float deadline = Time.realtimeSinceStartup + 60;
            while (!match.Finished)
            {
                if (Time.realtimeSinceStartup > deadline || (linked && (!Online || !string.IsNullOrEmpty(notice))))
                {
                    Debug.LogError("SCRAPGO_PLAYER_CHECK_FAILED " + notice);
                    Application.Quit(2);
                    yield break;
                }
                if (showingReport)
                {
                    if (capture || inviteCheck != null) Tap(1290, 853);
                    else PlanTurn();
                }
                if (Editing)
                {
                    if (capture || inviteCheck != null)
                    {
                        Tap(1050, 850);
                        if (capture && match.Index == 0) Screenshot("plan");
                        Tap(1270, 850);
                    }
                    else
                    {
                        draft.Suggest();
                        Commit();
                    }
                }
                yield return null;
                if (capture && showingReport && match.Index == 1)
                {
                    Screenshot("report");
                    Tap(1260, 324);
                    Screenshot("events");
                    Tap(348, 853);
                    if (page != 1) throw new InvalidOperationException("Event paging failed");
                    int charge = Array.FindIndex(lines, line => line.Contains("破阵斩") && line.Contains("OC2"));
                    if (charge < 0 || !lines.Any(line => line.Contains("特性 2") && line.Contains("130%")))
                        throw new InvalidOperationException("Missing OC or trait result in the report");
                    page = charge / 18;
                    Screenshot("overcharge");
                    page = 1;
                    Tap(95, 853);
                    Tap(1260, 324);
                }
            }
            var finished = match;
            var records = new[] { Replay.Header(history[0], seed) }.Concat(history.Skip(1).Select(Replay.Entry));
            if (Replay.VerifyPractice(records).Digest != finished.Digest)
                throw new InvalidOperationException("Player history mismatch");
            if (capture || inviteCheck != null)
            {
                if (capture) Screenshot("finish");
                for (int i = finished.Index - 1; i > 0; i--)
                {
                    Tap(975, 324);
                    if (VisiblePosition != history[i] || match != finished || page != 0)
                        throw new InvalidOperationException("Browsing changed the match");
                }
                if (finished.Index > 1)
                {
                    if (capture) Screenshot("review");
                    Tap(1260, 324);
                    Tap(1120, 324);
                    if (!details || viewedRound != 2) throw new InvalidOperationException("Review navigation failed");
                    if (viewedRound < finished.Index) Tap(1290, 853);
                    if (VisiblePosition != finished) throw new InvalidOperationException("Could not return to final report");
                }
            }
            Seat resultSide = side;
            if (capture)
            {
                Tap(1290, 853);
                if (match.Index != 0 || draft.CanUndo || showingReport || history.Count != 1)
                    throw new InvalidOperationException("Rematch failed");
            }
            Debug.Log("SCRAPGO_PLAYER_CHECK_OK " + resultSide + " " + finished.Index + " " + finished.State.Result + " " + finished.Digest);
            Application.Quit(0);
        }

        private void Screenshot(string name)
        {
            string folder = Path.Combine(Application.dataPath, "..", "Checks");
            Directory.CreateDirectory(folder);
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var frame = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                tableCamera.targetTexture = target;
                DrawBoard();
                Canvas.ForceUpdateCanvases();
                tableCamera.Render();
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                frame.Apply();
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), frame.EncodeToPNG());
                int bright = 0;
                for (int x = 0; x < width; x += 8)
                    for (int y = 0; y < height; y += 8)
                        if (frame.GetPixel(x, y).maxColorComponent > .65f) bright++;
                Debug.Log("SCRAPGO_FRAME " + name + " " + width + "x" + height + " bright samples " + bright);
                if (bright < 50) throw new InvalidOperationException("Blank frame: " + name);
            }
            finally
            {
                tableCamera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Destroy(frame);
            }
        }
    }
}
