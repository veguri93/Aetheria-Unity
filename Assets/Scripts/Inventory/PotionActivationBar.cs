using TMPro;
using UnityEngine;
using UnityEngine.UI;

// One non-interactive HUD strip. Packet 25 alone supplies the chat line.
public sealed class PotionActivationBar : MonoBehaviour
{
    private PotionSession state;
    private Image fill;
    private GameObject root;
    private TMP_Text caption;
    private int tenths = -1;
    private long request;

    internal static void Show(GameServerConnection owner, PotionSession state)
    {
        var view = owner.GetComponent<PotionActivationBar>();
        if (state.Activation == null)
        {
            if (view) view.enabled = false;
            return;
        }
        if (!view) view = owner.gameObject.AddComponent<PotionActivationBar>();
        if (!view.caption)
        {
            var stats = FindAnyObjectByType<PlayerStatsUI>(FindObjectsInactive.Include);
            var canvas = stats ? stats.GetComponentInParent<Canvas>(true) : null;
            if (!canvas) return;
            view.Build(canvas.rootCanvas.transform);
        }
        view.state = state;
        view.enabled = true;
        view.Update();
    }

    private static T Part<T>(string name, Transform parent, Vector2 size, Color color) where T : Graphic
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(T));
        obj.layer = parent.gameObject.layer;
        var g = obj.GetComponent<T>();
        g.rectTransform.SetParent(parent,false);
        g.rectTransform.sizeDelta = size;
        g.raycastTarget = false;
        g.color = color;
        return g;
    }

    private void Build(Transform canvas)
    {
        var gold = new Color(.77f,.57f,.27f);
        var rim = Part<Image>("Potion activation",canvas,new Vector2(436,54),gold);
        root = rim.gameObject;
        rim.rectTransform.anchorMin = rim.rectTransform.anchorMax = new Vector2(.5f,.21f);
        var panel = Part<Image>("Inset",rim.transform,new Vector2(432,50),new Color(.065f,.043f,.033f));
        caption = Part<TextMeshProUGUI>("Result",panel.transform,new Vector2(410,34),new Color(1,.85f,.58f));
        caption.alignment = TextAlignmentOptions.Center;
        caption.richText = false;
        caption.textWrappingMode = TextWrappingModes.NoWrap;
        caption.enableAutoSizing = true;
        caption.fontSizeMin = 12;
        caption.fontSizeMax = 20;
        caption.overflowMode = TextOverflowModes.Ellipsis;
        fill = Part<Image>("Activation",panel.transform,new Vector2(410,5),gold);
        fill.rectTransform.pivot = new Vector2(0,.5f);
        fill.rectTransform.anchoredPosition = new Vector2(-205,-18);
    }

    private void Update()
    {
        double now = PotionSession.Now;
        if (state == null || state != GameServerConnection.Potions ||
            state.Activation == null)
        {
            enabled = false;
            return;
        }
        root.SetActive(true);
        var use = state.Activation;
        float elapsed = Mathf.Clamp01((float)((now - use.Start) * 1000 / use.Duration));
        fill.rectTransform.sizeDelta = new Vector2(410 * elapsed,5);
        int n = Mathf.CeilToInt((1-elapsed) * use.Duration / 100);
        if (request == use.Request && tenths == n) return;
        tenths = n;
        request = use.Request;
        string name = state.Find(use.Template).Name;
        caption.text = n == 0 ? "Awaiting confirmation · " + name : $"{n / 10f:0.0}s  ·  Using {name}";
    }

    private void OnDisable()
    {
        if (root) root.SetActive(false);
        state = null;
        request = 0;
    }
    private void OnDestroy()
    {
        if (root) Destroy(root);
    }
}
