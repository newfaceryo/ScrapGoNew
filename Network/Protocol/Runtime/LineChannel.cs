using System.IO;
using System.Text;

namespace ScrapGo.Protocol
{
    // Bounded ASCII framing over an ordered, full-duplex stream. The caller owns the stream.
    public sealed class LineChannel : IRoundChannel
    {
        private readonly Stream stream;
        public LineChannel(Stream stream) { this.stream = stream; }

        public void Send(string message)
        {
            if (message.Length > 512) throw new InvalidDataException("Frame too large");
            foreach (char c in message)
                if (c < 32 || c > 126) throw new InvalidDataException("Invalid ASCII message");
            var data = Encoding.ASCII.GetBytes(message + "\n");
            stream.Write(data, 0, data.Length);
            stream.Flush();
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
    }
}
