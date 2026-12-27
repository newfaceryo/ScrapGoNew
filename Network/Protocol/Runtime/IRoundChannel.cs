namespace ScrapGo.Protocol
{
    // Ordered messages, one transport instance per remote seat. The current
    // synchronous adapter is for the command-line probe only.
    public interface IRoundChannel
    {
        void Send(string message);
        string[] Receive(string phase, int fieldCount);
    }
}
