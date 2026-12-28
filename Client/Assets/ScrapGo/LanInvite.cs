#if !UNITY_WEBGL || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using ScrapGo.Protocol;

namespace ScrapGo.Client
{
    internal sealed class LobbyException : Exception
    {
        public LobbyException(string message) : base(message) { }
    }

    // This is a public room locator and deal seed, not an account or a password.
    public sealed class LanInvite
    {
        internal const string Version = "1";
        public readonly IPAddress Address;
        public readonly int Port;
        public readonly uint Number;

        internal LanInvite(IPAddress address, int port, uint number)
        {
            if (!Allowed(address) || port < 1024 || port > 65535 || number < 10000000 || number > 99999999)
                throw new ArgumentException("Invalid room details");
            Address = address;
            Port = port;
            Number = number;
        }

        public override string ToString() => FormattableString.Invariant($"{Address} {Port} {Number}");

        internal static uint NewNumber() => 10000000u + Convert.ToUInt32(Session.Nonce().Substring(0, 8), 16) % 90000000u;

        public static bool Allowed(IPAddress address)
        {
            if (address == null || address.AddressFamily != AddressFamily.InterNetwork) return false;
            if (address.Equals(IPAddress.Loopback)) return true;
            var b = address.GetAddressBytes();
            return b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] <= 31 || b[0] == 192 && b[1] == 168;
        }

        public static List<(IPAddress Address, string Name)> Interfaces()
        {
            var result = new List<(IPAddress Address, string Name)>();
            var seen = new HashSet<IPAddress>();
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                try
                {
                    foreach (var item in nic.GetIPProperties().UnicastAddresses)
                        if (Allowed(item.Address) && !IPAddress.IsLoopback(item.Address) && seen.Add(item.Address))
                            result.Add((item.Address, nic.Name ?? "IPv4"));
                }
                catch (NetworkInformationException) { /* Adapter disappeared while refreshing. */ }
            }
            result.Add((IPAddress.Loopback, "本机自测"));
            return result;
        }

        public static bool TryParse(string text, out LanInvite invite)
        {
            invite = null;
            if (string.IsNullOrEmpty(text) || text.Length > 64) return false;
            var fields = text.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 3 || !IPAddress.TryParse(fields[0], out var address) ||
                !Allowed(address) || address.ToString() != fields[0] ||
                !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out int port) ||
                port < 1024 || port > 65535 || fields[1] != port.ToString(CultureInfo.InvariantCulture) ||
                !uint.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out uint number) ||
                number < 10000000 || number > 99999999 || fields[2].Length != 8) return false;
            invite = new LanInvite(address, port, number);
            return true;
        }

        internal bool Accept(IRoundChannel channel, string digest, Func<bool> active)
        {
            var request = channel.Receive("SGJOIN", 3);
            if (!active()) throw new TimeoutException("Lobby timeout");
            string reply = request[1] != Version ? "VERSION" :
                request[2] != Number.ToString(CultureInfo.InvariantCulture) ? "ROOM" :
                request[3] != digest ? "VERSION" : "OK";
            channel.Send("SGROOM " + reply);
            return reply == "OK";
        }

        internal void Join(IRoundChannel channel, string digest)
        {
            channel.Send(FormattableString.Invariant($"SGJOIN {Version} {Number} {digest}"));
            string result = channel.Receive("SGROOM", 1)[1];
            if (result == "ROOM") throw new LobbyException("房间号不符，请重新复制邀请。");
            if (result != "OK") throw new LobbyException("对局版本或规则不同，请使用同一版游戏。");
        }
    }
}
#endif
