using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using ChatService.Models;
using ChatService.Serialization;
using Newtonsoft.Json;

namespace ChatService.Network
{
    public class ChatServer
    {
        private const int MaxUsernameLength = 30;
        private const int MaxMessageLength = 4000;

        private readonly TcpListener _listener;
        private readonly IMessageSerializer _serializer;

        private readonly List<ClientSession> _clients =
            new List<ClientSession>();

        private readonly List<Task> _sessionTasks =
            new List<Task>();

        private readonly object _clientsLock = new object();
        private readonly object _sessionsLock = new object();
        private readonly object _lifecycleLock = new object();

        private CancellationTokenSource _cancellationTokenSource;

        private volatile bool _isRunning;

        public ChatServer(int port, IMessageSerializer serializer)
        {
            if (serializer == null)
                throw new ArgumentNullException("serializer");

            _listener = new TcpListener(IPAddress.Any, port);
            _serializer = serializer;
        }

        public async Task StartAsync()
        {
            CancellationTokenSource cancellationSource;

            lock (_lifecycleLock)
            {
                if (_isRunning)
                    return;

                cancellationSource = new CancellationTokenSource();
                _cancellationTokenSource = cancellationSource;

                try
                {
                    _listener.Start();
                    _isRunning = true;
                }
                catch
                {
                    _cancellationTokenSource = null;
                    cancellationSource.Dispose();
                    throw;
                }
            }

            Console.WriteLine("Сервер запущен.");
            Console.WriteLine("Ожидание подключений...");

            try
            {
                while (!cancellationSource.Token.IsCancellationRequested)
                {
                    TcpClient client =
                        await _listener.AcceptTcpClientAsync();

                    if (cancellationSource.Token.IsCancellationRequested)
                    {
                        client.Close();
                        break;
                    }

                    ClientSession session = new ClientSession(client);

                    lock (_clientsLock)
                    {
                        if (!_isRunning)
                        {
                            session.Close();
                            continue;
                        }

                        _clients.Add(session);
                    }

                    Console.WriteLine("Подключился новый клиент.");

                    Task sessionTask = HandleSessionAsync(session);

                    lock (_sessionsLock)
                    {
                        _sessionTasks.Add(sessionTask);
                    }

                    sessionTask.ContinueWith(
                        delegate (Task completedTask)
                        {
                            lock (_sessionsLock)
                            {
                                _sessionTasks.Remove(completedTask);
                            }
                        },
                        CancellationToken.None,
                        TaskContinuationOptions.None,
                        TaskScheduler.Default);
                }
            }
            catch (ObjectDisposedException)
            {
                // Listener был остановлен.
            }
            catch (SocketException)
            {
                if (!cancellationSource.IsCancellationRequested)
                    throw;
            }
            finally
            {
                _listener.Stop();

                CloseAllClients();

                List<Task> tasksCopy;

                lock (_sessionsLock)
                {
                    tasksCopy = new List<Task>(_sessionTasks);
                }

                try
                {
                    await Task.WhenAll(tasksCopy);
                }
                catch (Exception ex)
                {
                    Console.WriteLine(
                        "Ошибка при завершении клиентских сессий: "
                        + ex.Message);
                }

                lock (_lifecycleLock)
                {
                    if (_cancellationTokenSource == cancellationSource)
                    {
                        _isRunning = false;
                        _cancellationTokenSource = null;
                    }

                    cancellationSource.Dispose();
                }

                Console.WriteLine("Сервер остановлен.");
            }
        }

        public void Stop()
        {
            lock (_lifecycleLock)
            {
                if (!_isRunning)
                    return;

                _isRunning = false;

                if (_cancellationTokenSource != null)
                {
                    _cancellationTokenSource.Cancel();
                }

                _listener.Stop();
            }

            CloseAllClients();
        }

        private void CloseAllClients()
        {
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
        }

