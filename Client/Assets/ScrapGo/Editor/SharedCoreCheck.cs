using System;
using System.Linq;
using ScrapGo.Battle;
using ScrapGo.Protocol;
using UnityEditor;
using UnityEngine;

namespace ScrapGo.Editor
{
    public static class SharedCoreCheck
    {
        [MenuItem("ScrapGo/Verify shared core")]
        public static void Run()
        {
            var hand = new Hand("GBRBR", "RRR");
            var events = Clash.Resolve(hand, hand, "11Y22", "XY22");
            const string expected = "1AS,2AW,2BN,3-D,4AN,4BN,5-D,6-D";
            var actual = string.Join(",", events.Select(Session.Encode));
            if (actual != expected)
                throw new InvalidOperationException("ScrapGo schedule mismatch: " + actual);
            var match = new Duel(Practice.Start());
            while (!match.Finished)
                match = match.Play(Practice.Choose(match.State, Seat.A), Practice.Choose(match.State, Seat.B));
            if (!Session.IsDigest(match.Digest) || match.Index < 1)
                throw new InvalidOperationException("No complete battle");
            Debug.Log("SCRAPGO_EDITOR_CHECK_OK " + actual + " " + match.Index + " " + match.Digest);
        }
    }
}
