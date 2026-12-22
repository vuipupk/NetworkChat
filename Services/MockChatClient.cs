using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ChatClient.Interfaces;

namespace ChatClient.Services
{
    public class MockChatClient : IChatClient
    {
        public event Action<string> OnMessageReceived;
        public event Action<List<string>> OnUserListUpdated;
        public event Action<string> OnErrorOccurred;
        public event Action OnDisconnected;

        public async Task ConnectAsync(string ip, int port, string username)
        {
            await Task.Delay(500);
            OnUserListUpdated?.Invoke(new List<string> { username, "Бот" });
            OnMessageReceived?.Invoke($"[{DateTime.Now:HH:mm}] СИСТЕМА: Вы подключились как {username}");
        }

        public async Task DisconnectAsync()
        {
            await Task.Delay(200);
            OnMessageReceived?.Invoke($"[{DateTime.Now:HH:mm}] СИСТЕМА: Вы отключились");
        }

        public async Task SendMessageAsync(string text)
        {
            await Task.Delay(100);
            OnMessageReceived?.Invoke($"[{DateTime.Now:HH:mm}] {text}");
        }
    }
}
