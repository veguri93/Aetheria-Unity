
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ItemTooltipUI : MonoBehaviour
{
    public static ItemTooltipUI Instance
    {
        get;
        private set;
    }

    [SerializeField]
    private GameObject tooltipRoot;

    [SerializeField]
    private TMP_Text itemNameText;

    [SerializeField]
    private TMP_Text itemTypeText;

    [SerializeField]
    private TMP_Text itemTierText;

    [SerializeField]
    private TMP_Text statsText;

    [SerializeField]
    private TMP_Text descriptionText;


    [SerializeField]
    private RectTransform separatorTop;

    [SerializeField]
    private RectTransform separatorBottom;


    private Color normalDescription;
    private bool normalRichText;
    private bool descriptionRichText;

    private void Awake()
    {
        // The scene has both a Systems host and a component on the shared root.
        // A late duplicate must not hide the first tooltip while it is opening.
        if (Instance != null && Instance != this) { enabled = false; return; }
        Instance = this;
        normalDescription = descriptionText.color;
        normalRichText = itemNameText.richText;
        descriptionRichText = descriptionText.richText;
        foreach (var graphic in tooltipRoot.GetComponentsInChildren<Graphic>(true))
            graphic.raycastTarget = false;
        var group = tooltipRoot.GetComponent<CanvasGroup>();
        if (group == null) group = tooltipRoot.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        tooltipRoot.SetActive(false);
    }

    public void Show(
        ItemVisualDefinition definition,
        RectTransform itemRect)
    {
        ClientInventory.TryGetItemByItemId(definition.ItemId, out var item);
        Show(definition, itemRect, item);
    }

    // Storage snapshots have no combat stats. Never borrow them from a
    // different inventory instance that happens to share the template.
    public void Show(ItemVisualDefinition definition, RectTransform itemRect, ClientItemInstance item)
    {
        if (InventoryUI.ItemInteractionDialogOpen || InventoryItemContextMenu.IsOpen) return;
        var potion = GameServerConnection.Potions?.Find(definition.ItemId);
        bool potionItem = PotionSlotFeedback.IsPotion(definition.ItemId);
        itemNameText.richText = !potionItem && normalRichText;
        descriptionText.color = potionItem ? new Color(.91f,.86f,.73f) : normalDescription;
        itemNameText.text = potion?.Name ?? definition.ItemName;

        if (item != null)
        {
            itemTypeText.text =
                PotionSlotFeedback.IsPotion(definition.ItemId) || string.IsNullOrEmpty(item.DisplayType)
                    ? definition.Type
                    : item.DisplayType;



            itemTierText.text =
                item.Tier == "None"
                    ? string.Empty
                    : item.Tier;



            bool hasStats =
                item.PhysicalAttack.HasValue ||
                item.MagicAttack.HasValue ||
                item.CastingSpeed.HasValue ||
                item.AttackSpeed.HasValue;

            statsText.gameObject.SetActive(
                hasStats);

            statsText.text =
                "P.Atk: " + FormatStat(
                    item.PhysicalAttack) + "\n" +
                "M.Atk: " + FormatStat(
                    item.MagicAttack) + "\n" +
                "Casting Speed: " + FormatStat(
                    item.CastingSpeed) + "\n" +
                "Attack Speed: " + FormatStat(
                    item.AttackSpeed);
        }
        else
        {
            itemTypeText.text =
                definition.Type;

            itemTierText.text =
                string.Empty;

            statsText.text =
                string.Empty;

            statsText.gameObject.SetActive(false);
        }

        if (potionItem) itemTypeText.text = "Potion";
        else if(!string.IsNullOrEmpty(definition.CategoryLabel)) itemTypeText.text=definition.CategoryLabel;
        descriptionText.text = potionItem
            ? potion?.Description ?? "Potion details unavailable."
            : definition.Description;
        var data = EquipmentDetails.Catalog;
        descriptionText.richText = descriptionRichText;
        if (data != null && data.Items.TryGetValue(definition.ItemId, out var row))
        {
            descriptionText.richText = false;
            itemNameText.richText = false;
            itemNameText.text = row.Text("name");
            itemTierText.text = row.Text("tier") == "None" ? "" : row.Text("tier");
            itemTypeText.text = row.Text("itemCategory") ?? row.Text("category");
            statsText.gameObject.SetActive(false);
            var level = GameServerConnection.Instance.Views?.Owner?.Level ?? PlayerProgressUI.Instance?.Level;
            descriptionText.text = EquipmentDetails.Describe(data,row,level);
        }
        if(item?.IsQuestItem==true)
        {
            itemTypeText.text="Quest Item";
            descriptionText.text+="\nQuest use only   ×"+item.Quantity;
        }
        else if (item != null && definition.Icon == RegistryDisplay.Neutral)
            descriptionText.text += "\nItem #" + item.ItemId + "   x" + item.Quantity +
                (item.IsEquipped ? "\n" + item.EquippedSlot : string.Empty);

        UpdateLayout();

        ShowAt(itemRect);
    }


    private void UpdateLayout()
    {
        RectTransform tooltipRect =
            tooltipRoot.GetComponent<RectTransform>();

        RectTransform statsRect =
            statsText.rectTransform;

        RectTransform descriptionRect =
            descriptionText.rectTransform;

        float contentWidth =
            tooltipRect.rect.width - 20f;

        float currentY = 54f;

        bool hasStats =
            statsText.gameObject.activeSelf;

        bool hasDescription =
            !string.IsNullOrWhiteSpace(
                descriptionText.text);

        separatorTop.gameObject.SetActive(
            hasStats || hasDescription);

        separatorBottom.gameObject.SetActive(
            hasStats && hasDescription);

        if (hasStats)
        {
            float statsHeight =
                Mathf.Ceil(
                    statsText.GetPreferredValues(
                        statsText.text,
                        contentWidth,
                        Mathf.Infinity).y) + 2f;

            statsRect.anchoredPosition =
                new Vector2(0f, -currentY);

            statsRect.SetSizeWithCurrentAnchors(
                RectTransform.Axis.Vertical,
                statsHeight);

            currentY += statsHeight + 12f;
        }

        if (hasStats && hasDescription)
        {
            separatorBottom.anchoredPosition =
                new Vector2(0f, -currentY);

            currentY += 10f;
        }

        if (hasDescription)
        {
            float descriptionHeight =
                Mathf.Ceil(
                    descriptionText.GetPreferredValues(
                        descriptionText.text,
                        contentWidth,
                        Mathf.Infinity).y) + 2f;

            descriptionRect.anchoredPosition =
                new Vector2(0f, -currentY);

            descriptionRect.SetSizeWithCurrentAnchors(
                RectTransform.Axis.Vertical,
                descriptionHeight);

            currentY += descriptionHeight;
        }

        tooltipRect.SetSizeWithCurrentAnchors(
            RectTransform.Axis.Vertical,
            currentY + 14f);
    }


    private static string FormatStat(
        double? value)
    {
        return value.HasValue
            ? value.Value.ToString(
                "0.##",
                CultureInfo.InvariantCulture)
            : "—";
    }

    public void ShowSkill(
        SkillClientData skill,
        RectTransform skillRect)
    {
        // Skills remain immediate and cannot race a pending inventory hover.
        InventoryUI.InterruptTooltips();
        if (InventoryItemContextMenu.IsOpen) return;
        itemNameText.richText = EquipmentDetails.Catalog==null && normalRichText;
        descriptionText.richText = EquipmentDetails.Catalog==null && descriptionRichText;
        descriptionText.color = normalDescription;
        itemNameText.text =
            skill.DisplayName;

        itemTypeText.text =
            "Skill";

        itemTierText.text =
            string.Empty;

        statsText.text =
            string.Empty;

        statsText.gameObject.SetActive(false);

        descriptionText.text =
            skill.Description;

        UpdateLayout();

        ShowAt(skillRect);
    }

    internal void ShowEffect(SkillClientData skill, RectTransform slot, string kind, string details)
    {
        InventoryUI.InterruptTooltips();
        if (InventoryItemContextMenu.IsOpen) return;
        itemNameText.richText = false;
        itemNameText.text = skill.DisplayName;
        descriptionText.richText = descriptionRichText;
        itemTypeText.text = kind;
        itemTierText.text = string.Empty;
        statsText.gameObject.SetActive(false);
        descriptionText.color = normalDescription;
        descriptionText.text = details;
        UpdateLayout();
        ShowAt(slot);
    }

    private void ShowAt(
        RectTransform sourceRect)
    {
        tooltipRoot.transform.localScale = Vector3.one;
        tooltipRoot.transform.SetAsLastSibling();

        tooltipRoot.SetActive(true);

        RectTransform tooltipRect =
            tooltipRoot.GetComponent<RectTransform>();

        Vector3[] corners = new Vector3[4];

        sourceRect.GetWorldCorners(corners);

        Vector3 bottomCenter =
            (corners[0] + corners[3]) / 2f;

        tooltipRect.position =
            bottomCenter +
            new Vector3(0, -5f, 0);
        var canvas = tooltipRect.GetComponentInParent<Canvas>();
        if (!canvas || canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay) return;
        tooltipRect.GetWorldCorners(corners);
        float fit = Mathf.Min(1f, (Screen.height-12f)/Mathf.Max(1,corners[2].y-corners[0].y));
        tooltipRect.localScale = Vector3.one * Mathf.Max(.01f,fit);
        tooltipRect.GetWorldCorners(corners);
        tooltipRect.position += new Vector3(Mathf.Max(0,6-corners[0].x)-Mathf.Max(0,corners[2].x-Screen.width+6),
            Mathf.Max(0,6-corners[0].y)-Mathf.Max(0,corners[2].y-Screen.height+6),0);
    }

    public void Hide()
    {
        tooltipRoot.SetActive(false);
    }
}
