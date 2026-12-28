using System;
using System.Threading;
using ScrapGo.Battle;
using ScrapGo.Client;
using ScrapGo.Protocol;
using static ScrapGo.Probe.Example;

namespace ScrapGo.Probe
{
    internal static class LocalPeerCases
    {
        private static void Until(Func<bool> done, string message) =>
            Check(SpinWait.SpinUntil(done, 5000), message);

        internal static void Run()
        {
            using var first = new LocalPeer(true, 0);
            using var second = new LocalPeer(false, first.Port);
            var position = new Duel(Practice.Start());
            while (!position.Finished)
            {
                Until(() => first.Ready(position) && second.Ready(position), "Local handshake failed");
                string a = Practice.Choose(position.State, Seat.A), b = Practice.Choose(position.State, Seat.B);
                Check(first.Submit(position, a) && !first.Submit(position, a), "Double submit");
                Check(second.Submit(position, b), "B submission");
                Duel left = null, right = null;
                Until(() => first.TryRead(out left), "A confirmation");
                Until(() => second.TryRead(out right), "B confirmation");
                position = position.Play(a, b);
                Check(left.Digest == position.Digest && right.Digest == position.Digest, "Player peer digest");
            }
            Check(first.Failure == null && second.Failure == null, "Player worker crashed");
            using var host = new LocalPeer(true, 0);
            using var guest = new LocalPeer(false, host.Port);
            var lobby = new Duel(Practice.Start());
            Until(() => host.Ready(lobby) && guest.Ready(lobby), "New game handshake");
            Check(host.Submit(lobby, "012340"), "Initial move");
            guest.Dispose();
            Until(() => host.Failure != null, "Disconnect not detected");
            Check(!host.TryRead(out _) && lobby.Index == 0, "Disconnected game advanced");
        }
    }
}