        private async Task HandleMessageAsync(
            ClientSession sender, string message)
        {
            try
            {
                ClientRequest request =
                    _serializer.Deserialize<ClientRequest>(message);

                if (request == null ||
                    string.IsNullOrWhiteSpace(request.Type))
                {
                    await SendErrorAsync(
                        sender, "Некорректный запрос.");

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
                        await SendErrorAsync(
                            sender,
                            "Сначала нужно подключиться к чату.");

                        return;
                    }

                    if (string.IsNullOrWhiteSpace(request.Text))
                    {
                        await SendErrorAsync(
                            sender,
                            "Сообщение не должно быть пустым.");

                        return;
                    }

                    string messageText = request.Text.Trim();

                    if (messageText.Length > MaxMessageLength)
                    {
                        await SendErrorAsync(
                            sender,
                            "Сообщение слишком длинное. Максимум 4000 символов.");

                        return;
                    }

                    string chatMessage = _serializer.Serialize(new
                    {
                        type = "message",
                        sender = sender.Username,
                        text = messageText,
                        time = DateTime.Now.ToString("HH:mm:ss")
                    });

                    await BroadcastAsync(chatMessage);
                }
                else
                {
                    await SendErrorAsync(
                        sender,
                        "Неизвестный тип запроса.");
                }
            }
            catch (JsonException ex)
            {
                Console.WriteLine(
                    "Ошибка обработки JSON: " + ex.Message);

                await SendErrorAsync(
                    sender,
                    "Не удалось обработать JSON.");
            }
        }

        private async Task SendErrorAsync(
            ClientSession session, string errorText)
        {
            try
            {
                string errorMessage = _serializer.Serialize(new
                {
                    type = "error",
                    text = errorText
                });

                await session.SendAsync(errorMessage);
            }
            catch (IOException)
            {
                await DisconnectSessionAsync(session);
            }
            catch (SocketException)
            {
                await DisconnectSessionAsync(session);
            }
            catch (ObjectDisposedException)
            {
                await DisconnectSessionAsync(session);
            }
        }

