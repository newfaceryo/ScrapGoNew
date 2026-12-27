using System;
using System.Linq;
using ScrapGo.Protocol;
using static ScrapGo.Protocol.Session;
using ScrapGo.Battle;

namespace ScrapGo.Probe
{
    internal sealed class Example
    {
        public readonly Hand A, B;
        public readonly string PlanA, PlanB, Expected;
        public Example(Hand a, Hand b, string planA, string planB, string expected)
        {
            A = a;
            B = b;
            PlanA = planA;
            PlanB = planB;
            Expected = expected;
        }

        // First two fixtures use action order from the May 25 and March 29 logs.
        // Build 2dcc687 treated all specials as red. Remaining fixtures are synthetic.
        // A/B = seat, S = strike, W = weak,
        // D = draw, P = preparation, N = release, E = three-win extra.
        internal static readonly Example[] Cases = {
            new Example(new Hand("GBRBR", "RRR"), new Hand("GBRBR", "RRR"),
                "11Y22", "XY22", "1AS,2AW,2BN,3-D,4AN,4BN,5-D,6-D"),
            new Example(new Hand("BRRBR", "---"), new Hand("BRRBR", "---"),
                "223344", "432103", "1-D,2BS,3AS,4AW,5BS,6BW"),
            new Example(new Hand("RRRRR", "---"), new Hand("GGGGG", "---"),
                "012340", "432104", "1AS,2AS,3AS,3AE,4AS,5AS,6AW,6AE"),
            new Example(new Hand("BBBBB", "---"), new Hand("GGGGG", "---"),
                "001122", "012012", "1BS,2BS,3BS,3BE,4BW,5BW,6BW,6BE"),
            new Example(new Hand("RRRRR", "B--"), new Hand("GGGGG", "---"),
                "01X23", "012340", "1AS,2AS,3BS,4BS,4AN,5AS,6AS"),
            new Example(new Hand("GGGGG", "G--"), new Hand("BBBBB", "---"),
                "01X23", "012340", "1AS,2AS,3AP,4AN,4AE,5AS,6AS"),
        };

        internal static readonly RoundSetup[] Rounds =
            Cases.Select(f => new RoundSetup(f.A, f.B)).ToArray();

        internal string Schedule(string planA, string planB) =>
            string.Join(",", Clash.Resolve(A, B, planA, planB).Select(Encode));

        internal static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        internal static void SelfTest()
        {
            const string colors = "RGB";
            const string matrix = "-AB" + "B-A" + "AB-";
            for (int i = 0; i < 9; i++)
                Check("-AB"[(int)Clash.Compare(colors[i/3], colors[i%3])] == matrix[i], "Color mismatch");
            foreach (var sample in Cases)
                Check(sample.Schedule(sample.PlanA, sample.PlanB) == sample.Expected, "Schedule mismatch");
            foreach (string plan in new[]{"000123", "01234", "012345", "01234X", "XX12", "01Y23", "01-23", "0011223"})
            {
                bool refused = false;
                try { Clash.Validate(new Hand("RGBRB", "R--"), plan); }
                catch (ArgumentException) { refused = true; }
                Check(refused, "Invalid plan accepted: " + plan);
            }
            TestBinding();
        }
        public static void TestBinding()
        {
            string session = Nonce(), previous = Start(Rounds), salt = Nonce();
            const string plan = "11Y22";
            string seal = Bind(session, previous, 0, 'A', plan, salt);
            Check(Opens(seal, session, previous, 0, 'A', plan, salt), "Valid opening failed");
            Check(!Opens(seal, session, previous, 0, 'A', "22Y11", salt), "Changed plan");
            Check(!Opens(seal, session, previous, 0, 'A', plan, Nonce()), "Changed salt");
            Check(!Opens(seal, session, previous, 0, 'B', plan, salt), "Wrong seat");
            Check(!Opens(seal, session, previous, 1, 'A', plan, salt), "Wrong round");
            Check(!Opens(seal, session, Hash(previous), 0, 'A', plan, salt), "Wrong history");
            Check(!Opens(seal, Nonce(), previous, 0, 'A', plan, salt), "Wrong match");
        }
    }
}
