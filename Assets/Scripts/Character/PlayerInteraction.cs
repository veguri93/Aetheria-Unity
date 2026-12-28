using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerMovement))]
public class PlayerInteraction : MonoBehaviour
{
    private PlayerMovement _movement;
    private PlayerCombat _combat;

    private SkillShortcutBarUI _shortcutBar;
    [SerializeField]
    private SkillDatabase skillDatabase;

    internal SkillDatabase SkillVisuals => skillDatabase;
    private WorldItemDrop pendingPickup;

    private const float PickupRange = 2f;
    private Npc pendingNpcInteraction;

    private const float NpcInteractionRange = 2.2f;
    private void Awake()
    {
        _movement =
            GetComponent<PlayerMovement>();

        _combat =
            GetComponent<PlayerCombat>();

        _shortcutBar =
            FindAnyObjectByType<SkillShortcutBarUI>();
    }

    private void Update()
    {
        HandleShortcutHotkeys();

        HandlePendingNpcInteraction();

        if (pendingPickup == null)
            return;

        float distance =
            Vector3.Distance(
                transform.position,
                pendingPickup.transform.position);

        if (distance > PickupRange)
            return;

        TryPickup(pendingPickup);
    }

    private void HandleShortcutHotkeys()
    {
        if (Keyboard.current == null)
            return;

        if (Keyboard.current.f1Key.wasPressedThisFrame)
            ActivateShortcut(1);
        else if (Keyboard.current.f2Key.wasPressedThisFrame)
            ActivateShortcut(2);
        else if (Keyboard.current.f3Key.wasPressedThisFrame)
            ActivateShortcut(3);
        else if (Keyboard.current.f4Key.wasPressedThisFrame)
            ActivateShortcut(4);
        else if (Keyboard.current.f5Key.wasPressedThisFrame)
            ActivateShortcut(5);
        else if (Keyboard.current.f6Key.wasPressedThisFrame)
            ActivateShortcut(6);
        else if (Keyboard.current.f7Key.wasPressedThisFrame)
            ActivateShortcut(7);
        else if (Keyboard.current.f8Key.wasPressedThisFrame)
            ActivateShortcut(8);
        else if (Keyboard.current.f9Key.wasPressedThisFrame)
            ActivateShortcut(9);
        else if (Keyboard.current.f10Key.wasPressedThisFrame)
            ActivateShortcut(10);
        else if (Keyboard.current.f11Key.wasPressedThisFrame)
            ActivateShortcut(11);
        else if (Keyboard.current.f12Key.wasPressedThisFrame)
            ActivateShortcut(12);
    }

    public void ActivateShortcut(
        int slotNumber)
    {
        if (_shortcutBar == null)
            return;

        if (!_shortcutBar.TryGetShortcut(
                slotNumber,
                out ShortcutType shortcutType,
                out int referenceId))
        {
            return;
        }

        switch (shortcutType)
        {
            case ShortcutType.Skill:
                ActivateSkillShortcut(
                    slotNumber,
                    referenceId);
                break;

            case ShortcutType.Item:
                ActivateItemShortcut(
                    slotNumber,
                    referenceId);
                break;
        }
    }

    internal bool CanRequestSkill(int id, out SkillClientData skill)
    {
        skill = null;
        return TrainingSession.Current?.Ready!=false && skillDatabase && ClientSkillBook.HasSkill(id) &&
            skillDatabase.TryGetSkill(id, out skill) && skill.CanActivate && CombatSession.Allowed(skill);
    }

    private void ActivateSkillShortcut(
        int slotNumber,
        int skillId)
    {
        if (!CanRequestSkill(skillId, out var skill)) return;
        if(slotNumber>0 && TrainingSession.Current is TrainingSession training && !training.Allows(slotNumber,skillId)) return;

        switch (skill.TargetType)
        {
            case SkillClientTargetType.SELF:
            case SkillClientTargetType.AREA:
            case SkillClientTargetType.PARTY:
                {
                    GameServerConnection.Instance?
                        .SendSkillUseRequest(
                            skillId,
                            "Self",
                            0,
                            false);

                    break;
                }

            case SkillClientTargetType.ONE:
                {
                    if (TargetManager.Instance == null)
                        return;

                    ITargetable currentTarget =
                        TargetManager.Instance.CurrentTarget;

                    if (currentTarget == null)
                    {

                        return;
                    }

                    string targetEntityType;

                    if(currentTarget is OwnedActor unit)
                    {
                        if(!skill.Supports(unit)) return;
                        targetEntityType="3";
                    }
                    else if (currentTarget is Monster)
                    {
                        targetEntityType =
                            "Monster";
                    }
                    else if (currentTarget is RemotePlayer ||
                             currentTarget is LocalPlayer)
                    {
                        targetEntityType =
                            "Player";
                    }
                    else
                    {

                        return;
                    }

                    GameServerConnection.Instance?
                        .SendSkillUseRequest(
                            skillId,
                            targetEntityType,
                            currentTarget.ObjectId,
                            false);

                    break;
                }
        }
    }

