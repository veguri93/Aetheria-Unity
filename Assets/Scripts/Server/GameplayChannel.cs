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
    internal PotionSession Potions { get; private set; }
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

    // Movement is sampled repeatedly. If a write is in progress, let the next
    // sample try again instead of queueing coordinates across a relocation.
    internal bool TryWriteMovement(byte[] frame)
    {
        if (!Open || !writer.Wait(0)) return false;
        _ = WriteMovementAsync(frame);
        return true;
    }

    private async Task WriteMovementAsync(byte[] frame)
    {
        try { await stream.WriteAsync(frame, 0, frame.Length).ConfigureAwait(false); }
        catch { Dispose(); } // Wake the existing receive loop on transport failure.
        finally { writer.Release(); }
    }

    internal async Task<List<ClientPacket>> EnterAsync(Task<ClientPacket> first, CancellationToken token, bool syncPotions)
    {
        byte[] enter = { 3, 0, 110, 0, 1 };
        var staged = syncPotions ? new PotionSession() : null;
        if (syncPotions)
            await WriteAsync(token, new byte[] { 3, 0, 122, 0, 1 }, enter).ConfigureAwait(false);
        else
            await WriteAsync(token, enter).ConfigureAwait(false);
        var initial = new List<ClientPacket>();
        int buffered = 0;
        ClientPacket frame = await first.ConfigureAwait(false);
        bool accepted = false;
        while (true)
        {
            if (frame.Type == 111 && !accepted)
            {
                if (frame.Data.Length != 2 || frame.Data[0] != 1 || frame.Data[1] > 1)
                    throw new InvalidDataException("Invalid world entry response.");
                if (frame.Data[1] == 1) throw new LoginRejectedException("GameServer rejected world entry. Sign in again.");
                if (staged != null && !staged.Ready) throw new InvalidDataException("Missing initial potion state.");
                await WriteAsync(token, new byte[] { 3, 0, 114, 0, (byte)'1' }).ConfigureAwait(false);
                accepted = true;
                frame = await Reader.ReadPacketAsync().ConfigureAwait(false);
                continue;
            }
            if (!accepted && staged != null && (frame.Type == 123 || frame.Type == 124))
            {
                staged.Apply(frame);
                frame = await Reader.ReadPacketAsync().ConfigureAwait(false);
                continue;
            }
            if (frame.Type == 24 && staged != null && !staged.Ready)
                throw new InvalidDataException("Inventory before potion initialization.");
            ValidateGameplay(frame, accepted, accepted && staged != null);
            // Include per-frame object overhead when bounding an unconfirmed snapshot.
            buffered += frame.Data.Length + 64;
            if (buffered > 64 * 1024 * 1024) throw new InvalidDataException("World snapshot exceeds the client buffer.");
            initial.Add(frame);
            if (frame.Type == 115)
            {
                if (PlayerPose.Decode(frame.Data).Kind != PoseKind.Baseline)
                    throw new InvalidDataException("Expected initial owner pose.");
                Potions = staged;
                return initial;
            }
            frame = await Reader.ReadPacketAsync().ConfigureAwait(false);
        }
    }

    internal static void ValidateGameplay(ClientPacket packet, bool poseEnabled, bool potions = false)
    {
        // Packet 10 would invoke the legacy login handler and send Hello.
        bool gameplayExtension = packet.Type == 116 ||
            (poseEnabled && potions && (packet.Type == 124 || packet.Type == 125)) ||
            (poseEnabled && (packet.Type == 115 || packet.Type == 117 || packet.Type == 120));
        if (packet.Type <= 3 || packet.Type == 9 || packet.Type == 10 || (packet.Type >= 104 && !gameplayExtension))
            throw new InvalidDataException("Unexpected session-control packet on the gameplay stream.");
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref closed, 1) == 0) owner.Dispose();
    }
}
