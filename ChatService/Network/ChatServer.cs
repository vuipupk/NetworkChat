using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace ChatService.Network
{
    public class ChatServer
    {
        private readonly TcpListener _listener;
        private CancellationTokenSource _cancellationTokenSource;
        private bool _isRunning;

        public ChatServer(int port)
        {
            _listener = new TcpListener(IPAddress.Any, port);
        }

        public async Task StartAsync()
        {
            if (_isRunning)
                return;

            _cancellationTokenSource = new CancellationTokenSource();

            _listener.Start();
            _isRunning = true;

            Console.WriteLine("Сервер запущен.");
            Console.WriteLine("Ожидание подключений...");

            try
            {
                while (!_cancellationTokenSource.Token.IsCancellationRequested)
                {
                    TcpClient client = await _listener.AcceptTcpClientAsync();

                    Console.WriteLine("Подключился новый клиент.");

                    // Пока только принимаем подключения.
                    // Обработку клиентов добавим на следующем этапе.
                    client.Close();
                }
            }
            catch (ObjectDisposedException)
            {
                // Listener был остановлен.
            }
            catch (SocketException)
            {
                if (_isRunning)
                    throw;
            }
            finally
            {
                _isRunning = false;
            }
        }

        public void Stop()
        {
            if (!_isRunning)
                return;

            _isRunning = false;

            _cancellationTokenSource.Cancel();
            _listener.Stop();

            Console.WriteLine("Сервер остановлен.");
        }
    }
}