    private void HandlePendingNpcInteraction()
    {
        if (pendingNpcInteraction == null)
            return;

        Npc npc = pendingNpcInteraction;

        // NPC disappeared or was disabled.
        if (!npc.gameObject.activeInHierarchy)
        {
            pendingNpcInteraction = null;
            return;
        }

        // Player selected a different target.
        if (TargetManager.Instance == null ||
            !ReferenceEquals(
                TargetManager.Instance.CurrentTarget,
                npc))
        {
            pendingNpcInteraction = null;
            return;
        }

        float distance = Vector3.Distance(
            transform.position,
            npc.transform.position);

        if (distance > NpcInteractionRange)
            return;

        // Close enough! Stop and talk.
        pendingNpcInteraction = null;

        _movement.Stop();

        GameServerConnection.Instance?
            .SendNpcInteractRequest(npc.ObjectId);
    }

    public void ActivateSkillFromWindow(
    int skillId)
    {
        ActivateSkillShortcut(
            0,
            skillId);
    }
    private void ActivateItemShortcut(
      int slotNumber,
      int itemId)
    {
        if (!ClientInventory.TryGetItemByItemId(
                itemId,
                out ClientItemInstance item))
        {
            Debug.LogWarning(
                $"[SHORTCUT] F{slotNumber} item failed: " +
                $"ItemId={itemId} is not in inventory.");

            return;
        }

        if(item.IsQuestItem || !ItemPolicy.Actionable(item.ItemId)) return;
        if (item.IsEquipped)
        {
            GameServerConnection.Instance?
                .SendUnequipItemRequest(
                    item.ObjectId);

            return;
        }

        GameServerConnection.Instance?
            .SendItemActionRequest(
                item.ObjectId);
    }

    public void OnGroundClicked(
        Vector3 position)
    {
        pendingNpcInteraction = null;
        pendingPickup = null;

        if (_combat.IsAttackLocked)
        {
            _combat.StopAttack(
                position);

            return;
        }

        _combat.StopAttack();

        _movement.MoveTo(
            position);
    }

    internal void OnOwnedClicked(OwnedActor unit)
    {
        if(!unit || !unit.Alive || unit.Registry!=OwnedRegistry.Current) return;
        pendingNpcInteraction=null;
        pendingPickup=null;
        _combat.StopAttack();
        TargetManager.Instance?.SetTarget(unit);
    }
    public void OnMonsterClicked(
        Monster monster)
    {
        pendingNpcInteraction = null;
        pendingPickup = null;

        if (TargetManager.Instance == null)
            return;

        if (!ReferenceEquals(
                TargetManager.Instance.CurrentTarget,
                monster))
        {
            TargetManager.Instance.SetTarget(
                monster);

            return;
        }

        _combat.StartAttack(
            monster);
    }

    public void OnWorldItemClicked(
        WorldItemDrop worldItem)
    {

        pendingNpcInteraction = null;
        if (worldItem == null)
            return;

        pendingPickup =
            worldItem;

        float distance =
            Vector3.Distance(
                transform.position,
                worldItem.transform.position);



        if (distance <= PickupRange)
        {
            TryPickup(
                worldItem);

            return;
        }


        _combat.StopAttack();

        _movement.MoveTo(
            worldItem.transform.position);
    }

    private void TryPickup(
        WorldItemDrop worldItem)
    {
        if (worldItem == null)
        {
            pendingPickup = null;
            return;
        }

        if (!GroundItemManager.Instance || !GroundItemManager.Instance.Contains(worldItem))
        {
            pendingPickup = null;
            return;
        }
        int objectId =
            worldItem.ObjectId;

        pendingPickup = null;

        _movement.Stop();



        GameServerConnection.Instance?
            .SendPickupItemRequest(
                objectId);
    }
    public void OnNpcClicked(Npc npc)
    {
        if (npc == null)
            return;

        pendingPickup = null;
        pendingNpcInteraction = null;

        _combat.StopAttack();

        if (TargetManager.Instance == null)
            return;

        // First click selects the NPC.
        if (!ReferenceEquals(
                TargetManager.Instance.CurrentTarget,
                npc))
        {
            TargetManager.Instance.SetTarget(npc);
            return;
        }

        float distance = Vector3.Distance(
            transform.position,
            npc.transform.position);

        // Already close enough: talk immediately.
        if (distance <= NpcInteractionRange)
        {
            _movement.Stop();

            GameServerConnection.Instance?
                .SendNpcInteractRequest(npc.ObjectId);

            return;
        }

        // Too far away: approach NPC automatically.
        pendingNpcInteraction = npc;

        _movement.MoveTo(npc.transform.position);
    }

    public void OnRemotePlayerClicked(
    RemotePlayer remotePlayer)
    {
        pendingNpcInteraction = null;
        if (remotePlayer == null)
            return;

        pendingPickup = null;

        _combat.StopAttack();

        if (TargetManager.Instance == null)
            return;

        if (!ReferenceEquals(
                TargetManager.Instance.CurrentTarget,
                remotePlayer))
        {
            TargetManager.Instance.SetTarget(
                remotePlayer);

            return;
        }
    }
}
