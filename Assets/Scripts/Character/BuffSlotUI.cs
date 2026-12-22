using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

public class BuffSlotUI : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField]
    private Image _icon;

    [SerializeField]
    private Image _durationOverlay;

    private int _skillId;

    private double _expiresAt;
    internal int Index { get; private set; } = -1;
    internal int Stacks { get; private set; }
    internal int SourceId { get; private set; }
    internal string Kind { get; private set; }
    private SkillClientData definition;
    private TMP_Text header, timer;
    private int shown = -1;
    private bool hovered;
    private float _durationSeconds;

    public int SkillId =>
        _skillId;

    public float RemainingSeconds => Mathf.Max(0f, (float)(_expiresAt - PotionSession.Now));

    private void Awake()
    {
        if (_durationOverlay == null)
            return;

        _durationOverlay.type =
            Image.Type.Filled;

        _durationOverlay.fillMethod =
            Image.FillMethod.Radial360;

        _durationOverlay.fillOrigin =
            (int)Image.Origin360.Top;

        _durationOverlay.fillClockwise =
            true;

        _durationOverlay.fillAmount =
            0f;

        _durationOverlay.raycastTarget =
            false;
    }

    private void Update()
    {
        UpdateDurationVisual();
    }

    public void Initialize(
        int skillId,
        Sprite icon,
        int durationMilliseconds)
    {
        _skillId =
            skillId;

        if (_icon != null)
        {
            RegistryDisplay.Bind(_icon, icon, skillId);
        }

        if (_durationOverlay != null)
        {
            _durationOverlay.sprite =
                icon;

            _durationOverlay.preserveAspect =
                true;
        }

        Refresh(
            durationMilliseconds);
    }

    public void Refresh(
        int durationMilliseconds)
    {
        _durationSeconds =
            durationMilliseconds /
            1000f;

        _expiresAt =
            PotionSession.Now +
            _durationSeconds;

        UpdateDurationVisual();
    }

    internal void BindEffect(SkillClientData skill, int index, string kind, int ms,
        int stacks, int source, double receivedAt)
    {
        definition = skill;
        Index = index;
        Stacks = stacks;
        SourceId = source;
        Kind = kind;
        _durationSeconds = ms / 1000f;
        _expiresAt = receivedAt + ms / 1000d;
        if (!header)
        {
            header = Caption(1);
            timer = Caption(0);
            if (_durationOverlay) _durationOverlay.color = new Color(0, 0, 0, .35f);
        }
        string shortName = kind switch
        {
            "DamageOverTime" => "DoT", "RestoreOverTime" => "Regen",
            "Resistance" => "Resist", "Immunity" => "Immune", _ => kind
        };
        header.text = shortName;
        shown = -1;
        UpdateDurationVisual();
        if (hovered) ShowDetails();
    }

    private TMP_Text Caption(float edge)
    {
        var label = new GameObject(edge == 0 ? "Time" : "Effect", typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.gameObject.layer = gameObject.layer;
        var rect = label.rectTransform;
        rect.SetParent(transform, false);
        rect.anchorMin = new Vector2(0, edge);
        rect.anchorMax = new Vector2(1, edge);
        rect.pivot = new Vector2(.5f, edge);
        rect.sizeDelta = new Vector2(0, 11);
        rect.anchoredPosition = Vector2.zero;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.enableAutoSizing = true;
        label.fontSizeMin = 6;
        label.fontSizeMax = 10;
        label.raycastTarget = false;
        label.color = new Color(1, .93f, .75f);
        var shadow = label.gameObject.AddComponent<Shadow>();
        shadow.effectDistance = new Vector2(1, -1);
        shadow.effectColor = Color.black;
        return label;
    }

    public void OnPointerEnter(PointerEventData data)
    {
        if (definition == null) return;
        hovered = true;
        ShowDetails();
    }

    private CombatWire.Effect combatEffect;
    internal void BindSource(CombatWire.Effect effect)
    {
        combatEffect=effect;
        shown=-1;
        UpdateDurationVisual();
    }
    private void ShowDetails()
    {
        var source = combatEffect?.Source.Label ?? AdvancedEffects.PlayerLabel(SourceId);
        if(combatEffect?.Kind=="Absorb") source+="\nBarrier  "+combatEffect.Capacity;
        ItemTooltipUI.Instance?.ShowEffect(definition, (RectTransform)transform, Kind,
            $"Effect #{Index}   x{Stacks}\nSource  {source}\n{shown}s remaining");
    }

    public void OnPointerExit(PointerEventData data) => HideDetails();
    private void OnDisable() => HideDetails();

    private void HideDetails()
    {
        if (hovered && ItemTooltipUI.Instance) ItemTooltipUI.Instance.Hide();
        hovered = false;
    }

    private void UpdateDurationVisual()
    {
        int seconds = Mathf.CeilToInt(RemainingSeconds);
        if (timer && seconds != shown)
        {
            shown = seconds;
            timer.text = (Stacks > 1 ? $"x{Stacks} " : "") + seconds + "s";
            if (hovered) ShowDetails();
        }
        if (_durationOverlay == null)
            return;

        if (_durationSeconds <= 0f)
        {
            _durationOverlay.fillAmount =
                0f;

            return;
        }

        float normalizedRemaining =
            RemainingSeconds /
            _durationSeconds;

        _durationOverlay.fillAmount =
            Mathf.Clamp01(
                normalizedRemaining);
    }
}
