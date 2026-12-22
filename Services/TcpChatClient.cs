using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ChatClient.Interfaces;
using ChatClient.Models;

namespace ChatClient.Services
{
    public class TcpChatClient : IChatClient
    {
        private TcpClient _tcpClient;
        private NetworkStream _stream;
        private StreamReader _reader;

        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);
        private readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        private Task _receiveTask;
        private TaskCompletionSource<bool> _connectTcs;
        private bool _isDisconnecting;

        public event Action<string> OnMessageReceived;
        public event Action<List<string>> OnUserListUpdated;
        public event Action<string> OnErrorOccurred;
        public event Action OnDisconnected;

        public async Task ConnectAsync(string ip, int port, string username)
        {
            if (string.IsNullOrWhiteSpace(ip))
                throw new ArgumentException("IP-адрес не указан.");
            if (port <= 0 || port > 65535)
                throw new ArgumentException("Некорректный порт.");
            if (string.IsNullOrWhiteSpace(username))
                throw new ArgumentException("Введите имя пользователя.");

            _tcpClient = new TcpClient();

            Task connectTask = _tcpClient.ConnectAsync(ip, port);
            Task timeoutTask = Task.Delay(5000);
            if (await Task.WhenAny(connectTask, timeoutTask) == timeoutTask)
            {
                _tcpClient.Close();
                throw new TimeoutException("Превышено время ожидания подключения к серверу.");
            }
            await connectTask;

            _stream = _tcpClient.GetStream();
            _reader = new StreamReader(_stream, Encoding.UTF8);
            _connectTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _isDisconnecting = false;

            _receiveTask = Task.Run(ReceiveLoopAsync);

            try
            {
                await SendRequestRawAsync(new ClientRequest
                {
                    Type = "connect",
                    Username = username
                });

                Task resultTask = await Task.WhenAny(_connectTcs.Task, Task.Delay(5000));
                if (resultTask != _connectTcs.Task)
                {
                    throw new TimeoutException("Сервер не ответил на запрос подключения.");
                }

                await _connectTcs.Task;
            }
            catch
            {
                _isDisconnecting = true;
                await DisconnectInternalAsync();
                throw;
            }
        }

        private async Task ReceiveLoopAsync()
        {
            try
            {
                string line;
                while ((line = await _reader.ReadLineAsync()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;

                    ServerPacket packet;
                    try
                    {
                        packet = JsonSerializer.Deserialize<ServerPacket>(line, _jsonOptions);
                    }
                    catch (JsonException)
                    {
                        continue;
                    }

                    if (packet == null || string.IsNullOrWhiteSpace(packet.Type))
                        continue;

                    switch (packet.Type.ToLowerInvariant())
                    {
                        case "connect_success":
                            _connectTcs?.TrySetResult(true);
                            break;

                        case "message":
                            OnMessageReceived?.Invoke($"[{packet.Time}] {packet.Sender}: {packet.Text}");
                            break;

                        case "system":
                            OnMessageReceived?.Invoke($"[{packet.Time}] {packet.Text}");
                            break;

                        case "userlist":
                            OnUserListUpdated?.Invoke(packet.Users ?? new List<string>());
                            break;

                        case "error":
                            if (_connectTcs != null && !_connectTcs.Task.IsCompleted)
                            {
                                _connectTcs.TrySetException(new Exception(packet.Text));
                            }
                            else
                            {
                                OnErrorOccurred?.Invoke(packet.Text);
                            }
                            break;
                    }
                }

                HandleUnexpectedDisconnect();
            }
            catch
            {
                HandleUnexpectedDisconnect();
            }
        }

        private void HandleUnexpectedDisconnect()
        {
            if (_connectTcs != null && !_connectTcs.Task.IsCompleted)
            {
                _connectTcs.TrySetException(new Exception("Сервер разорвал соединение при подключении."));
            }

            if (!_isDisconnecting)
            {
                OnErrorOccurred?.Invoke("Соединение с сервером потеряно.");
                OnDisconnected?.Invoke();
            }
        }

        public async Task SendMessageAsync(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            if (_tcpClient == null || !_tcpClient.Connected)
                throw new InvalidOperationException("Нет соединения с сервером.");

            await SendRequestRawAsync(new ClientRequest
            {
                Type = "message",
                Text = text
            });
        }

        private async Task SendRequestRawAsync(ClientRequest request)
        {
            await _sendLock.WaitAsync();
            try
            {
                string json = JsonSerializer.Serialize(request);
                byte[] data = Encoding.UTF8.GetBytes(json + "\n");
                await _stream.WriteAsync(data, 0, data.Length);
                await _stream.FlushAsync();
            }
            finally
            {
                _sendLock.Release();
            }
        }

        public async Task DisconnectAsync()
        {
            _isDisconnecting = true;
            await DisconnectInternalAsync();
            OnDisconnected?.Invoke();
        }

        private async Task DisconnectInternalAsync()
        {
            try
            {
                _reader?.Dispose();
                _stream?.Dispose();
                _tcpClient?.Close();
            }
            catch { }

            if (_receiveTask != null)
            {
                try { await Task.WhenAny(_receiveTask, Task.Delay(1000)); } catch { }
            }

            _reader = null;
            _stream = null;
            _tcpClient = null;
            _receiveTask = null;
            _connectTcs = null;
        }
    }
}