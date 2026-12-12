using UnityEngine;
using UnityEngine.EventSystems;

public sealed class WarehouseItemHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private ItemVisualDefinition definition;
    private ClientItemInstance inventoryItem;
    private bool showing;

    internal void Bind(ItemVisualDefinition visual, ClientItemInstance source)
    {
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
        if (showing && ItemTooltipUI.Instance) ItemTooltipUI.Instance.Hide();
        showing = false;
    }
}
