using System;
using System.Net.Sockets;
using ScrapGo.Protocol;

namespace ScrapGo.Probe
{
    // Test transport only. Never bind the demo to an external interface.
    internal sealed class Wire : IRoundChannel, IDisposable
    {
        private readonly TcpClient socket;
        private readonly LineChannel channel;

        public Wire(TcpClient socket, bool interactive = false)
        {
            this.socket = socket;
            socket.NoDelay = true;
            socket.ReceiveTimeout = socket.SendTimeout = interactive ? 300000 : 6000;
            channel = new LineChannel(socket.GetStream());
        }

        public void Send(string message) => channel.Send(message);
        public string[] Receive(string phase, int count) => channel.Receive(phase, count);
        public void Dispose() => socket.Dispose();
    }
}
