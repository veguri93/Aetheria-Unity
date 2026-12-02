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
        byte[] packetBuffer = new byte[length];

        await ReadExactlyAsync(
            packetBuffer,
            length).ConfigureAwait(false);

        ushort packetType = System.BitConverter.ToUInt16(
            packetBuffer,
            0);

        byte[] data = new byte[length - 2];

        System.Array.Copy(
            packetBuffer,
            2,
            data,
            0,
            length - 2);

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