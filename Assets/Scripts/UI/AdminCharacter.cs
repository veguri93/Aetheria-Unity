using System;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class AdminPanel
{
    bool Selected=>character.ValueKind==JsonValueKind.Object;
    bool Online=>character.GetProperty("online").GetBoolean();
    int ID=>N(character,"id");
    int Account=>N(character,Online?"account":"accountId");
    string Who=>character.Text("name");
    int Access=>N(character,"access");
    string Identity=>$"{Who}    /    Character #{ID}    /    Account #{Account}";
    string ClassName(int id)=>Metadata?.Active.Title(id)??"Class "+id;
    static string Words(string key)=>Regex.Replace(key,"([a-z])([A-Z])","$1 $2");
    static void ValidateCharacter(JsonElement d,bool offline)
    {
        if(d.GetProperty("online").GetBoolean()==offline || !NameOK(d.Text("name")??"") || N(d,"id")<=0 ||
            N(d,offline?"accountId":"account")<=0 || N(d,"access") is <0 or >3)throw new FormatException();
        N(d,"classId");N(d,"level");d.GetProperty("experience").GetInt64();d.GetProperty("skillPoints").GetInt64();
        d.GetProperty("banned").GetBoolean();d.GetProperty("muteMs").GetInt64();d.Text("race");d.Text("gender");
        if(!offline)
        {
            foreach(var k in new[]{"hp","mp","cp","stats","effects","abnormals","buffs"})d.GetProperty(k);
            if(d.GetProperty("buffs").GetArrayLength()>32 || d.GetProperty("effects").GetArrayLength()>64 ||
                d.GetProperty("abnormals").GetArrayLength()>32)throw new FormatException();
        }
    }
    void SelectCharacter(string query,bool offline,bool summon=false,bool kill=false)
    {
        if(offline?!Positive(query):!NameOK(query)){Warn("Enter an online name or a positive offline character ID.");return;}
        character=default;ClearPage();
        Request((offline?"record ":"inspect ")+query,d=>{
            ValidateCharacter(d,offline);
            if(offline?N(d,"id")!=int.Parse(query):!query.Equals(d.Text("name"),StringComparison.OrdinalIgnoreCase))throw new FormatException();
            character=d;grant=skill=0;inputs.Clear();inputs["lookup"]=Who;inputs["offline"]=ID.ToString();
            Go(1,"Profile");
            if(kill && Access<session.Level)Mutate("kill");
            if(summon && session.Can("summon") && Access<session.Level)Mutate("summon");
        });
    }
    void Character()
    {
        if(Selected)Line(Identity+"    •    "+(Online?"Online":"Offline"),Gold);
        if(!Selected)
        {
            Heading("Find a character");
            if(session.Can("inspect"))
            {
                Field("lookup","Online name","",32);
                Row(("Inspect",()=>SelectCharacter(V("lookup"),false)),("My character",()=>SelectCharacter(LocalPlayer.Instance.Name,false)),
                    ("World selection",()=>{if(Target is RemotePlayer or LocalPlayer && Live(Target))SelectCharacter(Target.Name,false);else Warn("Select a player in the world.");}));
            }
            if(session.Can("record"))
            {
                Field("offline","Offline character ID","",10);
                Row(("Open offline record",()=>SelectCharacter(V("offline"),true)));
            }
            Line("Inspect an online character or load a saved record to begin.",Muted);return;
        }
        if(section=="Profile")
        {
            Row(("Find another character",()=>{character=default;inputs.Clear();Go(1,"Profile");}),
                ("Reload profile",()=>SelectCharacter(Online?Who:ID.ToString(),!Online)));
            Heading(Who+"    /    "+AdminSession.Role(Access)+"   ·   "+Access);
            Line($"{character.Text("race")}   •   {character.Text("gender")}   •   {ClassName(N(character,"classId"))}   •   Level {N(character,"level")}");
            Line($"XP   {character.GetProperty("experience")}       SP   {character.GetProperty("skillPoints")}");
            Line($"Banned   {character.GetProperty("banned")}     Mute remaining   {character.GetProperty("muteMs")} ms",Muted);
            if(Online)
            {
                Line($"HP   {character.GetProperty("hp")}     MP   {character.GetProperty("mp")}     CP   {character.GetProperty("cp")}");
                Row(Do("goto","Go to",()=>Request("goto "+Who)));
                if(session.Level>Access)
                {
                    Row(Do("healplayer","Heal",()=>Mutate("healplayer")),Do("resplayer","Resurrect",()=>Mutate("resplayer")),
                        Do("summon","Summon",()=>Mutate("summon")),Do("kill","Kill player",()=>Mutate("kill")));
                }
                Heading("Attributes & combat");
                Details(character.GetProperty("stats"),"");
                Heading("Active effects");
                foreach(var key in new[]{"buffs","abnormals","effects"})
                    foreach(var effect in character.GetProperty(key).EnumerateArray())Details(effect,key);
            }
            else Line("Live resources, effects and storage require an online inspection.",Muted);
            return;
        }
        bool writable=Access<session.Level;
        if(section=="Access")
        {
            if(!session.Can("access"))return;
            Heading("Account access");
            Line($"Current level   {Access}    /    {AdminSession.Role(Access)}");
            Choice("role","New level",Enumerable.Range(0,4).Select(i=>i+"  "+AdminSession.Role(i)).ToArray());
            ReasonField();Row(("Review access change",()=>Mutate("access",V("role")[0].ToString(),true)));return;
        }
        if(section=="Moderation")
        {
            Heading("Moderation");
            if(!writable){Line("Only lower-level accounts can be moderated.");return;}
            ReasonField();
            if(tool=="Mute" || tool=="Ban" && session.Can("ban"))Field("minutes","Minutes   1–525600","60",6);
            if(tool=="Kick" && !Online)Line("Kick requires an online character.");
            else if(tool=="Ban")Row(Do("ban","Temporary ban",()=>Duration("ban")),Do("permban","Permanent ban",()=>Mutate("permban","",true)));
            else if(tool=="Mute")Row(("Apply mute",()=>Duration("mute")));
            else Row(("Review "+tool,()=>Mutate(tool.ToLowerInvariant(),"",true)));
            return;
        }
        if(Online)
        {
            if(section=="Progression" || tool is "Add Item" or "Remove Item" or "Add Skill" or "Remove Skill")
            {
                Line("Corrections require logout. Once saved, reload this ID.",Muted);
                Row(Do("record","Load offline record",()=>SelectCharacter(ID.ToString(),true)));
                return;
            }
            string key=tool.ToLowerInvariant();
            Row(Do(key,"Reload "+tool,()=>FetchPage(key+" "+Who,1)));
            if(list!="")Rows(key);
            return;
        }
        if(tool is "Inventory" or "Equipment" or "Skills" or "Quests" or "Warehouse"){Line("Read-only inspection requires an online character.");return;}
        if(!writable){Line("Only a lower-level character may be edited.");return;}
        Heading(section+"    /    Offline correction");
        ReasonField();
        if(section=="Progression")Progression();
        else if(section=="Items")Items();
        else if(section=="Skills")Skills();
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
    void Progression()
    {
        if(tool is "Set Level" or "Set XP" or "Set SP")
        {
            string key=tool.Substring(4).ToLowerInvariant();
            long current=character.GetProperty(key=="xp"?"experience":key=="sp"?"skillPoints":"level").GetInt64();
            Line("Current "+tool.Substring(4)+"    "+current,Gold);
            Field(key,"New "+tool.Substring(4),"",19);
            Row(("Apply",()=>{
                if(!long.TryParse(V(key),System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out long next) ||
                   current==next || key=="level" && next is <1 or >99)
                {Warn("Enter a different valid value.");return;}
                Mutate(key,(key=="level"?next:next-current).ToString(),true);
            }),("Cancel",Dismiss));
        }
        if(tool=="Set Name")
        {
            Field("rename","New name","",32);
            Row(("Rename",()=>{if(NameOK(V("rename")))Mutate("rename",V("rename"),true);else Warn("Use 3–32 English letters.");}));
        }
        if(tool=="Set Gender")
        {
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
            var options=active.Classes.Values.Where(v=>(v.Id.ToString()==term || v.Name.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0) && v.Ready && v.Available && v.Parent==N(character,"classId") &&
                v.Minimum<=N(character,"level") && active.Races.TryGetValue(v.Race,out var race) &&
                string.Equals(race,character.Text("race"),StringComparison.OrdinalIgnoreCase)).ToArray();
            if(options.Length==0)Line("No available direct advancement in the active catalog.",Muted);
            foreach(var choice in options)Row(("Advance to "+choice.Name,()=>Mutate("class",choice.Id.ToString(),true)));
        }
    }
    void Items()
    {
        Field("quantity","Quantity   1–30000","1",5);
        void Change(bool add)
        {
            string id=add?grant.ToString():V("object");
            if(!Positive(id)||!Positive(V("quantity"),30000)){Warn("Select an item and a valid quantity.");return;}
            Mutate(add?"additem":"removeitem",id+" "+V("quantity"),true);
        }
        if(tool=="Remove Item")
        {
            Field("object","Unequipped object ID","",10);
            Row(("Remove by instance ID",()=>Change(false)));
        }
        if(tool!="Add Item")return;
        if(Metadata==null){Line("Verified item catalog unavailable.");return;}
        if(grant>0)Row(("Grant "+WarehouseItemHover.Visual(grant).ItemName+"   #"+grant,()=>Change(true)));
        Field("search","Item name or ID");
        Choice("category","Category",new[]{"All"}.Concat(Enum.GetNames(typeof(ItemCategory)).Select(ItemLabels.Category)).ToArray(),()=>localPage=0);
        Catalog(false);
    }
    void Skills()
    {
        Line("Permanent trainer skills only. The server checks prerequisites.",Muted);
        if(Metadata==null){Line("Verified skill catalog unavailable.");return;}
        if(skill>0)
        {
            Line(Metadata.Skills[skill].Text("name")+"    #"+skill,Gold);
            Row((tool,()=>Mutate(tool=="Add Skill"?"grantskill":"removeskill",skill.ToString(),true)));
        }
        Field("skillSearch","Skill name or ID");Catalog(true);
    }
    void Catalog(bool skills)
    {
        Row(("Search",()=>{localPage=0;dirty=true;}));
        string term=V(skills?"skillSearch":"search");
        var rows=(skills?Metadata.Skills:Metadata.Items).Where(p=>
            (skills || V("category")=="All" || ItemLabels.Category(p.Value.Text("itemCategory"))==V("category")) &&
            (p.Key.ToString()==term || (p.Value.Text("name")??"").IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0))
            .OrderBy(p=>p.Key).ToArray();
        if(localPage*10>=rows.Length)localPage=0;
        Line(rows.Length+" matches    •    Page "+(localPage+1),Muted);
        Row(("Previous",localPage>0?()=>{localPage--;dirty=true;}:null),("Next",rows.Length>(localPage+1)*10?()=>{localPage++;dirty=true;}:null));
        foreach(var pair in rows.Skip(localPage*10).Take(10))
        {
            int id=pair.Key;
            bool protectedItem=!skills && (!Metadata.Policies.TryGetValue(id,out var rules) || rules.Quest || !rules.Consistent);
            CatalogRow(id,skills,pair.Value.Text("name")+(skills?"    Rank "+pair.Value.GetProperty("skillLevel"):"")+"    #"+id+
                (protectedItem?"   Protected":""),protectedItem?null:()=>{if(skills)skill=id;else grant=id;dirty=resetScroll=true;});
        }
    }
    void CatalogRow(int id,bool isSkill,string text,Action click)
    {
        var root=Box(content,"Entry",15,y,Body,36,Slate);
        var image=Box(root,"Icon",3,2,32,32,Color.white).GetComponent<Image>();
        if(isSkill)
        {
            var db=LocalPlayer.Instance.GetComponent<PlayerInteraction>().SkillVisuals;
            image.sprite=db && db.TryGetSkill(id,out var def)?def.Icon:RegistryDisplay.Neutral;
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
        if(key=="quests"){Line($"Quest #{N(row,"questId")}     Stage {N(row,"stage")}     {row.Text("status")}");return;}
        if(key=="skills")
        {
            int id=N(row,"id"),flags=N(row,"flags");
            string name="Skill";
            if(Metadata!=null && Metadata.Skills.TryGetValue(id,out var def))name=def.Text("name")+"   Rank "+def.GetProperty("skillLevel");
            string sources=string.Join(", ",new[]{(flags&1)!=0?"Learned":null,(flags&2)!=0?"Automatic":null,
                (flags&4)!=0?"Temporary":null,(flags&8)!=0?"Effective":null}.Where(v=>v!=null));
            CatalogRow(id,true,$"{name}    #{id}    Root {N(row,"root")}    {sources}",null);return;
        }
        int item=N(row,"itemId");
        var visual=WarehouseItemHover.Visual(item);
        CatalogRow(item,false,$"{visual.ItemName} ×{N(row,"quantity")}    {ItemLabels.Category(visual.CategoryLabel)}    #{item}\nObject {N(row,"objectId")}    {row.Text("slot")}    Enchant {N(row,"enchantLevel")}",null);
    }
    void Mutate(string key,string value="",bool reason=false)
    {
        if(!Selected || !session.Can(key) || key!="access" && Access>=session.Level)return;
        if(reason && !Reason(V("reason"))){Warn("Provide a reason with 3–120 characters including a letter.");return;}
        bool account=key is "access" or "ban" or "permban" or "unban" or "mute" or "unmute";
        bool offline=key is "level" or "xp" or "sp" or "rename" or "class" or "gender" or "additem" or "removeitem" or "grantskill" or "removeskill";
        if(!account && offline==Online){Warn(offline?"Log out the selected character first.":"Select an online player.");return;}
        int id=ID,accountId=Account,level=Access;
        string balance=key=="xp"?"experience":key=="sp"?"skillPoints":null;
        string name=Who;
        bool online=Online;
        var targetArg=account?Account.ToString():offline?ID.ToString():Who;
        string command=key+" "+targetArg+(value==""?"":" "+value)+(reason?" "+V("reason"):"");
        string detail=key switch
        {
            "xp" or "sp"=>character.GetProperty(balance)+" to "+V(key)+" (change "+value+")",
            "additem"=>WarehouseItemHover.Visual(grant).ItemName+"   #"+grant+" ×"+V("quantity"),
            "removeitem"=>"Object #"+V("object")+" ×"+V("quantity"),
            "grantskill" or "removeskill"=>Metadata.Skills[skill].Text("name")+" #"+skill,
            "mute" or "ban"=>value+" minutes", "class"=>ClassName(int.Parse(value)),
            "access"=>AdminSession.Role(Access)+" → "+AdminSession.Role(int.Parse(value))+" ("+value+")",_=>value
        };
        Confirm(Words(AdminSession.Contract[key])+"    "+detail+"\n"+Identity+(reason?"\nReason   "+V("reason"):""),()=>{
            if(!Selected || ID!=id || Who!=name || Online!=online)return;
            Request(online?"inspect "+name:"record "+id,d=>{
                ValidateCharacter(d,!online);
                if(balance!=null && d.GetProperty(balance).GetInt64()!=character.GetProperty(balance).GetInt64())
                {character=d;Warn("Balance changed. Review the new amount.");return;}
                if(N(d,"id")!=id || N(d,online?"account":"accountId")!=accountId || N(d,"access")!=level || d.Text("name")!=name)
                {character=default;Go(1,"Profile");Warn("Identity or access changed. Inspect again.");return;}
                Request(command,_=>{
                    character=default;inputs.Clear();grant=skill=0;Go(1,"Profile");
                    inputs["lookup"]=name;inputs["offline"]=id.ToString();
                    if(key!="kick" && key!="ban" && key!="permban")SelectCharacter(online?name:id.ToString(),!online);
                });
            });
        });
    }
}
