public class ClientPacket
{
    internal double ReceivedAt { get; } = PotionSession.Now;
    public ushort Type { get; }
    public byte[] Data { get; }

    public ClientPacket(ushort type, byte[] data)
    {
        Type = type;
        Data = data;
    }
}