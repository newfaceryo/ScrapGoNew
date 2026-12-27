using System;
using System.Collections.Generic;
using ScrapGo.Battle;
using static ScrapGo.Protocol.Session;

namespace ScrapGo.Protocol
{
    public static class PlayerSession
    {
        public static string Peer(IRoundChannel other, bool first, IReadOnlyList<RoundSetup> rounds,
            Func<int, Seat, string> choose)
        {
            char seat = first ? 'A' : 'B', remote = first ? 'B' : 'A';
            string chain = Start(rounds), hello = Nonce();
            other.Send($"PEER {chain} {seat} {hello}");
            var welcome = other.Receive("PEER", 3);
            Require(welcome[1] == chain && welcome[2] == remote.ToString() && IsDigest(welcome[3]), "Peer mismatch");
            string session = Hash(first ? hello + welcome[3] : welcome[3] + hello);
            for (int i = 0; i < rounds.Count; i++)
            {
                var f = rounds[i];
                string local = choose(i, first ? Seat.A : Seat.B);
                Clash.Validate(first ? f.A : f.B, local);
                string salt = Nonce();
                other.Send($"C{i} " + Bind(session, chain, i, seat, local, salt));
                string seal = other.Receive($"C{i}", 1)[1];
                Require(IsDigest(seal), "Invalid commitment");
                other.Send($"R{i} {local} {salt}");
                var opening = other.Receive($"R{i}", 2);
                Clash.Validate(first ? f.B : f.A, opening[1]);
                Require(Opens(seal, session, chain, i, remote, opening[1], opening[2]), "Opening mismatch");
                chain = first ? Advance(chain, i, rounds[i], local, opening[1]) : Advance(chain, i, rounds[i], opening[1], local);
                other.Send($"D{i} {chain}");
                Require(other.Receive($"D{i}", 1)[1] == chain, "Peer results differ");
            }
            return chain;
        }

        public static string Online(IRoundChannel server, IReadOnlyList<RoundSetup> rounds,
            Func<int, Seat, string> choose)
        {
            var welcome = server.Receive("START", 2);
            string chain = Start(rounds);
            Require(welcome[2] == chain && (welcome[1] == "A" || welcome[1] == "B"), "Rules or seat mismatch");
            bool first = welcome[1] == "A";
            for (int i = 0; i < rounds.Count; i++)
            {
                string local = choose(i, first ? Seat.A : Seat.B);
                Clash.Validate(first ? rounds[i].A : rounds[i].B, local);
                server.Send($"PLAN{i} {local}");
                var report = server.Receive($"RESULT{i}", 3);
                Require(report[first ? 1 : 2] == local, "Different local input");
                chain = Advance(chain, i, rounds[i], report[1], report[2]);
                Require(report[3] == chain, "Different server result");
                server.Send($"ACK{i} {chain}");
            }
            return chain;
        }
    }
}
