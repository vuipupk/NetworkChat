using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ChatClient.Models
{
    public class ClientRequest
    {
        [JsonPropertyName("Type")]
        public string Type { get; set; }

        [JsonPropertyName("Username")]
        public string Username { get; set; }

        [JsonPropertyName("Text")]
        public string Text { get; set; }
    }

    public class ServerPacket
    {
        [JsonPropertyName("type")]
        public string Type { get; set; }

        [JsonPropertyName("username")]
        public string Username { get; set; }

        [JsonPropertyName("sender")]
        public string Sender { get; set; }

        [JsonPropertyName("text")]
        public string Text { get; set; }

        [JsonPropertyName("time")]
        public string Time { get; set; }

        [JsonPropertyName("users")]
        public List<string> Users { get; set; }
    }
}