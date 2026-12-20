using System;
using System.Threading.Tasks;
using ChatService.Network;

namespace ChatService
{
    class Program
    {
        static void Main(string[] args)
        {
            RunServerAsync().GetAwaiter().GetResult();
        }

        static async Task RunServerAsync()
        {
            ChatServer server = new ChatServer(5000);

            Console.CancelKeyPress += (sender, e) =>
            {
                e.Cancel = true;
                server.Stop();
            };

            await server.StartAsync();
        }
    }
}