using System.Collections.Generic;
using ScrapGo.Protocol;
using static ScrapGo.Protocol.Session;

namespace ScrapGo.Server
{
    public static class Room
    {
        public static string Run(IRoundChannel a, IRoundChannel b, IReadOnlyList<RoundSetup> rounds)
        {
            string chain = Start(rounds);
            a.Send("START A " + chain);
            b.Send("START B " + chain);
            for (int i = 0; i < rounds.Count; i++)
            {
                var left = a.Receive($"PLAN{i}", 1)[1];
                var right = b.Receive($"PLAN{i}", 1)[1];
                chain = Advance(chain, i, rounds[i], left, right);
                string report = $"RESULT{i} {left} {right} {chain}";
                a.Send(report);
                b.Send(report);
                Require(a.Receive($"ACK{i}", 1)[1] == chain && b.Receive($"ACK{i}", 1)[1] == chain,
                    "Server and client results differ");
            }
            return chain;
        }
    }
}
