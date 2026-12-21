using System;

using System.Net;
using System.Net.Sockets;

using System.Threading;
using System.Threading.Tasks;

using System.IO;
using System.Text;
using System.Collections.Generic;
using ChatService.Models;
using Newtonsoft.Json;

namespace ChatService.Network
{
    public class ChatServer
    {
        private readonly TcpListener _listener;
        private readonly List<ClientSession> _clients = new List<ClientSession>();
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

                    ClientSession session = new ClientSession(client);

                    lock (_clientsLock)
                    {
                        _clients.Add(session);
                    }
                    _ = HandleSessionAsync(session);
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
        private async Task HandleSessionAsync(ClientSession session)
        {
            try
            {
                await session.RunAsync(HandleMessageAsync);
            }
            catch (IOException ex)
            {
                Console.WriteLine("Ошибка чтения данных: " + ex.Message);
            }
            catch (SocketException ex)
            {
                Console.WriteLine("Ошибка соединения: " + ex.Message);
            }
            catch (ObjectDisposedException)
            {
                // Соединение уже было закрыто.
            }
            finally
            {
                lock (_clientsLock)
                {
                    _clients.Remove(session);
                }

                session.Close();

                Console.WriteLine("Клиент отключился.");
            }
        }

        private Task HandleMessageAsync(ClientSession sender, string message)
        {
            try
            {
                ClientRequest request = JsonConvert.DeserializeObject<ClientRequest>(message);

                if (request == null || string.IsNullOrWhiteSpace(request.Type))
                {
                    Console.WriteLine("Получено некорректное сообщение.");
                    return Task.CompletedTask;
                }

                Console.WriteLine("Получен запрос типа: " + request.Type);

                return Task.CompletedTask;
            }
            catch (JsonException ex)
            {
                Console.WriteLine("Ошибка обработки JSON: " + ex.Message);
                return Task.CompletedTask;
            }
        }

        private async Task BroadcastAsync(string message, ClientSession sender)
        {
            List<ClientSession> clientsCopy;

            lock (_clientsLock)
            {
                clientsCopy = new List<ClientSession>(_clients);
            }

            foreach (ClientSession client in clientsCopy)
            {
                if (client == sender)
                    continue;

                try
                {
                    await client.SendAsync(message);
                }
                catch (IOException ex)
                {
                    Console.WriteLine("Ошибка отправки клиенту: " + ex.Message);

                    client.Close();

                    lock (_clientsLock)
                    {
                        _clients.Remove(client);
                    }
                }
                catch (SocketException ex)
                {
                    Console.WriteLine("Ошибка сети: " + ex.Message);

                    client.Close();

                    lock (_clientsLock)
                    {
                        _clients.Remove(client);
                    }
                }
                catch (ObjectDisposedException)
                {
                    client.Close();

                    lock (_clientsLock)
                    {
                        _clients.Remove(client);
                    }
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

            List<ClientSession> clientsCopy;

            lock (_clientsLock)
            {
                clientsCopy = new List<ClientSession>(_clients);
                _clients.Clear();
            }

            foreach (ClientSession client in clientsCopy)
            {
                client.Close();
            }

            Console.WriteLine("Сервер остановлен.");
        }
    }
}