using System.Globalization;
using TMPro;
using UnityEngine;

/// <summary>Read-only Character Information view of existing authoritative client snapshots.</summary>
public sealed class CharacterInfoUI : MonoBehaviour
{
    [SerializeField] private TMP_Text nameValue,guildValue,levelValue,cpValue,hpValue,mpValue;
    [SerializeField] private TMP_Text mightValue,graceValue,aetherValue,resolveValue;
    [SerializeField] private TMP_Text physicalAttackValue,magicAttackValue,physicalDefenseValue,magicDefenseValue,attackSpeedValue,castingSpeedValue;
    [SerializeField] private TMP_Text accuracyValue,evasionValue,criticalRateValue,movementValue,pvpValue,pkValue;
    private PlayerStatsUI stats;
    private PlayerProgressUI progress;
    private LocalPlayer player;
    private RectTransform experienceFill;

    private void Awake()
    {
        if (!levelValue) return;
        levelValue.fontSizeMax = levelValue.fontSize;
        levelValue.fontSizeMin = 10;
        levelValue.enableAutoSizing = true;
        levelValue.textWrappingMode = TextWrappingModes.NoWrap;
        // Fit the existing gap between Level and the resource divider.
        var track = Bar(levelValue.rectTransform, "XP track", new Color(.18f,.14f,.09f));
        track.anchorMax = Vector2.right;
        track.offsetMin = new Vector2(0,-7);
        track.offsetMax = new Vector2(0,-3);
        experienceFill = Bar(track, "XP fill", new Color(.88f,.66f,.29f));
    }

    private static RectTransform Bar(RectTransform parent, string label, Color color)
    {
        var image = new GameObject(label, typeof(UnityEngine.UI.Image)).GetComponent<UnityEngine.UI.Image>();
        image.raycastTarget = false;
        image.color = color;
        var rect = image.rectTransform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect;
    }
    private void OnEnable()
    {
        stats=GetComponentInParent<PlayerStatsUI>();
        if(!stats)stats=FindAnyObjectByType<PlayerStatsUI>(FindObjectsInactive.Include);
        progress=FindAnyObjectByType<PlayerProgressUI>(FindObjectsInactive.Include);
        player=FindAnyObjectByType<LocalPlayer>(FindObjectsInactive.Include);
        if(stats)stats.Changed+=Refresh;
        if(progress)progress.Changed+=Refresh;
        if(player)player.GuildChanged+=OnGuild;
        Refresh();
    }
    private void OnDisable()
    {
        if(stats)stats.Changed-=Refresh;
        if(progress)progress.Changed-=Refresh;
        if(player)player.GuildChanged-=OnGuild;
    }
    private void OnGuild(string value)=>Refresh();
    public void Close()=>gameObject.SetActive(false);
    private static string Number(int? value)=>value.HasValue?value.Value.ToString(CultureInfo.InvariantCulture):"—";
    private static string Rating(double? value)=>value.HasValue?value.Value.ToString("F1",CultureInfo.InvariantCulture):"—";
    private static string Resource(bool known,int current,int maximum)=>known?current.ToString(CultureInfo.InvariantCulture)+" / "+maximum.ToString(CultureInfo.InvariantCulture):"— / —";
    private void Refresh()
    {
        if(!nameValue)return;
        string name=progress?progress.PlayerName:player?player.Name:string.Empty;
        nameValue.text=string.IsNullOrEmpty(name)?"—":name;
        guildValue.text=player&&!string.IsNullOrEmpty(player.GuildName)?player.GuildName:"—";
        decimal? fraction = progress ? progress.ExperienceFraction : null;
        string xp = fraction.HasValue
            ? (decimal.Truncate(fraction.Value * 10000m) / 100m).ToString("F2", CultureInfo.InvariantCulture) + "%"
            : "-";
        string sp = progress && progress.PointsDisabled ? "Disabled" :
            progress ? progress.SkillPoints?.ToString(CultureInfo.InvariantCulture) ?? "-" : "-";
        levelValue.text = $"{Number(progress?progress.Level:null)}    XP {xp}    SP {sp}";
        experienceFill.parent.gameObject.SetActive(fraction.HasValue);
        experienceFill.anchorMax = new Vector2((float)fraction.GetValueOrDefault(), 1);
        cpValue.text=Resource(stats&&stats.HasCombatPoints,stats?stats.CurrentCp:0,stats?stats.MaxCp:0);
        hpValue.text=Resource(stats&&stats.HasHealth,stats?stats.CurrentHp:0,stats?stats.MaxHp:0);
        mpValue.text=Resource(stats&&stats.HasMana,stats?stats.CurrentMp:0,stats?stats.MaxMp:0);
        mightValue.text=Number(stats?stats.Might:null);graceValue.text=Number(stats?stats.Grace:null);aetherValue.text=Number(stats?stats.Aether:null);resolveValue.text=Number(stats?stats.Resolve:null);
        bool known=stats&&stats.HasStats;
        physicalAttackValue.text=Number(known?stats.PhysicalAttack:(int?)null);magicAttackValue.text=Number(known?stats.MagicAttack:(int?)null);
        physicalDefenseValue.text=Number(known?stats.PhysicalDefense:(int?)null);magicDefenseValue.text=Number(known?stats.MagicDefense:(int?)null);
        attackSpeedValue.text=Number(known?stats.AttackSpeed:(int?)null);castingSpeedValue.text=Number(known?stats.CastingSpeed:(int?)null);
        accuracyValue.text=Rating(stats?stats.Accuracy:null);
        evasionValue.text=Rating(stats?stats.Evasion:null);
        // No authoritative final values exist for these fields yet. Never substitute template or client movement values.
        criticalRateValue.text=movementValue.text=pvpValue.text=pkValue.text="—";
    }
}
