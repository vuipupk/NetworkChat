namespace ChatClient.Models
{
    public class ChatMessage
    {
        public string Type { get; set; }
        public string Sender { get; set; }
        public string Text { get; set; }
        public string Time { get; set; }
    }

    public class UserListMessage
    {
        public string Type { get; set; } = "userlist";
        public System.Collections.Generic.List<string> Users { get; set; }
    }
}