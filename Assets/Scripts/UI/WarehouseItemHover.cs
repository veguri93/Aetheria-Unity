using UnityEngine;
using UnityEngine.EventSystems;

public sealed class WarehouseItemHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private ItemVisualDefinition definition;
    private ClientItemInstance inventoryItem;
    private bool showing;
    private static InventoryUI inventory;
    internal static ItemVisualDefinition Visual(int id)
    {
        if (!inventory) inventory=Object.FindAnyObjectByType<InventoryUI>(FindObjectsInactive.Include);
        return inventory && inventory.ItemVisuals ? inventory.ItemVisuals.DisplayItem(id) : ItemVisualDefinition.Unresolved(id);
    }

    // Shared by template-only rows. Never borrow a different owned object's stats.
    internal static void Attach(GameObject target, int id)
    {
        var hover=target.GetComponent<WarehouseItemHover>();
        if (!hover && id>0) hover=target.AddComponent<WarehouseItemHover>();
        if (hover && hover.definition?.ItemId!=id) hover.Bind(id>0 ? Visual(id) : null,null);
    }

    internal void Bind(ItemVisualDefinition visual, ClientItemInstance source)
    {
        Hide();
        definition = visual;
        inventoryItem = source;
    }

    public void OnPointerEnter(PointerEventData data)
    {
        if (definition == null || !ItemTooltipUI.Instance) return;
        ItemTooltipUI.Instance.Show(definition, (RectTransform)transform, inventoryItem);
        showing = true;
    }

    public void OnPointerExit(PointerEventData data) => Hide();
    private void OnDisable() => Hide();

    private void Hide()
    {
        if (showing && ItemTooltipUI.Instance) ItemTooltipUI.Instance.HideFrom((RectTransform)transform);
        showing = false;
    }
}
