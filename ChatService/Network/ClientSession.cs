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
        private const int MaxLineLength = 16384;

        private readonly TcpClient _client;
        private readonly NetworkStream _stream;
        private readonly StreamReader _reader;

        private readonly SemaphoreSlim _sendLock =
            new SemaphoreSlim(1, 1);

        private int _isClosed;

        public string Username { get; set; }

        public ClientSession(TcpClient client)
        {
            _client = client;
            _stream = client.GetStream();
            _reader = new StreamReader(_stream, Encoding.UTF8);
        }

        public async Task RunAsync(
            Func<ClientSession, string, Task> messageHandler)
        {
            try
            {
                string line;

                while ((line = await ReadLineLimitedAsync()) != null)
                {
                    await messageHandler(this, line);
                }
            }
            finally
            {
                Close();
            }
        }

        private async Task<string> ReadLineLimitedAsync()
        {
            StringBuilder builder = new StringBuilder();
            char[] buffer = new char[1];

            while (true)
            {
                int read = await _reader.ReadAsync(buffer, 0, 1);

                if (read == 0)
                {
                    return null;
                }

                char current = buffer[0];

                if (current == '\n')
                {
                    if (builder.Length > 0 &&
                        builder[builder.Length - 1] == '\r')
                    {
                        builder.Length--;
                    }

                    if (builder.Length > MaxLineLength)
                    {
                        throw new InvalidDataException(
                            "Превышена максимальная длина запроса.");
                    }

                    return builder.ToString();
                }

                builder.Append(current);

                if (builder.Length > MaxLineLength + 1)
                {
                    throw new InvalidDataException(
                        "Превышена максимальная длина запроса.");
                }
            }
        }

        public async Task SendAsync(string message)
        {
            await _sendLock.WaitAsync();

            try
            {
                if (Interlocked.CompareExchange(
                    ref _isClosed, 0, 0) == 1)
                {
                    throw new ObjectDisposedException("ClientSession");
                }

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