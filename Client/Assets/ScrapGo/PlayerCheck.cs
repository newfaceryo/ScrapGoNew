using System;
using System.Collections;
using System.IO;
using System.Linq;
using ScrapGo.Battle;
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

        private IEnumerator CheckPlayer(bool linked, bool first, bool capture)
        {
            checking = true;
            Application.logMessageReceived += (_, __, type) =>
            {
                if (type == LogType.Exception || type == LogType.Assert) Application.Quit(4);
            };
            yield return null;
            if (linked) Connect(first);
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
                Tap(200, 850);
                if (draft.Slots != 0 || draft.CanUndo) throw new InvalidOperationException("Draft did not clear");
                Screenshot("deal");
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
                    if (capture) Tap(1290, 853);
                    else PlanTurn();
                }
                if (Editing)
                {
                    if (capture)
                    {
                        Tap(1050, 850);
                        if (match.Index == 0) Screenshot("plan");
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
                    Tap(95, 853);
                    Tap(1260, 324);
                }
            }
            if (capture)
            {
                Screenshot("finish");
                var finished = match;
                Tap(1290, 853);
                if (match.Index != 0 || draft.CanUndo || showingReport)
                    throw new InvalidOperationException("Rematch failed");
                match = finished;
            }
            Debug.Log("SCRAPGO_PLAYER_CHECK_OK " + side + " " + match.Index + " " + match.State.Result + " " + match.Digest);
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
