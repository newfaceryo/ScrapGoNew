#if !UNITY_WEBGL || UNITY_EDITOR
using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using ScrapGo.Battle;
using ScrapGo.Protocol;

namespace ScrapGo.Client
{
    // This lab adapter is deliberately limited to loopback. No Unity APIs on the worker.
    public sealed class LocalPeer : IDisposable
    {
        public const int DefaultPort = 28732;
        public readonly Seat Side;
        public readonly int Port;
        private readonly object gate = new object();
        private readonly TcpListener listener;
        private readonly ConcurrentQueue<Duel> reports = new ConcurrentQueue<Duel>();
        private TcpClient socket;
        private string expected, plan;
        private bool closed;
        private volatile string failure;
        public string Failure => failure;

        public LocalPeer(bool host, int port = DefaultPort)
        {
            Side = host ? Seat.A : Seat.B;
            if (host)
            {
                listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start(1);
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            else Port = port;
            var worker = new Thread(Run) { IsBackground = true, Name = "ScrapGo local peer" };
            worker.Start();
        }

        public bool Ready(Duel match)
        {
            lock (gate) return !closed && expected == match.Digest && plan == null;
        }

        public bool Submit(Duel match, string input)
        {
            match.Validate(Side, input);
            lock (gate)
            {
                if (closed || expected != match.Digest || plan != null) return false;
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
                expected = match.Digest;
                while (!closed && plan == null)
                    if (!Monitor.Wait(gate, 300000)) throw new TimeoutException("Plan timeout");
                if (closed) throw new OperationCanceledException();
                string submitted = plan;
                expected = plan = null;
                return submitted;
            }
        }

        private void Run()
        {
            try
            {
                using var client = listener != null ? listener.AcceptTcpClient() : new TcpClient();
                lock (gate)
                {
                    if (closed) return;
                    socket = client;
                }
                if (listener == null) client.Connect(IPAddress.Loopback, Port);
                client.NoDelay = true;
                client.ReceiveTimeout = client.SendTimeout = 300000;
                var channel = new LineChannel(client.GetStream());
                PlayerSession.Peer(channel, Side == Seat.A, new Duel(Practice.Start()), Choose,
                    m => reports.Enqueue((Duel)m));
            }
            catch (Exception e)
            {
                lock (gate) if (!closed) failure = e.Message;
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
