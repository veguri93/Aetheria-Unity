using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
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
        ["status"]="OpenAdmin",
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
    bool disposed,authorityKnown;
    string lastChatWrite;
    double lastChatTime;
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
        authorityKnown=true;Level=0;God=Hidden=FreeMp=false;allowed.Clear();Close();
    }
    internal void Tell(string text)
    {
        Status=text;chat?.Invoke(text);Changed?.Invoke();
    }
    string confirmation;
    bool mutation,detached;
    // Single write-ahead marker per acting character. No command arguments or replay.
    string marker,uncertain;
    Guid operation,query;
    internal Guid Operation=>operation;
    internal string ReviewAction=>uncertain;
    internal static bool Durable(string key)=>key is "additem" or "removeitem" or "level" or
        "xp" or "sp" or "setxp" or "setsp" or "class" or "gender" or "rename" or "grantskill" or
        "removeskill" or "access" or "mute" or "unmute" or "ban" or "permban" or "unban";
    internal void BindRecovery(string directory,int character)
    {
        OwnerId=character;
        marker=Path.Combine(directory,"gm-"+character+".pending");
        try
        {
            if(character<=0)throw new InvalidDataException();
            Directory.CreateDirectory(directory);
            var parts=File.ReadAllText(marker).Split(' ');
            if(parts.Length!=2 || !Durable(parts[0]) || !Guid.TryParseExact(parts[1],"D",out var id) || id==Guid.Empty)
                throw new InvalidDataException();
            uncertain=parts[0];operation=id;
        }
        catch(FileNotFoundException){}
        catch(Exception){uncertain="recovery storage unavailable";}
    }
    bool Reserve(string key,Guid id)
    {
        if(marker!=null)
        {
            try
            {
                using var stream=new FileStream(marker,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                var bytes=System.Text.Encoding.ASCII.GetBytes(key+" "+id);
                stream.Write(bytes,0,bytes.Length);stream.Flush(true);
            }
            catch(Exception){Tell("Cannot reserve operation. Check recovery storage. Nothing sent.");return false;}
        }
        operation=id;return true;
    }
    bool Release(string key)
    {
        if(operation!=Guid.Empty && marker!=null)
        {
            try
            {
                if(File.ReadAllText(marker)!=key+" "+operation)throw new InvalidDataException();
                File.Delete(marker);
            }
            catch(Exception){uncertain=key;Tell("Recovery marker unavailable. Changes blocked.");return false;}
        }
        operation=Guid.Empty;uncertain=null;return true;
    }
    internal string RecoveryHint=>operation==Guid.Empty?"Owner review required. Do not repeat.":
        "Check //status "+operation+". Do not repeat.";
    void Resolve(JsonElement data)
    {
        if(!Guid.TryParseExact(data.Text("operation"),"D",out var id) || id!=query || id==Guid.Empty)
        {Tell("Status mismatch. Outcome unresolved.");return;}
        bool committed=data.Text("state")=="committed";
        if(committed && operation==id && uncertain!=null && Release(uncertain))ResetView?.Invoke();
        Tell("Operation "+id+(committed?" committed. Refresh affected state.":" unresolved. Do not repeat."));
    }
    internal bool Chat(string text)
    {
        var parts=text.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length==0)return false;
        string key=parts[0].ToLowerInvariant();
        if(!Contract.ContainsKey(key) && key is not ("help" or "remove"))
        {Tell("Unknown administration command.");return true;}
        parts[0]=key;
        string line=string.Join(" ",parts);
        if(Busy || uncertain!=null && ChangesState(line)){Tell(Busy?"Waiting for server.":RecoveryHint);return true;}
        if(!Durable(key) && key!="status")return false;
        // Typed writes now travel over 155. Keep the chat route's rapid replay protection.
        if(key is "additem" or "removeitem" or "xp" or "sp")
        {
            if(string.Equals(lastChatWrite,line,StringComparison.OrdinalIgnoreCase) && clock()-lastChatTime<2)
            {Tell("Duplicate submission blocked.");return true;}
            if(Request(line,fromChat:true)){lastChatWrite=line;lastChatTime=clock();}
        }
        else Request(line,fromChat:true);
        return true;
    }
    static bool ChangesState(string line)
    {
        string key=line.Split(' ')[0];
        if(key=="teleport" && (line.StartsWith("teleport list ") || line.StartsWith("teleport categories ") ||
           line.StartsWith("teleport territories ") || line.StartsWith("teleport info ")))return false;
        return key is not ("admin" or "coords" or "directory" or "character" or "inspect" or "record" or "npc" or "online" or "npcs" or "status" or "inventory" or "equipment" or "skills" or "warehouse" or "quests");
    }
    internal bool Request(string line,Action<JsonElement> onOk=null,string success=null,bool fromChat=false)
    {
        if(disposed || Busy || string.IsNullOrEmpty(line))return false;
        string key=line?.Split(' ')[0];
        if(!Valid(line) || !Contract.ContainsKey(key) || (line!="admin" && (!fromChat && !Open || (!fromChat || authorityKnown) && !Can(key))))
        { Tell("Action unavailable or invalid input.");return false; }
        if(uncertain!=null && ChangesState(line))
        {Tell(RecoveryHint);return false;}
        double now=clock();
        while(times.Count>0 && times.Peek()<=now-10) times.Dequeue();
        if(times.Count>=30){Tell("Too many requests. Wait a few seconds.");return false;}
        if(key=="status" && (!line.StartsWith("status ",StringComparison.Ordinal) ||
            !Guid.TryParseExact(line.Substring(7),"D",out query) || query==Guid.Empty))
        {Tell("Use //status <operation-UUID>.");return false;}
        var id=Durable(key)?Guid.NewGuid():Guid.Empty;
        string command=id==Guid.Empty?line:"once "+id+" "+line;
        string payload="1|"+(sequence+1).ToString(CultureInfo.InvariantCulture)+"|"+command;
        if(command.Length>240 || payload.Length>256){Tell("Shorten the command.");return false;}
        if(id!=Guid.Empty && !Reserve(key,id))return false;
        sequence++;times.Enqueue(now);
        mutation=ChangesState(line);confirmation=success;detached=fromChat;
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
        var key=pending;if(mutation)uncertain=key;
        pending=null;completed=null;
        if(mutation || key=="status")Close();else Clear();
        Tell(key=="admin"?"Administration unavailable or timed out.":"No confirmation. "+(uncertain==null?"Request timed out.":RecoveryHint));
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
        authorityKnown=true;Level=level;allowed=next;God=god && Can("invul");Hidden=hidden && Can("invisible");FreeMp=free && Can("mp");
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
            if(!push && seq<=0)return;
            if(push)
            {
                State(data);
                if(!Can("admin"))Tell("Administration access revoked.");
                else {Status="GM state synchronized.";Changed?.Invoke();}
                return;
            }
            if((!Busy || seq!=sequence || (action!=pending && !(action=="invalid" && code!="ok"))))return;
            if(id==Guid.Empty && code!="unavailable")return;
            if(mutation && operation!=Guid.Empty && id!=operation)return;
            if(id!=Guid.Empty)
            {
                if(!replies.Add(id))return;
                recent.Enqueue(id);if(recent.Count>128)replies.Remove(recent.Dequeue());
                LastId=id;
            }
            var callback=completed;
            bool announce=mutation;
            bool background=announce && (detached || !Open || !Can(action));
            if(announce)
            {
                resolving=pending;
                if(code is "unconfirmed" or "duplicate" or "partial" or "too-large")uncertain=pending;
                else Release(pending);
            }
            pending=null;completed=null;
            if(action=="status" && code=="ok"){Resolve(data);return;}
            if(code!="ok")
            {
                if(action=="admin" || code=="denied")Clear();
                else if(code=="unconfirmed")Close();
                if(!background || code=="skill-unverified" && Open && Can(action))Rejected?.Invoke(action,code);
                string details=data.ValueKind==JsonValueKind.Number?" #"+data:
                    code=="partial" && data.ValueKind==JsonValueKind.Array?" Created IDs "+data:"";
                Tell(Error(code)+details+(uncertain!=null?" "+RecoveryHint:""));return;
            }
            if(background)
            {
                if(Open && Durable(action))ResetView?.Invoke();
                Tell(confirmation??(Contract[action]+" confirmed."));
                return;
            }
            if(action=="admin" || action is "invul" or "invisible" or "mp" && Open && Can(action))
            {
                State(data);
                if(action=="admin"){Open=Can("admin");if(Open && uncertain!=null)Tell(RecoveryHint);}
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
            if(Busy && mutation)uncertain=pending;
            else if(resolving!=null && operation!=Guid.Empty)uncertain=resolving;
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
        "partial" or "unconfirmed" or "duplicate"=>"Outcome uncertain ("+code+"). Do not repeat.",
        "unavailable"=>"Requested data or operation unavailable.", "too-large"=>"Result too large for the server response.",
        "skill-unverified"=>"Skill eligibility could not be verified. Class change deferred for server review. Inspect skills again.",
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
