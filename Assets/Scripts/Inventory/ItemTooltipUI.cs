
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

    private static void StylePanel(Image background)
    {
        if (!background) return;
        background.color = new Color(.085f,.078f,.075f,.985f);
        var frame = background.GetComponent<Outline>() ?? background.gameObject.AddComponent<Outline>();
        frame.effectColor = new Color(.69f,.51f,.27f);
        frame.effectDistance = new Vector2(1.5f,-1.5f);
        frame.useGraphicAlpha = false;
    }

    private void Awake()
    {
        // The scene has both a Systems host and a component on the shared root.
        // A late duplicate must not hide the first tooltip while it is opening.
        if (Instance != null && Instance != this) { enabled = false; return; }
        Instance = this;
        // The original fixed horizontal header would reflow these labels during the canvas pass.
        foreach (var label in new[] { itemNameText, itemTypeText, itemTierText })
            label.transform.SetParent(tooltipRoot.transform, false);
        StylePanel(tooltipRoot.GetComponent<Image>());
        separatorTop.GetComponent<Image>().color = separatorBottom.GetComponent<Image>().color =
            new Color(.69f,.51f,.27f,.65f);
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
    private Image itemIcon;
    private RectTransform anchor;
    private Canvas adminLayer;
    private readonly Vector3[] corners = new Vector3[4];
    private Vector2 canvasSize;
    private float zoom;
    private float ReadableScale => Mathf.Clamp(.9f / Mathf.Max(.01f,zoom),1,2.4f);

    public void Show(ItemVisualDefinition definition, RectTransform itemRect, ClientItemInstance item)
    {
        if (!itemRect || definition == null || InventoryUI.ItemInteractionDialogOpen || InventoryItemContextMenu.IsOpen) return;
        int id = definition.ItemId;
        var row = EquipmentDetails.Item(id);
        bool verified = row.ValueKind == System.Text.Json.JsonValueKind.Object;
        bool quest = item?.IsQuestItem == true || ItemPolicy.Protected(id);
        var potion = GameServerConnection.Potions?.Find(id);
        bool legacyPotion = !verified && PotionSlotFeedback.IsPotion(id);
        string category = definition.CategoryLabel ?? row.Text("category") ?? definition.Type;

        itemNameText.richText = itemTypeText.richText = itemTierText.richText = false;
        statsText.richText = descriptionText.richText = false;
        itemNameText.text = row.Text("name") ?? potion?.Name ?? definition.ItemName;
        itemTypeText.text = quest ? "Quest Item" : legacyPotion ? "Potion" : ItemLabels.Category(category);
        string tier = row.Text("tier") ?? item?.Tier;
        itemTierText.text = tier is null or "None" || itemNameText.text.EndsWith("("+tier+")") ? "" : tier;
        var lines = new System.Collections.Generic.List<string>();
        void Add(string value) { if (!string.IsNullOrWhiteSpace(value)) lines.Add(value); }
        if (verified)
        {
            var level = GameServerConnection.Instance?.Views?.Owner?.Level ?? PlayerProgressUI.Instance?.Level;
            Add(EquipmentDetails.Describe(EquipmentDetails.Catalog, row, level, false));
        }
        else if (legacyPotion) Add(potion?.Description ?? "Potion details unavailable.");
        else if (item != null && category is "Weapon" or "Armor" or "Accessory")
        {
            void Stat(string label, double? value)
            {
                if (value.HasValue && value != 0)
                    Add(label + " " + value.Value.ToString("0.##", CultureInfo.InvariantCulture));
            }
            Stat("Physical attack", item.PhysicalAttack);
            Stat("Magic attack", item.MagicAttack);
            Stat("Casting speed", item.CastingSpeed);
            Stat("Attack speed", item.AttackSpeed);
        }
        if (quest) Add("Quest use only" + (item == null ? "" : "   x" + item.Quantity));
        else
        {
            var policy = ItemPolicy.Lookup(id);
            if (policy != null && policy.Consistent)
            {
                var restrictions = new System.Collections.Generic.List<string>();
                if (!policy.Allows(ItemRight.Trade)) restrictions.Add("trade");
                if (!policy.Allows(ItemRight.Drop) || item is { HasDropRules:true, Droppable:false }) restrictions.Add("drop");
                if (!policy.Allows(ItemRight.Warehouse)) restrictions.Add("store");
                if (!policy.Allows(ItemRight.Sell)) restrictions.Add("sell");
                if (restrictions.Count > 0) Add("Cannot " + string.Join(", ", restrictions));
            }
            if (item != null && definition.Icon == RegistryDisplay.Neutral) Add("Quantity   x" + item.Quantity);
        }

        // The existing detail label also hosts skill and potion feedback.
        statsText.text = lines.Count > 0 ? definition.Description ?? "" : "";
        statsText.gameObject.SetActive(!string.IsNullOrWhiteSpace(statsText.text));
        descriptionText.text = lines.Count > 0 ? string.Join("\n", lines) : definition.Description ?? "";
        descriptionText.color = new Color(.93f,.88f,.77f);
        ShowArtwork(definition.Icon);
        ShowAt(itemRect);
    }

    private void ShowArtwork(Sprite sprite)
    {
        if (!itemIcon)
        {
            itemIcon = new GameObject("Item artwork", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            itemIcon.transform.SetParent(tooltipRoot.transform, false);
            itemIcon.raycastTarget = false;
            itemIcon.preserveAspect = true;
        }
        itemIcon.sprite = sprite;
        itemIcon.gameObject.SetActive(true);
    }

    static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0,1);
        rect.sizeDelta = new Vector2(width,height);
        rect.anchoredPosition = new Vector2(x,-y);
    }

    internal static string StackLabel(string name,int? quantity) =>
        quantity > 1 ? name + " ×" + quantity.Value.ToString(CultureInfo.InvariantCulture) : name;

    private RectTransform groundPanel;
    private TMP_Text groundLabel;
    private Image groundIcon;
    private Canvas groundCanvas;
    private WorldItemDrop shownDrop;
    private Vector2 groundSize;
    private float groundZoom;
    private PublicMetadata groundCatalog;

    private void CreateGroundPanel()
    {
        groundCanvas = tooltipRoot.GetComponentInParent<Canvas>(true).rootCanvas;
        var root = new GameObject("Ground item hover",typeof(RectTransform),typeof(Image),typeof(CanvasGroup));
        groundPanel = (RectTransform)root.transform;
        groundPanel.SetParent(groundCanvas.transform,false);
        var group = root.GetComponent<CanvasGroup>();
        group.interactable = group.blocksRaycasts = false;
        var background = root.GetComponent<Image>();
        background.raycastTarget = false;
        StylePanel(background);
        groundIcon = new GameObject("Icon",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
        groundIcon.transform.SetParent(groundPanel,false);
        groundIcon.raycastTarget = false;
        groundIcon.preserveAspect = true;
        groundLabel = Instantiate(itemNameText,groundPanel,false);
        groundLabel.gameObject.SetActive(true);
        groundLabel.richText = groundLabel.raycastTarget = groundLabel.enableAutoSizing = false;
        groundLabel.margin = Vector4.zero;
        groundLabel.fontSize = 17;
        groundLabel.textWrappingMode = TextWrappingModes.Normal;
        groundLabel.alignment = TextAlignmentOptions.MidlineLeft;
        groundLabel.overflowMode = TextOverflowModes.Overflow;
        groundLabel.color = new Color(1,.84f,.51f);
    }

    internal void ShowGround(WorldItemDrop drop, Vector2 screen)
    {
        if (!groundPanel) CreateGroundPanel();
        var bounds = (RectTransform)groundCanvas.transform;
        Rect area = bounds.rect;
        float scale = groundCanvas.scaleFactor;
        if (shownDrop != drop || groundSize!=area.size || groundZoom!=scale || groundCatalog!=EquipmentDetails.Catalog)
        {
            shownDrop = drop;
            groundSize = area.size;
            groundZoom = scale;
            groundCatalog = EquipmentDetails.Catalog;
            var visual = WarehouseItemHover.Visual(drop.ItemId);
            groundIcon.sprite = visual.Icon;
            groundLabel.text = StackLabel(visual.ItemName,drop.Quantity);
            float fit = Mathf.Clamp(1/Mathf.Max(.01f,scale),1,2.4f);
            float width = Mathf.Max(100,Mathf.Min(328,(area.width-16)/fit-60,
                Mathf.Ceil(groundLabel.GetPreferredValues(groundLabel.text,10000,10000).x)+6));
            float height = Mathf.Max(32,Mathf.Ceil(groundLabel.GetPreferredValues(groundLabel.text,width,10000).y)+4);
            var size = new Vector2(width+60,height+16);
            groundPanel.sizeDelta = size;
            groundPanel.localScale = Vector3.one * Mathf.Max(.01f,Mathf.Min(fit,(area.width-16)/size.x,(area.height-16)/size.y));
            Place(groundIcon.rectTransform,10,8+(height-32)/2,32,32);
            Place(groundLabel.rectTransform,50,8,width,height);
            groundPanel.SetAsLastSibling();
            groundPanel.gameObject.SetActive(true);
        }
        var cam = groundCanvas.renderMode==RenderMode.ScreenSpaceOverlay ? null : groundCanvas.worldCamera;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(bounds,screen,cam,out var point);
        Vector2 half = groundPanel.sizeDelta * (.5f*groundPanel.localScale.x);
        float offset = 18/Mathf.Max(.01f,scale);
        float x = point.x+offset+half.x, y = point.y+offset+half.y;
        if (x+half.x>area.xMax-6) x=point.x-offset-half.x;
        if (y+half.y>area.yMax-6) y=point.y-offset-half.y;
        groundPanel.localPosition = new Vector3(
            Mathf.Clamp(x,area.xMin+6+half.x,area.xMax-6-half.x),
            Mathf.Clamp(y,area.yMin+6+half.y,area.yMax-6-half.y),0);
    }

    internal void HideGround()
    {
        shownDrop = null;
        groundCatalog = null;
        if (groundPanel) groundPanel.gameObject.SetActive(false);
    }

    private void UpdateLayout()
    {
        var panel = (RectTransform)tooltipRoot.transform;
        bool artwork = itemIcon && itemIcon.gameObject.activeSelf;
        float inset = artwork ? 46 : 0;
        const float pad = 16;
        void Style(TMP_Text text, float size, Color color)
        {
            text.enableAutoSizing = false;
            text.fontSize = size;
            text.color = color;
            text.margin = Vector4.zero;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Overflow;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.lineSpacing = 2;
        }
        Style(itemNameText, 19, new Color(1,.84f,.51f));
        Style(itemTypeText, 15, new Color(.82f,.74f,.59f));
        Style(itemTierText, 15, new Color(.98f,.79f,.42f));
        Style(statsText, 16, new Color(.96f,.91f,.81f));
        Style(descriptionText, 16, descriptionText.color);
        float Preferred(TMP_Text t) => Mathf.Ceil(t.GetPreferredValues(t.text, 10000, 10000).x)+4;
        bool stats = statsText.gameObject.activeSelf;
        bool details = !string.IsNullOrWhiteSpace(descriptionText.text);
        float header = inset + Mathf.Max(Preferred(itemNameText),Preferred(itemTypeText)+64);
        float body = Mathf.Max(stats ? Preferred(statsText) : 0, details ? Preferred(descriptionText) : 0);
        float width = Mathf.Min((canvasSize.x-16)/ReadableScale, Mathf.Clamp(Mathf.Max(header, Mathf.Min(358,body))+pad*2, 286, 442));
        width = Mathf.Max(200,width);
        float inner = width-pad*2;
        float y = pad;
        float Row(TMP_Text text, float x, float available)
        {
            float h = Mathf.Ceil(text.GetPreferredValues(text.text,available,Mathf.Infinity).y)+3;
            Place(text.rectTransform, x, y, available, h);
            return h;
        }
        if (artwork) Place(itemIcon.rectTransform, pad, pad+3, 36,36);
        y += Row(itemNameText,pad+inset,inner-inset)+1;
        bool tier = !string.IsNullOrWhiteSpace(itemTierText.text);
        itemTierText.gameObject.SetActive(tier);
        float tierSpace = tier ? Mathf.Min(Preferred(itemTierText)+10,inner*.35f) : 0;
        float sub = Row(itemTypeText,pad+inset,inner-inset-tierSpace);
        if (tier) sub = Mathf.Max(sub,Row(itemTierText,width-pad-tierSpace+8,tierSpace-8));
        y += sub;
        if (artwork) y = Mathf.Max(y,pad+39);
        void Rule(RectTransform line, bool visible)
        {
            line.gameObject.SetActive(visible);
            if (!visible) return;
            y += 8;
            Place(line,pad,y,inner,1);
            y += 11;
        }
        Rule(separatorTop,stats || details);
        if (stats) y += Row(statsText,pad,inner);
        Rule(separatorBottom,stats && details);
        descriptionText.gameObject.SetActive(details);
        if (details) y += Row(descriptionText,pad,inner);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f,.5f);
        panel.sizeDelta = new Vector2(width, y+pad);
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

        ShowArtwork(skill.Icon);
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
        if (itemIcon) itemIcon.gameObject.SetActive(false);
        ShowAt(slot);
    }

    private void ShowAt(RectTransform source)
    {
        anchor = source;
        var owner = source.GetComponentInParent<Canvas>();
        if (owner && owner.rootCanvas.gameObject.name=="Aetheia Administration")
        {
            adminLayer = tooltipRoot.GetComponent<Canvas>() ?? tooltipRoot.AddComponent<Canvas>();
            adminLayer.overrideSorting = true;
            adminLayer.sortingOrder = owner.rootCanvas.sortingOrder+1;
        }
        else if(adminLayer) adminLayer.overrideSorting=false;
        tooltipRoot.transform.SetAsLastSibling();
        tooltipRoot.SetActive(true);
        Position(true);
    }

    private void LateUpdate()
    {
        if (Instance != this || !tooltipRoot.activeSelf) return;
        if (!anchor || !anchor.gameObject.activeInHierarchy) { Hide(); return; }
        Position(false);
    }

    private void Position(bool changed)
    {
        var panel = (RectTransform)tooltipRoot.transform;
        var canvas = panel.GetComponentInParent<Canvas>().rootCanvas;
        var bounds = (RectTransform)canvas.transform;
        var rect = bounds.rect;
        if (changed || rect.size != canvasSize || canvas.scaleFactor != zoom)
        {
            canvasSize = rect.size;
            zoom = canvas.scaleFactor;
            UpdateLayout();
        }
        anchor.GetWorldCorners(corners);
        var low = bounds.InverseTransformPoint(corners[0]);
        var high = bounds.InverseTransformPoint(corners[2]);
        var size = panel.rect.size;
        float fit = Mathf.Clamp(Mathf.Min((rect.width-16)/size.x,(rect.height-16)/size.y),.01f,ReadableScale);
        panel.localScale = Vector3.one * fit;
        Vector2 half = size * (fit*.5f);
        float x = (low.x+high.x)*.5f;
        float y = low.y-8-half.y;
        if (y-half.y < rect.yMin+8)
        {
            y = high.y+8+half.y;
            if (y+half.y > rect.yMax-8)
            {
                x = x < rect.center.x ? high.x+8+half.x : low.x-8-half.x;
                y = (low.y+high.y)*.5f;
            }
        }
        panel.position = bounds.TransformPoint(new Vector3(
            Mathf.Clamp(x,rect.xMin+8+half.x,rect.xMax-8-half.x),
            Mathf.Clamp(y,rect.yMin+8+half.y,rect.yMax-8-half.y),0));
    }

    internal void HideFrom(RectTransform source)
    {
        if (anchor == source) Hide();
    }

    public void Hide()
    {
        anchor = null;
        tooltipRoot.SetActive(false);
    }
}