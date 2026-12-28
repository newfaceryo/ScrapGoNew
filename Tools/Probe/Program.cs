using System;
using System.Net;
using System.Net.Sockets;
using ScrapGo.Battle;
using ScrapGo.Protocol;
using ScrapGo.Server;
using static ScrapGo.Probe.Example;
using static ScrapGo.Protocol.Session;

namespace ScrapGo.Probe
{
    internal static class Program
    {
        private static readonly string[] OwnPlans =
            Environment.GetEnvironmentVariable("SCRAPGO_PRIVATE_PLANS")?.Split(',');

        private static string Choose(int i, Seat seat)
        {
            Check(OwnPlans == null || OwnPlans.Length == Cases.Length, "Incomplete local input");
            return OwnPlans == null ? (seat == Seat.A ? Cases[i].PlanA : Cases[i].PlanB) : OwnPlans[i];
        }

        private static string Reference()
        {
            string chain = Start(Rounds);
            for (int i = 0; i < Cases.Length; i++)
                chain = Advance(chain, i, Rounds[i], Cases[i].PlanA, Cases[i].PlanB);
            return chain;
        }

        private static string Run(string[] args)
        {
            if (args[0] == "sweep" || args[0] == "matchups")
            {
                if (args.Length != 2 || !int.TryParse(args[1], out var count))
                    throw new ArgumentException("Expected sweep or matchups <1..10000>");
                if (args[0] == "matchups")
                {
                    foreach (var pack in new[] { Pilot.Create(), LaplacePilot.Create() })
                    foreach (bool flip in new[] { false, true })
                    foreach (bool patterns in new[] { false, true })
                    {
                        var rules = flip ? pack.SwapTeams() : pack;
                        string version = rules.Extended ? "v2" : "M2";
                        string label = $"{version} A1={rules.Lineup[0].Id} patternA={(patterns ? "B" : "A")}";
                        Console.WriteLine(label + " " + InvariantCases.Sweep(count, rules, patterns));
                    }
                    return "matchups";
                }
                return InvariantCases.Sweep(count);
            }
            if (args[0] == "seeded-arena")
            {
                if (args.Length != 2 || !uint.TryParse(args[1], out var seed) || seed == 0)
                    throw new ArgumentException("Expected a nonzero seed");
                return Showcase.Run("arena", null, seed);
            }
            if (args[0] == "arena" || args[0] == "demo" || args[0] == "play" || args[0] == "replay")
            {
                Check(args.Length <= 2 && (args[0] != "replay" || args.Length == 2), "Expected replay file");
                return Showcase.Run(args[0], args.Length == 2 ? args[1] : null);
            }
            if (args[0] == "test")
            {
                SelfTest();
                BattleCases.Run();
                EffectCases.Run();
                LaplaceCases.Run();
                InvariantCases.Run();
                LocalPeerCases.Run();
                return Reference();
            }
            bool interactive = args[0] == "host" || args[0] == "connect";
            bool duel = args[0].StartsWith("duel-", StringComparison.Ordinal) || interactive;
            string mode = interactive ? (args[0] == "host" ? "listen" : "join") :
                duel ? args[0].Substring(5) : args[0];
            Match match = duel ? new Duel(Practice.Start()) : new Schedule(Rounds);
            Func<Match, Seat, string> choose = interactive ? Showcase.Play :
                duel ? Showcase.Choose : (m, seat) => Choose(m.Index, seat);
            Action<Match> report = interactive ? Showcase.Report : null;
            if (mode == "listen" || mode == "server")
            {
                var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start(2);
                try
                {
                    Console.WriteLine("PORT " + ((IPEndPoint)listener.LocalEndpoint).Port);
                    Console.Out.Flush();
                    using var a = new Wire(listener.AcceptTcpClient(), interactive);
                    if (mode == "listen") return PlayerSession.Peer(a, true, match, choose, report);
                    using var b = new Wire(listener.AcceptTcpClient());
                    return Room.Run(a, b, match);
                }
                finally { listener.Stop(); }
            }
            Check((mode == "join" || mode == "client") && args.Length == 2, "Expected join/client and port");
            using var wire = new Wire(new TcpClient("127.0.0.1", int.Parse(args[1])), interactive);
            return mode == "join" ? PlayerSession.Peer(wire, false, match, choose, report) :
                PlayerSession.Online(wire, match, choose, report);
        }

        static int Main(string[] args)
        {
            try
            {
                if (args.Length == 0)
                    throw new ArgumentException("Use test | sweep <count> | matchups <count> | demo [file] | replay <file> | play [file] | host | connect <port>");
                string result = Run(args);
                Console.WriteLine("OK " + result);
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.GetType().Name + ": " + e.Message);
                return 1;
            }
        }
    }
}
