using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ChatClient.Interfaces
{
    public interface IChatClient
    {
        event Action<string> OnMessageReceived;
        event Action<List<string>> OnUserListUpdated;
        event Action<string> OnErrorOccurred;
        event Action OnDisconnected;

        Task ConnectAsync(string ip, int port, string username);
        Task DisconnectAsync();
        Task SendMessageAsync(string text);
    }
}