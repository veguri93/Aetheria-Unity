using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Presentation only. Fallback values are never inserted into either registry.
internal static class RegistryDisplay
{
    internal static ItemVisualDefinition DisplayItem(this ItemVisualDatabase db, int id) =>
        db && db.TryGet(id, out var item) ? item : ItemVisualDefinition.Unresolved(id);

    internal static SkillClientData DisplaySkill(this SkillDatabase db, int id) =>
        db && db.TryGetSkill(id, out var skill) ? skill : SkillClientData.Unresolved(id);

    private static Sprite neutral;
    internal static Sprite Neutral
    {
        get
        {
            if (neutral) return neutral;
            var texture = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            texture.hideFlags = HideFlags.HideAndDontSave;
            var edge = new Color32(169, 152, 118, 255);
            var slate = new Color32(46, 50, 57, 255);
            for (int y = 0; y < 32; y++)
            for (int x = 0; x < 32; x++)
            {
                int d = Mathf.Min(Mathf.Min(x, 31-x), Mathf.Min(y, 31-y));
                texture.SetPixel(x, y, d == 1 || (d > 1 && d < 5 && Mathf.Abs(x-15.5f)+Mathf.Abs(y-15.5f)>24) ? edge : slate);
            }
            texture.Apply(false, true);
            neutral = Sprite.Create(texture, new Rect(0, 0, 32, 32), new Vector2(.5f,.5f), 32, 0, SpriteMeshType.FullRect);
            neutral.name = "Unresolved content";
            neutral.hideFlags = HideFlags.HideAndDontSave;
            return neutral;
        }
    }

    internal static void Bind(Image image, Sprite sprite, int id, string prefix = "")
    {
        if (!image) return;
        image.sprite = sprite;
        var child = image.transform.Find("Template ID");
        bool needed = sprite && sprite == neutral && id > 0;
        if (child) child.gameObject.SetActive(needed);
        if (!needed) return;
        var text = child ? child.GetComponent<TextMeshProUGUI>() :
            new GameObject("Template ID", typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        if (!child)
        {
            var rect = text.rectTransform;
            rect.SetParent(image.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(2, 3);
            rect.offsetMax = new Vector2(-2, -2);
            text.raycastTarget = false;
            text.alignment = TextAlignmentOptions.Center;
            text.enableAutoSizing = true;
            text.fontSizeMin = 4;
            text.fontSizeMax = 13;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.color = new Color(1f, .91f, .73f);
        }
        text.text = prefix + id;
    }
}
