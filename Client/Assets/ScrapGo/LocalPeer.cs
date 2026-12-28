#if !UNITY_WEBGL || UNITY_EDITOR
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using ScrapGo.Battle;
using ScrapGo.Protocol;

namespace ScrapGo.Client
{
    // No Unity APIs on the worker. A LAN listener is bound to one explicitly chosen IP.
    public sealed class LocalPeer : IDisposable
    {
        public const int DefaultPort = 28732;
        private const int WaitMs = 300000;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly int waitMs;
        private long deadlineMs;
        public int SecondsLeft => (int)Math.Max(0, (Interlocked.Read(ref deadlineMs) - clock.ElapsedMilliseconds + 999) / 1000);
        public readonly Seat Side;
        public readonly int Port;
        public readonly LanInvite Invite;
        private readonly IPAddress address;
        private readonly object gate = new object();
        private readonly TcpListener listener;
        private readonly ConcurrentQueue<Duel> reports = new ConcurrentQueue<Duel>();
        private TcpClient socket;
        private string expected, plan;
        private bool closed, started;
        private volatile string failure;
        public string Failure => failure;
        public bool Started { get { lock (gate) return !closed && started; } }

        public LocalPeer(bool host, int port = DefaultPort)
            : this(host, IPAddress.Loopback, port, 0) { }

        public static LocalPeer Host(IPAddress local) => new LocalPeer(true, local, 0, LanInvite.NewNumber());
        public static LocalPeer Join(LanInvite invite) => new LocalPeer(false, invite.Address, invite.Port, invite.Number);

        internal LocalPeer(bool host, IPAddress ip, int port, uint number, int waitMs = WaitMs)
        {
            if (waitMs <= 0) throw new ArgumentOutOfRangeException(nameof(waitMs));
            this.waitMs = waitMs;
            deadlineMs = waitMs;
            if (!LanInvite.Allowed(ip) || (number == 0 && !ip.Equals(IPAddress.Loopback)) ||
                (number != 0 && (number < 10000000 || number > 99999999 || (port < 1024 && (!host || port != 0)))))
                throw new ArgumentException("Invalid peer address or room");
            address = ip;
            Side = host ? Seat.A : Seat.B;
            if (host)
            {
                listener = new TcpListener(ip, port);
                try { listener.Start(1); }
                catch { listener.Stop(); throw; }
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            else Port = port;
            if (number != 0) Invite = new LanInvite(ip, Port, number);
            var worker = new Thread(Run) { IsBackground = true, Name = "ScrapGo peer" };
            worker.Start();
        }

        public bool Ready(Duel match)
        {
            lock (gate) return !closed && expected == match.Digest && plan == null && SecondsLeft > 0;
        }

        public bool Submit(Duel match, string input)
        {
            match.Validate(Side, input);
            lock (gate)
            {
                if (closed || expected != match.Digest || plan != null || SecondsLeft == 0) return false;
                plan = input;
                Monitor.PulseAll(gate);
                return true;
            }
        }

        public bool TryRead(out Duel match) => reports.TryDequeue(out match);

        private string Choose(Match match, Seat side)
        {
            lock (gate)
            {
                if (closed) throw new OperationCanceledException();
                if (!started)
                {
                    socket.ReceiveTimeout = socket.SendTimeout = waitMs;
                    started = true;
                }
                expected = match.Digest;
                Interlocked.Exchange(ref deadlineMs, clock.ElapsedMilliseconds + waitMs);
                while (!closed && plan == null)
                {
                    Monitor.Wait(gate, 250);
                    if (closed || plan != null) break;
                    if (SecondsLeft == 0) throw new TimeoutException("Plan timeout");
                    if (socket.Client.Poll(0, SelectMode.SelectRead) && socket.Available == 0)
                        throw new EndOfStreamException("Peer left");
                }
                if (closed) throw new OperationCanceledException();
                string submitted = plan;
                expected = plan = null;
                return submitted;
            }
        }

        private bool AcceptInvite(TcpClient client, LineChannel channel, Duel duel)
        {
            try
            {
                if (!LanInvite.Allowed(((IPEndPoint)client.Client.RemoteEndPoint).Address)) return false;
                return Invite.Accept(channel, duel.Digest, () => SecondsLeft > 0);
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is SocketException ||
                e is InvalidOperationException) { return false; }
        }

        private void Run()
        {
            try
            {
                var duel = new Duel(Practice.Start(Invite?.Number ?? Practice.Seed));
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    if (listener != null && Invite != null)
                    {
                        do
                        {
                            if (SecondsLeft == 0) throw new TimeoutException("Lobby timeout");
                        } while (!listener.Server.Poll(250000, SelectMode.SelectRead));
                        if (SecondsLeft == 0) throw new TimeoutException("Lobby timeout");
                    }
                    using var client = listener != null ? listener.AcceptTcpClient() : new TcpClient();
                    lock (gate)
                    {
                        if (closed) return;
                        socket = client;
                    }
                    LineChannel channel;
                    using (var deadline = new Timer(_ => client.Dispose(), null, 8000, Timeout.Infinite))
                    {
                        if (listener == null) client.Connect(address, Port);
                        client.NoDelay = true;
                        client.ReceiveTimeout = client.SendTimeout = 5000;
                        channel = new LineChannel(client.GetStream());
                        if (Invite != null)
                        {
                            if (listener == null) Invite.Join(channel, duel.Digest);
                            else if (!AcceptInvite(client, channel, duel)) continue;
                        }
                    }
                    listener?.Stop();
                    PlayerSession.Peer(channel, Side == Seat.A, duel, Choose, m => reports.Enqueue((Duel)m));
                    return;
                }
                throw new LobbyException("邀请连续校验失败，请重新开房。");
            }
            catch (Exception e)
            {
                lock (gate) if (!closed) failure = e is TimeoutException ? "等待超时，请重新开房。" :
                    e is LobbyException ? e.Message :
                    !started && Invite != null ? "连接失败，请核对邀请，确认两台设备在同一局域网。" :
                    !started ? "连接失败，请先在另一窗口开房，再从练习界面加入。" :
                    "连接已中断，未确认的回合不计入结果。请返回练习重新开房。";
            }
            finally { Dispose(); }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (closed) return;
                closed = true;
                Monitor.PulseAll(gate);
                listener?.Stop();
                socket?.Dispose();
            }
        }
    }
}
#endif
