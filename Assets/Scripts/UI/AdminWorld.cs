using System;
using System.Linq;
using System.Text.Json;
using UnityEngine;

public sealed partial class AdminPanel
{
    void Main()
    {
        switch(section)
        {
            case "World target":WorldTarget();break;
            case "Spawn NPC":
                Heading("NPC & monster catalog");
                if(session.Can("spawn") && tool=="Spawn")
                {
                    if(template>0){Line("Selected template   #"+template+"   "+V("templateName"),Gold);
                        Row(("Clear template",()=>{template=0;inputs.Remove("templateName");dirty=true;}));}
                    if(!session.Can("npcs"))Field("template","Template ID");
                    Field("count","Quantity   1–10","1",2);
                    Field("spawnPos","X Y Z   (optional)");Field("yaw","Rotation at X Y Z");
                    Row(("Spawn at my position",()=>Spawn(false)),("Spawn at coordinates",()=>Spawn(true)));
                }
                if(session.Can("npcs"))
                {
                    Choice("npcFilter","Type",new[]{"all","monsters","npcs","Monster","RaidBoss","GrandBoss","Merchant","Teleporter","Trainer","Guard","QuestNpc","Citizen","GuildMaster","WarehouseKeeper"},()=>NpcSearch());
                    Choice("npcSort","Sort",new[]{"id","name","level","type"},()=>NpcSearch());
                    Choice("npcOrder","Order",new[]{"asc","desc"},()=>NpcSearch());
                    Field("query","Name / !exact / ID");
                    Row(("Search templates",()=>NpcSearch()));
                    Rows("npcs");
                }
                break;
            case "Online players":
                Heading("Visible players");
                Row(("Load players",()=>FetchPage("online",1)));
                Rows("online");break;
            case "Teleport":
                if(tool=="Teleport")
                {
                    Row(("Registered Destinations",()=>{manual=false;dirty=true;}),("Coordinates",()=>{manual=true;dirty=true;}));
                    if(!manual){Registered();break;}
                }
                if(tool is "Coordinates" or "Teleport")Row(Do("coords","Get coordinates",Coordinates));
                Line(summary,Gold);
                if(tool=="Teleport")
                {
                    foreach(string axis in new[]{"X","Y","Z"})Field(axis,axis);
                    Row(("Teleport self",()=>{
                        var p=V("X")+" "+V("Y")+" "+V("Z");
                        if(!Coords(p)){Warn("Enter three finite coordinates within ±100000.");return;}
                        Confirm("Teleport yourself to "+p+"?\nTerrain safety is not checked.",()=>Request("teleport "+p));
                    }));
                }
                if(tool is "Go To" or "Summon")
                {
                    Field("player","Online player",Selected && Online?Who:"");
                    Row((tool+" player",()=>Travel(tool=="Summon"?"summon":"goto")));
                }
                break;
            case "Announcement":
                Heading("Server announcement");
                Field("broadcast","Message");
                Row(("Review announcement",()=>{
                    var message=V("broadcast");
                    if(!Reason(message)){Warn("Use 3–120 characters including a letter.");return;}
                    Confirm("Announce to every connected player?\n\n"+message,()=>Request("announce "+message,_=>inputs.Remove("broadcast")));
                }));break;
            case "History":
                Heading("Action history");
                if(session.ReviewAction!=null)
                    Line("Pending review: "+session.ReviewAction+". Check My actions. If needed, page back to the preceding request, then return to the result.",Gold);
                Row(Do("history","My actions",()=>History("history")),Do("lowerlogs","Lower ranks",()=>History("lowerlogs")),
                    Do("logs","All actions",()=>History("logs")));
                if(page.ValueKind==JsonValueKind.Array)
                {
                    if(page.GetArrayLength()==0)Line("No earlier entries.");
                    foreach(var e in page.EnumerateArray())
                    {
                        Line("#"+e.GetProperty("seq")+"   "+e.Text("utc")+"   "+e.Text("action")+"   /   "+e.Text("result"),Gold);
                        Line($"Account {e.GetProperty("actor")}   •   Character {e.GetProperty("character")}   →   {e.Text("target")}");
                        Line(e.Text("details"));Line(e.Text("request"),Muted);
                        if(list=="history" && session.Reviewable(e))
                            Row(("Review outcome #"+e.GetProperty("seq"),()=>ReviewOutcome(e)));
                    }
                    if(page.GetArrayLength()==5)Row(("Earlier entries",()=>History(list,page[4].GetProperty("seq").GetInt64())));
                }
                break;
        }
    }
    void Coordinates()=>Request("coords",data=>{
        var pos=string.Join(" ",new[]{"x","y","z"}.Select(k=>data.GetProperty(k).GetRawText()));
        foreach(string axis in new[]{"X","Y","Z"})inputs[axis]=data.GetProperty(axis.ToLowerInvariant()).GetRawText();summary="X Y Z     "+pos;
    });
    static bool NameOK(string name)=>name.Length is >=3 and <=32 && name.All(c=>c is >= 'A' and <= 'Z' or >= 'a' and <= 'z');
    void Travel(string key)
    {
        string name=V("player");
        if(!NameOK(name)){Warn("Enter an online character name.");return;}
        if(key=="goto" && session.Can("character")){resume="Go To";SelectName(name);}
        else if(key=="goto")Request("goto "+name);
        else if(session.Can("character")){resume="Summon";SelectName(name);}
        else Confirm("Summon "+name+" to your location?",()=>Request("summon "+name));
    }
    void History(string command,long before=0)=>Request(command+(before==0?"":" "+before),data=>{
        if(data.GetArrayLength()>5)throw new FormatException();
        foreach(var row in data.EnumerateArray())
        {
            row.GetProperty("seq").GetInt64();N(row,"actor");N(row,"character");
            foreach(var k in new[]{"action","utc","result","target","details","request"})row.Text(k);
        }
        if(command=="history")session.ObserveHistory(data);
        list=command;page=data;resetScroll=true;
    });
    void ReviewOutcome(JsonElement row)
    {
        int view=revision;
        if(list!="history" || !session.Reviewable(row))return;
        string action=row.Text("action"),targetText=row.Text("target");
        Confirm("I reviewed "+action+" / "+row.Text("result")+"\n"+targetText+"\n"+row.Text("details")+
            "\n"+row.Text("request")+"\nUnlock changes without repeating this operation?",()=>{
            if(view!=revision || list!="history" || !session.Acknowledge(row))return;
            ResetView();
            string[] parts=targetText.Split(' ');
            if(parts.Length>1 && int.TryParse(parts[1],out int id) && id>0)
            {
                if(parts[0]=="character" && session.Can("character"))
                {
                    Show("Character","Inspect");
                    if(action is "additem" or "removeitem" && session.Can("inventory"))resume="Inventory";
                    if(action is "grantskill" or "removeskill" && session.Can("skills"))resume="Skills";
                    Choose(id);return;
                }
                if(parts[0]=="entity" && session.Can("npc") && action!="delete")
                {Show("World target","Inspect");InspectNpc(id,null);return;}
            }
            if(action=="teleport" && session.Can("coords")){Show("Teleport","Coordinates");Coordinates();}
            else if(session.Can("admin"))Request("admin");
        });
    }
    JsonElement territories,categories,locations,destination;
    string region="all",regionName="All Territories",category="all";
    bool manual,travelOther;
    void ClearTravel()
    {
        territories=categories=locations=destination=default;
        region=category="all";regionName="All Territories";manual=travelOther=false;
    }
    void StartTravel()
    {
        manual=travelOther=false;destination=default;
        if(territories.ValueKind!=JsonValueKind.Object)LoadTerritories(1);
        else if(categories.ValueKind==JsonValueKind.Object)Locations(1);
        else Region(region,regionName);
    }
    void LoadTerritories(int number)
    {
        Request("teleport territories "+number,d=>{
            CheckPage(d,number,10);N(d,"total");
            foreach(var r in d.GetProperty("rows").EnumerateArray()){Require(N(r,"key")>0);N(r,"count");r.Text("name");}
            territories=d;
            if(categories.ValueKind!=JsonValueKind.Object)Region("all","All Territories");
        });
    }
    void Region(string token,string name)
    {
        dropdown=null;region=token;regionName=name;category="all";categories=locations=destination=default;
        Request("teleport categories "+region,d=>{
            N(d,"total");Require(d.GetProperty("rows").GetArrayLength()<=7);
            foreach(var r in d.GetProperty("rows").EnumerateArray()){r.Text("category");r.Text("label");N(r,"count");}
            categories=d;Locations(1);
        });
    }
    static string SearchToken(string text)
    {
        if(text=="" || AdminSession.Valid(text) && !text.TrimStart('!').StartsWith("?"))return text;
        string prefix=text.StartsWith("!")?"!?":"?";
        return prefix+BitConverter.ToString(System.Text.Encoding.UTF8.GetBytes(text.Substring(prefix.Length-1))).Replace("-","");
    }
    void Locations(int number)
    {
        destination=locations=default;
        string term=SearchToken(V("travelQuery"));if(term!=locationTerm)number=1;locationTerm=term;
        Request($"teleport list {region} {category} {number}"+(term==""?"":" "+term),d=>{
            CheckPage(d,number,5);N(d,"matches");
            foreach(var r in d.GetProperty("rows").EnumerateArray()){Require(N(r,"id")>0);r.Text("name");}
            locations=d;resetScroll=true;
        });
    }
    void Registered()
    {
        if(territories.ValueKind!=JsonValueKind.Object){Row(("Reload territories",StartTravel));return;}
        Row(("Territory / "+regionName,()=>{dropdown=dropdown=="regions"?null:"regions";dirty=true;}));
        if(dropdown=="regions")
        {
            Row(("All Territories",()=>Region("all","All Territories")));
            foreach(var r in territories.GetProperty("rows").EnumerateArray())
                Row(($"{r.Text("name")}  ({N(r,"count")})",()=>Region(N(r,"key").ToString(),r.Text("name"))));
            Pages(territories,LoadTerritories);return;
        }
        if(categories.ValueKind!=JsonValueKind.Object){Row(("Refresh categories",()=>Region(region,regionName)));return;}
        var rows=categories.GetProperty("rows").EnumerateArray().ToArray();
        string LabelFor(JsonElement r)=>r.Text("label")+" ("+N(r,"count")+")";
        string all="All Categories ("+N(categories,"total")+")";
        string[] labels=new[]{all}.Concat(rows.Select(LabelFor)).ToArray();
        int index=Array.FindIndex(rows,r=>r.Text("category")==category)+1;
        inputs["areaCategory"]=labels[index];
        Choice("areaCategory","Category",labels,()=>{
            int i=Array.IndexOf(labels,V("areaCategory"));category=i==0?"all":rows[i-1].Text("category");Locations(1);
        });
        Field("travelQuery","Name or ID","",96);Row(("Search destinations",()=>Locations(1)));
        if(destination.ValueKind==JsonValueKind.Object)
        {
            var d=destination;
            Line($"#{N(d,"id")}  {Value(d,"name")}  /  {Value(d,"territory")}  /  {Words(Value(d,"category"))}",Gold);
            Line(Value(d,"description",""));
            Line($"X {Value(d,"x")}   Y {Value(d,"y")}   Z {Value(d,"z")}   Facing {Value(d,"rotation")}",Muted);
            bool other=Flag(d,"character") && session.Can("summon") && session.Can("character");
            Row(("Self",()=>{travelOther=false;dirty=true;}),other?("Selected character",()=>{travelOther=true;dirty=true;}):default);
            if(travelOther)
            {
                if(!other)return;
                Row(("Choose player",()=>Database("Travel target")));
                if(!Selected || !Online || Access>=session.Level || ID==session.OwnerId){Line("Choose an online player of lower authority.");return;}
                Line(Identity);ReasonField();
            }
            else if(!Flag(d,"self"))return;
            Row((travelOther?"Teleport player":"Teleport self",()=>TravelTo(d)));
        }
        if(locations.ValueKind!=JsonValueKind.Object)return;
        Line($"Matches {N(locations,"matches")}    Page {N(locations,"page")}",Muted);
        foreach(var r in locations.GetProperty("rows").EnumerateArray())
        {
            int id=N(r,"id");
            Row(($"#{id}   {Value(r,"name")}   /   {Value(r,"territory")}",()=>{
                destination=default;
                Request("teleport info "+id,d=>{
                    Require(N(d,"id")==id);Flag(d,"self");Flag(d,"character");destination=d;resetScroll=true;
                });
            }));
        }
        Pages(locations,Locations);
    }
    void TravelTo(JsonElement d)
    {
        int dest=N(d,"id"),id=travelOther?ID:session.OwnerId;
        string why=travelOther?V("reason"):"";
        if(travelOther && !Reason(why)){Warn("Enter a reason for moving this character.");return;}
        string cmd=travelOther?$"teleport character {id} {dest} {why}":"teleport self "+dest;
        Confirm("Teleport "+(travelOther?Identity:"yourself")+" to "+Value(d,"name")+" #"+dest+"?\n"+why,()=>{
            Request(cmd,result=>{Require(N(result,"characterId")==id && N(result,"destinationId")==dest);destination=default;},(travelOther?"Moved "+Who+" to ":"Teleported to ")+Value(d,"name")+".");
        });
    }
    void NpcSearch(int n=1)
    {
        if(npcTerm!=V("query"))n=1;npcTerm=V("query");template=0;inputs.Remove("templateName");
        FetchPage($"npcs list {V("npcFilter","all")} {V("npcSort","id")} {V("npcOrder","asc")}",n);
    }
    void Spawn(bool explicitPosition)
    {
        string id=session.Can("npcs")?template.ToString():V("template");
        string amount=V("count"),pos=V("spawnPos");
        if(!Positive(id)||!Positive(amount,10)||explicitPosition && !Coords(pos)){Warn("Select a template, count 1–10 and valid location.");return;}
        string yaw=V("yaw");
        if(yaw!="" && (!explicitPosition || yaw.Contains(" ") || !Coords("0 0 "+yaw))){Warn("Use explicit coordinates with a valid rotation.");return;}
        Confirm($"Spawn {amount} × {V("templateName")} #{id}\nLocation   {(explicitPosition?pos:"your current position")}  {yaw}",
            ()=>Request("spawn "+id+" "+(explicitPosition?pos+" ":"")+amount+(yaw==""?"":" "+yaw),data=>{
                inputs["count"]="1";var ids=data.EnumerateArray().Select(v=>v.GetInt32()).ToArray();
                summary="Spawned IDs   "+string.Join(", ",ids);
                if(session.Can("npc") && ids.Length>0){Show("World target","Spawned NPCs");spawned=ids;InspectNpc(ids[0],null);}
            },"Spawn confirmed for template #"+id+" ×"+amount+"."));
    }
    void FetchPage(string query,int number)
    {
        if(number<1 || number>100000)return;
        page=default;list="";
        Request(query+" "+number+(query.StartsWith("npcs ") && V("query")!=""?" "+V("query"):""),data=>{
            var rows=data.GetProperty("rows");
            if(N(data,"page")!=number || rows.GetArrayLength()>10)throw new FormatException();
            data.GetProperty("more").GetBoolean();
            foreach(var row in rows.EnumerateArray())
            {
                switch(query.Split(' ')[0])
                {
                    case "npcs":N(data,"matches");N(data,"total");N(row,"level");Flag(row,"spawn");N(row,"id");row.Text("name");row.Text("type");break;
                    case "online":N(row,"sessionId");N(row,"level");row.Text("name");break;
                    case "skills":N(row,"id");N(row,"root");N(row,"flags");break;
                    case "quests":N(row,"questId");N(row,"stage");row.Text("status");break;
                    default:N(row,"objectId");N(row,"itemId");N(row,"quantity");N(row,"enchantLevel");row.Text("slot");break;
                }
            }
            page=data;list=query;resetScroll=true;
        });
    }
    void Rows(string key)
    {
        if(page.ValueKind!=JsonValueKind.Object || list.Split(' ')[0]!=key)return;
        int number=N(page,"page");
        if(key=="npcs")Line($"Matches {Value(page,"matches")}   Total {Value(page,"total")}",Gold);
        Line(page.GetProperty("rows").GetArrayLength()==0?"No matches.":"Page "+number,Muted);
        foreach(var row in page.GetProperty("rows").EnumerateArray())
        {
            if(key=="npcs")
            {
                int id=N(row,"id");var name=row.Text("name");
                var ops=string.Join(", ",new[]{"spawn","inspect","kill","delete","respawn"}.Where(k=>Value(row,k)=="True"));
                string label=$"#{id}    {name}    /    {row.Text("type")}    Lv.{N(row,"level")}\n{ops}";
                if(session.Can("spawn") && Flag(row,"spawn"))
                {
                    Row((label,()=>{tool="Spawn";template=id;inputs["templateName"]=name;resetScroll=dirty=true;}));
                    if(template==id)content.GetChild(content.childCount-1).GetComponent<UnityEngine.UI.Image>().color=Teal;
                }
                else Line(label);
            }
            else if(key=="online")
            {
                var name=row.Text("name");
                string label=$"{name}    /    Lv. {N(row,"level")}    /    Session {N(row,"sessionId")}";
                if(session.Can("character"))Row((label,()=>SelectName(name)));else Line(label);
            }
            else CharacterRow(key,row);
        }
        if(key=="npcs"){Pages(page,NpcSearch);return;}
        Row(("Previous",number>1?()=>FetchPage(list,number-1):null),
            ("Next",page.GetProperty("more").GetBoolean()?()=>FetchPage(list,number+1):null));
    }

