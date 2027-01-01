using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

// Immutable for the selection, entry and gameplay lifetime of one TLS session.
internal readonly struct EntryCapabilities
{
    private enum Option : ushort { Potions = 122, Combat = 126, SkillPoints = 128, Effects = 130, Units = 133, Views = 139, Training = 142, Presentation = 146, Engineering = 150, Projectiles = 157 }
    private static readonly Option[] Order = { Option.Combat, Option.Effects, Option.Potions, Option.SkillPoints, Option.Units, Option.Views, Option.Training, Option.Presentation, Option.Engineering, Option.Projectiles };
    internal readonly bool Potions, Monsters, SkillPoints, Views, Training, Presentation, Units, Engineering, Projectiles;

    internal EntryCapabilities(bool potions, bool monsters, bool skillPoints = false, bool views = false, bool training = false, bool presentation = false, bool units = false, bool engineering = false, bool projectiles = false)
    {
        Potions = potions;
        Monsters = monsters;
        SkillPoints = skillPoints;
        Views = views;
        Training = training;
        Presentation = presentation;
        Units = units;
        Engineering = engineering && units && presentation;
        Projectiles = projectiles && presentation;
    }

    private bool Enabled(Option option) => option switch
    {
        Option.Potions => Potions,
        Option.Combat or Option.Effects => Monsters,
        Option.SkillPoints => SkillPoints,
        Option.Engineering => Engineering,
        Option.Projectiles => Projectiles,
        Option.Units => Units,
        Option.Views => Views,
        Option.Training => Training,
        Option.Presentation => Presentation,
        _ => false
    };

    internal byte[][] EntryFrames()
    {
        var frames = new List<byte[]>();
        foreach (var option in Order)
            if (Enabled(option)) frames.Add(new byte[] { 3, 0, (byte)option, 0, 1 });
        frames.Add(new byte[] { 3, 0, 110, 0, 1 });
        return frames.ToArray();
    }

    internal enum Stage { Snapshot, AwaitingBaseline, Playing }
    internal enum Route { Gameplay, InitialPotion, Potion, Monster, Pose, SkillPoints, View, Training, Presentation, Unit, Engineering }

    internal Route Classify(ushort id, Stage stage)
    {
        // Keep the inbound direction explicit, even for the original low IDs.
        switch (id)
        {
            case 152 when Engineering && stage==Stage.Playing:
            case 153 when Engineering:
            case 154 when Engineering: return Route.Engineering;
            case 134 when Units: return Route.Unit;
            case 158 when Projectiles:
            case 147 when Presentation:
            case 148 when Presentation:
            case 149 when Presentation && stage!=Stage.Snapshot:
                return Route.Presentation;
            case 143 when Training:
            case 144 when Training && stage==Stage.Playing:
            case 145 when Training && stage==Stage.Playing:
                return Route.Training;
            case 4: case 5: case 6: case 7 when stage == Stage.Snapshot: case 8: case 12: case 13: case 14: case 15: case 16:
            case 18: case 19: case 20: case 23: case 24: case 25: case 26: case 28: case 29:
            case 31: case 32: case 34: case 36: case 37: case 38: case 39: case 40: case 41:
            case 43: case 45: case 48: case 51: case 52: case 53: case 54: case 55: case 59:
            case 61: case 65: case 68: case 70: case 72: case 74: case 77: case 78: case 80:
            case 86: case 87: case 88: case 91: case 94: case 97: case 99: case 101: case 102:
            case 103: case 116:
                return Route.Gameplay;
            case 115 when stage != Stage.Snapshot:
                return Route.Pose;
            case 117 when stage == Stage.Playing:
            case 120 when stage == Stage.Playing:
                return Route.Gameplay;
            case 123 when stage == Stage.Snapshot && Enabled(Option.Potions):
            case 124 when stage == Stage.Snapshot && Enabled(Option.Potions):
                return Route.InitialPotion;
            case 124 when Enabled(Option.Potions):
            case 125 when stage != Stage.Snapshot && Enabled(Option.Potions):
                return Route.Potion;
            case 140 when Views:
            case 141 when Views:
                return Route.View;
            case 129 when Enabled(Option.SkillPoints):
                return Route.SkillPoints;
            case 127 when Enabled(Option.Combat):
            case 131 when Enabled(Option.Effects):
                return Route.Monster;
            default:
                throw new InvalidDataException($"Unexpected packet {id} during {stage}.");
        }
    }
}

internal sealed class SelectionBudget
{
    internal readonly EntryCapabilities Capabilities;
    private readonly int entryCost;
    private int remaining = 32;
    internal readonly CharacterCatalog Catalog;
    internal SelectionBudget(EntryCapabilities capabilities, CharacterCatalog catalog = null)
    {
        Catalog = catalog;
        Capabilities = capabilities;
        entryCost = capabilities.EntryFrames().Length; // All opt-ins plus 110. Probe 114 is gameplay.
    }

    internal bool CanSelect => remaining >= 1 + entryCost;
    internal bool CanCreate => remaining >= 2 + 1 + entryCost;

    // Called only by the single selection workflow, immediately before each write.
    internal void Spend(ushort packet)
    {
        bool allowed = packet switch
        {
            106 => remaining >= 2 + entryCost, // initial or mandatory refresh
            108 => CanSelect,
            112 => CanCreate,
            _ => false
        };
        if (!allowed) throw new LoginRejectedException("Character request limit reached. Please sign in again.");
        remaining--;
    }
}

