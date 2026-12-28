using System;
using System.Collections.Generic;
using ScrapGo.Battle;
using static ScrapGo.Protocol.Session;

namespace ScrapGo.Protocol
{
    public static class PlayerSession
    {
        public static string Peer(IRoundChannel other, bool first, IReadOnlyList<RoundSetup> rounds,
            Func<int, Seat, string> choose) =>
            Peer(other, first, new Schedule(rounds), (m, s) => choose(m.Index, s));

        public static string Peer(IRoundChannel other, bool first, Match match,
            Func<Match, Seat, string> choose, Action<Match> confirmed = null)
        {
            char seat = first ? 'A' : 'B', remote = first ? 'B' : 'A';
            string hello = Nonce();
            other.Send($"PEER {match.Digest} {seat} {hello}");
            var welcome = other.Receive("PEER", 3);
            Require(welcome[1] == match.Digest && welcome[2] == remote.ToString() && IsDigest(welcome[3]), "Peer mismatch");
            string session = Hash(first ? hello + welcome[3] : welcome[3] + hello);
            while (!match.Finished)
            {
                int i = match.Index;
                string chain = match.Digest;
                string local = choose(match, first ? Seat.A : Seat.B);
                match.Validate(first ? Seat.A : Seat.B, local);
                string salt = Nonce();
                other.Send($"C{i} " + Bind(session, chain, i, seat, local, salt));
                string seal = other.Receive($"C{i}", 1)[1];
                Require(IsDigest(seal), "Invalid commitment");
                other.Send($"R{i} {local} {salt}");
                var opening = other.Receive($"R{i}", 2);
                Require(Opens(seal, session, chain, i, remote, opening[1], opening[2]), "Opening mismatch");
                var next = first ? match.Advance(local, opening[1]) : match.Advance(opening[1], local);
                other.Send($"D{i} {next.Digest}");
                Require(other.Receive($"D{i}", 1)[1] == next.Digest, "Peer results differ");
                match = next;
                confirmed?.Invoke(match);
            }
            return match.Digest;
        }

        public static string Online(IRoundChannel server, IReadOnlyList<RoundSetup> rounds,
            Func<int, Seat, string> choose) =>
            Online(server, new Schedule(rounds), (m, s) => choose(m.Index, s));

        public static string Online(IRoundChannel server, Match match,
            Func<Match, Seat, string> choose, Action<Match> confirmed = null)
        {
            var welcome = server.Receive("START", 2);
            Require(welcome[2] == match.Digest && (welcome[1] == "A" || welcome[1] == "B"), "Rules or seat mismatch");
            bool first = welcome[1] == "A";
            while (!match.Finished)
            {
                int i = match.Index;
                string local = choose(match, first ? Seat.A : Seat.B);
                match.Validate(first ? Seat.A : Seat.B, local);
                server.Send($"PLAN{i} {local}");
                var report = server.Receive($"RESULT{i}", 3);
                Require(report[first ? 1 : 2] == local, "Different local input");
                var next = match.Advance(report[1], report[2]);
                Require(report[3] == next.Digest, "Different server result");
                server.Send($"ACK{i} {next.Digest}");
                match = next;
                confirmed?.Invoke(match);
            }
            return match.Digest;
        }
    }
}
