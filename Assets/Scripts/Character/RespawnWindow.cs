using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class RespawnWindow : MonoBehaviour
{
    public static RespawnWindow Instance { get; private set; }

    private readonly HashSet<string> seen = new();
    private RectTransform panel;
    private TMP_Text countdown;
    private Button accept, decline;
    private GameplayChannel owner;
    private string token;
    internal string PendingToken { get; private set; }
    internal void ResolveOffer(string value)
    {
        if(string.Equals(value,PendingToken,System.StringComparison.OrdinalIgnoreCase)) PendingToken=null;
        if(string.Equals(value,token,System.StringComparison.OrdinalIgnoreCase))
        {
            seen.Add(value);
            CloseOffer();
        }
    }
    internal void ResetCombatOffers() { PendingToken=null; seen.Clear(); CloseOffer(); }
    private double deadline;
    private int seconds;

    private void Awake()
    {
        Instance = this;
        gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void Show() => gameObject.SetActive(true);

    public void Hide()
    {
        CloseOffer();
        if(CombatSession.Current==null) seen.Clear();
        gameObject.SetActive(false);
    }

    public void RespawnVillage() => GameServerConnection.Instance?.SendRespawnRequest("Village");

    internal void Offer(GameplayChannel channel, string value, int source, int skill, double expires)
    {
        if (!channel.Open || !channel.MonsterSync || !LocalPlayer.Instance ||
            !LocalPlayer.Instance.TryGetComponent<PlayerHealth>(out var health) || !health.IsDead ||
            !seen.Add(value)) return;

        CloseOffer();
        if (expires <= PotionSession.Now) return;
        owner = channel;
        token = value;
        deadline = expires;
        seconds = -1;
        Show();
        transform.SetAsLastSibling();

        // The existing village panel stays centered and fully interactive below this one.
        panel = Box((RectTransform)transform, "Resurrection offer", 0, 78, 400, 140, new Color(.64f,.49f,.25f));
        panel.anchorMin = panel.anchorMax = new Vector2(.5f, 1);
        var body = Box(panel, "Inset", 0, 0, 396, 136, new Color(.065f,.074f,.096f));
        Label(body, "Resurrection", 47, 20, new Color(.97f,.8f,.49f));
        Label(body, AdvancedEffects.PlayerLabel(source) + " offers to revive you.", 20, 16, Color.white);
        countdown = Label(body, "", -4, 14, new Color(.82f,.78f,.69f));
        // Capture the particular channel and token. Superseded buttons cannot answer another offer.
        accept = Choice(body, "Accept", -91, new Color(.19f,.36f,.29f), () => Answer(channel, value, true));
        decline = Choice(body, "Decline", 91, new Color(.35f,.19f,.18f), () => Answer(channel, value, false));
        offerSkill = skill;
        RefreshTime();
    }

    private int offerSkill;
    private void Update()
    {
        if (token == null) return;
        if (!owner.Open || !GameServerConnection.Instance || !GameServerConnection.Instance.CanAnswerOffer(owner))
        {
            CloseOffer();
            return;
        }
        RefreshTime();
    }

    private void RefreshTime()
    {
        int left = Mathf.CeilToInt((float)(deadline - PotionSession.Now));
        if (left <= 0) { CloseOffer(); return; }
        if (left == seconds) return;
        seconds = left;
        countdown.text = $"{SkillPresentation.Name(offerSkill)}    ·    {left}s remaining";
    }

    private void Answer(GameplayChannel channel, string value, bool yes)
    {
        if (channel != owner || value != token) return;
        var connection = GameServerConnection.Instance;
        bool valid = PotionSession.Now < deadline && connection && connection.CanAnswerOffer(channel);
        CloseOffer();
        if (valid)
        {
            if(channel.Capabilities.Presentation) PendingToken=value;
            connection.SendResurrectionAnswer(channel, value, yes);
        }
    }

    internal void CloseOffer()
    {
        owner = null;
        token = null;
        deadline = 0;
        if (!panel) return;
        accept.interactable = decline.interactable = false;
        panel.gameObject.SetActive(false);
        Destroy(panel.gameObject);
        panel = null;
        countdown = null;
        accept = decline = null;
    }

    private static RectTransform Box(RectTransform parent, string name, float x, float y, float width, float height, Color color)
    {
        var image = new GameObject(name, typeof(Image)).GetComponent<Image>();
        image.gameObject.layer = parent.gameObject.layer;
        image.color = color;
        var rect = image.rectTransform;
        rect.SetParent(parent, false);
        rect.anchoredPosition = new Vector2(x,y);
        rect.sizeDelta = new Vector2(width,height);
        return rect;
    }

    private static TMP_Text Label(RectTransform parent, string text, float y, int size, Color color)
    {
        var label = new GameObject("Label", typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.gameObject.layer = parent.gameObject.layer;
        label.rectTransform.SetParent(parent, false);
        label.rectTransform.anchoredPosition = new Vector2(0,y);
        label.rectTransform.sizeDelta = new Vector2(parent.sizeDelta.x-12,26);
        label.richText = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.enableAutoSizing = true;
        label.fontSizeMin = 10;
        label.fontSizeMax = size;
        label.color = color;
        label.text = text;
        return label;
    }

    private static Button Choice(RectTransform parent, string text, int x, Color color, UnityEngine.Events.UnityAction click)
    {
        var rect = Box(parent, text, x, -41, 168, 36, color);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = rect.GetComponent<Image>();
        button.onClick.AddListener(click);
        Label(rect, text, 0, 17, new Color(1,.92f,.76f));
        return button;
    }
}
