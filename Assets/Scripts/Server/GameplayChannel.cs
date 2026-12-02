using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

// One reader and one write queue for the lifetime of a gameplay connection.
internal sealed class GameplayChannel : IDisposable
{
    private readonly Stream stream;
    private readonly IDisposable owner;
    private readonly SemaphoreSlim writer = new SemaphoreSlim(1, 1);
    private int closed;
    internal bool Open => Volatile.Read(ref closed) == 0;
    internal ClientPacketReader Reader { get; }

    internal GameplayChannel(Stream stream, IDisposable owner)
    {
        this.stream = stream;
        this.owner = owner;
        Reader = new ClientPacketReader(stream);
    }

    internal async Task WriteAsync(CancellationToken token, params byte[][] frames)
    {
        await writer.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (!Open) throw new IOException("Gameplay connection closed.");
            foreach (var frame in frames)
                await stream.WriteAsync(frame, 0, frame.Length, token).ConfigureAwait(false);
        }
        catch
        {
            Dispose();
            throw;
        }
        finally { writer.Release(); }
    }

    internal async Task<List<ClientPacket>> EnterAsync(Task<ClientPacket> first, CancellationToken token)
    {
        await WriteAsync(token, new byte[] { 3, 0, 110, 0, 1 }).ConfigureAwait(false);
        var initial = new List<ClientPacket>();
        int buffered = 0;
        ClientPacket frame = await first.ConfigureAwait(false);
        while (frame.Type != 111)
        {
            ValidateGameplay(frame);
            // Include per-frame object overhead when bounding an unconfirmed snapshot.
            buffered += frame.Data.Length + 64;
            if (buffered > 64 * 1024 * 1024) throw new InvalidDataException("World snapshot exceeds the client buffer.");
            initial.Add(frame);
            frame = await Reader.ReadPacketAsync().ConfigureAwait(false);
        }
        if (frame.Data.Length != 2 || frame.Data[0] != 1 || frame.Data[1] > 1)
            throw new InvalidDataException("Invalid world entry response.");
        if (frame.Data[1] == 1) throw new LoginRejectedException("GameServer rejected world entry. Sign in again.");
        return initial;
    }

    internal static void ValidateGameplay(ClientPacket packet)
    {
        // Packet 10 would invoke the legacy login handler and send Hello.
        if (packet.Type <= 3 || packet.Type == 9 || packet.Type == 10 || packet.Type >= 104)
            throw new InvalidDataException("Unexpected session-control packet on the gameplay stream.");
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref closed, 1) == 0) owner.Dispose();
    }
}
