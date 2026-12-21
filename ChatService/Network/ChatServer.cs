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
        private async Task HandleMessageAsync(ClientSession sender, string message)
        {
            try
            {
                ClientRequest request =
                    JsonConvert.DeserializeObject<ClientRequest>(message);

                if (request == null || string.IsNullOrWhiteSpace(request.Type))
                {
                    Console.WriteLine("Получено некорректное сообщение.");
                    return;
                }

                if (request.Type == "connect")
                {
                    await RegisterClientAsync(sender, request.Username);
                }
                else if (request.Type == "message")
                {
                    if (string.IsNullOrWhiteSpace(sender.Username))
                    {
                        await sender.SendAsync(JsonConvert.SerializeObject(new
                        {
                            type = "error",
                            text = "Сначала нужно подключиться к чату"
                        }));

                        return;
                    }
                    if (string.IsNullOrWhiteSpace(request.Text))
                    {
                        await sender.SendAsync(JsonConvert.SerializeObject(new
                        {
                            type = "error",
                            text = "Сообщение не должно быть пустым"
                        }));
                        return;
                    }

                    string chatMessage = JsonConvert.SerializeObject(new
                    {
                        type = "message",
                        sender = sender.Username,
                        text = request.Text.Trim(),
                        time = DateTime.Now.ToString("HH:mm:ss")
                    });

                    await BroadcastAsync(chatMessage);
                }
                else
                {
                    Console.WriteLine("Неизвестный тип запроса: " + request.Type);
                }
            }
            catch (JsonException ex)
            {
                Console.WriteLine("Ошибка обработки JSON: " + ex.Message);
            }
        }

        private async Task RegisterClientAsync(ClientSession session, string username)
        {
            if (string.IsNullOrWhiteSpace(username))
            {
                await session.SendAsync(
                    JsonConvert.SerializeObject(new
                    {
                        type = "error",
                        text = "Имя пользователя не может быть пустым."
                    }));

                return;
            }

            username = username.Trim();

            bool usernameExists = false;
            bool alreadyRegistered = false;

            lock (_clientsLock)
            {
                if (session.Username != null)
                {
                    alreadyRegistered = true;
                }
                else
                {
                    foreach (ClientSession client in _clients)
                    {
                        if (client.Username != null &&
                            string.Equals(client.Username, username,
                                StringComparison.OrdinalIgnoreCase))
                        {
                            usernameExists = true;
                            break;
                        }
                    }

                    if (!usernameExists)
                    {
                        session.Username = username;
                    }
                }
            }

            if (alreadyRegistered)
            {
                await session.SendAsync(
                    JsonConvert.SerializeObject(new
                    {
                        type = "error",
                        text = "Вы уже зарегистрированы."
                    }));

                return;
            }

            if (usernameExists)
            {
                await session.SendAsync(
                    JsonConvert.SerializeObject(new
                    {
                        type = "error",
                        text = "Это имя пользователя уже занято."
                    }));

                return;
            }

            await session.SendAsync(
                JsonConvert.SerializeObject(new
                {
                    type = "connect_success",
                    username = username
                }));

            Console.WriteLine("Пользователь подключился: " + username);
            string systemMessage = JsonConvert.SerializeObject(new
            {
                type = "system",
                text = username + " присоединился к чату",
                time = DateTime.Now.ToString("HH:mm:ss")
            });

            await BroadcastAsync(systemMessage);

            await SendUserListAsync();
        }

        private async Task SendUserListAsync()
        {
            List<string> usernames = new List<string>();

            lock (_clientsLock)
            {
                foreach (ClientSession client in _clients)
                {
                    if (!string.IsNullOrWhiteSpace(client.Username))
                    {
                        usernames.Add(client.Username);
                    }
                }
            }

            string message = JsonConvert.SerializeObject(new
            {
                type = "userlist",
                users = usernames
            });

            await BroadcastAsync(message);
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
                string username = session.Username;

                lock (_clientsLock)
                {
                    _clients.Remove(session);
                }

                session.Close();

                Console.WriteLine("Клиент отключился.");

                if (!string.IsNullOrWhiteSpace(username))
                {
                    string systemMessage = JsonConvert.SerializeObject(new
                    {
                        type = "system",
                        text = username + " покинул чат",
                        time = DateTime.Now.ToString("HH:mm:ss")
                    });

                    await BroadcastAsync(systemMessage);

                    await SendUserListAsync();
                }
            }
        }

        private async Task BroadcastAsync(string message, ClientSession excludedSession = null)
        {
            List<ClientSession> clientsCopy;

            lock (_clientsLock)
            {
                clientsCopy = new List<ClientSession>(_clients);
            }

            foreach (ClientSession client in clientsCopy)
            {
                if (string.IsNullOrWhiteSpace(client.Username))
                    continue;

                if (excludedSession != null && client == excludedSession)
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