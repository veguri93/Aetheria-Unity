using UnityEngine;
using System.Net.Sockets;
using System.Text;
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.SceneManagement;

public class GameServerConnection : MonoBehaviour
{
    public static GameServerConnection Instance { get; private set; }

    private TcpClient connecting;
    private GameplayChannel channel;
    private bool secure;
    private OwnerPoseState ownerPose;
    internal CharacterViews Views { get; private set; }
    internal TrainingSession Training { get; private set; }
    internal CombatSession Combat { get; private set; }
    internal OwnedRegistry Units { get; private set; }
    internal AdminSession Administration {get;private set;}
    private AdminPanel adminPanel;
    private int adminOwnerId;
    private void LateUpdate()
    {
        Combat?.Tick();
        Administration?.Tick(Time.realtimeSinceStartupAsDouble);
    }

    private void OpenAdministration(string command=null)
    {
        if(!secure) { AdminText("Administration requires secure world entry.");return; }
        if(Administration==null)
        {
            var owner=channel;
            var session=new AdminSession((seq,line)=>SendAdministration(owner,seq,line),AdminText);
            string directory=Application.persistentDataPath;
#if UNITY_EDITOR
            if(AdminChecks.Running)directory=AdminChecks.RecoveryDirectory;
#endif
            session.BindRecovery(directory,adminOwnerId);
            Administration=session;
            adminPanel=gameObject.AddComponent<AdminPanel>();
            adminPanel.Bind(session);
        }
        if(command==null)Administration.Toggle();
        else Administration.Chat(command);
    }
    private static void AdminText(string text)=>ChatManager.Instance?.AddCombatMessage(GameMessageType.System,text,61);
    private async void SendAdministration(GameplayChannel owner,long seq,string payload)
    {
        try
        {
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(8));
            await owner.WriteAsync(timeout.Token,BuildPacket(155,payload));
        }
        catch(Exception){ if(channel==owner)Administration?.Fail(seq); }
    }
    private void OnGUI() => Combat?.Cues.Draw();
    private PublicMetadata legacyMetadata;
    internal bool PolicyRequired {get;private set;}
    internal PublicMetadata ItemCatalog => Views != null ? Views.Metadata : legacyMetadata;
    private void ReleaseViews()
    {
        if(ChatManager.Instance)ChatManager.Instance.ClearIncidents();
        adminOwnerId=0;
        Administration?.Dispose();
        Administration=null;
        if(adminPanel){adminPanel.Shutdown();Destroy(adminPanel);adminPanel=null;}
        if (GroundItemManager.Instance) GroundItemManager.Instance.ClearSession();
        else WorldPointer.Reset();
        if (Training!=null && NpcHtmlWindow.Instance) NpcHtmlWindow.Instance.Hide();
        if (Combat!=null && RespawnWindow.Instance) RespawnWindow.Instance.ResetCombatOffers();
        Units?.Clear();
        Units=null;
        Combat?.Clear();
        Combat=null;
        Training=null;
        var old = Views;
        Views = null;
        legacyMetadata = null;
        PolicyRequired=false;
        old?.Clear();
    }
    private bool ready;
    private readonly List<Behaviour> gatedControls = new List<Behaviour>();
    public bool IsConnected => ready && channel != null && channel.Open;
    internal static PotionSession Potions => Instance != null && Instance.channel?.Open == true
        ? Instance.channel.Potions : null;

    private Task WriteAsync(byte[] frame) => channel.WriteAsync(CancellationToken.None, frame);
    public async void SendNpcDialogueAction(int npcId, string token, string action)
    {
        try
        {
            if (!IsConnected) return;
            string encoded = System.Convert.ToBase64String(Encoding.UTF8.GetBytes(action));
            await WriteAsync(BuildPacket(49, npcId + "|" + token + "|" + encoded));
        }
        catch (System.Exception ex) { Debug.LogWarning("NPC action failed: " + ex.Message); }
    }

    private void Awake()
    {
        Instance = this;

    }

    private async void Start()
    {
        if (LoginManager.Instance != null && !LoginManager.Instance.UseLegacyGameServerLogin)
        {
            GateControls();
            return;
        }

        var tcp = new TcpClient();
        connecting = tcp;
        try
        {
            await tcp.ConnectAsync("127.0.0.1", 7777);
            if (connecting != tcp) return;
            connecting = null;
            var legacy = new GameplayChannel(tcp.GetStream(), tcp);
            channel = legacy;
            ready = true;
            ReceiveGameplay(legacy, true);
        }
        catch (Exception ex)
        {
            if (connecting != tcp) return;
            connecting = null;
            tcp.Dispose();
            Debug.LogWarning("Legacy GameServer connection failed: " + ex.Message);
        }
    }

    private void GateControls()
    {
        var player = LocalPlayer.Instance;
        if (player == null) return;
        Gate(player.GetComponent<PlayerInputController>());
        Gate(player.GetComponent<PlayerInteraction>());
        Gate(FindAnyObjectByType<CameraController>());
    }

    private void Gate(Behaviour component)
    {
        if (component == null || !component.enabled) return;
        gatedControls.Add(component);
        component.enabled = false;
    }

    internal void InstallSecure(GameplayChannel admitted, List<ClientPacket> initial, CharacterSummary selected, PublicMetadata metadata = null, bool metadataRequested=false)
    {
        if (!isActiveAndEnabled || channel != null || connecting != null || !admitted.Open)
            throw new InvalidOperationException("Gameplay connection is unavailable.");
        if (LocalPlayer.Instance == null || initial.Count(p => p.Type == 7) != 1)
            throw new InvalidDataException("Missing or ambiguous local player spawn.");

        ownerPose = new OwnerPoseState();
        secure = true;
        channel = admitted;
        adminOwnerId=selected.Id;
        Training = admitted.Capabilities.Training ? new TrainingSession() : null;
        PolicyRequired=metadata?.HasPolicies==true || metadataRequested;
        legacyMetadata = admitted.Capabilities.Views ? null : metadata;
        try
        {
            PlayerProgressUI.Instance?.ResetProgress();
            int sessionId=int.Parse(Encoding.UTF8.GetString(initial.Single(p=>p.Type==7).Data).Split('|')[0],
                System.Globalization.CultureInfo.InvariantCulture);
            if(admitted.Capabilities.Presentation) Combat=new CombatSession(sessionId);
            if(admitted.Capabilities.Units) Units=new OwnedRegistry(sessionId,admitted.Capabilities.Engineering);
            if (admitted.Capabilities.Views)
            {
                var spawn = initial.Single(p => p.Type == 7);
                int id = int.Parse(Encoding.UTF8.GetString(spawn.Data).Split('|')[0], System.Globalization.CultureInfo.InvariantCulture);
                Views = new CharacterViews(id, metadata);
                // Resolve the shell before the first equipment snapshot, even if 7 arrives later.
                var owner = initial.FirstOrDefault(p => p.Type == 140 && Encoding.UTF8.GetString(p.Data).StartsWith("1|owner|", StringComparison.Ordinal));
                if (owner == null) throw new InvalidDataException("Missing owner identity.");
                Views.Receive(owner);
            }
            else BodyRegistry.Apply(LocalPlayer.Instance.gameObject,
                metadata?.Active?.Body(selected.Race, selected.Gender), selected.Name);
            foreach (var packet in initial)
            {
                if (channel != admitted || !admitted.Open) throw new IOException("Entry session ended.");
                DispatchGameplay(packet);
                if (packet.Type == 7 && (LocalPlayer.Instance.PlayerId <= 0 || LocalPlayer.Instance.Name != selected.Name))
                    throw new InvalidDataException("Could not initialize the selected player.");
            }
            if (channel != admitted || !admitted.Open) throw new IOException("Entry session ended.");
            ready = true;
            PlayerProgressUI.Instance?.SetPoints(admitted.Points);
            foreach (var component in gatedControls)
                if (component != null) component.enabled = true;
            gatedControls.Clear();
        }
        catch
        {
            EndConnection(admitted, "Could not initialize the selected player. Sign in again.");
            throw;
        }
    }

    internal async void ReceiveGameplay(GameplayChannel active, bool consumeWelcome = false)
    {
        try
        {
            if (consumeWelcome) await active.Reader.ReadPacketAsync();
            while (channel == active)
            {
                var packet = await active.Reader.ReadPacketAsync();
                if (channel != active || !active.Open) return;
                DispatchGameplay(packet);
            }
        }
        catch (Exception ex)
        {
            if (channel == active) Debug.LogWarning("GameServer session ended: " + ex.Message);
        }
        finally
        {
            if (channel == active) EndConnection(active, "GameServer disconnected. Sign in again.");
        }
    }

    private void EndConnection(GameplayChannel active, string message)
    {
        if (active == null || channel != active) return;
        channel = null;
        ready = false;
        ownerPose = null;
        ReleaseViews();
        active.Dispose();
        WarehouseWindow.Disconnect();
        NpcHtmlWindow.Instance?.Hide();
        MerchantPurchaseState.Disconnected();
        TradeWindowUI.Instance?.Disconnected();
        NotifyAttackConnectionLost();
        if (secure && isActiveAndEnabled && Application.isPlaying)
        {
            // Scene-owned actors, snapshots and movement flags must start fresh on the next login.
            GateControls();
            ClearGameplayCaches();
            LoginManager.SetDisconnectMessage(message);
            SceneManager.LoadSceneAsync(gameObject.scene.buildIndex);
        }
    }

    private static void ClearGameplayCaches()
    {
        if (RespawnWindow.Instance) RespawnWindow.Instance.Hide();
        if (ChatManager.Instance) ChatManager.Instance.ClearImpacts();
        if (PlayerProgressUI.Instance) PlayerProgressUI.Instance.ResetProgress();
        ClientInventory.Clear();
        ClientSkillBook.Clear();
        SkillReuseTracker.Clear();
        SkillToggleTracker.Clear();
        FindAnyObjectByType<SkillShortcutBarUI>(FindObjectsInactive.Include)?.ClearAllShortcuts();
        FindAnyObjectByType<BuffBarUI>(FindObjectsInactive.Include)?.ClearEffects();
        FindAnyObjectByType<InventoryUI>()?.Refresh();
        // During scene teardown the static instance can outlive its Unity objects.
        if (EquipmentUI.Instance && EquipmentUI.Instance.isActiveAndEnabled)
            EquipmentUI.Instance.RefreshFromInventory();
    }

    private void OnDisable()
    {
        if (Instance == this) WarehouseWindow.Disconnect();
        var active = channel;
        channel = null;
        ready = false;
        ownerPose = null;
        ReleaseViews();
        active?.Dispose();
        connecting?.Dispose();
        connecting = null;
        if (secure) ClearGameplayCaches();
    }

    private void DispatchGameplay(ClientPacket packet)
    {
        // Buffered events have already passed their wire-stage checks. During
        // installation only the initial spawn is exclusive to the snapshot.
        var active = channel;
        if (active == null || !active.Open) return;
        if(secure && ready && packet.Type==156)
        {
            Administration?.Receive(packet.Data);
            return;
        }
        var stage = !ready && packet.Type == 7 ? EntryCapabilities.Stage.Snapshot : EntryCapabilities.Stage.Playing;
        var route = secure ? active.Capabilities.Classify(packet.Type, stage)
            : packet.Type >= 115 ? new EntryCapabilities(active.Potions != null, active.MonsterSync).Classify(packet.Type, stage)
            : EntryCapabilities.Route.Gameplay;
        if(route==EntryCapabilities.Route.Engineering)
        {
            Units.Apply(EngineeringFrame.Decode(packet));
            return;
        }
        if(route==EntryCapabilities.Route.Unit)
        {
            Units.Receive(packet);
            return;
        }
        if(route==EntryCapabilities.Route.Presentation)
        {
            Combat.Receive(packet);
            return;
        }
        if(Combat!=null && packet.Type is 52 or 53 or 54 or 55 or 127) return;
        if (Training!=null && (route==EntryCapabilities.Route.Training || packet.Type is 36 or 40))
        {
            long previous=Training.Revision;
            Training.Receive(packet);
            if(previous>0 && Training.Revision!=previous && adminPanel)adminPanel.OwnerChanged();
            return;
        }
        if (route == EntryCapabilities.Route.View)
        {
            if (Views == null) throw new InvalidDataException("Missing character view session.");
            var previousClass=Views.Owner?.ClassId;
            Views.Receive(packet);
            if(previousClass.HasValue && previousClass!=Views.Owner?.ClassId)
            {
                if(NpcHtmlWindow.Instance)NpcHtmlWindow.Instance.InvalidateTrainer();
                if(adminPanel)adminPanel.OwnerChanged();
            }
            return;
        }
        if (route == EntryCapabilities.Route.SkillPoints)
        {
            var points = active.Points ?? throw new InvalidDataException("Missing SP session.");
            points.Apply(packet);
            if (channel == active && active.Open) PlayerProgressUI.Instance?.SetPoints(points);
            if (Training!=null) NpcHtmlWindow.Instance?.UpdateTrainingBalance(points.Balance);
            return;
        }
        if (route == EntryCapabilities.Route.Monster)
        {
            if (active.MonsterSync) MonsterFeedbackPacketHandler.Handle(packet, active);
            return;
        }
        // Pick a single presentation source per session, irrespective of frame order.
        // Never correlate by damage, actor pair or time. Identical ticks are distinct.
        if (active.MonsterSync || Combat!=null)
        {
            switch (packet.Type)
            {
                case 12: MonsterDamagePacketHandler.Handle(packet, showDamage: false); return;
                case 16: PlayerDamagePacketHandler.Handle(packet, animateStrike: false); return;
                case 25: SystemMessagePacketHandler.Handle(packet, combatFeedback: true); return;
            }
        }
        if (route == EntryCapabilities.Route.Potion)
        {
            var potions = active.Potions;
            if (potions == null || packet.Type < 124)
                throw new InvalidDataException("Unexpected potion packet.");
            potions.Apply(packet);
            if (packet.Type == 125 && channel == active && active.Open) PotionActivationBar.Show(this, potions);
            return;
        }
        if (packet.Type == 51 || packet.Type == 19 || packet.Type == 18)
            WarehouseWindow.LeaveInteraction();
        if (secure && route == EntryCapabilities.Route.Pose)
        {
            var pose = PlayerPose.Decode(packet.Data);
            var local = LocalPlayer.Instance;
            if (pose.SessionId == local.PlayerId)
            {
                if (ownerPose.Accept(pose))
                {
                    if(pose.Kind is PoseKind.Teleport or PoseKind.Respawn)
                        CombatSession.Current?.Cues.Visuals.Forget(("P",pose.SessionId));
                    local.SetSpawnPosition(new Vector3(pose.X, pose.Y, pose.Z), pose.Yaw);
                }
            }
            else if (pose.Kind == PoseKind.Teleport || pose.Kind == PoseKind.Respawn)
                PlayerManager.Instance?.RelocatePlayer(pose);
            else
                throw new InvalidDataException("Owner pose has the wrong session ID.");
            return;
        }

        if (secure && (packet.Type == 51 || packet.Type == 19))
            ownerPose.BeginRelocation(packet.Type);
        ClientPacketHandler.Handle(packet);
    }

    public bool SendPlayerMove(Vector3 position, float yaw)
    {
        if (CombatSession.Blocked(3) || !IsConnected || (secure && !ownerPose.CanPublish)) return false;
        if (!float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z) || !float.IsFinite(yaw))
            return false;
        string data = PlayerPose.Movement(secure ? ownerPose.Revision : null, position.x, position.y, position.z, yaw);
        return channel.TryWriteMovement(BuildPacket((ushort)(secure ? 114 : 6), data));
    }
    public async void SendChatMessage(
        ChatType type,
        string message)
    {
        try
        {
            if (!IsConnected)
                return;

            if (string.IsNullOrWhiteSpace(message))
                return;

            if(message.Trim().Equals("//admin",StringComparison.OrdinalIgnoreCase))
            {
                OpenAdministration();
                return;
            }
            string text=message.Trim();
            if(text.StartsWith("//",StringComparison.Ordinal))
            {
                string command=text.Substring(2).Trim();
                string key=command.Split(' ')[0].ToLowerInvariant();
                if(key=="help"){OpenAdministration();return;}
                if(!AdminSession.Contract.ContainsKey(key) && key!="remove")
                {AdminText("Unknown administration command.");return;}
                if(key=="status" || AdminSession.Durable(key))
                {OpenAdministration(command);return;}
                if(Administration!=null && Administration.Chat(command))return;
            }
            string data =
                type.ToString() + "|Local|" + message.Trim();

            byte[] packet = BuildPacket(
                8,
                data);

            await WriteAsync(packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send chat message: {ex.Message}");
        }
    }

    public async void SendLogin(
    string username,
    string password)
    {
        try
        {
            if (secure || !IsConnected)
            {
                Debug.LogWarning(
                    "Cannot login: not connected to GameServer.");

                return;
            }

            string data =
                username.Trim() + "|" + password;

            byte[] packet = BuildPacket(
                9,
                data);

            await WriteAsync(packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send login: {ex.Message}");
        }
    }

    public async void SendHello()
    {
        try
        {
            if (secure || !IsConnected)
                return;

            byte[] packet = BuildPacket(
                2,
                "HELLO");

            await WriteAsync(packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send hello: {ex.Message}");
        }
    }

    public async void SendAttackRequest(int monsterId, long requestId)
    {
        var active = channel;
        try
        {
            if (!IsConnected || CombatSession.Blocked(4|256))
            {
                NotifyAttackConnectionLost();
                return;
            }

            byte[] packet =
                BuildPacket(11, $"{requestId}|{monsterId}");

            await WriteAsync(packet);
        }
        catch (System.Exception ex)
        {
            if (active != channel || this == null) return;
            Debug.LogError(
                $"Failed to send attack request: {ex.Message}");

            NotifyAttackConnectionLost();
        }
    }

    public async void SendAttackCancel(long requestId)
    {
        try
        {
            if (!IsConnected) return;
            await WriteAsync(BuildPacket(89, requestId.ToString()));
        }
        catch (System.Exception ex)
        {
            Debug.LogError($"Failed to cancel attack: {ex.Message}");
            // A failed write closes its own channel and wakes the receive loop.
        }
    }


    private void NotifyAttackConnectionLost()
    {
        LocalPlayer player = LocalPlayer.Instance;

        // Unity objects may already be destroyed
        // when exiting Play Mode.
        if (player == null)
            return;

        PlayerCombat combat =
            player.GetComponent<PlayerCombat>();

        if (combat == null)
            return;

        combat.OnAttackConnectionLost();
    }



    internal bool CanAnswerOffer(GameplayChannel owner) =>
        IsConnected && secure && channel == owner && owner.MonsterSync &&
        LocalPlayer.Instance && LocalPlayer.Instance.GetComponent<PlayerHealth>().IsDead;

    internal async void SendResurrectionAnswer(GameplayChannel owner, string token, bool accept)
    {
        if (!CanAnswerOffer(owner)) return;
        try
        {
            await owner.WriteAsync(CancellationToken.None,
                BuildPacket(132, "1|" + token + (accept ? "|1" : "|0")));
        }
        catch (Exception)
        {
            if (channel == owner) EndConnection(owner, "Resurrection reply failed. Sign in again.");
        }
    }

    public async void SendRespawnRequest(
    string destination)
    {
        try
        {
            if (!IsConnected)
                return;

            if (string.IsNullOrWhiteSpace(destination))
                return;

            if (RespawnWindow.Instance) RespawnWindow.Instance.CloseOffer();
            byte[] packet =
                BuildPacket(
                    17,
                    destination);

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send respawn request: {ex.Message}");
        }
    }
    public async void SendItemActionRequest(
        int objectId,
        EquipmentSlot targetSlot = EquipmentSlot.None)
    {
        var active = channel;
        try
        {
            if (!IsConnected)
                return;

            // All inventory, shortcut and equipment drag paths converge here.
            if (!ClientInventory.TryGetItem(objectId, out var current) || current.Quantity <= 0 || current.IsQuestItem ||
                !(targetSlot==EquipmentSlot.None ? ItemPolicy.Actionable(current.ItemId) : ItemPolicy.Allowed(current.ItemId,ItemRight.Equip))) return;
            var inventory = FindAnyObjectByType<InventoryUI>(FindObjectsInactive.Include);
            if (!inventory || !inventory.ItemVisuals || !inventory.ItemVisuals.TryGet(current.ItemId, out _)) return;

            string data;

            if (targetSlot == EquipmentSlot.None)
            {
                if (CombatSession.Blocked(64) && PotionSlotFeedback.IsPotion(current.ItemId)) return;
                // Inventory and shortcuts submit the same instance ID. Reserve before yielding.
                if (active.Potions != null && (active.Potions.Uncertain ||
                    (ClientInventory.TryGetItem(objectId, out var item) &&
                     !active.Potions.Reserve(objectId, item.ItemId)))) return;
                data =
                    objectId.ToString();
            }
            else
            {
                // Dragged directly onto an equipment slot.
                data =
                    string.Join(
                        "|",
                        objectId,
                        targetSlot);
            }

            byte[] packet =
                BuildPacket(
                    21,
                    data);

            await WriteAsync(
                    packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send item action request: {ex.Message}");
            return;
        }

    }
    public async void SendUnequipItemRequest(
    int objectId)
    {
        if(!ClientInventory.TryGetItem(objectId,out var gear) || !ItemPolicy.Allowed(gear.ItemId,ItemRight.Equip)) return;
        try
        {
            if (!IsConnected)
            {
                return;
            }

            string data =
                objectId.ToString();

            byte[] packet =
                BuildPacket(
                    22,
                    data);

            await WriteAsync(packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send unequip item request: {ex.Message}");
        }
    }

    public async void SendDropItemRequest(
    int objectId,
    int quantity,
    Vector3? position = null)
    {
        if(!ClientInventory.TryGetItem(objectId,out var drop) || !InventoryUI.CanDrop(drop) || quantity<1 || quantity>drop.Quantity) return;
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (objectId <= 0 ||
                quantity <= 0)
            {
                return;
            }

            string data =
                string.Join(
                    "|",
                    objectId,
                    quantity);

            if (position.HasValue)
            {
                var point = position.Value;
                if (!float.IsFinite(point.x) || !float.IsFinite(point.y) || !float.IsFinite(point.z)) return;
                data += "|" + point.x.ToString("R", System.Globalization.CultureInfo.InvariantCulture) +
                    "|" + point.y.ToString("R", System.Globalization.CultureInfo.InvariantCulture) +
                    "|" + point.z.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            }

            byte[] packet =
                BuildPacket(
                    27,
                    data);

            await WriteAsync(packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send drop item request: {ex.Message}");
        }
    }
    public async void SendPickupItemRequest(
    int objectId)
    {
        if(!GroundItemManager.Instance || !GroundItemManager.Instance.CanPickup(objectId)) return;
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (objectId <= 0)
                return;

            string data =
                objectId.ToString();



            byte[] packet =
                BuildPacket(
                    30,
                    data);

            await WriteAsync(packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send pickup item request: {ex.Message}");
        }
    }

    internal async void SendUnitOrder(OwnedRegistry registry,string data)
    {
        var active=channel;
        if(!IsConnected || active==null || !active.Capabilities.Units || registry!=Units ||
            Encoding.UTF8.GetByteCount(data)>(active.Capabilities.Engineering?128:96)) return;
        try { await active.WriteAsync(CancellationToken.None,BuildPacket((ushort)(active.Capabilities.Engineering?151:135),data)); }
        catch(Exception) { EndConnection(active,"Unit command could not be sent."); }
    }
    public async void SendSkillUseRequest(
    int skillId,
    string targetEntityType,
    int targetObjectId,
    bool forceUse)
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (skillId <= 0 ||
                string.IsNullOrWhiteSpace(
                    targetEntityType))
            {
                return;
            }

            bool isSelf =
                targetEntityType.Equals(
                    "Self",
                    System.StringComparison.OrdinalIgnoreCase);

            var actor = LocalPlayer.Instance ? LocalPlayer.Instance.GetComponent<PlayerInteraction>() : null;
            if (!actor || !actor.CanRequestSkill(skillId, out var skill) ||
                skill.SelfAnchor != isSelf || !CombatSession.Allowed(skill,targetEntityType,targetObjectId)) return;
            if(targetEntityType=="3")
            {
                if(TargetManager.Instance?.CurrentTarget is not OwnedActor unit || !unit ||
                    unit.ObjectId!=targetObjectId || !skill.Supports(unit)) return;
            }
            else if(!isSelf && targetEntityType is not ("Player" or "Monster")) return;
            if(skill.Deployment && isSelf) targetEntityType="2";

            if (isSelf)
            {
                if (targetObjectId != 0)
                    return;
            }
            else
            {
                if (targetObjectId <= 0)
                    return;
            }

            string data =
                string.Join(
                    "|",
                    skillId,
                    targetEntityType,
                    targetObjectId,
                    forceUse);


            byte[] packet =
                BuildPacket(
                    33,
                    data);

            await WriteAsync(
                    packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send skill use request: " +
                $"{ex.Message}");
        }
    }
    public async void SendShortcutUpdateRequest(
    int page,
    int slot,
    ShortcutType shortcutType,
    int referenceId)
    {
        if(shortcutType==ShortcutType.Item && !ItemPolicy.Actionable(referenceId)) return;
        try
        {
            if (!IsConnected)
            {
                return;
            }

            string data =
                string.Join(
                    "|",
                    page,
                    slot,
                    (int)shortcutType,
                    referenceId);


            byte[] packet =
                BuildPacket(
                    35,
                    data);

            await WriteAsync(
                    packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send shortcut update: " +
                $"{ex.Message}");
        }
    }

    public async void SendMultiSellBuyRequest(
    int npcObjectId,
    int multiSellId,
    int entryId,
    int quantity)
    {
        var active = channel;
        var shop=MultiSellWindow.Instance;
        if(!shop || shop.NpcObjectId!=npcObjectId || shop.MultiSellId!=multiSellId ||
            shop.SelectedOffer?.EntryId!=entryId || !ItemPolicy.CanExchange(shop.SelectedOffer)) return;
        if (!MerchantPurchaseState.Begin(out long requestId)) return;
        try
        {
            if (!IsConnected)
            {
                MerchantPurchaseState.Complete(requestId, false);
                return;
            }

            if (npcObjectId <= 0 ||
                multiSellId <= 0 ||
                entryId <= 0 ||
                quantity <= 0)
            {
                MerchantPurchaseState.Complete(requestId, false);
                return;
            }

            string data =
                string.Join(
                    "|",
                    npcObjectId,
                    multiSellId,
                    entryId,
                    quantity,
                    requestId);

            byte[] packet =
                BuildPacket(
                    46,
                    data);

            await WriteAsync(
                    packet);
        }
        catch (System.Exception ex)
        {
            if (active != channel || this == null) return;
            MerchantPurchaseState.Complete(requestId, false);
            Debug.LogError(
                $"Failed to send multisell buy request: " +
                $"{ex.Message}");
        }
    }

    public async void SendMultiSellOpenRequest(
    int npcObjectId,
    int multiSellId)
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (npcObjectId <= 0 ||
                multiSellId <= 0)
            {
                return;
            }

            string data =
                string.Join(
                    "|",
                    npcObjectId,
                    multiSellId);

            byte[] packet =
                BuildPacket(
                    44,
                    data);

            await WriteAsync(
                    packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send multisell open request: " +
                $"{ex.Message}");
        }
    }
    public async void SendNpcInteractRequest(
    int objectId)
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (objectId <= 0)
                return;

            var window = NpcHtmlWindow.Instance;
            string requestId = window ? window.Begin(objectId) : null;
            if (string.IsNullOrEmpty(requestId)) { Debug.LogError("[NPC dialogue] Cannot send interaction: window unavailable or invalid."); return; }
            string data = objectId + "|" + requestId;
            NpcHtmlWindow.Trace("Sending packet 42 npc=" + objectId);

            byte[] packet =
                BuildPacket(
                    42,
                    data);

            await WriteAsync(
                    packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send NPC interact request: " +
                $"{ex.Message}");
        }
    }
    public async void SendTargetSelect(
       int objectId)
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (objectId < 0)
                return;

            byte[] packet =
                BuildPacket(
                    47,
                    objectId.ToString());

            await WriteAsync(packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send target selection: " +
                $"{ex.Message}");
        }
    }
    public async void SendTeleportRequest(
    int npcObjectId,
    int destinationId)
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (npcObjectId <= 0 ||
                destinationId <= 0)
            {
                return;
            }

            string data =
                string.Join(
                    "|",
                    npcObjectId,
                    destinationId);

            byte[] packet =
                BuildPacket(
                    50,
                    data);

            await WriteAsync(packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send teleport request: " +
                $"{ex.Message}");
        }
    }

    public async void SendClassChangeRequest(
    int npcObjectId,
    int classId)
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (npcObjectId <= 0 ||
                classId < 0)
            {
                return;
            }

            string data =
                string.Join(
                    "|",
                    npcObjectId,
                    classId);

            byte[] packet =
                BuildPacket(
                    56,
                    data);

            await WriteAsync(packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send class change request: " +
                $"{ex.Message}");
        }
    }

    public async void SendGuildCreateRequest(
    int npcObjectId,
    string guildName)
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (npcObjectId <= 0 ||
                string.IsNullOrWhiteSpace(
                    guildName))
            {
                return;
            }

            string data =
                string.Join(
                    "|",
                    npcObjectId,
                    guildName.Trim());

            byte[] packet =
                BuildPacket(
                    58,
                    data);

            await WriteAsync(packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send guild create request: " +
                $"{ex.Message}");
        }
    }
    public async void SendGuildInviteRequest(
        int targetPlayerId,
        string message)
    {

        try
        {
            if (!IsConnected)
                return;

            if (targetPlayerId <= 0)
                return;

            string payload =
                $"{targetPlayerId}|{message}";

            byte[] packet =
                BuildPacket(
                    60,
                    payload);

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send guild invite request: " +
                $"{ex.Message}");
        }
    }
    public async void SendGuildInviteRejectRequest()
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            byte[] packet =
                BuildPacket(
                    62,
                    string.Empty);

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send guild invite reject request: " +
                $"{ex.Message}");
        }
    }

    public async void SendGuildInviteAcceptRequest()
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            byte[] packet =
                BuildPacket(
                    63,
                    string.Empty);

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send guild invite accept request: " +
                $"{ex.Message}");
        }
    }
    public async void SendGuildWindowRequest()
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            byte[] packet =
                BuildPacket(
                    64,
                    string.Empty);

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send guild window request: " +
                $"{ex.Message}");
        }
    }
    public async void SendGuildMemberRoleChangeRequest(
    int targetCharacterId,
    int role)
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (targetCharacterId <= 0)
                return;

            string payload =
                $"{targetCharacterId}|{role}";

            byte[] packet =
                BuildPacket(
                    66,
                    payload);

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send guild member role change request: " +
                $"{ex.Message}");
        }
    }
    public async void SendGuildLeaveRequest()
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            byte[] packet =
                BuildPacket(
                    67,
                    string.Empty);

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send guild leave request: " +
                $"{ex.Message}");
        }
    }
    public async void SendGuildDismissRequest(
    int targetCharacterId)
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (targetCharacterId <= 0)
                return;

            byte[] packet =
                BuildPacket(
                    69,
                    targetCharacterId.ToString());

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send guild dismiss request: " +
                $"{ex.Message}");
        }
    }
    public async void SendGuildTitleChangeRequest(
    string title)
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            string payload =
                title.Trim();

            byte[] packet =
                BuildPacket(
                    71,
                    payload);

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send guild title change request: " +
                $"{ex.Message}");
        }
    }
    public async void SendPartyInviteRequest(
    int targetPlayerId,
    int lootMode)
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (targetPlayerId <= 0)
                return;

            string payload =
                string.Join(
                    "|",
                    targetPlayerId,
                    lootMode);

            byte[] packet =
                BuildPacket(
                    73,
                    payload);

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send party invite request: " +
                $"{ex.Message}");
        }
    }
    public async void SendPartyInviteAcceptRequest()
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            byte[] packet =
                BuildPacket(
                    75,
                    string.Empty);

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send party invite accept request: " +
                $"{ex.Message}");
        }
    }

    public async void SendPartyInviteRejectRequest()
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            byte[] packet =
                BuildPacket(
                    76,
                    string.Empty);

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send party invite reject request: " +
                $"{ex.Message}");
        }
    }

    public async void SendPartyInviteByNameRequest(
    string playerName,
    int lootMode)
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(
                    playerName))
            {
                return;
            }

            string payload =
                string.Join(
                    "|",
                    playerName.Trim(),
                    lootMode);

            byte[] packet =
                BuildPacket(
                    79,
                    payload);

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send party invite by name request: " +
                $"{ex.Message}");
        }
    }

    public async void SendQuestAbandonRequest(
    int questId)
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (questId <= 0)
                return;

            byte[] packet =
                BuildPacket(
                    81,
                    questId.ToString());

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send quest abandon request: " +
                $"{ex.Message}");
        }
    }

    public async void SendQuestNpcRequest(
    int npcObjectId,
    int questId)
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (npcObjectId <= 0 ||
                questId <= 0)
            {
                return;
            }

            string payload =
                string.Join(
                    "|",
                    npcObjectId,
                    questId);

            byte[] packet =
                BuildPacket(
                    82,
                    payload);

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send quest NPC request: " +
                $"{ex.Message}");
        }
    }

    public async void SendQuestAcceptRequest(
    int npcObjectId,
    int questId)
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (npcObjectId <= 0 ||
                questId <= 0)
            {
                return;
            }

            string payload =
                string.Join(
                    "|",
                    npcObjectId,
                    questId);

            byte[] packet =
                BuildPacket(
                    83,
                    payload);

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send quest accept request: " +
                $"{ex.Message}");
        }
    }

    public async void SendQuestContinueRequest(
    int npcObjectId,
    int questId)
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (npcObjectId <= 0 ||
                questId <= 0)
            {
                return;
            }

            string payload =
                string.Join(
                    "|",
                    npcObjectId,
                    questId);

            byte[] packet =
                BuildPacket(
                    84,
                    payload);

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send quest continue request: " +
                $"{ex.Message}");
        }
    }

    public async void SendQuestCompleteRequest(
    int npcObjectId,
    int questId)
    {
        try
        {
            if (!IsConnected)
            {
                return;
            }

            if (npcObjectId <= 0 ||
                questId <= 0)
            {
                return;
            }

            string payload =
                string.Join(
                    "|",
                    npcObjectId,
                    questId);

            byte[] packet =
                BuildPacket(
                    85,
                    payload);

            await WriteAsync(
                packet);
        }
        catch (System.Exception ex)
        {
            Debug.LogError(
                $"Failed to send quest complete request: " +
                $"{ex.Message}");
        }
    }

    internal async void SendWarehouse(ushort type, string payload)
    {
        if (!IsConnected || !WarehouseWindow.CanSend(type,payload) || (type != 118 && type != 119 && type != 121)) return;
        var active = channel;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var abort = timeout.Token.Register(active.Dispose);
        try
        {
            await active.WriteAsync(timeout.Token, BuildPacket(type, payload));
        }
        catch (Exception)
        {
            EndConnection(active, "Warehouse connection lost. Sign in again to verify your items.");
        }
    }

    public async void SendTradeInvitation(int targetId)
    {
        await SendTradeFramesAsync(BuildPacket(47, targetId.ToString()), BuildPacket(90, string.Empty));
    }

    public async void SendTradePacket(ushort type, string payload)
    {
        if (type != 92 && type != 93 && type != 95 && type != 96 && type != 98 && type != 100) return;
        if(type==95)
        {
            var fields=payload.Split('|');
            if(fields.Length!=3 || !int.TryParse(fields[1],out int id) || !ClientInventory.TryGetItem(id,out var item) ||
                item.IsEquipped || !ItemPolicy.Allowed(item.ItemId,ItemRight.Trade)) return;
        }
        await SendTradeFramesAsync(BuildPacket(type, payload));
    }

    private async System.Threading.Tasks.Task SendTradeFramesAsync(params byte[][] packets)
    {
        var active = channel;
        if (!IsConnected) return;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var abort = timeout.Token.Register(active.Dispose);
        try { await active.WriteAsync(timeout.Token, packets); }
        catch (Exception ex)
        {
            if (channel != active) return;
            Debug.LogWarning("Trade send failed: " + ex.Message);
            DisconnectForTradeFailure();
        }
    }

    public void DisconnectForTradeFailure()
    {
        EndConnection(channel, "Trade connection ended. Sign in again.");
    }

    private byte[] BuildPacket(ushort packetType, string data)
    {
        byte[] dataBytes = Encoding.UTF8.GetBytes(data);

        ushort length = checked((ushort)(2 + dataBytes.Length));

        byte[] packet = new byte[2 + length];

        System.BitConverter.GetBytes(length).CopyTo(packet, 0);
        System.BitConverter.GetBytes(packetType).CopyTo(packet, 2);

        dataBytes.CopyTo(packet, 4);

        return packet;
    }
}