        private async Task RegisterClientAsync(
            ClientSession session, string username)
        {
            if (string.IsNullOrWhiteSpace(username))
            {
                await SendErrorAsync(
                    session,
                    "Имя пользователя не может быть пустым.");

                return;
            }

            username = username.Trim();

            if (username.Length > MaxUsernameLength)
            {
                await SendErrorAsync(
                    session,
                    "Имя пользователя не должно превышать 30 символов.");

                return;
            }

            bool usernameExists = false;
            bool registrationInvalid = false;

            lock (_clientsLock)
            {
                if (!_isRunning ||
                    !_clients.Contains(session) ||
                    session.Username != null)
                {
                    registrationInvalid = true;
                }
                else
                {
                    foreach (ClientSession client in _clients)
                    {
                        if (client.Username != null &&
                            string.Equals(
                                client.Username,
                                username,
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

            if (registrationInvalid)
            {
                await SendErrorAsync(
                    session,
                    "Вы уже зарегистрированы или сервер остановлен.");

                return;
            }

            if (usernameExists)
            {
                await SendErrorAsync(
                    session,
                    "Это имя пользователя уже занято.");

                return;
            }

            try
            {
                await session.SendAsync(
                    _serializer.Serialize(new
                    {
                        type = "connect_success",
                        username = username
                    }));
            }
            catch (IOException)
            {
                await DisconnectSessionAsync(session);
                return;
            }
            catch (SocketException)
            {
                await DisconnectSessionAsync(session);
                return;
            }
            catch (ObjectDisposedException)
            {
                await DisconnectSessionAsync(session);
                return;
            }

            Console.WriteLine(
                "Пользователь подключился: " + username);

            string systemMessage = _serializer.Serialize(new
            {
                type = "system",
                text = username + " присоединился к чату",
                time = DateTime.Now.ToString("HH:mm:ss")
            });

            await BroadcastAsync(systemMessage);
            await SendUserListAsync();
        }

        private async Task SendUserListAsync(
            bool updateAfterFailures = true)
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

            string message = _serializer.Serialize(new
            {
                type = "userlist",
                users = usernames
            });

            await BroadcastAsync(message, updateAfterFailures);
        }

        private async Task HandleSessionAsync(ClientSession session)
        {
            try
            {
                await session.RunAsync(HandleMessageAsync);
            }
            catch (IOException ex)
            {
                Console.WriteLine(
                    "Ошибка чтения данных: " + ex.Message);
            }
            catch (SocketException ex)
            {
                Console.WriteLine(
                    "Ошибка соединения: " + ex.Message);
            }
            catch (ObjectDisposedException)
            {
                Console.WriteLine(
                    "Соединение уже было закрыто.");
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    "Непредвиденная ошибка при обработке клиента: "
                    + ex.Message);
            }
            finally
            {
                try
                {
                    await DisconnectSessionAsync(session);
                }
                catch (Exception ex)
                {
                    Console.WriteLine(
                        "Ошибка при отключении клиента: " + ex.Message);

                    session.Close();
                }
            }
        }

        private bool RemoveSession(
            ClientSession session, out string username)
        {
            bool wasRemoved;

            lock (_clientsLock)
            {
                wasRemoved = _clients.Remove(session);
                username = wasRemoved ? session.Username : null;
            }

            session.Close();

            return wasRemoved;
        }

        private async Task DisconnectSessionAsync(
            ClientSession session)
        {
            string username;

            bool wasRemoved = RemoveSession(session, out username);

            if (!wasRemoved)
                return;

            Console.WriteLine("Клиент отключился.");

            if (string.IsNullOrWhiteSpace(username))
                return;

            Console.WriteLine(
                "Пользователь покинул чат: " + username);

            if (!_isRunning)
                return;

            string systemMessage = _serializer.Serialize(new
            {
                type = "system",
                text = username + " покинул чат",
                time = DateTime.Now.ToString("HH:mm:ss")
            });

            await BroadcastAsync(systemMessage);
            await SendUserListAsync();
        }

        private async Task BroadcastAsync(
            string message, bool updateAfterFailures = true)
        {
            if (!_isRunning)
                return;

            List<ClientSession> clientsCopy;

            lock (_clientsLock)
            {
                clientsCopy = new List<ClientSession>(_clients);
            }

            List<ClientSession> failedClients =
                new List<ClientSession>();

            foreach (ClientSession client in clientsCopy)
            {
                if (string.IsNullOrWhiteSpace(client.Username))
                    continue;

                try
                {
                    await client.SendAsync(message);
                }
                catch (IOException ex)
                {
                    Console.WriteLine(
                        "Ошибка отправки клиенту: " + ex.Message);

                    failedClients.Add(client);
                }
                catch (SocketException ex)
                {
                    Console.WriteLine(
                        "Ошибка отправки клиенту: " + ex.Message);

                    failedClients.Add(client);
                }
                catch (ObjectDisposedException)
                {
                    failedClients.Add(client);
                }
            }

            if (failedClients.Count == 0)
                return;

            List<string> disconnectedUsernames =
                new List<string>();

            foreach (ClientSession failedClient in failedClients)
            {
                string username;

                bool wasRemoved = RemoveSession(
                    failedClient, out username);

                if (wasRemoved &&
                    !string.IsNullOrWhiteSpace(username))
                {
                    disconnectedUsernames.Add(username);
                }
            }

            if (!updateAfterFailures || !_isRunning)
                return;

            foreach (string username in disconnectedUsernames)
            {
                string systemMessage = _serializer.Serialize(new
                {
                    type = "system",
                    text = username + " покинул чат",
                    time = DateTime.Now.ToString("HH:mm:ss")
                });

                await BroadcastAsync(systemMessage, false);
            }

            if (disconnectedUsernames.Count > 0)
            {
                await SendUserListAsync(false);
            }
        }
    }
}