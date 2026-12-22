using System;
using System.Threading.Tasks;
using ChatService.Network;
using ChatService.Serialization;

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
            IMessageSerializer serializer = new JsonMessageSerializer();
            ChatServer server = new ChatServer(5000, serializer);

            Console.CancelKeyPress += (sender, e) =>
            {
                e.Cancel = true;
                server.Stop();
            };

            try
            {
                await server.StartAsync();
            }
            finally
            {
                server.Stop();
            }
        }
    }
}