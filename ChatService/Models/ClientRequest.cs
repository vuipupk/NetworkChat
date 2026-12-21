using Newtonsoft.Json;

namespace ChatService.Models
{
    public class ClientRequest
    {
        [JsonProperty("type")]
        public string Type { get; set; }

        [JsonProperty("username")]
        public string Username { get; set; }

        [JsonProperty("text")]
        public string Text { get; set; }
    }
}