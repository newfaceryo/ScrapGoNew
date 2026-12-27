using System;
using System.Security.Cryptography;
using System.Text;
using ScrapGo.Battle;
using System.Collections.Generic;
using System.Linq;

namespace ScrapGo.Protocol
{
    public readonly struct RoundSetup
    {
        public readonly Hand A, B;
        public RoundSetup(Hand a, Hand b)
        {
            A = a ?? throw new ArgumentNullException(nameof(a));
            B = b ?? throw new ArgumentNullException(nameof(b));
        }
    }

    // A small deterministic, ASCII-only transcript format for this proof.
    // Per-session secrets protect the plan until both commitments arrive.
    public static class Session
    {
        public const string Version = "scrapgo-schedule-v1";
        public static string Hash(string text)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(text))).Replace("-", "");
        }

        public static string Nonce()
        {
            var bytes = new byte[32];
            using var source = RandomNumberGenerator.Create();
            source.GetBytes(bytes);
            return BitConverter.ToString(bytes).Replace("-", "");
        }

        public static bool IsDigest(string value)
        {
            if (value == null || value.Length != 64) return false;
            foreach (char c in value)
                if (!(c >= 'A' && c <= 'F') && !(c >= '0' && c <= '9')) return false;
            return true;
        }

        public static string Start(IReadOnlyList<RoundSetup> rounds)
        {
            var s = new StringBuilder(Version);
            foreach (var f in rounds)
                s.Append("|").Append(f.A.Normal).Append(f.A.Specials)
                 .Append("|").Append(f.B.Normal).Append(f.B.Specials);
            return Hash(s.ToString());
        }

        public static string Bind(string session, string previous, int round, char side, string plan, string salt)
        {
            return Hash(FormattableString.Invariant(
                $"commit|{Version}|{session}|{previous}|{round}|{side}|{plan}|{salt}"));
        }

        public static bool Opens(string commitment, string session, string previous, int round, char side, string plan, string salt)
        {
            return IsDigest(salt) && commitment == Bind(session, previous, round, side, plan, salt);
        }

        public static string Advance(string before, int round, RoundSetup setup, string a, string b)
        {
            var events = string.Join(",", Clash.Resolve(setup.A, setup.B, a, b).Select(Encode));
            return Hash(FormattableString.Invariant($"step|{before}|{round}|{a}|{b}|{events}"));
        }

        public static string Encode(BattleAction action)
        {
            char side = action.Actor == Seat.A ? 'A' : action.Actor == Seat.B ? 'B' : '-';
            char kind = action.Kind switch {
                ActionKind.Draw => 'D', ActionKind.Strike => action.Weak ? 'W' : 'S',
                ActionKind.Prepare => 'P', ActionKind.Release => 'N', ActionKind.Extra => 'E',
                _ => throw new InvalidOperationException()
            };
            return new string(new[] { (char)('1' + action.Slot), side, kind });
        }

        public static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
    }
}
