namespace ChatService.Serialization
{
    public interface IMessageSerializer
    {
        string Serialize(object value);

        T Deserialize<T>(string value);
    }
}