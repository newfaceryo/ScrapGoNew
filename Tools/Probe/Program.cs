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
            if (args[0] == "test")
            {
                SelfTest();
                return Reference();
            }
            if (args[0] == "listen" || args[0] == "server")
            {
                var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start(2);
                try
                {
                    Console.WriteLine("PORT " + ((IPEndPoint)listener.LocalEndpoint).Port);
                    Console.Out.Flush();
                    using var a = new Wire(listener.AcceptTcpClient());
                    if (args[0] == "listen") return PlayerSession.Peer(a, true, Rounds, Choose);
                    using var b = new Wire(listener.AcceptTcpClient());
                    return Room.Run(a, b, Rounds);
                }
                finally { listener.Stop(); }
            }
            Check(args[0] == "join" || args[0] == "client", "Invalid mode");
            using var wire = new Wire(new TcpClient("127.0.0.1", int.Parse(args[1])));
            return args[0] == "join" ? PlayerSession.Peer(wire, false, Rounds, Choose) : PlayerSession.Online(wire, Rounds, Choose);
        }

        static int Main(string[] args)
        {
            try
            {
                if (args.Length == 0 || ((args[0] == "client" || args[0] == "join") && args.Length != 2))
                    throw new ArgumentException("Expected test, server, client <port>, listen or join <port>");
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