    int[] spawned=Array.Empty<int>();
    ITargetable inspectedActor;
    void WorldTarget()
    {
        if(tool=="Spawned NPCs")foreach(int entity in spawned)Row(("Inspect #"+entity,()=>InspectNpc(entity,null)));
        if(Live(target))
        {
            Line($"{target.Name}    /    {target.GetType().Name}    /    Runtime #{targetId}",Gold);
            if(target is RemotePlayer or LocalPlayer)
                Row(Do("inspect","Inspect character",()=>SelectName(target.Name)));
            else if(target is Monster or Npc)
            {
                if(target is Monster m)Line($"Template {m.TemplateId}     HP {m.CurrentHp} / {m.MaxHp}");
                else Line("Template "+((Npc)target).TemplateId);
                Row(Do("npc","Inspect target",()=>InspectNpc(targetId,target)));
            }
        }
        else Line("Select a monster or NPC in the world.",Muted);
        if(!session.Can("npc"))return;
        Field("entity","Retained entity ID");
        Row(("Look up runtime ID",()=>{if(Positive(V("entity")))InspectNpc(int.Parse(V("entity")),null);else Warn("Enter a runtime ID.");}));
        if(npc.ValueKind!=JsonValueKind.Object)return;
        int id=N(npc,"id");string identity=$"{npc.Text("name")}   #{id}   /   Template {N(npc,"templateId")}";
        Line(identity,Gold);
        Line($"{Value(npc,"type")}   Lv.{Value(npc,"level")}   Generation {Value(npc,"generation")}   Life {Value(npc,"life")}");
        Line($"HP {Value(npc,"hp")}/{Value(npc,"maxHp")}   MP {Value(npc,"mp")}/{Value(npc,"maxMp")}   Dead {Value(npc,"dead")}   Spawned {Value(npc,"isSpawned")}");
        Line($"Position {Value(npc,"positionX")} {Value(npc,"positionY")} {Value(npc,"positionZ")}   Facing {Value(npc,"rotation")}");
        Line($"Spawn {Value(npc,"spawnPositionX")} {Value(npc,"spawnPositionY")} {Value(npc,"spawnPositionZ")}   Facing {Value(npc,"spawnRotation")}");
        Line($"Combat {Value(npc,"inCombat")}   Target {Value(npc,"target")}   Respawn {Value(npc,"pending")}   {Value(npc,"remainingMs")} ms");
        if(!Generation(npc,out _)){Line("Generation unavailable. Inspect again.");return;}
        void ActionRow(string key,string label)
        {
            if(Value(npc,key)=="True")Row(Do(key,label,()=>NpcAction(key,identity,inspectedActor)));
        }
        ActionRow("kill","Kill without rewards");ActionRow("respawn","Respawn retained monster");ActionRow("delete","Delete runtime instance");
    }
    static bool Matches(ITargetable t,int id)=>Live(t) && ReferenceEquals(Target,t) && t.ObjectId==id;
    static bool Generation(JsonElement data,out long gen)
    {
        gen=0;return data.TryGetProperty("generation",out var g) && g.ValueKind==JsonValueKind.Number && g.TryGetInt64(out gen) && gen>0;
    }
    void InspectNpc(int id,ITargetable selected)
    {
        npc=default;
        Request("npc "+id,d=>{
            if(N(d,"id")!=id || selected!=null && !Matches(selected,id)){Warn("Selection changed.");return;}
            N(d,"templateId");d.Text("name");
            npc=d;inspectedActor=selected;inputs["entity"]=id.ToString();
        });
    }
    void NpcAction(string key,string identity,ITargetable selected)
    {
        var old=npc;int id=N(old,"id");
        if(!Generation(old,out long gen) || !Flag(old,key))return;
        Confirm(Words(AdminSession.Contract[key])+" / "+identity+"  Generation "+gen+"\n"+
            (key=="delete"?"Remove runtime instance.":key=="kill"?"Death without rewards.":"Restore retained monster."),()=>{
            if(npc.ValueKind!=JsonValueKind.Object || N(npc,"id")!=id || !Generation(npc,out var current) || current!=gen ||
                selected!=null && (!Matches(selected,id) || selected is Npc n && n.TemplateId!=N(old,"templateId") ||
                    selected is Monster m && (m.IsDead || m.TemplateId!=N(old,"templateId"))))
            {npc=default;Warn("Target changed. Inspect again.");return;}
            npc=default;
            Request((key=="kill"?"kill npc":key)+" "+id+" "+gen,_=>{
                if(key!="delete")InspectNpc(id,null);
                else {inputs.Remove("entity");spawned=spawned.Where(x=>x!=id).ToArray();}
            });
        });
    }
}
