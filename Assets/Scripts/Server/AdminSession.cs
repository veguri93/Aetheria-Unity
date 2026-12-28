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
    internal AdminSession(Action<long,string> send,Action<string> chat){this.send=send;this.chat=chat;}
    internal bool Can(string action)=>!disposed && Level>0 && allowed.Contains("admin") && allowed.Contains(action)
        && (action!="access" || Level==3)
        && (!Hidden || action is "admin" or "invisible" or "coords" or "online" or "inspect" or "npc" or "npcs" or "history");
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
        disposed=true; pending=null; Clear(); Changed=null;ResetView=null;
    }
    void Clear()
    {
        Level=0;God=Hidden=FreeMp=false;allowed.Clear();Close();
    }
    internal void Tell(string text)
    {
        Status=text;chat?.Invoke(text);Changed?.Invoke();
    }
    internal bool Request(string line,Action<JsonElement> onOk=null)
    {
        if(disposed || Busy || string.IsNullOrEmpty(line))return false;
        string key=line?.Split(' ')[0];
        if(!Valid(line) || !Contract.ContainsKey(key) || (line!="admin" && (!Open || !Can(key))))
        { Tell("Action unavailable or invalid input.");return false; }
        double now=Time.realtimeSinceStartupAsDouble;
        while(times.Count>0 && times.Peek()<=now-10) times.Dequeue();
        if(times.Count>=30){Tell("Too many requests. Wait a few seconds.");return false;}
        string payload="1|"+(++sequence).ToString(CultureInfo.InvariantCulture)+"|"+line;
        if(payload.Length>256){Tell("Shorten the command.");return false;}
        times.Enqueue(now);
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
        var key=pending;pending=null;completed=null;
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
        bool reset=Level!=level || !allowed.SetEquals(next) || Hidden!=hidden;
        Level=level;allowed=next;God=god;Hidden=hidden;FreeMp=free;
        if(!Can("admin")){Clear();return;}
        if(reset)ResetView?.Invoke();
    }
    internal void Receive(byte[] bytes)
    {
        if(disposed || bytes==null || bytes.Length is 0 or >16384)return;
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
                pending=null;completed=null;
                State(data);
                ResetView?.Invoke();
                Tell(Can("admin")?"Permissions refreshed.":"Administration access revoked.");
                return;
            }
            if(!chatOpen && (!Busy || seq!=sequence || (action!=pending && !(action=="invalid" && code!="ok"))))return;
            if(id==Guid.Empty && code!="unavailable")return;
            if(id!=Guid.Empty)
            {
                if(!replies.Add(id))return;
                recent.Enqueue(id);if(recent.Count>128)replies.Remove(recent.Dequeue());
                LastId=id;
            }
            var callback=chatOpen?null:completed;
            if(!chatOpen){pending=null;completed=null;}
            if(code!="ok")
            {
                if(action=="admin" || code is "denied" or "unavailable" or "unconfirmed" or "partial")Clear();
                Tell(Error(code));return;
            }
            if(action=="admin" || action is "invul" or "invisible" or "mp" && Open && Can(action))
            {
                State(data);
                if(action=="admin")Open=Can("admin");
            }
            if(!Open || !Can(action)){Changed?.Invoke();return;}
            Status=action=="admin"?"Permissions verified.":System.Text.RegularExpressions.Regex.Replace(Contract[action],"([a-z])([A-Z])","$1 $2")+" confirmed.";
            if(action!="admin" && action is not ("inspect" or "record" or "npc" or "online" or "npcs" or "history" or "logs" or "lowerlogs" or "inventory" or "equipment" or "skills" or "warehouse" or "quests"))
                chat?.Invoke(Status);
            callback?.Invoke(data.Clone());
            Changed?.Invoke();
        }
        catch(Exception e) when(e is JsonException or FormatException or InvalidOperationException or KeyNotFoundException or ArgumentException or OverflowException)
        {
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
        "unavailable"=>"Administration is unavailable.", "too-large"=>"Result too large for the server response.",
        "hidden"=>"Reveal yourself before using this action.", "busy"=>"Target or service is busy.",
        _=>"Request rejected: "+code.Replace('-',' ')+"."
    };
}
