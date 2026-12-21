using System;

using System.Net;
using System.Net.Sockets;

using System.Threading;
using System.Threading.Tasks;

using System.IO;
using System.Text;
using System.Collections.Generic;

namespace ChatService.Network
{
    public class ChatServer
    {
        private readonly TcpListener _listener;
        private readonly List<TcpClient> _clients = new List<TcpClient>();
        private readonly object _clientsLock = new object();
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

                    lock (_clientsLock)
                    {
                        _clients.Add(client);
                    }
                    _ = HandleClientAsync(client);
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
        private async Task HandleClientAsync(TcpClient client)
        {
            try
            {
                NetworkStream stream = client.GetStream();

                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    string message;

                    while ((message = await reader.ReadLineAsync()) != null)
                    {
                        await BroadcastAsync(message, client);
                    }
                }
            }
            catch (IOException ex)
            {
                Console.WriteLine("Ошибка чтения данных: " + ex.Message);
            }
            catch (SocketException ex)
            {
                Console.WriteLine("Ошибка соединения: " + ex.Message);
            }
            finally
            {
                lock (_clientsLock)
                {
                    _clients.Remove(client);
                }
                client.Close();
                Console.WriteLine("Клиент отключился.");
            }
        }

        private async Task BroadcastAsync (string message, TcpClient sender)
        {
            List<TcpClient> clientsCopy;
            lock (_clientsLock) 
            {
                clientsCopy = new List<TcpClient>(_clients);
            }

            foreach (TcpClient client in clientsCopy)
            {
                if (client == sender)
                    continue;
                try
                {
                    byte[] data = Encoding.UTF8.GetBytes(message + "\n");

                    NetworkStream stream = client.GetStream();

                    await stream.WriteAsync(data, 0, data.Length);
                }
                catch (IOException ex)
                {
                    Console.WriteLine("Ошибка отправки клиенту: " + ex.Message);
                    client.Close();
                }
                catch (SocketException ex)
                {
                    Console.WriteLine("Ошибка сети: " + ex.Message);
                    client.Close();
                }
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