// One reader and one write queue for the lifetime of a gameplay connection.
internal sealed class GameplayChannel : IDisposable
{
    private readonly Stream stream;
    private readonly IDisposable owner;
    private readonly SemaphoreSlim writer = new SemaphoreSlim(1, 1);
    private int closed;
    internal PotionSession Potions { get; private set; }
    internal SkillPointSession Points { get; private set; }
    private int entryStarted;
    private readonly object lifecycle = new object();
    internal EntryCapabilities Capabilities { get; private set; }
    internal bool MonsterSync => Capabilities.Monsters;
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

    // The first read is already pending while the Enter World button is visible.
    internal Task<List<ClientPacket>> EnterAsync(Task<ClientPacket> first, CancellationToken token,
        bool syncPotions, bool syncMonsters = false) =>
        EnterAsync(first, token, new EntryCapabilities(syncPotions, syncMonsters));

    internal async Task<List<ClientPacket>> EnterAsync(Task<ClientPacket> first, CancellationToken token,
        EntryCapabilities requested)
    {
        if (Interlocked.Exchange(ref entryStarted, 1) != 0)
            throw new InvalidOperationException("Entry already started.");
        using var cancellation = token.Register(Dispose);
        try
        {
            token.ThrowIfCancellationRequested();
            await WriteAsync(token, requested.EntryFrames()).ConfigureAwait(false);
            var staged = requested.Potions ? new PotionSession() : null;
            var points = requested.SkillPoints ? new SkillPointSession() : null;
            var training = requested.Training ? new TrainingSession() : null;
            var status = requested.Presentation ? new CombatWire() : null;
            var owners = new HashSet<int>();
            int session=0;
            var initial = new List<ClientPacket>();
            int buffered = 0;
            var stage = EntryCapabilities.Stage.Snapshot;
            var read = first;
            while (true)
            {
                var frame = await read.ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (!Open) throw new IOException("Entry channel closed.");
                buffered += frame.Data.Length + 64;
                if (buffered > 64 * 1024 * 1024)
                    throw new InvalidDataException("World snapshot exceeds the client buffer.");

                if (frame.Type == 111 && stage == EntryCapabilities.Stage.Snapshot)
                {
                    if (frame.Data.Length != 2 || frame.Data[0] != 1 || frame.Data[1] > 1)
                        throw new InvalidDataException("Invalid world entry response.");
                    if (frame.Data[1] == 1)
                        throw new LoginRejectedException("GameServer rejected world entry. Sign in again.");
                    if (staged != null && !staged.Ready) throw new InvalidDataException("Missing initial potion state.");
                    if (points != null && !points.Ready) throw new InvalidDataException("Missing initial SP state.");
                    if (status!=null && (status.Partial || !owners.Contains(session)))
                        throw new InvalidDataException("Incomplete initial combat state.");
                    if (training!=null && !training.Ready) throw new InvalidDataException("Incomplete skill ownership.");
                    await WriteAsync(token, new byte[] { 3, 0, 114, 0, (byte)'1' }).ConfigureAwait(false);
                    stage = EntryCapabilities.Stage.AwaitingBaseline;
                }
                else
                {
                    var route = requested.Classify(frame.Type, stage);
                    if(frame.Type==158) ProjectileFrame.Parse(frame);
                    if(route==EntryCapabilities.Route.Engineering) EngineeringFrame.Decode(frame);
                    if(route==EntryCapabilities.Route.Unit) OwnedFrame.Decode(frame);
                    if(status!=null && stage==EntryCapabilities.Stage.Snapshot)
                    {
                        if(frame.Type==7) int.TryParse(System.Text.Encoding.UTF8.GetString(frame.Data).Split('|')[0],out session);
                        if(frame.Type==148 && status.Page(frame) is CombatWire.State state && state.Actor.Kind=="P")
                            owners.Add(state.Actor.Id);
                        if(frame.Type==147) CombatWire.Event(frame);
                    }
                    if (training!=null && stage==EntryCapabilities.Stage.Snapshot && frame.Type is 40 or 36 or 143)
                        training.ReadOwnership(frame,false);
                    if (route == EntryCapabilities.Route.SkillPoints)
                        points.Apply(frame);
                    else if (route == EntryCapabilities.Route.InitialPotion)
                        staged.Apply(frame);
                    else
                    {
                        if (frame.Type == 24 && staged != null && !staged.Ready)
                            throw new InvalidDataException("Inventory before potion initialization.");
                        // Preserve arrival order, including early 127/131. Only install on the Unity thread.
                        initial.Add(frame);
                        if (route == EntryCapabilities.Route.Pose)
                        {
                            if (PlayerPose.Decode(frame.Data).Kind != PoseKind.Baseline)
                                throw new InvalidDataException("Expected initial owner pose.");
                            lock (lifecycle)
                            {
                                token.ThrowIfCancellationRequested();
                                if (!Open) throw new IOException("Entry channel closed.");
                                Potions = staged;
                                Points = points;
                                Capabilities = requested;
                            }
                            return initial;
                        }
                    }
                }
                read = Reader.ReadPacketAsync();
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal static void ValidateGameplay(ClientPacket packet, bool poseEnabled, bool potions = false, bool monsters = false) =>
        new EntryCapabilities(potions, monsters).Classify(packet.Type,
            poseEnabled ? EntryCapabilities.Stage.Playing : EntryCapabilities.Stage.Snapshot);

    public void Dispose()
    {
        lock (lifecycle)
        {
            if (Interlocked.Exchange(ref closed, 1) != 0) return;
            Potions = null;
            Points = null;
            Capabilities = default;
        }
        owner.Dispose();
    }
}
