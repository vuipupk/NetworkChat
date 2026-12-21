using System.Net.Sockets;

namespace ChatService.Network
{
    public class ClientSession
    {
        private readonly TcpClient _client;
        private readonly NetworkStream _stream;

        public ClientSession(TcpClient client)
        {
            _client = client;
            _stream = client.GetStream();
        }
    }
}