using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class PlayerInputController : MonoBehaviour
{
    private Player _player;
    private PlayerHealth health;
    private Camera _camera;
    private PlayerInputActions _controls;
    public PlayerInputActions Controls => _controls;

    private RaycastHit[] hits = new RaycastHit[16];
    private readonly List<RaycastResult> uiHits = new();
    private PointerEventData pointer;
    private EventSystem events;

    private void Awake()
    {
        _player = GetComponent<Player>();
        health = GetComponent<PlayerHealth>();
        _camera = Camera.main;
        _controls = new PlayerInputActions();
        WorldPointer.Reset();
    }

    private void OnEnable()
    {
        if (_controls == null) _controls = new PlayerInputActions();
        _controls.Enable();
        _controls.Player.LeftClick.performed += OnLeftClick;
    }

    private void OnDisable()
    {
        WorldPointer.Reset();
        if (_controls == null) return;
        _controls.Player.LeftClick.performed -= OnLeftClick;
        _controls.Disable();
    }

    // Query at this event's coordinates, including a move and press in one frame.
    internal bool Blocked(Vector2 position)
    {
        if (InventoryUI.ItemDragConsumesWorldPointer || InventoryUI.ItemInteractionDialogOpen ||
            InventoryItemContextMenu.IsOpen) return true;
        if (!EventSystem.current) return false;
        if (events != EventSystem.current)
        {
            events = EventSystem.current;
            pointer = new PointerEventData(events);
        }
        pointer.Reset();
        pointer.position = position;
        events.RaycastAll(pointer,uiHits);
        foreach (var hit in uiHits)
            if (hit.module is GraphicRaycaster) return true;
        return false;
    }

    // Nearest selectable actor or drop wins. Terrain is only the movement fallback.
    internal Component Resolve(Ray ray, out Vector3? ground)
    {
        ground = null;
        int count;
        while ((count = Physics.RaycastNonAlloc(ray,hits)) == hits.Length)
            System.Array.Resize(ref hits,hits.Length*2);
        Component selected = null;
        float nearest = float.PositiveInfinity, floor = float.PositiveInfinity;
        for (int i=0;i<count;i++)
        {
            var hit = hits[i];
            var collider = hit.collider;
            if (hit.distance > nearest || collider.GetComponentInParent<LocalPlayer>()) continue;
            Component target = null;
            var unit = collider.GetComponentInParent<OwnedActor>();
            if (unit && unit.Alive) target = unit;
            else if (collider.GetComponentInParent<Monster>() is Monster monster) target = monster;
            else if (collider.GetComponentInParent<RemotePlayer>() is RemotePlayer player) target = player;
            else if (collider.GetComponentInParent<Npc>() is Npc npc) target = npc;
            else if (collider.GetComponentInParent<WorldItemDrop>() is WorldItemDrop drop)
            {
                if (!GroundItemManager.Instance || !GroundItemManager.Instance.Contains(drop)) continue;
                target = drop;
            }
            if (target)
            {
                if (selected && hit.distance == nearest && target.GetEntityId().CompareTo(selected.GetEntityId()) >= 0) continue;
                selected = target;
                nearest = hit.distance;
            }
            else if (hit.distance < floor)
            {
                floor = hit.distance;
                ground = hit.point;
            }
        }
        return selected;
    }

    private void LateUpdate()
    {
        var mouse = Mouse.current;
        if (mouse == null || !_camera || !GameServerConnection.Instance || !GameServerConnection.Instance.IsConnected ||
            (health && health.IsDead) || !Application.isFocused || Cursor.lockState == CursorLockMode.Locked)
        {
            WorldPointer.Reset();
            return;
        }
        Hover(mouse.position.ReadValue());
    }

    internal void Hover(Vector2 position)
    {
        if (!_camera.pixelRect.Contains(position) || Blocked(position)) WorldPointer.Reset();
        else WorldPointer.Show(Resolve(_camera.ScreenPointToRay(position),out _),position);
    }

    private void OnLeftClick(InputAction.CallbackContext context)
    {
        Vector2 position = _controls.Player.MousePosition.ReadValue<Vector2>();
        if (!_camera || Blocked(position)) return;
        var target = Resolve(_camera.ScreenPointToRay(position),out var ground);
        switch (target)
        {
            case OwnedActor unit: _player.Interaction.OnOwnedClicked(unit); break;
            case Monster monster: _player.Interaction.OnMonsterClicked(monster); break;
            case RemotePlayer remote: _player.Interaction.OnRemotePlayerClicked(remote); break;
            case Npc npc: _player.Interaction.OnNpcClicked(npc); break;
            case WorldItemDrop drop:
                if (GroundItemManager.Instance.CanPickup(drop.ObjectId)) _player.Interaction.OnWorldItemClicked(drop);
                break;
            default:
                if (ground.HasValue) _player.Interaction.OnGroundClicked(ground.Value);
                break;
        }
    }
}

internal static class WorldPointer
{
    internal enum Kind { Default, Attack, Pickup, Talk }
    internal static Kind Current { get; private set; }
    internal static WorldItemDrop Hovered { get; private set; }
    private static readonly Texture2D[] textures = new Texture2D[4];
    private static bool applied;
    internal static Texture2D Texture(Kind kind)
    {
        int index = (int)kind;
        if (!textures[index]) textures[index] = Resources.Load<Texture2D>("Aetheia/Cursors/cursor_"+kind.ToString().ToLowerInvariant());
        return textures[index];
    }

    // Hotspots.csv, 32 px, top-left origin. Arrow, sword, fingertip and bubble all start here.
    internal static readonly Vector2 Hotspot = new Vector2(1,1);
    internal static void Reset() => Show(null,Vector2.zero);
    internal static void Show(Component target, Vector2 position)
    {
        Kind next = Kind.Default;
        if (target is Monster monster && monster.isActiveAndEnabled && monster.ObjectId>0 &&
            !monster.IsDead && monster.CurrentHp>0 && !CombatSession.Blocked(4|256))
            next = Kind.Attack;
        else if (target is Npc npc && npc.isActiveAndEnabled && npc.ObjectId>0 && npc.Type>=NpcType.Merchant &&
            npc.Type<=NpcType.WarehouseKeeper) next = Kind.Talk;
        else if (target is WorldItemDrop drop && GroundItemManager.Instance &&
            GroundItemManager.Instance.Contains(drop) && GroundItemManager.Instance.CanPickup(drop.ObjectId))
            next = Kind.Pickup;

        if (!applied || next!=Current)
        {
            var texture = Texture(next);
            Cursor.SetCursor(texture,texture ? Hotspot : Vector2.zero,CursorMode.Auto);
            Current = next;
            applied = true;
        }
        if (next == Kind.Pickup)
        {
            Hovered = (WorldItemDrop)target;
            if (ItemTooltipUI.Instance) ItemTooltipUI.Instance.ShowGround(Hovered,position);
        }
        else if (!ReferenceEquals(Hovered,null))
        {
            Hovered = null;
            if (ItemTooltipUI.Instance) ItemTooltipUI.Instance.HideGround();
        }
    }
}
