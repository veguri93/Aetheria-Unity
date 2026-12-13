using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Shared by inventory and shortcuts. Slot reuse never changes a deadline.
[DisallowMultipleComponent]
public sealed class PotionSlotFeedback : MonoBehaviour
{
    private Image shade;
    private TMP_Text label;
    private int template, seconds;
    private bool shortcut, missing;
    private Sprite radialSprite;

    internal static bool IsPotion(int id) => GameServerConnection.Potions?.Find(id) != null ||
        id == 2001 || id == 2002 || id == 2005 || id == 2006;

    internal void Bind(int id, bool onBar = false)
    {
        template = id;
        shortcut = onBar;
        enabled = true;
        InventoryChanged();
    }

    private void Awake()
    {
        shade = new GameObject("Potion status", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        Stretch(shade.rectTransform, transform);
        // Filled images require a sprite. Use the engine's shared white texture
        // so transparent icon pixels and editor-only skins cannot mask the arc.
        shade.sprite = radialSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0,0,1,1), new Vector2(.5f,.5f),
            1, 0, SpriteMeshType.FullRect);
        shade.type = Image.Type.Filled;
        shade.fillMethod = Image.FillMethod.Radial360;
        shade.fillOrigin = (int)Image.Origin360.Top;
        shade.color = new Color(.02f,.012f,.01f,.75f);
        shade.raycastTarget = false;

        // Separate from the radial image so the digits stay legible near expiry.
        label = new GameObject("Countdown", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        Stretch(label.rectTransform, transform);
        label.rectTransform.offsetMin = new Vector2(1,6);
        label.alignment = TextAlignmentOptions.Center;
        label.enableAutoSizing = true;
        label.fontSizeMin = 8;
        label.fontSizeMax = 20;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.fontStyle = FontStyles.Bold;
        label.color = new Color(1f,.89f,.61f);
        label.raycastTarget = false;
        label.outlineColor = new Color32(12, 6, 1, 255);
        label.outlineWidth = .28f;
    }

    private static void Stretch(RectTransform child, Transform parent)
    {
        child.gameObject.layer = parent.gameObject.layer;
        child.SetParent(parent, false);
        child.anchorMin = Vector2.zero;
        child.anchorMax = Vector2.one;
        child.offsetMin = child.offsetMax = Vector2.zero;
    }

    private void OnDestroy()
    {
        if (radialSprite) Destroy(radialSprite);
    }

    private void OnEnable()
    {
        ClientInventory.Changed += InventoryChanged;
        InventoryChanged();
    }
    private void InventoryChanged()
    {
        missing = shortcut && !ClientInventory.TryGetItemByItemId(template, out _);
        Update();
    }
    private void OnDisable()
    {
        ClientInventory.Changed -= InventoryChanged;
        if (shade) shade.enabled = false;
        if (label) label.enabled = false;
        seconds = 0;
    }

    private void Update()
    {
        if (!shade || !isActiveAndEnabled) return;
        var state = GameServerConnection.Potions;
        float fraction = 0;
        int left = state == null ? 0 : state.Countdown(template, PotionSession.Now, out fraction);
        string text = null;
        if (left > 0)
            text = left == seconds ? label.text : left.ToString();
        else if (state != null && missing) text = "Empty";
        seconds = left;
        shade.enabled = label.enabled = text != null;
        if (text == null) return;
        shade.fillAmount = left > 0 ? fraction : 1;
        if (label.text != text) label.text = text;
    }
}
