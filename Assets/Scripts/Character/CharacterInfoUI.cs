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
    private RectTransform details, toggle;
    private TMP_Text caption, labels, values;
    private int page;
    private static readonly string[] Names = {
        "Max HP","Max MP","Max CP","Physical attack","Magical attack","Physical defense","Magical defense",
        "Attack speed","Casting speed","Accuracy","Evasion","Physical critical chance","Physical critical damage",
        "Magical critical chance","Magical critical damage","Shield block chance","Shield defense","Block reduction",
        "HP regeneration","MP regeneration","CP regeneration","Movement speed","Attack range","Attack interval",
        "Skill reuse duration","Might","Grace","Aether","Resolve","Outgoing damage","Outgoing factor","Incoming damage",
        "Incoming factor","Healing done","Healing done factor","Healing received","Healing received factor"
    };
    internal static string Format(int i,double? number)
    {
        if (number is not double v) return "-";
        string unit = i switch {
            14 or 16 or 18 or 20 => "%",
            15 or 17 or 27 or 33 or 35 or 37 or 39 => "x",
            21 or 22 or 23 => " /s", 24 => " u/s", 25 => " u", 26 => " ms", _ => ""
        };
        if(unit=="%") v*=100;
        return v.ToString("G8",CultureInfo.InvariantCulture)+unit;
    }

    private TMP_Text Label(RectTransform parent,string title,TextAlignmentOptions alignment)
    {
        var text = new GameObject(title,typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        text.rectTransform.SetParent(parent,false);
        text.rectTransform.anchorMin=Vector2.zero;
        text.rectTransform.anchorMax=Vector2.one;
        text.rectTransform.offsetMin=text.rectTransform.offsetMax=Vector2.zero;
        text.font=levelValue.font;
        text.fontSize=15;
        text.alignment=alignment;
        text.raycastTarget=false;
        text.textWrappingMode=TextWrappingModes.NoWrap;
        return text;
    }

    private void ShowRatings()
    {
        var r=GameServerConnection.Instance?.Views?.Ratings;
        if(r==null) page=0;
        if(!toggle && r!=null)
        {
            details=Bar((RectTransform)transform,"Final ratings",new Color(.065f,.075f,.09f,1));
            details.offsetMin=new Vector2(10,8);
            details.offsetMax=new Vector2(-10,-66);
            details.GetComponent<UnityEngine.UI.Image>().raycastTarget=true;
            labels=Label(details,"Rating names",TextAlignmentOptions.MidlineLeft);
            values=Label(details,"Final values",TextAlignmentOptions.MidlineRight);
            labels.margin=values.margin=new Vector4(12,0,12,0);
            labels.lineSpacing=values.lineSpacing=18;
            values.color=new Color(1,.83f,.51f);
            toggle=Bar((RectTransform)transform,"Cycle ratings",new Color(.31f,.24f,.15f));
            toggle.anchorMin=toggle.anchorMax=Vector2.up;
            toggle.anchoredPosition=new Vector2(68,-32);
            toggle.sizeDelta=new Vector2(106,30);
            var image=toggle.GetComponent<UnityEngine.UI.Image>();
            image.raycastTarget=true;
            var button=toggle.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic=image;
            button.onClick.AddListener(()=>{page=(page+1)%3; ShowRatings();});
            caption=Label(toggle,"Page",TextAlignmentOptions.Center);
        }
        if(toggle) toggle.gameObject.SetActive(r!=null);
        if(details) details.gameObject.SetActive(page!=0);
        if(r==null) return;
        caption.text=page==0?"Ratings >":page==1?"More >":"Overview";
        if(page!=0)
        {
            int start=page==1?3:22, end=page==1?22:40;
            var lines=new string[end-start];
            for(int i=start;i<end;i++) lines[i-start]=Format(i,r[i]);
            labels.text=string.Join("\n",Names,start-3,end-start);
            values.text=string.Join("\n",lines);
        }
        TMP_Text[] fields={physicalAttackValue,magicAttackValue,physicalDefenseValue,magicDefenseValue,
            attackSpeedValue,castingSpeedValue,accuracyValue,evasionValue,criticalRateValue};
        for(int i=0;i<fields.Length;i++) fields[i].text=Format(i+6,r[i+6]);
        movementValue.text=Format(24,r[24]);
        mightValue.text=Format(28,r[28]); graceValue.text=Format(29,r[29]);
        aetherValue.text=Format(30,r[30]); resolveValue.text=Format(31,r[31]);
        hpValue.text=Number(stats&&stats.HasHealth?stats.CurrentHp:(int?)null)+" / "+Format(3,r[3]);
        mpValue.text=Number(stats&&stats.HasMana?stats.CurrentMp:(int?)null)+" / "+Format(4,r[4]);
        cpValue.text=Number(stats&&stats.HasCombatPoints?stats.CurrentCp:(int?)null)+" / "+Format(5,r[5]);
    }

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
        CharacterViews.RatingsChanged+=Refresh;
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
        CharacterViews.RatingsChanged-=Refresh;
        page=0;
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
        criticalRateValue.text=movementValue.text=pvpValue.text=pkValue.text="—";
        ShowRatings();
    }
}
