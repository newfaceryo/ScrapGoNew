using System;
using System.Net;
using System.Net.Sockets;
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
            Invites();
            using var first = new LocalPeer(true, 0);
            using var second = new LocalPeer(false, first.Port);
            Play(first, second, Practice.Seed);
            using var host = new LocalPeer(true, 0);
            using var guest = new LocalPeer(false, host.Port);
            var lobby = new Duel(Practice.Start());
            Until(() => host.Ready(lobby) && guest.Ready(lobby), "New game handshake");
            Check(host.Submit(lobby, "012340"), "Initial move");
            guest.Dispose();
            Until(() => host.Failure != null, "Disconnect not detected");
            Check(!host.TryRead(out _) && lobby.Index == 0, "Disconnected game advanced");
        }

        private static void Play(LocalPeer first, LocalPeer second, uint seed)
        {
            var position = new Duel(Practice.Start(seed));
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
        }

        private static void Invites()
        {
            const string suffix = " 54321 12345678";
            foreach (var ip in new[] { "10.0.2.5", "172.16.0.1", "172.31.99.3", "192.168.1.5", "127.0.0.1" })
                Check(LanInvite.TryParse(ip + suffix, out var p) && p.ToString() == ip + suffix, "Valid invite lost");
            foreach (var ip in new[] { "0.0.0.0", "127.1", "127.0.0.2", "172.15.0.1", "172.32.0.1",
                "192.169.0.1", "8.8.8.8", "::1", "localhost", "10.0.01.2", "224.0.0.1" })
                Check(!LanInvite.TryParse(ip + suffix, out _), "Unexpected invite address");
            foreach (var data in new[] { "80 12345678", "00000 12345678", "65536 12345678", "50000 123",
                "50000 12345678 extra", "50000 00000000", "50000 12345678\n1", "0025000 12345678" })
                Check(!LanInvite.TryParse("10.0.0.1 " + data, out _), "Malformed invite");

            var ip4 = IPAddress.Loopback;
            using var host = new LocalPeer(true, ip4, 0, 12345678);
            bool conflict = false;
            try { using var duplicate = new LocalPeer(true, ip4, host.Port, 11111111); }
            catch (SocketException) { conflict = true; }
            Check(conflict, "Room replaced an existing listener");
            using (var malformed = new TcpClient())
            {
                malformed.Connect(ip4, host.Port);
                malformed.GetStream().WriteByte(0);
            }
            using (var wrong = LocalPeer.Join(new LanInvite(ip4, host.Port, 87654321)))
            {
                Until(() => wrong.Failure != null, "Wrong room not detected");
                Check(wrong.Failure.Contains("房间号") && !host.Started, "Client entered wrong room");
            }
            foreach (string request in new[] { "SGJOIN 99 12345678 OTHER", "SGJOIN 1 12345678 DIFFERENT" })
            {
                using var invalid = new TcpClient();
                invalid.Connect(ip4, host.Port);
                invalid.ReceiveTimeout = 3000;
                var wire = new LineChannel(invalid.GetStream());
                wire.Send(request);
                Check(wire.Receive("SGROOM", 1)[1] == "VERSION" && !host.Started, "Mismatch not rejected");
            }
            Check(LanInvite.TryParse(host.Invite.ToString(), out var invitation), "Generated invite invalid");
            using var friend = LocalPeer.Join(invitation);
            Play(host, friend, invitation.Number);

            using var idle = LocalPeer.Host(ip4);
            using var joiner = LocalPeer.Join(idle.Invite);
            Until(() => idle.Started && joiner.Started, "Invite not ready");
            joiner.Dispose();
            Until(() => idle.Failure != null, "Idle disconnect not detected");
            Check(!idle.TryRead(out _), "Idle disconnect changed match");
            using var cancelled = LocalPeer.Host(ip4);
            cancelled.Dispose();
            using var replacement = new LocalPeer(true, ip4, cancelled.Port, 22222222);
            Check(!cancelled.Started && cancelled.Failure == null, "Cancelled invitation stayed open");
            using var expired = new LocalPeer(true, ip4, 0, 33333333, 150);
            Until(() => expired.Failure != null, "Idle invitation did not expire");
            Check(expired.SecondsLeft == 0 && !expired.Started, "Expired invitation entered a match");
            using var timed = new LocalPeer(true, ip4, 0, 44444444, 650);
            using var waiting = LocalPeer.Join(timed.Invite);
            Until(() => timed.Started && waiting.Started, "Timed room could not start");
            Until(() => timed.Failure != null && waiting.Failure != null, "No timeout while choosing");
            Check(!timed.TryRead(out _) && !waiting.TryRead(out _), "Timeout resolved an unfinished round");
        }
    }
}
