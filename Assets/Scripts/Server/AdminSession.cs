using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using UnityEngine;

// One outstanding command per authenticated gameplay channel. Never replay a write.
internal sealed class AdminSession
{
    // Wire vocabulary only. Minimum levels and the allowed subset come from 156.
    internal static readonly Dictionary<string,string> Contract = new()
    {
        ["admin"]="OpenAdmin",
        ["character"]="ViewCharacter",["directory"]="ViewCharacter",
        ["setxp"]="ModifyXp",["setsp"]="ModifySp",
        ["invul"]="SelfInvulnerability",
        ["invisible"]="SelfInvisibility",
        ["heal"]="SelfHeal",
        ["res"]="SelfResurrection",
        ["mp"]="UnlimitedMp",
        ["coords"]="Coordinates",
        ["teleport"]="SelfTeleport",
        ["goto"]="GoToPlayer",
        ["summon"]="SummonPlayer",
        ["npc"]="InspectNpc",
        ["npcs"]="InspectNpc",
        ["kill"]="KillTarget",
        ["spawn"]="SpawnNpc",
        ["delete"]="DeleteNpc",
        ["respawn"]="RespawnNpc",
        ["inspect"]="ViewCharacter",
        ["record"]="ViewCharacter",
        ["inventory"]="ViewInventory",
        ["equipment"]="ViewEquipment",
        ["skills"]="ViewSkills",
        ["quests"]="ViewQuests",
        ["warehouse"]="ViewWarehouse",
        ["healplayer"]="HealCharacter",
        ["resplayer"]="ResurrectCharacter",
        ["level"]="SetLevel",
        ["xp"]="ModifyXp",
        ["sp"]="ModifySp",
        ["additem"]="AddItem",
        ["removeitem"]="RemoveItem",
        ["gender"]="ChangeGender",
        ["class"]="ChangeClass",
        ["rename"]="ChangeName",
        ["grantskill"]="GrantSkill",
        ["removeskill"]="RemoveSkill",
        ["online"]="OnlinePlayers",
        ["mute"]="Mute",
        ["unmute"]="Unmute",
        ["kick"]="Kick",
        ["ban"]="TemporaryBan",
        ["permban"]="PermanentBan",
        ["unban"]="Unban",
        ["announce"]="Announcement",
        ["history"]="OwnHistory",
        ["lowerlogs"]="LowerHistory",
        ["logs"]="AllHistory",
        ["access"]="ChangeAdminLevel",
    };
    internal static string Role(int level)=>level switch {1=>"Game Master",2=>"Senior Game Master",3=>"Administrator",_=>"Player"};
    internal int Level {get;private set;}
    internal bool God,Hidden,FreeMp,Open;
    internal bool Busy=>pending!=null;
    internal Guid LastId {get;private set;}
    internal string Status {get;private set;}="";
    internal Action Changed;
    internal Action ResetView;
    readonly Action<long,string> send;
    readonly Action<string> chat;
    readonly Queue<double> times=new();
    readonly HashSet<Guid> replies=new();
    readonly Queue<Guid> recent=new();
    HashSet<string> allowed=new();
    long sequence;
    string pending;
    double deadline;
    bool disposed;
    Action<JsonElement> completed;
    readonly Func<double> clock;
    internal AdminSession(Action<long,string> send,Action<string> chat,Func<double> clock=null)
    {this.send=send;this.chat=chat;this.clock=clock??(()=>Time.realtimeSinceStartupAsDouble);}
    internal bool Can(string action)=>!disposed && Level>0 && allowed.Contains("admin") && allowed.Contains(action)
        && (action!="access" || Level==3);
    internal int OwnerId;
    internal Action<string,string> Rejected;
    internal static bool Valid(string line)=>!string.IsNullOrWhiteSpace(line) && line.Length<=240 &&
        line.All(c=>c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' || " .,+-_!?".Contains(c));
    internal void Toggle()
    {
        if(Open) Close();
        else if(!Busy) Request("admin");
    }
    internal void Close()
    {
        Open=false;completed=null;if(pending=="admin")pending=null;ResetView?.Invoke();Changed?.Invoke();
    }
    internal void Dispose()
    {
        disposed=true; pending=null; Clear(); Changed=null;ResetView=null;Rejected=null;
    }
    void Clear()
    {
        Level=0;God=Hidden=FreeMp=false;allowed.Clear();Close();
    }
    internal void Tell(string text)
    {
        Status=text;chat?.Invoke(text);Changed?.Invoke();
    }
    string confirmation;
    bool mutation,detached;
    // The audit's seq is a database cursor. The wire sequence is in details and restarts per session.
    string uncertain;
    long uncertainSeq,anchorCursor;
    Guid uncertainId,anchor,prior;
    internal string ReviewAction=>uncertain;
    void Hold(Guid id)
    {
        uncertain=pending;uncertainSeq=sequence;uncertainId=id;anchor=prior;anchorCursor=0;
    }
    internal void ObserveHistory(JsonElement rows)
    {
        if(uncertain==null || anchor==Guid.Empty)return;
        foreach(var row in rows.EnumerateArray())
            if(Guid.TryParse(row.Text("request"),out var id) && id==anchor)
                anchorCursor=row.GetProperty("seq").GetInt64();
    }
    internal bool Reviewable(JsonElement row)
    {
        if(!Open || Busy || uncertain==null || !Can("history") || OwnerId<=0 ||
           row.GetProperty("character").GetInt32()!=OwnerId || row.Text("action")!=uncertain ||
           !Guid.TryParse(row.Text("request"),out var id) || id==Guid.Empty)return false;
        string result=row.Text("result");
        // Only final decisions from the existing handlers can release the gate. A partial
        // spawn is final for the listed IDs, and still requires explicit review.
        if(result is not ("ok" or "partial" or "arguments" or "busy" or "capacity" or "class" or
            "class-level" or "coordinates" or "dead" or "denied" or "destination" or "duplicate" or
            "duration" or "equipment" or "gender" or "hierarchy" or "invalid-level" or "invalid-target" or
            "inventory" or "item" or "last-admin" or "load-failed" or "name" or "name-used" or
            "not-dead" or "not-despawned" or "not-found" or "not-monster" or "offline" or
            "online-or-recovering" or "prerequisite" or "protected" or "quantity" or "range" or
            "select-npc" or "skill" or "skill-incompatible" or "smaller-batch" or "stale" or
            "territory" or "unchanged" or "unequip-first" or "unsupported"))return false;
        if(uncertainId!=Guid.Empty)return id==uncertainId;
        return anchorCursor>0 && row.GetProperty("seq").GetInt64()>anchorCursor &&
            row.Text("details").StartsWith("seq="+uncertainSeq.ToString(CultureInfo.InvariantCulture)+" ",StringComparison.Ordinal);
    }
    internal bool Acknowledge(JsonElement row)
    {
        if(!Reviewable(row))return false;
        uncertain=null;
        Tell("Reviewed "+row.Text("action")+" / "+row.Text("result")+". No action repeated.");
        return true;
    }
    static bool ChangesState(string line)
    {
        string key=line.Split(' ')[0];
        if(key=="teleport" && (line.StartsWith("teleport list ") || line.StartsWith("teleport categories ") ||
           line.StartsWith("teleport territories ") || line.StartsWith("teleport info ")))return false;
        return key is not ("admin" or "coords" or "directory" or "character" or "inspect" or "record" or "npc" or "online" or "npcs" or "history" or "logs" or "lowerlogs" or "inventory" or "equipment" or "skills" or "warehouse" or "quests");
    }
    internal bool Request(string line,Action<JsonElement> onOk=null,string success=null)
    {
        if(disposed || Busy || string.IsNullOrEmpty(line))return false;
        string key=line?.Split(' ')[0];
        if(!Valid(line) || !Contract.ContainsKey(key) || (line!="admin" && (!Open || !Can(key))))
        { Tell("Action unavailable or invalid input.");return false; }
        if(uncertain!=null && ChangesState(line))
        {Tell("Uncertain outcome. Read My actions in Admin Logs before retrying.");return false;}
        double now=clock();
        while(times.Count>0 && times.Peek()<=now-10) times.Dequeue();
        if(times.Count>=30){Tell("Too many requests. Wait a few seconds.");return false;}
        string payload="1|"+(++sequence).ToString(CultureInfo.InvariantCulture)+"|"+line;
        if(payload.Length>256){Tell("Shorten the command.");return false;}
        times.Enqueue(now);
        mutation=ChangesState(line);confirmation=success;detached=false;prior=LastId;
        pending=key;completed=onOk;deadline=now+14;
        Status="Waiting for "+Contract[key]+"…";
        Changed?.Invoke();
        send(sequence,payload);
        return true;
    }

    internal void Tick(double now){if(Busy && now>=deadline)Fail(sequence);}
    internal void Fail(long seq)
    {
        if(disposed || !Busy || seq!=sequence)return;
        var key=pending;if(mutation)Hold(Guid.Empty);
        pending=null;completed=null;
        Clear();
        Tell(key=="admin"?"Administration unavailable or timed out.":"No confirmation. Check history and current state before retrying.");
    }
    static void Check(bool value){if(!value) throw new FormatException();}
    static void Unique(JsonElement data)
    {
        if(data.ValueKind==JsonValueKind.Object)
        {
            var keys=new HashSet<string>();
            foreach(var p in data.EnumerateObject()){Check(keys.Add(p.Name));Unique(p.Value);}
        }
        else if(data.ValueKind==JsonValueKind.Array) foreach(var row in data.EnumerateArray()) Unique(row);
    }
    void State(JsonElement data)
    {
        int level=data.GetProperty("level").GetInt32();
        var list=data.GetProperty("actions");
        Check(level>=0 && level<=3 && list.GetArrayLength()<=128 && !data.GetProperty("worldSettings").GetBoolean());
        var next=new HashSet<string>();
        foreach(var a in list.EnumerateArray())
        {
            string key=a.Text("command"),permission=a.Text("permission");
            Check(!string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(permission));
            if(Contract.TryGetValue(key,out string known)) Check(known==permission && next.Add(key));
        }
        bool god=data.GetProperty("invulnerable").GetBoolean(),hidden=data.GetProperty("invisible").GetBoolean(),
             free=data.GetProperty("unlimitedMp").GetBoolean();
        bool reset=Level!=level || !allowed.SetEquals(next) ;
        Level=level;allowed=next;God=god && Can("invul");Hidden=hidden && Can("invisible");FreeMp=free && Can("mp");
        if(reset)
        {
            completed=null;
            if(Busy && mutation)detached=true;
            else pending=null;
        }
        if(!Can("admin")){Clear();return;}
        if(reset)ResetView?.Invoke();
    }
    internal void Receive(byte[] bytes)
    {
        if(disposed || bytes==null || bytes.Length is 0 or >16384)return;
        string resolving=null;
        Guid resolvingId=Guid.Empty;
        try
        {
            using var doc=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=16});
            var root=doc.RootElement; Unique(root);
            Check(root.GetProperty("version").GetInt32()==1);
            long seq=root.GetProperty("seq").GetInt64();
            string action=root.Text("action"),code=root.Text("code");
            Guid id=root.GetProperty("id").GetGuid();
            Check(!string.IsNullOrEmpty(code) && code.Length<=64 && code.All(c=>char.IsLetterOrDigit(c)||c=='-'));
            root.TryGetProperty("data",out var data);
            bool push=seq==0 && action=="permissions" && code=="changed" && id==Guid.Empty;
            bool chatOpen=seq==0 && action=="admin" && code=="ok" && id!=Guid.Empty;
            if(push)
            {
                State(data);
                if(!Can("admin"))Tell("Administration access revoked.");
                else {Status="GM state synchronized.";Changed?.Invoke();}
                return;
            }
            // A late reply can identify an audit row, never complete a newer request.
            if(uncertain!=null && seq==uncertainSeq && action==uncertain && id!=Guid.Empty && !replies.Contains(id))
            {if(uncertainId==Guid.Empty)uncertainId=id;Changed?.Invoke();return;}
            if(!chatOpen && (!Busy || seq!=sequence || (action!=pending && !(action=="invalid" && code!="ok"))))return;
            if(id==Guid.Empty && code!="unavailable")return;
            if(id!=Guid.Empty)
            {
                if(!replies.Add(id))return;
                recent.Enqueue(id);if(recent.Count>128)replies.Remove(recent.Dequeue());
                LastId=id;
            }
            var callback=chatOpen?null:completed;
            bool announce=!chatOpen && mutation;
            bool background=announce && (detached || !Open || !Can(action));
            if(announce)
            {
                resolving=pending;resolvingId=id;
                if(code is "unconfirmed" or "duplicate" or "partial" or "too-large")Hold(id);
            }
            if(!chatOpen){pending=null;completed=null;}
            if(code!="ok")
            {
                if(action=="admin" || code is "denied" or "unconfirmed")Clear();
                if(!background)Rejected?.Invoke(action,code);
                string details=data.ValueKind==JsonValueKind.Number?" #"+data:
                    code=="partial" && data.ValueKind==JsonValueKind.Array?" Created IDs "+data:"";
                Tell(Error(code)+details);return;
            }
            if(background)
            {
                Tell(confirmation??(Contract[action]+" confirmed."));
                return;
            }
            if(action=="admin" || action is "invul" or "invisible" or "mp" && Open && Can(action))
            {
                State(data);
                if(action=="admin")Open=Can("admin");
            }
            if(!Open || !Can(action)){Changed?.Invoke();return;}
            Status=action=="admin"?"Permissions verified.":System.Text.RegularExpressions.Regex.Replace(Contract[action],"([a-z])([A-Z])","$1 $2")+" confirmed.";
            if(!announce && action!="admin")Status="Ready.";
            string message=confirmation??Status;
            if(action=="invul")message="Invulnerability "+(God?"enabled.":"disabled.");
            if(action=="invisible")message="Invisibility "+(Hidden?"enabled.":"disabled.");
            if(action=="mp")message="Unlimited MP "+(FreeMp?"enabled.":"disabled.");
            callback?.Invoke(data.Clone());
            if(announce)chat?.Invoke(message);
            Changed?.Invoke();
        }
        catch(Exception e) when(e is JsonException or FormatException or InvalidOperationException or KeyNotFoundException or ArgumentException or OverflowException)
        {
            if(Busy && mutation)Hold(Guid.Empty);
            else if(resolving!=null){pending=resolving;Hold(resolvingId);}
            pending=null;completed=null;Clear();Tell("Invalid administration response. Verify the outcome before retrying.");
        }
    }
    internal static string Error(string code)=>code switch
    {
        "denied"=>"Permission denied.", "hierarchy"=>"The target must have lower access.",
        "last-admin"=>"The last administrator cannot be demoted.",
        "online-or-recovering"=>"Character must log out and finish saving first.",
        "offline"=>"Character is offline or unavailable. Use the offline ID.",
        "stale" or "not-found" or "invalid-target" or "select-npc"=>"Target unavailable. Select it again.",
        "arguments" or "coordinates" or "range" or "duration"=>"Check the values and reason.",
        "partial" or "unconfirmed" or "duplicate"=>"Outcome uncertain ("+code+"). Check history before retrying.",
        "unavailable"=>"Requested data or operation unavailable.", "too-large"=>"Result too large for the server response.",
        "skill-incompatible"=>"Incompatible learned skill.", "prerequisite"=>"Missing prerequisite or dependent skill.",
        "class-level"=>"Level incompatible with class.", "unequip-first"=>"Unequip this item first.",
        "protected"=>"Item protected or quantity unavailable.", "capacity"=>"Insufficient inventory capacity.",
        "name-used"=>"Name already taken.", "territory"=>"Territory changed. Reload destinations.",
        "not-despawned"=>"Monster has no pending respawn.", "unchanged"=>"Already in that state.",
        "destination"=>"Destination no longer available.", "load-failed"=>"Unable to load inspection.",
         "busy"=>"Target or service is busy.",
        _=>"Request rejected: "+code.Replace('-',' ')+"."
    };
}
