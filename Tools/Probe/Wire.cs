using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ScrapGo.Protocol;

namespace ScrapGo.Probe
{
    // Test transport only. Never bind the demo to an external interface.
    internal sealed class Wire : IRoundChannel, IDisposable
    {
        private readonly TcpClient socket;
        private readonly NetworkStream stream;

        public Wire(TcpClient socket)
        {
            this.socket = socket;
            socket.NoDelay = true;
            socket.ReceiveTimeout = socket.SendTimeout = 6000;
            stream = socket.GetStream();
        }

        public void Send(string message)
        {
            var data = Encoding.ASCII.GetBytes(message + "\n");
            stream.Write(data, 0, data.Length);
        }

        public string[] Receive(string phase, int count)
        {
            var buffer = new StringBuilder();
            while (true)
            {
                int c = stream.ReadByte();
                if (c == -1) throw new EndOfStreamException("Peer disconnected");
                if (c == 10) break;
                if (c < 32 || c > 126 || buffer.Length >= 512) throw new InvalidDataException("Invalid frame");
                buffer.Append((char)c);
            }
            var fields = buffer.ToString().Split(' ');
            Session.Require(fields.Length == count + 1 && fields[0] == phase, "Unexpected phase or round");
            return fields;
        }

        public void Dispose() => socket.Dispose();
    }
}
