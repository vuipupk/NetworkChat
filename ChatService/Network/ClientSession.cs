using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ChatService.Network
{
    public class ClientSession
    {
        private readonly TcpClient _client;
        public string Username { get; set; }
        private readonly NetworkStream _stream;
        private readonly StreamReader _reader;
        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);
        private int _isClosed;

        public ClientSession(TcpClient client)
        {
            _client = client;
            _stream = client.GetStream();
            _reader = new StreamReader(_stream, Encoding.UTF8);
        }

        public async Task RunAsync(Func<ClientSession, string, Task> messageHandler)
        {
            try
            {
                string line;

                while ((line = await _reader.ReadLineAsync()) != null)
                {
                    await messageHandler(this, line);
                }
            }
            finally
            {
                Close();
            }
            
        }

        public async Task SendAsync(string message)
        {
            await _sendLock.WaitAsync();

            try
            {
                byte[] data = Encoding.UTF8.GetBytes(message + "\n");
                await _stream.WriteAsync(data, 0, data.Length);
            }
            finally
            {
                _sendLock.Release();
            }
        }

        public void Close()
        {
            if (Interlocked.Exchange(ref _isClosed, 1) == 1)
                return;

            try
            {
                _reader.Dispose();
            }
            finally
            {
                _client.Close();
            }
        }
    }
}