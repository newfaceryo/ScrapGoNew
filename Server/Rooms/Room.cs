using System.Collections.Generic;
using ScrapGo.Protocol;
using static ScrapGo.Protocol.Session;

namespace ScrapGo.Server
{
    public static class Room
    {
        public static string Run(IRoundChannel a, IRoundChannel b, IReadOnlyList<RoundSetup> rounds) =>
            Run(a, b, new Schedule(rounds));

        public static string Run(IRoundChannel a, IRoundChannel b, Match match)
        {
            a.Send("START A " + match.Digest);
            b.Send("START B " + match.Digest);
            while (!match.Finished)
            {
                int i = match.Index;
                var left = a.Receive($"PLAN{i}", 1)[1];
                var right = b.Receive($"PLAN{i}", 1)[1];
                var next = match.Advance(left, right);
                string report = $"RESULT{i} {left} {right} {next.Digest}";
                a.Send(report);
                b.Send(report);
                Require(a.Receive($"ACK{i}", 1)[1] == next.Digest && b.Receive($"ACK{i}", 1)[1] == next.Digest,
                    "Server and client results differ");
                match = next;
            }
            return match.Digest;
        }
    }
}
