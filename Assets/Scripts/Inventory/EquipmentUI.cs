using System.Collections.Generic;
using UnityEngine;

public class EquipmentUI : MonoBehaviour
{
    public static EquipmentUI Instance { get; private set; }

    [SerializeField]
    private ItemVisualDatabase _itemVisualDatabase;

    private readonly Dictionary<EquipmentSlot, EquipmentSlotUI>
        _slots = new();

    private void Awake()
    {
        Instance = this;

        EquipmentSlotUI[] slotUIs =
            GetComponentsInChildren<EquipmentSlotUI>(true);

        foreach (EquipmentSlotUI slotUI in slotUIs)
        {
            if (slotUI.Slot == EquipmentSlot.None)
                continue;

            _slots[slotUI.Slot] = slotUI;
        }


    }

    private void OnEnable()
    {
        RefreshFromInventory();
    }

    public void RefreshFromInventory()
    {
        var owner = GameServerConnection.Instance?.Views?.Owner;
        if (owner != null)
        {
            foreach (var pair in _slots)
            {
                int i = (int)pair.Key - 1;
                if (owner.Templates[i] > 0) EquipItem(owner.Objects[i],owner.Templates[i],pair.Key);
                else pair.Value.Clear();
                pair.Value.SetBlocked((owner.Blocked & (1 << i)) != 0);
            }
            return;
        }
        foreach (EquipmentSlotUI slotUI in _slots.Values)
            slotUI.Clear();

        foreach (ClientItemInstance item in ClientInventory.Items)
        {
            if (item.IsQuestItem || !item.IsEquipped)
                continue;

            if (!System.Enum.TryParse(
                    item.EquippedSlot,
                    out EquipmentSlot slot))
            {
                Debug.LogWarning(
                    $"Unknown equipped slot: {item.EquippedSlot}");

                continue;
            }

            EquipItem(
                item.ObjectId,
                item.ItemId,
                slot);
        }
    }

    public bool TryGetSlot(
        EquipmentSlot slot,
        out EquipmentSlotUI slotUI)
    {
        return _slots.TryGetValue(slot, out slotUI);
    }

    public void EquipItem(
        int objectId,
        int itemId,
        EquipmentSlot slot)
    {
        if (!_slots.TryGetValue(
                slot,
                out EquipmentSlotUI slotUI))
        {
            Debug.LogWarning(
                $"Equipment slot not found: {slot}");

            return;
        }

        var definition = _itemVisualDatabase.DisplayItem(itemId);
        slotUI.SetItem(
            objectId,
            itemId,
            definition.Icon);
    }
    public void ShowItemTooltip(int objectId, int itemId, RectTransform itemRect)
    {
        InventoryUI.InterruptTooltips();
        if (ClientInventory.TryGetItem(objectId, out var item) && item.ItemId == itemId)
            ItemTooltipUI.Instance?.Show(_itemVisualDatabase.DisplayItem(itemId), itemRect, item);
        else if (GameServerConnection.Instance?.Views?.Owner != null)
            ItemTooltipUI.Instance?.Show(_itemVisualDatabase.DisplayItem(itemId), itemRect, null);
    }

    public void UnequipItem(EquipmentSlot slot)
    {
        if (!_slots.TryGetValue(
                slot,
                out EquipmentSlotUI slotUI))
        {
            return;
        }

        slotUI.Clear();
    }

}
