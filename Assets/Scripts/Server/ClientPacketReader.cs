using System.IO;
using System.Threading.Tasks;

public class ClientPacketReader
{
    private readonly Stream _stream;

    public ClientPacketReader(Stream stream)
    {
        _stream = stream;
    }

    public async Task<ClientPacket> ReadPacketAsync()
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
        byte[] data = new byte[length - 2];
        await ReadExactlyAsync(data, data.Length).ConfigureAwait(false);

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