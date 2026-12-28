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
                    if(template>0)Line("Selected template   #"+template+"   "+V("templateName"),Gold);
                    if(!session.Can("npcs"))Field("template","Template ID");
                    Field("count","Quantity   1–10","1",2);
                    Field("spawnPos","X Y Z   (optional)");
                    Row(("Spawn at my position",()=>Spawn(false)),("Spawn at coordinates",()=>Spawn(true)));
                }
                if(session.Can("npcs"))
                {
                    Field("query","Name word or ID");
                    Row(("Search templates",()=>{
                        var q=V("query");
                        if(q.Contains(" "))Warn("Search for one word or numeric ID.");
                        else FetchPage("npcs "+(q==""?"all":q),1);
                    }));
                    Rows("npcs");
                }
                break;
            case "Online players":
                Heading("Visible players");
                Row(("Load players",()=>FetchPage("online",1)));
                Rows("online");break;
            case "Teleport":
                Heading("Relocation");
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
        if(key=="goto")Request("goto "+name);
        else if(session.Can("inspect"))SelectCharacter(name,false,true);
        else Confirm("Summon "+name+" to your location?",()=>Request("summon "+name));
    }
    void History(string command,long before=0)=>Request(command+(before==0?"":" "+before),data=>{
        if(data.GetArrayLength()>5)throw new FormatException();
        foreach(var row in data.EnumerateArray())
        {
            row.GetProperty("seq").GetInt64();N(row,"actor");N(row,"character");
            foreach(var k in new[]{"action","utc","result","target","details","request"})row.Text(k);
        }
        list=command;page=data;resetScroll=true;
    });
    void Spawn(bool explicitPosition)
    {
        string id=session.Can("npcs")?template.ToString():V("template");
        string amount=V("count"),pos=V("spawnPos");
        if(!Positive(id)||!Positive(amount,10)||explicitPosition && !Coords(pos)){Warn("Select a template, count 1–10 and valid location.");return;}
        Confirm($"Spawn {amount} × {V("templateName")} #{id}\nLocation   {(explicitPosition?pos:"your current position")}",
            ()=>Request("spawn "+id+" "+(explicitPosition?pos+" ":"")+amount,data=>{
                inputs["count"]="1";Warn("Spawned IDs   "+string.Join(", ",data.EnumerateArray().Select(v=>v.GetInt32())));
            }));
    }
    void FetchPage(string query,int number)
    {
        if(number<1 || number>100000)return;
        page=default;list="";
        Request(query+" "+number,data=>{
            var rows=data.GetProperty("rows");
            if(N(data,"page")!=number || rows.GetArrayLength()>10)throw new FormatException();
            data.GetProperty("more").GetBoolean();
            foreach(var row in rows.EnumerateArray())
            {
                switch(query.Split(' ')[0])
                {
                    case "npcs":N(row,"id");row.Text("name");row.Text("type");break;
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
        Line(page.GetProperty("rows").GetArrayLength()==0?"No matches.":"Page "+number,Muted);
        foreach(var row in page.GetProperty("rows").EnumerateArray())
        {
            if(key=="npcs")
            {
                int id=N(row,"id");var name=row.Text("name");
                string label=$"#{id}    {name}    /    {row.Text("type")}";
                if(session.Can("spawn"))Row((label,()=>{tool="Spawn";template=id;inputs["templateName"]=name;resetScroll=dirty=true;}));
                else Line(label);
            }
            else if(key=="online")
            {
                var name=row.Text("name");
                string label=$"{name}    /    Lv. {N(row,"level")}    /    Session {N(row,"sessionId")}";
                if(session.Can("inspect"))Row((label,()=>SelectCharacter(name,false)));else Line(label);
            }
            else CharacterRow(key,row);
        }
        Row(("Previous",number>1?()=>FetchPage(list,number-1):null),
            ("Next",page.GetProperty("more").GetBoolean()?()=>FetchPage(list,number+1):null));
    }

    void WorldTarget()
    {
        Heading("World target");
        if(Live(target))
        {
            Line($"{target.Name}    /    {target.GetType().Name}    /    Runtime #{targetId}",Gold);
            if(target is RemotePlayer or LocalPlayer)
                Row(Do("inspect","Inspect character",()=>SelectCharacter(target.Name,false)));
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
        Line(identity,Gold);Line($"{npc.Text("type")}    Level {N(npc,"level")}    HP {npc.GetProperty("hp")}    Life {npc.GetProperty("life")}");
        Line($"Position   {npc.GetProperty("positionX")}   {npc.GetProperty("positionY")}   {npc.GetProperty("positionZ")}");
        if(!npc.GetProperty("isSpawned").GetBoolean())
            Row(Do("respawn","Respawn retained monster",()=>NpcAction("respawn",identity,null)));
        else if(targetId==id && Live(target) && target is Monster or Npc)
        {
            if(target is Monster && !targetDead)Row(Do("kill","Kill without rewards",()=>NpcAction("kill",identity,target)));
            Row(Do("delete","Delete runtime instance",()=>NpcAction("delete",identity,target)));
        }
    }
    static bool Matches(ITargetable t,int id)=>Live(t) && ReferenceEquals(Target,t) && t.ObjectId==id;
    void InspectNpc(int id,ITargetable selected)
    {
        npc=default;
        Request("npc "+id,d=>{
            if(N(d,"id")!=id || selected!=null && !Matches(selected,id)){Warn("Selection changed.");return;}
            N(d,"templateId");N(d,"level");d.Text("name");d.Text("type");d.GetProperty("isSpawned").GetBoolean();
            foreach(var k in new[]{"positionX","positionY","positionZ","life","hp"})d.GetProperty(k);
            npc=d;inputs["entity"]=id.ToString();
        });
    }
    void NpcAction(string key,string identity,ITargetable selected)
    {
        var old=npc;int id=N(old,"id");
        bool Valid()=>selected==null || Matches(selected,id) && (selected is not Npc n || n.TemplateId==N(old,"templateId")) && (selected is not Monster m || !m.IsDead && m.TemplateId==N(old,"templateId"));
        Confirm(Words(AdminSession.Contract[key])+"    /    "+identity+"\n"+(key=="delete"?"Removes the instance without normal respawn.":key=="kill"?"Normal death without rewards.":"Return the retained monster to the world."),()=>{
            if(!Valid()){Warn("Target changed. Inspect again.");return;}
            Request(key=="kill"?"npc":"npc "+id,fresh=>{
                if(!Valid() || new[]{"id","life","templateId","isSpawned"}.Any(k=>old.GetProperty(k).GetRawText()!=fresh.GetProperty(k).GetRawText()))
                {npc=default;Warn("Target changed. Inspect again.");return;}
                Request(key=="kill"?"kill":key+" "+id,_=>npc=default);
            });
        });
    }
}
