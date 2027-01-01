using System.IO;
using System.Threading.Tasks;

public class ClientPacketReader
{
    private readonly Stream _stream;
    private int reading;
    static readonly System.Text.UTF8Encoding Strict=new(false,true);

    public ClientPacketReader(Stream stream)
    {
        _stream = stream;
    }

    public async Task<ClientPacket> ReadPacketAsync()
    {
        if (System.Threading.Interlocked.Exchange(ref reading, 1) != 0)
            throw new System.InvalidOperationException("A gameplay frame read is already pending.");
        try { return await ReadFrameAsync().ConfigureAwait(false); }
        finally { System.Threading.Volatile.Write(ref reading, 0); }
    }

    private async Task<ClientPacket> ReadFrameAsync()
    {
        byte[] lengthBuffer = new byte[2];

        await ReadExactlyAsync(lengthBuffer, 2).ConfigureAwait(false);

        ushort length = System.BitConverter.ToUInt16(
            lengthBuffer,
            0);

        if (length < 2) throw new InvalidDataException("Invalid gameplay frame length.");
        await ReadExactlyAsync(lengthBuffer, 2).ConfigureAwait(false);
        ushort packetType = System.BitConverter.ToUInt16(lengthBuffer, 0);
        if (packetType >= 122 && packetType <= 125 && (length < 3 || length > 4096))
            throw new InvalidDataException("Invalid potion frame length.");
        if(packetType==158 && (length<=2 || length>514)) throw new InvalidDataException("Invalid projectile length.");
        if(packetType==156 && (length<=2 || length>16386)) throw new InvalidDataException("Invalid panel frame length.");
        byte[] data = new byte[length - 2];
        await ReadExactlyAsync(data, data.Length).ConfigureAwait(false);

        // Only the text namespaces. Selection, metadata and admission have binary frames.
        if(packetType is >=4 and <=103 or >=115 and <=135 or >=139 and <=154)
            try { Strict.GetCharCount(data); }
            catch(System.Text.DecoderFallbackException e) { throw new InvalidDataException("Invalid gameplay UTF-8.",e); }

        return new ClientPacket(
            packetType,
            data);
    }

    private async Task ReadExactlyAsync(
        byte[] buffer,
        int length)
    {
        int totalRead = 0;

        while (totalRead < length)
        {
            int bytesRead = await _stream.ReadAsync(
                buffer,
                totalRead,
                length - totalRead).ConfigureAwait(false);

            if (bytesRead == 0)
            {
                throw new EndOfStreamException(
                    "Server disconnected.");
            }

            totalRead += bytesRead;
        }
    }
}
