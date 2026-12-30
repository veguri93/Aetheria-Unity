using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class AdminPanel
{
    bool Selected=>character.ValueKind==JsonValueKind.Object;
    JsonElement Profile=>character.GetProperty("content");
    bool Online=>Flag(character,"online");
    int ID=>N(character,"id");
    int Account=>N(Profile,"accountId");
    string Who=>Profile.Text("name");
    int Access=>N(Profile,"access");
    string Identity=>$"{Who}    /    Character #{ID}    /    Account #{Account}";
    string ClassName(int id)=>Metadata?.Active.Title(id)??"Class "+id;
    static string Words(string key)=>Regex.Replace(key,"([a-z])([A-Z])","$1 $2");
    static bool Flag(JsonElement d,string k)=>d.GetProperty(k).GetBoolean();
    static string Value(JsonElement d,string k,string missing="—")=>d.TryGetProperty(k,out var x)&&x.ValueKind!=JsonValueKind.Null?x.ToString():missing;
    static void Require(bool valid){if(!valid)throw new FormatException();}
    int ownAccount;
    JsonElement removal;
    string resume;
    double checkedAt;
    bool CanEdit=>Selected && (Access<session.Level || session.Level==3 && (ID==session.OwnerId || Account==ownAccount));
    bool CanBrowse=>session.Can("directory") && session.Can("online");
    // Each pass follows at most four server pages. Continue only on deliberate input.
    readonly Dictionary<int,JsonElement> permanentMatches=new();
    string scanTerm;
    int scanned,scanOffset;
    bool scanMore;
    void EndScan(){scanTerm=null;permanentMatches.Clear();scanned=scanOffset=0;scanMore=false;}
    void StartSkillScan()
    {
        if(!Selected || tool!="Skills" || session.Busy || !session.Can("skills"))return;
        EndScan();scanTerm=V("ownedSkill");scanMore=true;ScanNext(4);
    }
    void ScanNext(int budget)
    {
        if(!Selected || tool!="Skills" || !scanMore || !session.Can("skills"))return;
        int id=ID,number=scanned+1;
        if(number>100){Warn("Page limit reached. Results are partial.");return;}
        Request($"character {id} skills {number}",d=>{
            Require(N(d,"id")==id && d.Text("section")=="skills");
            if(!Selected || ID!=id || tool!="Skills" || scanTerm==null)return;
            if(Flag(d,"online")!=Online){EndScan();Choose(id);return;}
            var result=d.GetProperty("content");CheckPage(result,number,10);
            foreach(var r in result.GetProperty("rows").EnumerateArray())
            {
                int concrete=N(r,"id");
                if(Flag(r,"permanent") && (scanTerm=="" || concrete.ToString()==scanTerm ||
                   Value(r,"name","").IndexOf(scanTerm,StringComparison.OrdinalIgnoreCase)>=0))
                    permanentMatches[concrete]=r;
            }
            scanned=number;scanMore=Flag(result,"more");resetScroll=true;
            if(scanMore && budget>1)ScanNext(budget-1);
        });
    }
    void ScanResults()
    {
        Line($"Permanent skills   /   {scanTerm}   /   {permanentMatches.Count} matches",Gold);
        Line($"Pages checked: {scanned}   /   "+(scanMore?"Partial results":"Reached last page"),Muted);
        if(scanMore && scanned<100)Row(("Continue search",()=>ScanNext(4)));
        else if(scanMore)Line("100-page limit reached. Partial results only.",Gold);
        Row(("Earlier matches",scanOffset>0?()=>{scanOffset-=10;dirty=true;}:null),
            ("More matches",permanentMatches.Count>scanOffset+10?()=>{scanOffset+=10;dirty=true;}:null));
        foreach(var entry in permanentMatches.Values.Skip(scanOffset).Take(10))CharacterRow("skills",entry);
        if(!session.Busy && permanentMatches.Count==0)Line("No permanent matches in checked pages.");
    }
    void Invalidate()
    {
        EndScan();returnSection=null;character=removal=default;grant=grantSkill=removeSkill=0;
        inputs.Remove("reason");inputs.Remove("quantity");inputs.Remove("rename");inputs.Remove("ownedSkill");
        ClearPage();
    }
    internal void OwnerChanged()
    {
        if(!session.Open || !Selected || ID!=session.OwnerId || section!="Character")return;
        if(session.Busy){Invalidate();Dismiss();return;}
        int id=ID;
        string next=tool=="Skills"?"Skills":"Inspect";
        Show("Character","Inspect");resume=next;Choose(id);
    }
    void Rejected(string action,string code)
    {
        if(code=="skill-unverified")
        {
            int id=Selected?ID:0;
            Invalidate();
            if(id>0 && session.Open && session.Can("character"))
            {
                Show("Character","Inspect");resume=session.Can("skills")?"Skills":"Inspect";Choose(id);
            }
            return;
        }
        if(action is "npc" or "respawn" or "kill" or "delete")npc=default;
        if(code is "stale" or "not-found" or "offline" or "online-or-recovering" or "busy" or "hierarchy")
        {
            if(code!="busy" && !(action=="kill" && section=="World target") && action is not ("npc" or "npcs" or "spawn" or "respawn" or "delete"))Invalidate();
            destination=default;
        }
    }
    void Database(string next="")
    {
        Show("Database","Character Database");resume=next;
        if(CanBrowse)DirectoryPage(directoryNumber);
    }
    void DirectoryPage(int number)
    {
        string term=V("lookup");if(term!=directoryTerm)number=1;
        if(!Regex.IsMatch(term,"^(!?[A-Za-z0-9]{1,32})?$")){Warn("Search by name, !exact name or ID.");return;}
        page=default;
        string query=$"directory {V("status","all")} {V("sort","name")} {V("order","asc")}";
        Request(query+" "+number+(term==""?"":" "+term),d=>{
            CheckPage(d,number,10);
            foreach(var k in new[]{"total","online","matches"})Require(d.GetProperty(k).GetInt64()>=0);
            foreach(var row in d.GetProperty("rows").EnumerateArray())
            {
                Require(N(row,"id")>0 && N(row,"level")>0);Flag(row,"online");N(row,"classId");
                row.Text("name");
            }
            directoryNumber=number;directoryTerm=term;list=query;page=d;resetScroll=true;
        });
    }
    static void CheckPage(JsonElement d,int number,int size)
    {
        Require(N(d,"page")==number && d.GetProperty("rows").GetArrayLength()<=size);Flag(d,"more");
    }
    void Pages(JsonElement data,Action<int> fetch)
    {
        int n=N(data,"page");
        if(data.GetProperty("rows").GetArrayLength()==0)Line("No results.",Muted);
        Row(("Previous",n>1?()=>fetch(n-1):null),("Next",Flag(data,"more")?()=>fetch(n+1):null));
    }
    void DirectoryView()
    {
        if(Selected)Line($"{Who}  #{ID}  Lv. {N(Profile,"level")}  {(Online?"Online":"Offline")}",Gold);
        if(resume!="")Line("Select for "+resume,Gold);
        Row(("Select Self",Self),("World player",()=>{
            if(Live(Target) && Target is RemotePlayer or LocalPlayer)SelectName(Target.Name);
            else Warn("Select a player in the world.");
        }));
        Field("lookup","Name / !exact / ID","",33);
        if(!CanBrowse){Row(("Inspect by ID",()=>{if(Positive(V("lookup")))Choose(int.Parse(V("lookup")));else Warn("Enter a character ID.");}));return;}
        void Reload()=>DirectoryPage(1);
        Choice("status","Status",new[]{"all","online","offline"},Reload);
        Choice("sort","Sort",new[]{"name","level","race","class","online"},Reload);
        Choice("order","Order",new[]{"asc","desc"},Reload);
        Row(("Search / Refresh",Reload),("Clear search",()=>{inputs.Remove("lookup");Reload();}),
            Selected?("Clear selection",()=>{Invalidate();Reload();}):default);
        if(page.ValueKind!=JsonValueKind.Object)return;
        Line($"Matches {page.GetProperty("matches")}   Registered {page.GetProperty("total")}   Online {page.GetProperty("online")}   Page {N(page,"page")}",Gold);
        foreach(var row in page.GetProperty("rows").EnumerateArray())
        {
            int id=N(row,"id");
            string name=$"{row.Text("name")}  #{id}   Lv.{N(row,"level")}   {(Flag(row,"online")?"ONLINE":"Offline")}   GM {Value(row,"access")}";
            string label=$"{name}\n{Value(row,"race")}  {Value(row,"gender")}  {Value(row,"className",ClassName(N(row,"classId")))}";
            Row((label,()=>Choose(id)));if(Selected && ID==id)content.GetChild(content.childCount-1).GetComponent<Image>().color=Teal;
        }
        Pages(page,DirectoryPage);
    }
    void Self()
    {
        if(session.OwnerId>0)Choose(session.OwnerId);else SelectName(LocalPlayer.Instance.Name);
    }
    void SelectName(string name)
    {
        if(!NameOK(name)){Warn("Enter an online name.");return;}
        Request("inspect "+name,d=>{
            Require(string.Equals(d.Text("name"),name,StringComparison.OrdinalIgnoreCase));
            Choose(N(d,"id"));
        });
    }
    void General(int id,Action<JsonElement> done)
    {
        Require(id>0);
        Request("character "+id+" general",d=>{
            Require(N(d,"id")==id && d.Text("section")=="general");Flag(d,"online");
            var c=d.GetProperty("content");
            Require(N(c,"accountId")>0 && N(c,"access") is >=0 and <=3 && N(c,"level")>0 && !string.IsNullOrEmpty(c.Text("name")));
            N(c,"classId");c.GetProperty("xp").GetInt64();c.GetProperty("sp").GetInt64();
            if(id==session.OwnerId)ownAccount=N(c,"accountId");
            checkedAt=Time.realtimeSinceStartupAsDouble;
            done(d);
        });
    }
    void Choose(int id)
    {
        string next=resume=="Remove Skill"?"Skills":resume;
        Invalidate();
        General(id,d=>{
            void Finish()
            {
                character=d;resume="";
                if(next=="Travel target"){Show("Teleport","Teleport");travelOther=true;return;}
                tab=1;Operation(string.IsNullOrEmpty(next)?"Inspect":next);
            }
            if(session.Level==3 && N(d.GetProperty("content"),"access")==3 && ownAccount==0 && session.OwnerId>0)
                General(session.OwnerId,_=>Finish());
            else Finish();
        });
    }
    void Operation(string title)
    {
        if(!Selected){Database(title=="Remove Skill"?"Skills":title);return;}
        returnSection=null;
        if(section=="Character" && tool!=title && (tool is "Inspect" or "Inventory" or "Equipment" or "Warehouse" or "Skills" or "Quests" or "Effects"))
        {returnSection=tool;returnPage=inspectionNumber;}
        if(title!="Remove Skill")removal=default;
        Show("Character",title);
        string key=title.ToLowerInvariant();
        if(key is "inventory" or "equipment" or "skills" or "quests" or "effects" or "warehouse")ReadSection(key,1);
    }
    void ReadSection(string key,int number)
    {
        EndScan();int id=ID;page=removal=default;
        if(key=="effects" && !Online)return;
        Request($"character {id} {key} {number}",d=>{
            Require(N(d,"id")==id && d.Text("section")==key);
            if(!Selected || ID!=id)return;
            if(Flag(d,"online")!=Online){Choose(id);Warn("Presence changed. Review the refreshed character.");return;}
            var result=d.GetProperty("content");CheckPage(result,number,10);
            foreach(var row in result.GetProperty("rows").EnumerateArray())
            {
                if(key=="skills"){N(row,"id");Flag(row,"permanent");}
                else if(key=="quests"){N(row,"questId");N(row,"stage");}
                else if(key=="effects"){row.Text("kind");}
                else {N(row,"itemId");N(row,"objectId");N(row,"quantity");Flag(row,"equipped");}
            }
            inspectionNumber=number;page=result;list=key;resetScroll=true;
        });
    }
    void Character()
    {
        if(!Selected){Line("Select a character to continue.");Row(("Character Database",()=>Database(tool)));return;}
        var c=Profile;
        Line(Identity,Gold);Line($"Lv. {N(c,"level")}   {Value(c,"className",ClassName(N(c,"classId")))}   {(Online?"Online":"Offline")}   GM {Access}");
        if(tool=="Inspect")
        {
            Row(("Reload profile",()=>Choose(ID)),("Database",()=>Database()));
            Line($"{Value(c,"race")}   {Value(c,"gender")}   Class #{N(c,"classId")}   XP {c.GetProperty("xp")}   SP {c.GetProperty("sp")}");
            if(session.Level==3)Line(Value(c,"username",""));
            if(Online)
            {
                if(c.TryGetProperty("resources",out var vitals) && vitals.ValueKind==JsonValueKind.Object)
                    Line($"HP   {Value(vitals,"hp")}     MP   {Value(vitals,"mp")}     CP   {Value(vitals,"cp")}",Gold);
                else Line("Live resources unavailable.",Muted);
            }
            if(c.TryGetProperty("guild",out var guild) && guild.ValueKind==JsonValueKind.Object)
                Line($"Guild   {Value(guild,"name")}   #{Value(guild,"id")}   {Value(guild,"role")}");
            if(c.TryGetProperty("position",out var pos) && pos.ValueKind==JsonValueKind.Object)
                Line($"X {Value(pos,"x")}   Y {Value(pos,"y")}   Z {Value(pos,"z")}   Facing {Value(pos,"rotationY")}");
            Line($"Banned   {Value(c,"banned")}     Mute remaining   {Value(c,"muteMs")} ms");
            if(c.TryGetProperty("createdAt",out var created) && created.ValueKind!=JsonValueKind.Null)Line("Created   "+created);
            if(Online)
            {
                if(c.TryGetProperty("stats",out var stats) && stats.ValueKind==JsonValueKind.Object)
                {Heading("Statistics");Details(stats,"Stats");}
                else Line("Live statistics unavailable.",Muted);
            }
            if(!Online)Line("Offline: live resources, statistics and temporary effects unavailable.",Muted);
            return;
        }
        if(tool is "Inventory" or "Equipment" or "Skills" or "Warehouse" or "Quests" or "Effects")
        {
            if(tool=="Effects" && !Online){Line("Temporary effects unavailable offline.");return;}
            Row(("Refresh "+tool,()=>ReadSection(tool.ToLowerInvariant(),1)));
            if(removal.ValueKind==JsonValueKind.Object){RemoveItem();return;}
            if(page.ValueKind==JsonValueKind.Object)
            {
                Line("Page "+N(page,"page"),Gold);
                var rows=page.GetProperty("rows").EnumerateArray().ToArray();
                if(list=="skills")
                {
                    Field("ownedSkill","Skill name or ID");
                    Row(("Search permanent skills",StartSkillScan));
                    if(scanTerm!=null)
                    {
                        Row(("Back to page",()=>{EndScan();inputs.Remove("ownedSkill");dirty=true;}));
                        ScanResults();return;
                    }
                    Row(("Filter this page",()=>dirty=true),("Clear filter",()=>{inputs.Remove("ownedSkill");dirty=true;}));
                    string term=V("ownedSkill");
                    rows=rows.Where(row=>term=="" || Value(row,"id")==term ||
                        Value(row,"name","").IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
                    if(rows.Length==0 && term!="")Line("No skill matches on this page.");
                }
                foreach(var row in rows)CharacterRow(list,row);
                Pages(page,n=>ReadSection(list,n));
            }
            return;
        }
        if(tool=="Access Level")
        {
            if(!session.Can("access"))return;
            Line("Current level "+Access+" / "+AdminSession.Role(Access));
            Choice("role","New level",Enumerable.Range(0,4).Select(i=>i+"  "+AdminSession.Role(i)).ToArray());
            ReasonField();Row(("Review access change",()=>Mutate("access",V("role")[0].ToString(),true)));return;
        }
        if(tool=="Moderation")
        {
            if(Access>=session.Level){Line("Only lower-level accounts can be moderated.");return;}
            ReasonField();
            if(session.Can("mute") || session.Can("ban"))Field("minutes","Minutes 1–525600","60",6);
            Row(Online?Do("kick","Kick",()=>Mutate("kick","",true)):default,Do("mute","Mute",()=>Duration("mute")),
                Do("unmute","Unmute",()=>Mutate("unmute","",true)));
            Row(Do("ban","Temporary ban",()=>Duration("ban")),Do("permban","Permanent ban",()=>Mutate("permban","",true)),
                Do("unban","Unban",()=>Mutate("unban","",true)));return;
        }
        if(!CanEdit){Line("Administrator hierarchy prevents this action.");return;}
        string cmd=tool switch {"Go To"=>"goto","Summon"=>"summon","Kill"=>"kill","Heal"=>"healplayer","Revive"=>"resplayer",_=>null};
        if(cmd!=null)
        {
            if(!Online)Line("Requires an online character.");
            else Row(("Review "+tool,()=>Mutate(cmd)));
            return;
        }
        ReasonField();
        if(tool=="Give Item")Items();
        else if(tool is "Give Skill" or "Remove Skill")Skills();
        else Progression();
    }
    void Details(JsonElement obj,string label)
    {
        if(obj.ValueKind==JsonValueKind.Object)
        {
            foreach(var p in obj.EnumerateObject())Details(p.Value,Words(p.Name));
        }
        else if(obj.ValueKind==JsonValueKind.Array)
        {
            foreach(var row in obj.EnumerateArray())Details(row,label);
        }
        else if(obj.ValueKind!=JsonValueKind.Null)Line(label+"    "+obj);
    }
    void Duration(string key)
    {
        if(!Positive(V("minutes"),525600)){Warn("Duration must be 1–525600 minutes.");return;}
        Mutate(key,V("minutes"),true);
    }
    void ReasonField()=>Field("reason","Reason   (required)");
    bool Eligible(CharacterCatalog active,CharacterCatalog.Career path)
    {
        int gender=Array.IndexOf(active.Genders,Profile.Text("gender"));
        if(gender<0 || !active.Races.TryGetValue(path.Race,out var race) ||
           !race.Equals(Profile.Text("race"),StringComparison.OrdinalIgnoreCase))return false;
        for(int depth=0;depth<3;depth++)
        {
            if(!path.Ready || !path.Available || path.Minimum>N(Profile,"level"))return false;
            if(path.Parent is not int parent)return active.Allows(path.Race,(byte)gender,path.Id);
            if(!active.Classes.TryGetValue(parent,out path))return false;
        }
        return false;
    }
    void Progression()
    {
        if(tool is "Set Level" or "XP" or "SP")
        {
            string key=tool=="Set Level"?"level":tool.ToLowerInvariant();
            Line("Current "+key+"    "+Profile.GetProperty(key),Gold);
            if(key!="level" && session.Can(key) && session.Can("set"+key))Choice("mode","Operation",new[]{"Set","Modify"});
            bool delta=key!="level" && (!session.Can("set"+key) || session.Can(key) && V("mode")=="Modify");
            string field=delta?key+"Delta":key;
            Field(field,delta?"Signed change":"New "+key,"",20);
            Row(("Apply",()=>{
                if(!long.TryParse(V(field),System.Globalization.NumberStyles.AllowLeadingSign,System.Globalization.CultureInfo.InvariantCulture,out long n) ||
                    (delta?n==0:n<0) || key=="level" && n is <1 or >99)
                {Warn("Enter a valid value.");return;}
                Mutate(delta || key=="level"?key:"set"+key,n.ToString(System.Globalization.CultureInfo.InvariantCulture),true);
            }),("Cancel",Back));return;
        }
        if(tool=="Rename")
        {
            if(Online)Line("Online rename disconnects the character. Sign in again and reselect the character.",Gold);
            Field("rename","New name","",32);
            Row(("Rename",()=>{if(NameOK(V("rename")))Mutate("rename",V("rename"),true);else Warn("Use 3–32 English letters.");}));
        }
        if(tool=="Change Sex")
        {
            Line("Current "+Profile.Text("gender"));
            Choice("gender","Gender",new[]{"Male","Female"});
            Row(("Change gender",()=>Mutate("gender",V("gender"),true)));
        }
        if(tool=="Set Class")
        {
            if(Metadata==null){Line("Verified class catalog unavailable.");return;}
            Field("classFilter","Class name or ID");
            Row(("Filter classes",()=>dirty=true));
            string term=V("classFilter");
            var active=Metadata.Active;
            var options=active.Classes.Values.Where(v=>v.Id!=N(Profile,"classId") &&
                (v.Id.ToString()==term || v.Name.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0) && Eligible(active,v)).ToArray();
            Line("Active classes for this race, sex and level. Server checks skills and equipment.",Muted);
            if(options.Length==0)Line("No matching compatible classes.",Muted);
            foreach(var choice in options)Row(($"{choice.Name}   #{choice.Id}   Lv.{choice.Minimum}   {choice.Archetype}",()=>Mutate("class",choice.Id.ToString(),true)));
        }
    }
    void RemoveItem()
    {
        int id=N(removal,"itemId"),obj=N(removal,"objectId"),available=N(removal,"quantity");
        bool equipped=Flag(removal,"equipped");
        CatalogRow(id,false,$"{Value(removal,"name")}   Template #{id}   Object #{obj}\nAvailable ×{available}   {(equipped?"Equipped":"In bag")}",null);
        ReasonField();
        if(equipped)Line("Unequip and remove the complete equipped instance.",Gold);
        else Field("quantity","Quantity","1",5);
        Row((equipped?"Unequip and remove":"Remove item",()=>{
            var qty=equipped?available.ToString():V("quantity");
            if(!Positive(qty,Math.Min(30000,available))){Warn("Check available quantity.");return;}
            Mutate("removeitem",obj+" "+qty+(equipped?" unequip":""),true);
        }),("Cancel",()=>{removal=default;dirty=true;}));
    }
    void Items()
    {
        Field("quantity","Quantity   1–30000","1",5);
        if(Metadata==null){Line("Verified item catalog unavailable.");return;}
        ValidateGrant(false);
        int item=grant;
        if(item>0)Row(("Grant "+WarehouseItemHover.Visual(item).ItemName+"   #"+item,()=>{
            if(item!=grant || !ValidateGrant(false))return;
            if(!Positive(V("quantity"),30000)){Warn("Check quantity.");return;}
            Mutate("additem",grant+" "+V("quantity"),true);
        }));
        Field("search","Item name or ID");
        Choice("category","Category",new[]{"All"}.Concat(Enum.GetNames(typeof(ItemCategory)).Select(ItemLabels.Category)).ToArray(),()=>{grant=0;localPage=0;});
        Catalog(false);
    }
    void Skills()
    {
        Line("Permanent trainer skills only. The server checks prerequisites.",Muted);
        if(Metadata==null){Line("Verified skill catalog unavailable.");return;}
        bool giving=tool=="Give Skill";
        if(giving)ValidateGrant(true);
        int skill=giving?grantSkill:removeSkill;
        if(skill>0 && Metadata.Skills.ContainsKey(skill))
        {
            Line(Metadata.Skills[skill].Text("name")+"    #"+skill,Gold);
            Row((tool,()=>{
                if(giving ? skill==grantSkill && ValidateGrant(true) : skill==removeSkill)
                    Mutate(giving?"grantskill":"removeskill",skill.ToString(),true);
            }));
        }
        if(tool=="Remove Skill")return;
        Field("skillSearch","Skill name or ID");Catalog(true);
    }
    bool ValidateGrant(bool skills)
    {
        int id=skills?grantSkill:grant;
        if(id<=0)return false;
        if(Metadata!=null && (skills || Metadata.Policies.TryGetValue(id,out var rules) && !rules.Quest && rules.Consistent) &&
           CatalogResults(skills).Skip(localPage*10).Take(10).Any(pair=>pair.Key==id))return true;
        if(skills)grantSkill=0;else grant=0;
        return false;
    }
    KeyValuePair<int,JsonElement>[] CatalogResults(bool skills)
    {
        string term=V(skills?"skillSearch":"search");
        return (skills?Metadata.Skills:Metadata.Items).Where(p=>
            (skills || V("category")=="All" || ItemLabels.Category(p.Value.Text("itemCategory"))==V("category")) &&
            (p.Key.ToString()==term || (p.Value.Text("name")??"").IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0))
            .OrderBy(p=>p.Key).ToArray();
    }
    void Catalog(bool skills)
    {
        Row(("Search",()=>{localPage=0;dirty=true;}));
        var rows=CatalogResults(skills);
        if(localPage*10>=rows.Length)localPage=0;
        Line(rows.Length+(rows.Length==1?" match":" matches")+"    •    Page "+(localPage+1),Muted);
        Row(("Previous",localPage>0?()=>{localPage--;dirty=true;}:null),("Next",rows.Length>(localPage+1)*10?()=>{localPage++;dirty=true;}:null));
        foreach(var pair in rows.Skip(localPage*10).Take(10))
        {
            int id=pair.Key;
            bool protectedItem=!skills && (!Metadata.Policies.TryGetValue(id,out var rules) || rules.Quest || !rules.Consistent);
            CatalogRow(id,skills,pair.Value.Text("name")+(skills?"    Rank "+pair.Value.GetProperty("skillLevel"):"")+"    #"+id+
                (protectedItem?"   Protected":""),protectedItem?null:()=>{if(skills)grantSkill=id;else grant=id;dirty=resetScroll=true;});
        }
    }
    void CatalogRow(int id,bool isSkill,string text,Action click)
    {
        bool highlight=tool=="Give Skill" && grantSkill==id || tool=="Give Item" && grant==id ||
            removal.ValueKind==JsonValueKind.Object && !isSkill;
        var root=Box(content,"Entry",15,y,Body,36,highlight?Teal:Slate);
        var image=Box(root,"Icon",3,2,32,32,Color.white).GetComponent<Image>();
        if(isSkill)
        {
            var db=LocalPlayer.Instance.GetComponent<PlayerInteraction>().SkillVisuals;
            var entry=db.DisplaySkill(id);
            image.sprite=entry.Icon;
            var hover=root.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
            var parentScroll=scroll;
            var wheel=new UnityEngine.EventSystems.EventTrigger.Entry{eventID=UnityEngine.EventSystems.EventTriggerType.Scroll};
            wheel.callback.AddListener(e=>parentScroll.OnScroll((UnityEngine.EventSystems.PointerEventData)e));
            hover.triggers.Add(wheel);
            void Bind(UnityEngine.EventSystems.EventTriggerType type,Action callback)
            {
                var evt=new UnityEngine.EventSystems.EventTrigger.Entry{eventID=type};
                evt.callback.AddListener(_=>callback());hover.triggers.Add(evt);
            }
            Bind(UnityEngine.EventSystems.EventTriggerType.PointerEnter,()=>ItemTooltipUI.Instance?.ShowSkill(entry,root));
            Bind(UnityEngine.EventSystems.EventTriggerType.PointerExit,()=>ItemTooltipUI.Instance?.Hide());
        }
        else
        {
            image.sprite=WarehouseItemHover.Visual(id).Icon;
            WarehouseItemHover.Attach(root.gameObject,id);
        }
        var title=Label(root,text,43,0,Body-50,36,14,Paper);
        float h=Mathf.Max(36,title.GetPreferredValues(text,Body-50,9999).y+6);
        title.rectTransform.sizeDelta=new Vector2(Body-50,h);root.sizeDelta=new Vector2(Body,h);
        if(click!=null)
        {
            var b=root.gameObject.AddComponent<Button>();b.targetGraphic=root.GetComponent<Image>();
            b.onClick.AddListener(()=>{if(!session.Busy)click();});
        }
        y+=h+4;
    }
    void CharacterRow(string key,JsonElement row)
    {
        if(key=="quests"){Line($"Quest #{N(row,"questId")}   Stage {N(row,"stage")}   {Value(row,"status")}");Line(Value(row,"variablesJson",""),Muted);return;}
        if(key=="effects")
        {
            Line($"{Value(row,"kind")}  Skill #{Value(row,"skillId")}  {Value(row,"abnormalName","")}  {Value(row,"remainingMs","Unknown")} ms");
            if(row.TryGetProperty("stacks",out var count))Line($"Stacks {count}   Index {Value(row,"effectIndex")}");
            return;
        }
        if(key=="skills")
        {
            int id=N(row,"id");
            string states=string.Join(", ",new[]{"permanent","automatic","temporary","effective"}.Where(k=>Value(row,k)=="True"));
            if(!Online)states+="  /  Live ownership unavailable";
            bool removable=Flag(row,"permanent") && CanEdit && session.Can("removeskill");
            CatalogRow(id,true,$"{Value(row,"name","Skill")}  #{id}  Rank {Value(row,"rank")}  Root {Value(row,"root")}\n{states}"+(removable?"   Select to remove":""),
                removable?()=>{Operation("Remove Skill");removeSkill=id;}:null);
            return;
        }
        int item=N(row,"itemId");
        var visual=WarehouseItemHover.Visual(item);
        bool protect=Value(row,"protectedQuest")!="False";
        bool remove=key!="warehouse" && !protect && CanEdit && session.Can("removeitem");
        CatalogRow(item,false,$"{Value(row,"name",visual.ItemName)} ×{N(row,"quantity")}   #{item}   {ItemLabels.Category(visual.CategoryLabel)}\nObject {N(row,"objectId")}   {Value(row,"slot")}   +{Value(row,"enchantLevel")}   {(protect?"Protected":remove?"Select to remove":"")}",
            remove?()=>{removal=row;inputs.Remove("quantity");dirty=resetScroll=true;}:null);
    }
    void Mutate(string key,string value="",bool reason=false)
    {
        if(!Selected || !session.Can(key) || key!="access" && !CanEdit)return;
        if(reason && !Reason(V("reason"))){Warn("Provide a reason with 3–120 characters including a letter.");return;}
        bool account=key is "access" or "ban" or "permban" or "unban" or "mute" or "unmute";
        if(!Online && key is "goto" or "summon" or "healplayer" or "resplayer" or "kill" or "kick"){Warn("Select an online player.");return;}
        int id=ID,accountId=Account,level=Access;
        string name=Who;
        bool online=Online;
        string arg=account?Account.ToString():key=="kick"?Who:id.ToString();
        string command=key+" "+arg+(value==""?"":" "+value)+(reason?" "+V("reason"):"");
        string detail=key switch
        {
            "xp" or "sp"=>"Change by "+value,
            "additem"=>WarehouseItemHover.Visual(grant).ItemName+"   #"+grant+" ×"+V("quantity"),
            "removeitem"=>Value(removal,"name")+"  Object #"+N(removal,"objectId")+" / "+(value.Split(' ')[1]==N(removal,"quantity").ToString()?"Full stack ":"Partial stack ")+value.Substring(value.IndexOf(' ')+1),
            "grantskill" or "removeskill"=>Metadata.Skills[key=="grantskill"?grantSkill:removeSkill].Text("name")+" #"+value,
            "mute" or "ban"=>value+" minutes", "class"=>ClassName(int.Parse(value))+" #"+value,
            "access"=>AdminSession.Role(Access)+" → "+AdminSession.Role(int.Parse(value))+" ("+value+")",_=>value
        };
        Confirm(Words(AdminSession.Contract[key])+"    "+detail+"\n"+Identity+(reason?"\nReason   "+V("reason"):"")+
            (key=="rename" && online?"\nFresh login required after rename.":""),()=>{
            if(!Selected || ID!=id || Who!=name || Online!=online)return;
            General(id,d=>{
                character=d;
                if(Account!=accountId || Access!=level || Who!=name || Online!=online)
                {Operation("Inspect");Warn("Identity, presence or access changed. Review before retrying.");return;}
                Request(command,result=>{
                    bool reselect=result.ValueKind==JsonValueKind.Object && result.TryGetProperty("reselect",out var r) && r.GetBoolean();
                    if(result.ValueKind==JsonValueKind.Object && result.TryGetProperty("characterId",out var targetId))Require(targetId.GetInt32()==id);
                    Invalidate();Show("Character","Inspect");
                    if(reselect)Warn("Change committed. A fresh login and character selection are required.");
                    if(reselect && id==session.OwnerId || key is "kick" or "ban" or "permban")return;
                    resume=key switch{
                        "additem" or "removeitem" when session.Can("inventory")=>"Inventory",
                        "grantskill" or "removeskill" when session.Can("skills")=>"Skills",_=>"Inspect"};
                    Choose(id);
                },key switch{
                    "additem"=>"Granted "+detail+" to "+name+".",
                    "level" or "setxp" or "setsp" or "class" or "gender" or "rename"=>name+" / "+Words(AdminSession.Contract[key])+" confirmed: "+detail+".",
                    _=>Words(AdminSession.Contract[key])+" confirmed for "+name+"."
                });
            });
        });
    }
}
