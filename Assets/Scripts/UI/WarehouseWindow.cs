using System;
using System.Globalization;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class WarehouseWindow : MonoBehaviour
{
    private static WarehouseWindow instance;
    private WarehouseSession session;
    private InventoryUI inventory;
    private RectTransform panel, bag, vault;
    private TMP_Text status, capacity, selection, bagTitle, vaultTitle, actionLabel;
    private TMP_InputField quantity;
    private Button transfer, all, one, close;
    private Canvas canvas;
    private int selected, template, openingNpc;
    private bool dirty;
    private static readonly Color Gold = new Color(.90f, .74f, .46f);
    private static readonly Color Ivory = new Color(.93f, .89f, .78f);
    private static readonly Color Slate = new Color(.115f, .135f, .16f);
    private static readonly Color Bronze = new Color(.38f, .26f, .135f);
    private static readonly Color Ink = new Color(.045f, .054f, .072f, .99f);
    private static double Now => Time.realtimeSinceStartupAsDouble;

    internal static bool Begin(int npc, int mode)
    {
        if (!instance)
        {
            var source = FindAnyObjectByType<InventoryUI>(FindObjectsInactive.Include);
            var canvas = source ? source.GetComponentInParent<Canvas>(true) : null;
            if (!canvas) return false;
            var owner = new GameObject("Personal Warehouse", typeof(RectTransform));
            owner.layer = canvas.rootCanvas.gameObject.layer;
            owner.transform.SetParent(canvas.rootCanvas.transform, false);
            var window = owner.AddComponent<WarehouseWindow>();
            window.inventory = source;
            window.canvas = canvas.rootCanvas;
            window.session = new WarehouseSession(Send);
            window.Build();
            instance = window;
        }
        if (!instance.session.Begin(npc, mode, Now)) return false;
        instance.openingNpc = npc;
        instance.ResetView();
        return true;
    }

    internal static bool CanSend(ushort type,string payload)
    {
        if(type==121) return true;
        var fields=payload.Split('|');
        return instance && instance.session!=null && instance.session.Mode==(type==118?WarehouseSession.Deposit:WarehouseSession.Withdraw) &&
            fields.Length==4 && int.TryParse(fields[2],out int id) && instance.session.Source(id)!=null;
    }
    private static void Send(ushort type, string payload)
    {
        var connection = GameServerConnection.Instance;
        if (connection && connection.IsConnected) connection.SendWarehouse(type, payload);
    }

    internal static void CancelOpening(int npc, bool serverClosed = false)
    {
        // A successful 117 has already replaced Opening with an active token
        // when the NPC's independent "close" control arrives.
        if (!instance || !instance.session.Opening || instance.openingNpc != npc) return;
        if (serverClosed)
        {
            instance.session.Close("Access expired or out of range. Speak to the keeper again.");
            instance.Show();
        }
        else instance.session.Close();
    }

    internal static void InventorySnapshot()
    {
        if (instance) instance.session.InventoryReceived();
    }

    internal static void Receive(ClientPacket packet)
    {
        if (!instance) return;
        var state = instance.session;
        bool opening = state.Opening;
        string payload = Encoding.UTF8.GetString(packet.Data);
        if (state.Tick(Now) || (packet.Type == 117 ? state.Snapshot(payload, Now) : state.Result(payload)))
        {
            instance.ClearSelection();
            if (opening) instance.Show();
            else instance.Refresh();
        }
    }

    private void Show()
    {
        transform.SetAsLastSibling();
        panel.gameObject.SetActive(true);
        panel.anchoredPosition = Vector2.zero;
        bag.anchoredPosition = vault.anchoredPosition = Vector2.zero;
        if (session.Active) ClientInventory.Changed += InventoryChanged;
        Fit();
        Refresh();
    }

    internal static void Disconnect()
    {
        if (!instance) return;
        instance.session.Disconnect();
        instance.ResetView();
    }

    internal static void LeaveInteraction()
    {
        if (!instance) return;
        instance.session.Close();
        instance.ResetView();
    }

    private void ResetView()
    {
        ClientInventory.Changed -= InventoryChanged;
        if (panel.gameObject.activeSelf) InventoryUI.InterruptTooltips();
        panel.gameObject.SetActive(false);
        ClearRows(bag);
        ClearRows(vault);
        ClearSelection();
        dirty = false;
    }

    private void OnDestroy()
    {
        ClientInventory.Changed -= InventoryChanged;
        if (instance == this) instance = null;
    }

    private void InventoryChanged() => dirty = true;

    private void Update()
    {
        if (!session.Opening && !panel.gameObject.activeSelf) return;
        if (!GameServerConnection.Instance || !GameServerConnection.Instance.IsConnected)
        {
            Disconnect();
            return;
        }
        if (session.Tick(Now))
        {
            ClearSelection();
            Show();
        }
        if (!panel.gameObject.activeSelf) return;
        // A single inventory snapshot raises Changed once per item.
        if (dirty) Refresh();
        Fit();
    }

    private void Fit()
    {
        var size = ((RectTransform)transform.parent).rect.size;
        float preferred = Mathf.Max(1f, .85f / canvas.scaleFactor);
        float scale = Mathf.Clamp(Mathf.Min(size.x / 776f, size.y / 564f), .1f, preferred);
        transform.localScale = Vector3.one * scale;
        var limits = Vector2.Max(Vector2.zero, (size / scale - panel.sizeDelta) * .5f);
        panel.anchoredPosition = Vector2.Max(-limits, Vector2.Min(limits, panel.anchoredPosition));
    }

    private void ClearSelection()
    {
        selected = template = 0;
        quantity.SetTextWithoutNotify("1");
    }

    private void Select(ClientItemInstance item)
    {
        if (session.Pending || !session.Active) return;
        selected = item.ObjectId;
        template = item.ItemId;
        quantity.SetTextWithoutNotify("1");
        Refresh();
        status.text = item.Quantity > 1 ? "Choose a quantity or select All." : "One item selected.";
    }

    private void Submit()
    {
        if (session.Pending || !session.Active) return;
        if (!int.TryParse(quantity.text, NumberStyles.None, CultureInfo.InvariantCulture, out int count))
            count = 0;
        if (session.Submit(selected, template, count, Now) || !session.Active) ClearSelection();
        Refresh();
    }

    private void Refresh()
    {
        dirty = false;
        InventoryUI.InterruptTooltips();
        bool deposit = session.Mode == WarehouseSession.Deposit;
        bool active = session.Active;
        bool ready = active && !session.Pending;
        var chosen = session.Source(selected);
        if (chosen == null || chosen.ItemId != template)
        {
            ClearSelection();
            chosen = null;
        }
        status.text = session.Message;
        capacity.text = active ? $"{session.Items.Count} / {WarehouseSession.Capacity} slots" : "Access closed";
        bagTitle.color = active && deposit ? Gold : Ivory;
        vaultTitle.color = active && !deposit ? Gold : Ivory;
        actionLabel.text = deposit ? "Deposit" : "Withdraw";
        transfer.gameObject.SetActive(active);
        transfer.interactable = ready && chosen != null;
        close.interactable = !session.Pending;
        one.interactable = all.interactable = quantity.interactable = ready && chosen != null && chosen.Quantity > 1;
        selection.text = chosen != null ? ItemName(chosen.ItemId) + "   × " + chosen.Quantity :
            active ? (deposit ? "Inventory to warehouse" : "Warehouse to inventory") : "Speak to the keeper to reopen.";
        ClearRows(bag);
        ClearRows(vault);
        if (!active) return;

        int row = 0;
        foreach (var item in ClientInventory.Items.OrderBy(i => i.ObjectId))
        {
            if (!ItemPolicy.Allowed(item.ItemId,ItemRight.Warehouse) || item.IsEquipped || item.Quantity <= 0) continue;
            AddRow(bag, row++, item, 0, ready && deposit);
        }
        FinishList(bag, row, "No eligible items");
        row = 0;
        foreach (var entry in session.Items.Values.OrderBy(e => e.Item.ObjectId))
            if(ItemPolicy.Allowed(entry.Item.ItemId,ItemRight.Warehouse)) AddRow(vault, row++, entry.Item, entry.Enchant, ready && !deposit);
        FinishList(vault, row, "Your warehouse is empty");
    }

    private string ItemName(int itemId) =>
        inventory.ItemVisuals.DisplayItem(itemId).ItemName;

    private void AddRow(RectTransform content, int index, ClientItemInstance item, int enchant, bool selectable)
    {
        bool picked = selectable && selected == item.ObjectId;
        var row = Box(content, "Item " + item.ObjectId, 3, index * 46 + 3, 342, 43,
            picked ? Bronze : index % 2 == 0 ? Slate : new Color(.09f, .107f, .13f));
        if (selectable)
        {
            var button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = row.GetComponent<Image>();
            button.onClick.AddListener(() => Select(item));
            var colors = button.colors;
            colors.highlightedColor = new Color(1.55f, 1.45f, 1.22f);
            button.colors = colors;
        }
        var definition = inventory.ItemVisuals.DisplayItem(item.ItemId);
        {
            var icon = Box(row, "Icon", 5, 4, 35, 35, Color.white).GetComponent<Image>();
            icon.sprite = definition.Icon;
            icon.enabled = icon.sprite != null;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            row.gameObject.AddComponent<WarehouseItemHover>().Bind(definition, content == bag ? item : null);
        }
        string name = (enchant > 0 ? "+" + enchant + " " : "") + ItemName(item.ItemId);
        Text(row, name, 48, 0, 185, 43, 15).overflowMode = TextOverflowModes.Ellipsis;
        Text(row, item.Quantity.ToString("N0", CultureInfo.InvariantCulture), 235, 0, 99, 43, 14,
            TextAlignmentOptions.MidlineRight).color = Gold;
    }

    private static void ClearRows(RectTransform content)
    {
        foreach (Transform child in content)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
    }

    private static void FinishList(RectTransform content, int count, string empty)
    {
        content.sizeDelta = new Vector2(0, count * 46 + 3);
        if (count == 0) Text(content, empty, 0, 104, 348, 44, 16, TextAlignmentOptions.Center);
    }

    private void Build()
    {
        var root = (RectTransform)transform;
        root.anchorMin = root.anchorMax = root.pivot = Vector2.one * .5f;
        root.sizeDelta = Vector2.zero;
        panel = Box(root, "Warehouse", 0, 0, 752, 540, Gold);
        panel.pivot = Vector2.one * .5f;
        panel.anchoredPosition = Vector2.zero;
        Box(panel, "Frame", 2, 2, 748, 536, Ink);
        var bar = Box(panel, "Title bar", 4, 4, 744, 48, new Color(.17f, .136f, .095f));
        bar.gameObject.AddComponent<DraggableWindow>().SetWindow(panel);
        Text(bar, "Personal Warehouse", 17, 0, 425, 48, 24).color = Gold;
        capacity = Text(bar, "", 457, 0, 216, 48, 16, TextAlignmentOptions.MidlineRight);
        close = ActionButton(bar, "×", 696, 7, 38, LeaveInteraction);
        Box(panel, "Trim", 4, 52, 744, 1, Bronze);
        bagTitle = Text(panel, "INVENTORY", 20, 60, 340, 32, 16);
        vaultTitle = Text(panel, "STORED ITEMS", 386, 60, 340, 32, 16);
        bag = List(panel, "Inventory", 18);
        vault = List(panel, "Storage", 385);
        selection = Text(panel, "", 20, 391, 370, 50, 17);
        selection.overflowMode = TextOverflowModes.Ellipsis;
        Text(panel, "Quantity", 395, 391, 80, 50, 15).color = Gold;
        var box = Box(panel, "Quantity", 468, 398, 120, 36, Slate);
        quantity = box.gameObject.AddComponent<TMP_InputField>();
        quantity.textViewport = box;
        quantity.textComponent = Text(box, "1", 5, 0, 110, 36, 16, TextAlignmentOptions.Center);
        quantity.contentType = TMP_InputField.ContentType.IntegerNumber;
        quantity.characterLimit = 10;
        quantity.lineType = TMP_InputField.LineType.SingleLine;
        all = ActionButton(panel, "All", 596, 399, 60, () =>
        {
            var current = session.Source(selected);
            if (current != null) quantity.text = current.Quantity.ToString(CultureInfo.InvariantCulture);
        });
        one = ActionButton(panel, "One", 664, 399, 69, () => quantity.text = "1");
        Box(panel, "Divider", 19, 451, 714, 1, Bronze);
        status = Text(panel, "", 20, 457, 507, 72, 16);
        transfer = ActionButton(panel, "Deposit", 548, 476, 185, Submit);
        transfer.image.color = Bronze;
        actionLabel = transfer.GetComponentInChildren<TMP_Text>();
        panel.gameObject.SetActive(false);
    }

    private static RectTransform List(RectTransform parent, string name, int x)
    {
        var viewport = Box(parent, name, x, 95, 349, 286, new Color(.065f, .075f, .095f));
        viewport.gameObject.AddComponent<RectMask2D>();
        var scroll = viewport.gameObject.AddComponent<ScrollRect>();
        var content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
        content.gameObject.layer = parent.gameObject.layer;
        content.SetParent(viewport, false);
        content.anchorMin = new Vector2(0, 1);
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(0, 1);
        content.sizeDelta = Vector2.zero;
        scroll.content = content;
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.scrollSensitivity = 38;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        viewport.gameObject.AddComponent<InventoryTooltipScrollRelay>();
        return content;
    }

    private static RectTransform Box(RectTransform parent, string name, float x, float y, float w, float h, Color color)
    {
        var rect = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
        rect.gameObject.layer = parent.gameObject.layer;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(w, h);
        rect.GetComponent<Image>().color = color;
        return rect;
    }

    private static TMP_Text Text(RectTransform parent, string value, float x, float y, float w, float h,
        float size, TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
    {
        var label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.gameObject.layer = parent.gameObject.layer;
        var rect = label.rectTransform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(w, h);
        label.text = value;
        label.richText = false;
        label.fontSize = size;
        label.alignment = alignment;
        label.color = Ivory;
        label.raycastTarget = false;
        return label;
    }

    private static Button ActionButton(RectTransform parent, string label, float x, float y, float width, Action action)
    {
        var rect = Box(parent, label, x, y, width, 34, Slate);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = rect.GetComponent<Image>();
        button.onClick.AddListener(() => action());
        Text(rect, label, 0, 0, width, 34, 17, TextAlignmentOptions.Center);
        return button;
    }
}
