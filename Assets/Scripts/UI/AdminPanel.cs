using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class AdminPanel : MonoBehaviour
{
    const float W=334,Body=396;
    static readonly Color Ink=new Color32(23,23,27,255), Paper=new Color32(239,228,204,255),
        Gold=new Color32(238,193,118,255), Muted=new Color32(182,177,166,255),
        Bronze=new Color32(105,77,45,255), Slate=new Color32(48,49,54,255), Teal=new Color32(36,80,75,255),
        Red=new Color32(117,52,42,255);
    AdminSession session;
    Canvas canvas;
    RectTransform window,content;
    ScrollRect scroll;
    float y;
    int tab;
    string section="",dropdown;
    bool dirty,resetScroll;
    readonly Dictionary<string,string> inputs=new();
    JsonElement character,page,npc;
    string list="",summary="",prompt;
    Action confirmed;
    int template,grant,skill,localPage;
    ITargetable target;
    int targetId;
    bool targetDead;
    PublicMetadata Metadata=>EquipmentDetails.Catalog;
    static ITargetable Target=>TargetManager.Instance ? TargetManager.Instance.CurrentTarget:null;
    static bool Live(ITargetable t)=>t is Component c && c && c.gameObject.activeInHierarchy;
    internal bool Visible=>window && window.gameObject.activeInHierarchy;
    internal void Bind(AdminSession owner)
    {
        session=owner;
        owner.Changed=Refresh;
        owner.ResetView=ResetView;
    }
    void ResetView()
    {
        character=npc=default;target=null;tab=0;section="";
        inputs.Clear();ClearPage();prompt=null;confirmed=null;template=grant=skill=0;
        Dismiss();if(dialog)dialog.gameObject.SetActive(false);
        if(window)window.gameObject.SetActive(false);
        dirty=true;
    }
    void ClearPage()
    {
        page=default;list=summary="";dropdown=null;localPage=0;resetScroll=true;
    }
    void Refresh(){dirty=true;if(!session.Open && window)window.gameObject.SetActive(false);}
    internal void Shutdown()
    {
        enabled=false;
        if(canvas) Destroy(canvas.gameObject);
    }
    void OnDestroy(){if(canvas)Destroy(canvas.gameObject);}
    void LateUpdate()
    {
        if(!session.Open)return;
        var current=Target;
        if(!Live(current))current=null;
        bool dead=current is Monster m && m.IsDead;
        if(!ReferenceEquals(target,current) || targetId!=(current?.ObjectId??0) || targetDead!=dead)
        {
            target=current;targetId=current?.ObjectId??0;targetDead=dead;
            npc=default;
            dirty=true;
        }
        if(dirty)Draw();
        if(!window)return;
        Fit(window);
        if(dialog && dialog.gameObject.activeSelf)Fit(dialog);
        if(saved!=window.anchoredPosition && UnityEngine.InputSystem.Mouse.current?.leftButton.isPressed!=true)
        {
            saved=window.anchoredPosition;
            if(!Application.isEditor || !UnityEditorFixture())
            {
                PlayerPrefs.SetFloat(PosKey+"X",saved.x);PlayerPrefs.SetFloat(PosKey+"Y",saved.y);
            }
        }
    }
    static bool UnityEditorFixture()
    {
#if UNITY_EDITOR
        return AdminChecks.Running;
#else
        return false;
#endif
    }
    static RectTransform Box(Transform parent,string name,float x,float top,float width,float height,Color color)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(Image));
        var r=(RectTransform)go.transform;r.SetParent(parent,false);
        r.pivot=r.anchorMin=r.anchorMax=new Vector2(0,1);
        r.anchoredPosition=new Vector2(x,-top);r.sizeDelta=new Vector2(width,height);
        var image=go.GetComponent<Image>();image.color=color;image.raycastTarget=color.a>0;
        return r;
    }
    static TMP_Text Label(Transform parent,string value,float x,float top,float width,float height,float size,Color color,bool center=false)
    {
        var go=new GameObject("Text",typeof(RectTransform),typeof(TextMeshProUGUI));
        var t=go.GetComponent<TextMeshProUGUI>();var r=t.rectTransform;r.SetParent(parent,false);
        r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);r.anchoredPosition=new Vector2(x,-top);r.sizeDelta=new Vector2(width,height);
        t.font=TMP_Settings.defaultFontAsset;t.text=value;t.richText=false;t.raycastTarget=false;t.fontSize=size;
        t.color=color;t.alignment=center?TextAlignmentOptions.Center:TextAlignmentOptions.MidlineLeft;
        return t;
    }
    Button ButtonAt(Transform parent,string name,float x,float top,float width,Action click,Color color,bool always=false)
    {
        float height=parent==window || parent.name=="Title"?23:29;
        var r=Box(parent,name,x,top,width,height,color);
        var b=r.gameObject.AddComponent<Button>();b.targetGraphic=r.GetComponent<Image>();
        b.interactable=always || !session.Busy;
        var colors=b.colors;colors.highlightedColor=new Color(1.25f,1.2f,1.1f);colors.colorMultiplier=1.12f;
        b.colors=colors;b.navigation=new Navigation{mode=Navigation.Mode.None};
        b.onClick.AddListener(()=>{if(always || !session.Busy)click();});
        var text=Label(r,name,2,0,width-4,height,height==23?12:13,Paper,true);
        text.enableAutoSizing=true;text.fontSizeMin=10;text.fontSizeMax=text.fontSize;
        return b;
    }
    string tool="";
    RectTransform dialog;
    int revision;
    const string PosKey="Aetheia.GM.";
    Vector2 saved;
    void Go(int t,string area)
    {
        tab=t;section=area;tool=area;ClearPage();dirty=true;
    }
    void Dismiss()
    {
        revision++;section=tool="";confirmed=null;prompt=null;ClearPage();dirty=true;
    }
    void Show(string area,string title)
    {
        Dismiss();section=area;tool=title;
    }
    void Grid()
    {
        int count=0;
        void Add(string command,string title,Action click,bool? state=null)
        {
            if(!session.Can(command))return;
            int slot=count++;
            var button=ButtonAt(window,title,7+slot%3*108,59+slot/3*27,104,click,state==true?Teal:Slate);
            if(state.HasValue)
            {
                var label=button.GetComponentInChildren<TMP_Text>();
                label.fontSize=11;
                label.text=title+" "+(state.Value?"ON":"OFF");
                label.color=state.Value?Color.white:Muted;
            }
        }
        void Toggle(string command,string title,bool value)=>Add(command,title,()=>Request(command+(value?" off":" on")),value);
        void OnlineList()=>Add("online","Online Players",()=>{Show("Online players","Online Players");FetchPage("online",1);});
        void Inspect(string title)
        {
            if(tab==0 && Target is RemotePlayer or LocalPlayer && Live(Target))
            {
                if(!session.Can("inspect")){Warn("Player inspection unavailable.");return;}
                Show("Profile","Profile");SelectCharacter(Target.Name,false,false,title=="Kill Target");return;
            }
            if(!session.Can("npc")){Warn("Select a player.");return;}
            Show("World target",title);
            if(title!="Respawn" && Live(Target) && Target is Monster or Npc)InspectNpc(Target.ObjectId,Target);
        }
        if(tab==0)
        {
            Toggle("invul","Invincible",session.God);Toggle("invisible","Invisible",session.Hidden);Toggle("mp","Unlimited MP",session.FreeMp);
            Add("heal","Heal Self",()=>Request("heal"));Add("res","Revive Self",()=>Request("res"));
            if(session.Can("npc") || session.Can("inspect"))Add("kill","Kill Target",()=>Inspect("Kill Target"));
            foreach(var pair in new[]{("teleport","Teleport"),("goto","Go To"),("summon","Summon")})
                Add(pair.Item1,pair.Item2,()=>Show("Teleport",pair.Item2));
            Add("coords","Coordinates",()=>{Show("Teleport","Coordinates");Coordinates();});
            Add(session.Can("npc")?"npc":"inspect","Inspect",()=>Inspect("Inspect"));OnlineList();
        }
        if(tab==1 && (session.Can("inspect") || session.Can("record")))
        {
            void Player(string key,string title,string area)
            {
                Add(key,title,()=>{
                    Show(area,title);
                    if(!Selected)return;
                    if(area=="Profile" && key!="inspect" && key!="record"){if(Access<session.Level)Mutate(key);else Warn("Select a lower-level character.");return;}
                    if(Online && key is "inventory" or "equipment" or "skills" or "warehouse" or "quests")
                        FetchPage(key+" "+Who,1);
                });
            }
            Player(session.Can("inspect")?"inspect":"record","Select Player","Profile");
            if(session.Can("record")){
                Player("level","Set Level","Progression");Player("class","Set Class","Progression");
                Player("gender","Set Gender","Progression");Player("rename","Set Name","Progression");
                Player("xp","Set XP","Progression");Player("sp","Set SP","Progression");
            }
            if(session.Can("inspect")){
                Player("inventory","Inventory","Items");Player("equipment","Equipment","Items");
                Player("skills","Skills","Skills");Player("warehouse","Warehouse","Warehouse");Player("quests","Quests","Quests");
                Player("healplayer","Heal","Profile");Player("resplayer","Revive","Profile");
            }
            if(session.Can("record")){
                Player("additem","Add Item","Items");Player("removeitem","Remove Item","Items");
                Player("grantskill","Add Skill","Skills");Player("removeskill","Remove Skill","Skills");
            }
            Player("kick","Kick","Moderation");Player("mute","Mute","Moderation");Player("unmute","Unmute","Moderation");
            Player(session.Can("ban")?"ban":"permban","Ban","Moderation");Player("unban","Unban","Moderation");
            Player("access","Access Level","Access");
        }
        if(tab==2)
        {
            void CatalogWindow(string title)
            {
                Show("Spawn NPC",title);inputs["query"]="";template=0;inputs.Remove("templateName");
                if(session.Can("npcs"))FetchPage("npcs all",1);
            }
            Add("spawn","Spawn",()=>CatalogWindow("Spawn"));
            if(session.Can("npc")){
                Add("delete","Delete",()=>Inspect("Delete"));Add("kill","Kill",()=>Inspect("Kill"));
                Add("respawn","Respawn",()=>Inspect("Respawn"));Add("npc","Inspect",()=>Inspect("Inspect"));
            }
            Add("npcs","NPC List",()=>CatalogWindow("NPC List"));
        }
        if(tab==3)
        {
            Add("announce","Announce",()=>Show("Announcement","Announce"));OnlineList();
            string logs=new[]{"history","lowerlogs","logs"}.FirstOrDefault(session.Can);
            if(logs!=null)Add(logs,"Admin Logs",()=>{Show("History","Admin Logs");History(logs);});
        }
        float bottom=59+27*Mathf.Max(1,(count+2)/3);
        if(count==0)Label(window,"No available actions",10,59,310,23,12,Muted,true);
        window.sizeDelta=new Vector2(W,bottom+29);
        Box(window,"Rule",7,bottom+1,W-14,1,Bronze);
        var text=tab==1 && Selected?Who+"  #"+ID+(Online?" (online)":" (offline)"):Live(target)?target.Name+"  #"+targetId:"None";
        var footer=Label(window,"Target: "+text,10,bottom+2,W-20,25,12,Gold);
        footer.textWrappingMode=TextWrappingModes.NoWrap;footer.overflowMode=TextOverflowModes.Ellipsis;
    }
    static void Fit(RectTransform r)
    {
        float scale=Mathf.Clamp(Mathf.Min((Screen.width-8)/r.sizeDelta.x,(Screen.height-8)/r.sizeDelta.y),.1f,1);
        r.localScale=Vector3.one*scale;
        var half=new Vector2(Screen.width,Screen.height)*.5f-Vector2.one*4;
        var size=r.sizeDelta*scale;
        r.anchoredPosition=Vector2.Min(new Vector2(half.x-size.x,half.y),
            Vector2.Max(new Vector2(-half.x,size.y-half.y),r.anchoredPosition));
    }
    RectTransform Frame(string name,float width,Vector2 pos)
    {
        var r=Box(canvas.transform,name,0,0,width,100,Ink);
        r.anchorMin=r.anchorMax=new Vector2(.5f,.5f);r.anchoredPosition=pos;
        var edge=r.gameObject.AddComponent<Outline>();edge.effectColor=Bronze;edge.effectDistance=new Vector2(1,-1);
        return r;
    }
    static void Empty(RectTransform r)
    {
        foreach(Transform child in r){child.gameObject.SetActive(false);Destroy(child.gameObject);}
    }
    RectTransform Title(RectTransform r,string title,Action close)
    {
        float w=r.sizeDelta.x;
        var bar=Box(r,"Title",0,0,w,28,new Color32(48,38,29,255));
        bar.gameObject.AddComponent<DraggableWindow>().SetWindow(r);
        Label(bar,title,9,0,w-42,28,14,Gold);
        ButtonAt(bar,"X",w-26,3,22,close,Red,true);
        return bar;
    }
    void Draw()
    {
        dirty=false;
        if(!canvas)
        {
            var go=new GameObject("Aetheia Administration",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
            canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=90;
            saved=new Vector2(PlayerPrefs.GetFloat(PosKey+"X",16-Screen.width*.5f),PlayerPrefs.GetFloat(PosKey+"Y",Screen.height*.5f-96));
            window=Frame("Administration",W,saved);
        }
        float position=!resetScroll && scroll?scroll.verticalNormalizedPosition:1;
        resetScroll=false;
        Empty(window);window.gameObject.SetActive(true);
        var header=Title(window,"Aetheia Administration",session.Close);
        Label(header,"Lv."+session.Level,215,0,40,28,13,Gold,true);
        ButtonAt(header,"Refresh",253,3,52,()=>Request("admin"),Slate);
        string[] tabs={"Main","Character","NPC","Server"};
        for(int i=0;i<4;i++){int k=i;ButtonAt(window,tabs[i],7+i*81,31,77,()=>{Dismiss();tab=k;},i==tab?Bronze:Slate);}
        Grid();Fit(window);
        if(dialog){Empty(dialog);dialog.gameObject.SetActive(false);}
        if(section=="" && confirmed==null)return;
        const float width=Body+30;
        if(!dialog)
        {
            var p=window.anchoredPosition;
            p.x+=p.x+W+width+10<Screen.width*.5f?W+8:-width-8;
            dialog=Frame("Admin details",width,p);
        }
        dialog.gameObject.SetActive(true);
        Title(dialog,confirmed!=null?"Confirm action":tool,Dismiss);
        var viewport=Box(dialog,"Body",0,29,width,350,new Color32(32,31,34,255));
        viewport.gameObject.AddComponent<RectMask2D>();
        scroll=viewport.gameObject.AddComponent<ScrollRect>();scroll.viewport=viewport;scroll.horizontal=false;
        scroll.scrollSensitivity=28;scroll.movementType=ScrollRect.MovementType.Clamped;
        content=Box(viewport,"Contents",0,0,width,350,Color.clear);scroll.content=content;y=8;
        if(confirmed!=null)
        {
            foreach(var control in window.GetComponentsInChildren<Selectable>())control.interactable=false;
            Line(prompt,Gold);
            Row(("Cancel",()=>{confirmed=null;dirty=true;}),("Confirm",()=>{var action=confirmed;confirmed=null;dirty=true;action?.Invoke();}));
        }
        else if(section is "Profile" or "Progression" or "Items" or "Skills" or "Warehouse" or "Quests" or "Access" or "Moderation")Character();
        else Main();
        float h=Mathf.Min(y+5,Mathf.Clamp(Screen.height-75,150,360));
        content.sizeDelta=new Vector2(width,y+5);viewport.sizeDelta=new Vector2(width,h);
        dialog.sizeDelta=new Vector2(width,h+58);
        scroll.verticalNormalizedPosition=float.IsNaN(position)?1:Mathf.Clamp01(position);
        Label(dialog,session.Status,9,h+29,width-18,28,12,Muted);
    }
    void Heading(string text)
    {
        Label(content,text,15,y,Body,24,15,Gold);y+=25;Box(content,"Rule",15,y,Body,1,Bronze);y+=9;
    }
    void Line(string text,Color? color=null)
    {
        if(string.IsNullOrWhiteSpace(text))return;
        var t=Label(content,text,15,y,Body,24,15,color??Paper);
        float h=Mathf.Max(23,Mathf.Ceil(t.GetPreferredValues(text,Body,99999).y)+5);
        t.rectTransform.sizeDelta=new Vector2(Body,h);y+=h+3;
    }
    void Row(params (string title,Action click)[] options)
    {
        var valid=options.Where(o=>o.click!=null).ToArray();
        if(valid.Length==0)return;
        float w=(Body+6)/valid.Length;
        for(int i=0;i<valid.Length;i++)ButtonAt(content,valid[i].title,15+i*w,y,w-6,valid[i].click,Slate);
        y+=33;
    }
    (string,Action) Do(string command,string title,Action click)=>(title,session.Can(command)?click:null);
    string V(string key,string fallback="")=>inputs.TryGetValue(key,out var v)?v.Trim():fallback;
    void Field(string key,string title,string initial="",int max=120)
    {
        Label(content,title,15,y,172,30,14,Muted);
        var r=Box(content,key,190,y,Body-175,30,new Color32(16,17,21,255));
        var f=r.gameObject.AddComponent<TMP_InputField>();
        var view=Box(r,"Viewport",7,0,Body-189,30,Color.clear);view.gameObject.AddComponent<RectMask2D>();
        var t=Label(view,"",0,0,Body-189,30,15,Paper);
        t.textWrappingMode=TextWrappingModes.NoWrap;
        f.textViewport=view;f.textComponent=t;f.characterLimit=max;f.richText=false;
        f.text=V(key,initial);inputs[key]=f.text;
        f.onValueChanged.AddListener(v=>inputs[key]=v);
        f.interactable=!session.Busy;
        y+=36;
    }
    void Choice(string key,string title,string[] values,Action changed=null)
    {
        if(values.Length==0)return;
        if(!values.Contains(V(key)))inputs[key]=values[0];
        Row((title+"    /    "+V(key)+"    +",()=>{dropdown=dropdown==key?null:key;dirty=true;}));
        if(dropdown==key)foreach(var val in values)
            Row((val,()=>{inputs[key]=val;dropdown=null;changed?.Invoke();dirty=true;}));
    }
    bool Request(string command,Action<JsonElement> callback=null){
        int view=revision;
        return session.Request(command,data=>{if(view==revision)callback?.Invoke(data);});
    }
    void Warn(string text)=>session.Tell(text);
    void Confirm(string description,Action run){prompt=description;confirmed=run;resetScroll=dirty=true;}
    static int N(JsonElement row,string key)=>row.GetProperty(key).GetInt32();
    static bool Positive(string value,int max=int.MaxValue)=>int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out int i) && i>0 && i<=max;
    static bool Reason(string s)=>s.Length>=3 && s.Length<=120 && AdminSession.Valid(s) && s.Any(char.IsLetter);
    static bool Coords(string s)
    {
        var values=s.Split(' ');
        return values.Length==3 && values.All(v=>float.TryParse(v,NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture,out float n) && Mathf.Abs(n)<=100000);
    }
}
