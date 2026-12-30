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
    static AdminPanel active;
    internal static bool ConsumesWheel(Vector2 point)
    {
        if(!active || !active.Visible)return false;
        bool Inside(RectTransform r)=>r && r.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint(r,point);
        return Inside(active.window) || Inside(active.dialog);
    }
    int directoryNumber=1,inspectionNumber=1;
    string directoryTerm="",npcTerm="",locationTerm="";
    string returnSection;
    int returnPage;
    void Back()
    {
        if(confirmed!=null){confirmed=null;dirty=true;return;}
        if(dropdown!=null){dropdown=null;dirty=true;return;}
        if(section=="Database" && resume=="Travel target"){Show("Teleport","Teleport");return;}
        if(section=="Character" && Selected && !session.Busy)
        {
            if(removal.ValueKind==JsonValueKind.Object){removal=default;dirty=true;return;}
            if(returnSection!=null && tool!=returnSection)
            {
                string previous=returnSection;int number=returnPage;returnSection=null;
                Show("Character",previous);
                if(previous!="Inspect")ReadSection(previous.ToLowerInvariant(),number);
                return;
            }
            if(tool!="Inspect"){Operation("Inspect");return;}
        }
        Dismiss();
    }
    void Escape()
    {
        var events=UnityEngine.EventSystems.EventSystem.current;
        var focus=events?.currentSelectedGameObject;
        if(focus && focus.activeInHierarchy && focus.GetComponent<TMP_InputField>()?.isFocused==true)
        {
            if(focus.transform.IsChildOf(canvas.transform))events.SetSelectedGameObject(null);
            return;
        }
        if(confirmed!=null){Back();return;}
        if(section!="" || confirmed!=null)Back();else session.Close();
    }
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
    int template,grant,grantSkill,removeSkill,localPage;
    ITargetable target;
    int targetId;
    bool targetDead;
    PublicMetadata Metadata=>EquipmentDetails.Catalog;
    static ITargetable Target=>TargetManager.Instance ? TargetManager.Instance.CurrentTarget:null;
    static bool Live(ITargetable t)=>t is Component c && c && c.gameObject.activeInHierarchy;
    internal bool Visible=>window && window.gameObject.activeInHierarchy;
    internal void Bind(AdminSession owner)
    {
        active=this;session=owner;owner.Rejected=Rejected;
        owner.Changed=Refresh;
        owner.ResetView=ResetView;
    }
    void ResetView()
    {
        directoryNumber=inspectionNumber=1;directoryTerm=npcTerm=locationTerm="";returnSection=null;
        ownAccount=0;Invalidate();ClearTravel();character=npc=default;target=null;tab=0;section="";
        inputs.Clear();ClearPage();prompt=null;confirmed=null;template=0;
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
    void OnDestroy(){if(active==this)active=null;if(canvas)Destroy(canvas.gameObject);}
    void LateUpdate()
    {
        if(!session.Open)return;
        if(canvas && UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame==true)
        {Escape();if(!session.Open)return;}
        if(Selected && section=="Character" && !session.Busy && confirmed==null && Time.realtimeSinceStartupAsDouble-checkedAt>20 &&
            UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject?.GetComponent<TMPro.TMP_InputField>()?.isFocused!=true)
        {
            checkedAt=Time.realtimeSinceStartupAsDouble;
            int id=ID;
            General(id,d=>{
                if(!Selected || ID!=id)return;
                bool changed=N(Profile,"classId")!=N(d.GetProperty("content"),"classId") || Online!=Flag(d,"online") || Who!=d.GetProperty("content").Text("name") || Access!=N(d.GetProperty("content"),"access");
                character=d;if(changed)Operation("Inspect");
            });
        }
        var current=Target;
        if(!Live(current))current=null;
        bool dead=current is Monster m && m.IsDead;
        if(!ReferenceEquals(target,current) || targetId!=(current?.ObjectId??0) || targetDead!=dead)
        {
            target=current;targetId=current?.ObjectId??0;targetDead=dead;
            if(current!=null && section=="World target")npc=default;
            if(section=="World target" || section=="")dirty=true;
        }
        bool resized=lastSize!=new Vector2Int(Screen.width,Screen.height);
        if(resized){lastSize=new Vector2Int(Screen.width,Screen.height);dirty=true;}
        bool opening=dialog==null || !dialog.gameObject.activeSelf;
        if(dirty)Draw();
        if(!window)return;
        Fit(window);
        if(dialog && dialog.gameObject.activeSelf)
        {
            Fit(dialog);
            if(resized || opening)SeparateWindows();
        }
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
        float height=parent==window || parent.name is "Title" or "Footer"?23:29;
        if(name.Contains("\n"))height=42;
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
        grant=grantSkill=removeSkill=0;
        revision++;resume="";section=tool="";confirmed=null;prompt=null;ClearPage();dirty=true;
    }
    void Show(string area,string title)
    {
        Dismiss();section=area;tool=title;
        if(area!="Character")returnSection=null;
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
                Show("Character","Inspect");resume=title=="Kill Target"?"Kill":"Inspect";SelectName(Target.Name);return;
            }
            if(!session.Can("npc")){Warn("Select a player.");return;}
            Show("World target",title);npc=default;
            if(title!="Respawn" && Live(Target) && Target is Monster or Npc)InspectNpc(Target.ObjectId,Target);
        }
        if(tab==0)
        {
            Toggle("invul","Invincible",session.God);Toggle("invisible","Invisible",session.Hidden);Toggle("mp","Unlimited MP",session.FreeMp);
            Add("heal","Heal Self",()=>Request("heal"));Add("res","Revive Self",()=>Request("res"));
            if(session.Can("npc") || session.Can("inspect"))Add("kill","Kill Target",()=>Inspect("Kill Target"));
            foreach(var pair in new[]{("teleport","Teleport"),("goto","Go To"),("summon","Summon")})
                Add(pair.Item1,pair.Item2,()=>{Show("Teleport",pair.Item2);if(pair.Item1=="teleport")StartTravel();});
            Add("coords","Coordinates",()=>{Show("Teleport","Coordinates");Coordinates();});
            Add(session.Can("npc")?"npc":"inspect","Inspect",()=>Inspect("Inspect"));OnlineList();
        }
        if(tab==1 && session.Can("character"))
        {
            void Player(string key,string title)=>Add(key,title,()=>Operation(title));
            Add("character","Database",()=>Database());
            Add("character","Select Self",()=>{Show("Character","Inspect");Self();});
            Player("character","Inspect");Player("goto","Go To");Player("summon","Summon");Player("kill","Kill");
            Player("healplayer","Heal");Player("resplayer","Revive");Player("character","Effects");
            Player("level","Set Level");Player("class","Set Class");Player("gender","Change Sex");Player("rename","Rename");
            Player(session.Can("setxp")?"setxp":"xp","XP");Player(session.Can("setsp")?"setsp":"sp","SP");
            Player("inventory","Inventory");Player("equipment","Equipment");Player("skills","Skills");
            Player("warehouse","Warehouse");Player("quests","Quests");
            Player("additem","Give Item");Player("grantskill","Give Skill");
            var mod=new[]{"kick","mute","unmute","ban","permban","unban"}.FirstOrDefault(session.Can);
            if(mod!=null)Player(mod,"Moderation");
            Player("access","Access Level");
        }
        if(tab==2)
        {
            void CatalogWindow(string title)
            {
                Show("Spawn NPC",title);inputs["query"]="";template=0;inputs.Remove("templateName");
                if(session.Can("npcs"))NpcSearch();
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
            if(session.Operation!=Guid.Empty && session.ReviewAction!=null)
                Add("status","Check Status",()=>Request("status "+session.Operation));
        }
        float bottom=59+27*Mathf.Max(1,(count+2)/3);
        if(count==0)Label(window,"No available actions",10,59,310,23,12,Muted,true);
        window.sizeDelta=new Vector2(W,bottom+29);
        Box(window,"Rule",7,bottom+1,W-14,1,Bronze);
        var text=Selected?Who+"  #"+ID+"  Lv."+N(Profile,"level")+(Online?" (online)":" (offline)"):Live(target)?target.Name+"  #"+targetId:"None";
        var footer=Label(window,"Target: "+text,10,bottom+2,W-20,25,12,Gold);
        footer.enableAutoSizing=true;footer.fontSizeMin=10;footer.fontSizeMax=12;
        if(session.Can("character"))
        {
            var actions=Box(window,"Footer",W-66,bottom+3,59,23,Color.clear);
            ButtonAt(actions,"Change",0,0,59,()=>Database(section=="Character"?tool:""),Slate);
            footer.rectTransform.sizeDelta=new Vector2(W-81,25);
            footer.textWrappingMode=TextWrappingModes.NoWrap;
            footer.overflowMode=TextOverflowModes.Ellipsis;
        }
    }
    Vector2Int lastSize;
    void SeparateWindows()
    {
        float gap=W+8,limit=Screen.width*.5f-4,width=dialog.sizeDelta.x;
        if(2*limit<gap+width)return;
        var p=window.anchoredPosition;
        var q=dialog.anchoredPosition;
        if(q.x>=p.x+gap || q.x+width+8<=p.x)return;
        if(p.x+gap+width<=limit)q.x=p.x+gap;
        else if(p.x-width-8>=-limit)q.x=p.x-width-8;
        else {p.x=limit-width-gap;q.x=p.x+gap;}
        window.anchoredPosition=p;
        dialog.anchoredPosition=q;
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
        var focused=UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
        string focusKey=!resetScroll && focused && focused.transform.IsChildOf(canvas.transform) &&
            focused.GetComponent<TMP_InputField>()?.isFocused==true?focused.name:null;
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
        var bar=Title(dialog,confirmed!=null?"Confirm action":tool,()=>{if(confirmed!=null)Back();else Dismiss();});
        if(confirmed==null && section=="Character" && tool!="Inspect")
            ButtonAt(bar,"Back",width-98,3,62,Back,Slate);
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
        else if(section=="Character")
        {
            Character();
            if(Selected && tool is not ("Inspect" or "Inventory" or "Equipment" or "Warehouse" or "Quests" or "Skills" or "Effects" or "Set Level" or "XP" or "SP"))
                Row(("Cancel",Back));
        }
        else if(section=="Database")DirectoryView();
        else Main();
        if(focusKey!=null && !session.Busy)
        {
            var field=content.GetComponentsInChildren<TMP_InputField>().FirstOrDefault(f=>f.name==focusKey);
            if(field){field.Select();field.ActivateInputField();}
        }
        float h=Mathf.Min(y+5,Mathf.Clamp(Screen.height-130,150,510));
        content.sizeDelta=new Vector2(width,y+5);viewport.sizeDelta=new Vector2(width,h);
        dialog.sizeDelta=new Vector2(width,h+58);
        scroll.verticalNormalizedPosition=float.IsNaN(position)?1:Mathf.Clamp01(position);
        var status=Label(dialog,session.Busy?"Waiting for server…":session.Status=="Ready." && y+5>h?"Scroll for more":session.Status,9,h+29,width-18,28,12,Muted);
        status.enableAutoSizing=true;status.fontSizeMin=10;status.fontSizeMax=12;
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
        y+=valid.Any(o=>o.title.Contains("\n"))?46:33;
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
        if(key is "level" or "xp" or "sp" or "quantity" or "minutes" or "count" or "template" or "entity")
            f.onValidateInput=(s,i,c)=>c>='0' && c<='9'?c:'\0';
        if(key is "xpDelta" or "spDelta" or "X" or "Y" or "Z" or "yaw")
            f.onValidateInput=(s,i,c)=>c>='0' && c<='9' || (c=='-' || c=='+') && i==0 && !s.Contains('-') && !s.Contains('+') ||
                c=='.' && !key.EndsWith("Delta") && !s.Contains('.') ? c : '\0';
        int viewId=revision;
        f.onValueChanged.AddListener(v=>{
            if(viewId!=revision)return;
            inputs[key]=v;
            if(key=="search" && grant!=0 || key=="skillSearch" && grantSkill!=0)
            {grant=grantSkill=0;dirty=true;}
        });
        f.onSubmit.AddListener(_=>{
            if(viewId!=revision || session.Busy || confirmed!=null || !session.Open || !f.gameObject.activeInHierarchy)return;
            switch(key)
            {
                case "lookup":if(CanBrowse)DirectoryPage(1);break;
                case "query":NpcSearch();break;
                case "travelQuery":Locations(1);break;
                case "ownedSkill":StartSkillScan();break;
                case "classFilter":case "search":case "skillSearch":localPage=0;dirty=resetScroll=true;break;
            }
        });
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
    bool Request(string command,Action<JsonElement> callback=null,string success=null){
        int view=revision;
        return session.Request(command,data=>{if(view==revision)callback?.Invoke(data);},success);
    }
    void Warn(string text)=>session.Tell(text);
    void Confirm(string description,Action run)
    {
        UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
        prompt=description;confirmed=run;resetScroll=dirty=true;
    }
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
