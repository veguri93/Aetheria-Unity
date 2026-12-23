using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class OwnedPanel : MonoBehaviour
{
    internal static readonly string[] Orders={"Follow","Stay","Attack","Assist","Defend","Passive","Return","Dismiss"};
    static readonly Color Gold=new(.94f,.79f,.49f);
    static readonly Color Ink=new(.074f,.064f,.075f,.96f);
    OwnedRegistry registry;
    OwnedActor bound;
    RectTransform frame;
    TMP_Text title,mode,vitals,notice;
    Image hp,mp;
    Button prev,next;
    readonly Dictionary<string,Button> buttons=new();
    double refreshAt;
    TMP_Text description,feedback,ability,restriction,timers;
    Image badge,icon;
    Button earlier,later;
    int index,shown;
    SkillDatabase skills;
    void BuildDetails(float y)
    {
        if(!description)
        {
            skills=FindAnyObjectByType<SkillsWindowUI>(FindObjectsInactive.Include)?.Database;
            description=Label(frame,"Description",0,234,13);
            feedback=Label(frame,"Order result",0,234,14);
            ability=Label(frame,"Ability",0,152,14);
            timers=Label(frame,"Timing",0,234,13);
            restriction=Label(frame,"Restrictions",0,234,13);
            badge=Box(frame,"Template",-77,8,19,19,Color.white);
            title.rectTransform.sizeDelta=new Vector2(128,22);
            icon=Box(frame,"Skill",-75,0,18,18,Color.white);
            earlier=Make("‹",-108,0,26,()=>index--);
            later=Make("›",108,0,26,()=>index++);
        }
        void Place(Component c,float x,float dy)=>((RectTransform)c.transform).anchoredPosition=new Vector2(x,-y-dy);
        Place(description,0,0);Place(feedback,0,21);
        Place(earlier,-108,46);Place(later,108,46);Place(icon,-75,49);
        Place(ability,12,47);Place(timers,0,72);Place(restriction,0,94);
        index=shown=0;
        badge.sprite=OwnedRegistry.Asset<Sprite>(bound.Definition.Text("iconKey"))??RegistryDisplay.Neutral;
        description.text=bound.Spawn.Kind+"   "+bound.Definition.Text("description");
    }
    void Details()
    {
        feedback.text=registry.Feedback??"";
        var a=bound.Availability;
        var list=bound.Definition.ValueKind==System.Text.Json.JsonValueKind.Object?
            bound.Definition.GetProperty("abilities"):default;
        int count=a?.Rows.Length??(list.ValueKind==System.Text.Json.JsonValueKind.Array?list.GetArrayLength():0);
        earlier.interactable=later.interactable=count>1;
        icon.enabled=count>0;
        if(count==0)
        {
            ability.text=a==null?"Awaiting ability state":"No abilities";
            timers.text=restriction.text="";
            return;
        }
        index=(index%count+count)%count;
        int id=a==null?list[index].GetProperty("id").GetInt32():a.Rows[index].Skill;
        if(shown!=id) { icon.sprite=skills.DisplaySkill(id).Icon;shown=id; }
        string target="";
        if(list.ValueKind==System.Text.Json.JsonValueKind.Array)
            foreach(var spec in list.EnumerateArray())
                if(spec.GetProperty("id").GetInt32()==id)
                {
                    target=spec.Text("target")+(spec.GetProperty("friendly").GetBoolean()?" (allies)":"");
                    break;
                }
        ability.text=$"{index+1}/{count}  {SkillPresentation.Name(id)}  {target}";
        if(a==null){timers.text="Awaiting availability";restriction.text="";return;}
        var row=a.Rows[index];
        double elapsed=PotionSession.Now-a.Time;
        string Left(int ms)=>Math.Max(0,ms/1000d-elapsed).ToString("0.0")+"s";
        timers.text=$"MP {row.Cost} of {a.Mp}/{a.MaxMp}   Reuse {Left(row.Ms)}   Gate {Left(a.Next)}";
        restriction.text=row.Flags==0?"No reported restrictions":row.Flags.ToString();
        if(a.Action!=0) notice.text=$"Casting  {SkillPresentation.Name(a.Skill)}  {Left(a.Remaining)}";
    }
    internal static OwnedPanel Create(OwnedRegistry registry)
    {
        var stats=FindAnyObjectByType<PlayerStatsUI>(FindObjectsInactive.Include);
        var canvas=stats?stats.GetComponentInParent<Canvas>(true)?.rootCanvas:null;
        if(!canvas) return null;
        var panel=Box(canvas.transform,"Owned entities",0,0,262,250,new Color(.59f,.45f,.24f)).gameObject.AddComponent<OwnedPanel>();
        panel.registry=registry;
        panel.Build();
        return panel;
    }
    static Image Box(Transform parent,string name,float x,float y,float w,float h,Color color)
    {
        var image=new GameObject(name,typeof(Image)).GetComponent<Image>();
        image.gameObject.layer=parent.gameObject.layer;
        var r=image.rectTransform;
        r.SetParent(parent,false);
        r.pivot=r.anchorMin=r.anchorMax=new Vector2(.5f,1);
        r.sizeDelta=new Vector2(w,h);
        r.anchoredPosition=new Vector2(x,-y);
        image.color=color;
        return image;
    }
    TMP_Text Label(Transform parent,string name,float y,float width,int size)
    {
        var label=new GameObject(name,typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.gameObject.layer=parent.gameObject.layer;
        var r=label.rectTransform;
        r.SetParent(parent,false);
        r.pivot=r.anchorMin=r.anchorMax=new Vector2(.5f,1);
        r.anchoredPosition=new Vector2(0,-y);
        r.sizeDelta=new Vector2(width,22);
        label.alignment=TextAlignmentOptions.Center;
        label.enableAutoSizing=true;label.fontSizeMin=9;label.fontSizeMax=size;
        label.richText=false;label.raycastTarget=false;label.textWrappingMode=TextWrappingModes.NoWrap;
        label.color=Gold;
        return label;
    }
    Button Make(string name,float x,float y,float w,Action click)
    {
        var img=Box(frame,name,x,y,w,25,name=="Dismiss"?new Color(.39f,.17f,.14f):new Color(.24f,.19f,.14f));
        var button=img.gameObject.AddComponent<Button>();
        button.targetGraphic=img;
        var colors=button.colors;
        colors.highlightedColor=new Color(1.4f,1.35f,1.27f);
        colors.disabledColor=new Color(.42f,.42f,.42f,.7f);
        button.colors=colors;
        Label(img.transform,"Caption",1,w-6,14).text=name;
        button.onClick.AddListener(()=>click());
        return button;
    }
    Image Gauge(int y,Color color)
    {
        var gauge=Box(frame,"Resource",0,y,228,6,new Color(.25f,.22f,.19f));
        var fill=Box(gauge.transform,"Value",0,0,228,6,color);
        fill.rectTransform.anchorMin=fill.rectTransform.anchorMax=fill.rectTransform.pivot=Vector2.up;
        return fill;
    }
    void Build()
    {
        var r=(RectTransform)transform;
        r.anchorMin=r.anchorMax=new Vector2(1,.5f);
        r.pivot=new Vector2(1,.5f);
        r.anchoredPosition=new Vector2(-18,0);
        gameObject.AddComponent<PersistentUIPosition>().UseKeyBeforeStart("Aetheia.UI.OwnedPanel.position.v1");
        frame=Box(transform,"Inset",0,2,258,246,Ink).rectTransform;
        prev=Make("<",-108,7,28,()=>Step(-1));
        next=Make(">",108,7,28,()=>Step(1));
        title=Label(frame,"Active entity",8,182,16);
        mode=Label(frame,"Mode",34,238,14);
        vitals=Label(frame,"Vitals",58,238,14);vitals.color=Color.white;
        hp=Gauge(82,new Color(.75f,.21f,.17f));
        mp=Gauge(92,new Color(.22f,.51f,.8f));
        notice=Label(frame,"Model and action",101,238,13);
    }
    void Step(int d)
    {
        var all=registry.Mine;
        if(all.Count>1) registry.Select(all[(Index()+d+all.Count)%all.Count]);
    }
    int Index()
    {
        for(int i=0;i<registry.Mine.Count;i++) if(registry.Mine[i]==registry.Selected) return i;
        return 0;
    }
    void Update()
    {
        if(PotionSession.Now>=refreshAt) Refresh();
    }
    internal void Refresh()
    {
        refreshAt=PotionSession.Now+.1;
        var unit=registry.Selected;
        gameObject.SetActive(unit);
        if(!unit)
        {
            bound=null;
            foreach(var b in buttons.Values) { b.onClick.RemoveAllListeners();Destroy(b.gameObject); }
            buttons.Clear();
            return;
        }
        if(bound!=unit)
        {
            bound=unit;
            foreach(var b in buttons.Values){ b.gameObject.SetActive(false); Destroy(b.gameObject); }
            buttons.Clear();
            bool mobile=unit.Spawn.Mobile;
            float height=mobile?250:160;
            if(registry.Engineering)
            {
                BuildDetails(height-5);
                height+=119;
            }
            ((RectTransform)transform).sizeDelta=new Vector2(262,height);
            frame.sizeDelta=new Vector2(258,height-4);
            foreach(string order in Orders)
            {
                if(!unit.Supports(order)) continue;
                int i=buttons.Count;
                buttons[order]=Make(order,mobile?(i%2==0?-58:58):0,126+29*(i/2),mobile?111:228,()=>{
                    if(bound!=unit || !unit) return;
                    var target=order=="Attack"?TargetManager.Instance?.CurrentTarget:null;
                    registry.Submit(unit,order,target);
                });
            }
        }
        prev.interactable=next.interactable=registry.Mine.Count>1;
        title.text=$"{unit.Name}    {Index()+1}/{registry.Mine.Count}";
        var state=unit.State;
        int left=(int)Math.Ceiling(unit.Remaining);
        mode.text=$"{state.Mode}   /   {left/60}:{left%60:00}   /   "+(unit.Spawn.Destructible?"Destructible":"Protected");
        vitals.text=$"HP  {state.Hp}/{state.MaxHp}      MP  {state.Mp}/{state.MaxMp}";
        hp.rectTransform.sizeDelta=new Vector2(228f*state.Hp/state.MaxHp,6);
        mp.rectTransform.sizeDelta=new Vector2(state.MaxMp==0?0:228f*state.Mp/state.MaxMp,6);
        var cast=CombatSession.Current?.Cast("U",unit.ObjectId);
        int skill=cast?.Skill??unit.LegacyCast?.Skill??0;
        var attempt=unit.LastAttempt;
        notice.text=skill>0?"Casting  "+SkillPresentation.Name(skill):
            attempt!=null && PotionSession.Now-attempt.Received<1.25?
                (attempt.Event=="trigger"?"Triggered  ":"Attempted  ")+SkillPresentation.Name(attempt.Skill):
            (unit.Fallback?"Missing model #":"Model #")+unit.Spawn.Model+"   /   Template #"+unit.Spawn.Template;
        if(registry.Engineering) Details();
        foreach(var pair in buttons)
        {
            var target=pair.Key=="Attack"?TargetManager.Instance?.CurrentTarget:null;
            pair.Value.interactable=registry.CanOrder(unit,pair.Key,target,out _,out _);
        }
    }
}
