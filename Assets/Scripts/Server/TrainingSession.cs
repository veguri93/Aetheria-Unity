using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

// One session per accepted channel. No socket, inventory or progression writes.
internal sealed class TrainingSession
{
    internal static TrainingSession Current => GameServerConnection.Instance ? GameServerConnection.Instance.Training : null;
    internal sealed class Skill
    {
        internal int Root, Id, Rank, Flags;
        internal long Reuse;
        internal bool Effective => (Flags & 8)!=0;
        internal string Sources => string.Join(" + ",new[]{
            (Flags&1)!=0 ? "Learned" : null, (Flags&2)!=0 ? "Automatic" : null,
            (Flags&4)!=0 ? "Temporary" : null }.Where(s=>s!=null));
    }
    internal sealed class Binding
    {
        internal int Saved, Root, Effective;
    }
    internal sealed class Offer
    {
        internal int Root, Id, Current, Rank, Level, Book, Previous, Prerequisite;
        internal long Cost;
        internal string Reason;
        internal string Action => "learnskill "+Id.ToString(CultureInfo.InvariantCulture);
    }
    internal static readonly Dictionary<string,string> Reasons=new()
    {
        ["ready"]="Ready", ["learned"]="Skill learned", ["upgraded"]="Skill upgraded",
        ["owned"]="Already learned or superseded", ["level"]="Character level too low",
        ["previous"]="Previous rank required", ["prerequisite"]="Prerequisite skill missing",
        ["book"]="Required spellbook missing or unusable", ["unconfigured"]="Spellbook not configured",
        ["disabled"]="Paid learning disabled", ["insufficient"]="Insufficient SP",
        ["busy"]="Trade or recovery in progress", ["ineligible"]="Not eligible at this trainer",
        ["page"]="Not available on this page", ["stale"]="Trainer interaction expired",
        ["unconfirmed"]="Purchase unconfirmed. Refresh your character before trying again."
    };

    sealed class Pages
    {
        string header;
        int next;
        List<string[]> rows;
        internal bool Partial => rows!=null;
        internal List<string[]> Add(string[] f,int width)
        {
            Require(f.Length==width);
            int index=Int(f[width-3]), count=Int(f[width-2],1);
            string key=string.Join("|",f,0,width-3)+"|"+count;
            Require(count<=128 && index<count && index==next && (index==0 || key==header));
            var lines=f[width-1].Length==0 ? Array.Empty<string>() : f[width-1].Split(';');
            Require(lines.Length<=20 && (lines.Length>0 || count==1));
            if(index==0) { header=key;rows=new List<string[]>(); }
            foreach(var line in lines) { Require(line.Length!=0); rows.Add(line.Split(',')); }
            if(++next<count) return null;
            var result=rows;
            rows=null; next=0;
            return result;
        }
    }
    readonly Pages ownership=new(), options=new();
    internal long Revision { get; private set; }
    internal long Balance { get; private set; }
    internal Dictionary<int,Skill> Skills { get; private set; }=new();
    internal Dictionary<int,Binding> Bindings { get; private set; }=new();
    Dictionary<int,(int type,int id)> bar, nextBar;
    HashSet<int> effective,nextSkills;
    readonly Dictionary<int,int> roots=new();
    int pendingNpc,pendingId;
    string pendingToken;
    double until;
    internal bool Pending => pendingToken!=null && Time.realtimeSinceStartupAsDouble<until;
    internal int Root(int id) => roots.TryGetValue(id,out var root)?root:id;
    internal bool Ready => Revision>0 && !ownership.Partial && nextBar==null && nextSkills==null;
    static void Require(bool valid)
    {
        if(!valid) throw new InvalidDataException("Invalid training snapshot.");
    }
    static int Int(string value,int min=0)
    {
        Require(int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out var n) && n>=min);
        return n;
    }
    static long Long(string value,long min=0)
    {
        Require(long.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out var n) && n>=min);
        return n;
    }
    static string[] Fields(ClientPacket packet,int size)
    {
        Require(packet.Data!=null && packet.Data.Length>0 && packet.Data.Length<4096);
        foreach(byte b in packet.Data) Require(b>32 && b<127);
        var fields=Encoding.ASCII.GetString(packet.Data).Split('|');
        Require(fields.Length==size && fields[0]=="1");
        return fields;
    }

    // 40 and 36 are staged. Only a complete 143 commits the effective book and bar.
    internal void ReadOwnership(ClientPacket packet,bool publish)
    {
        if(packet.Type==40 || packet.Type==36)
        {
            Require(!ownership.Partial && packet.Data!=null);
            string text=Encoding.ASCII.GetString(packet.Data);
            if(packet.Type==40)
            {
                var ids=new HashSet<int>();
                if(text.Length>0) foreach(string id in text.Split('|')) Require(ids.Add(Int(id,1)));
                nextSkills=ids;
            }
            else
            {
                var slots=new Dictionary<int,(int,int)>();
                if(text.Length>0) foreach(string line in text.Split(';'))
                {
                    var parts=line.Split(',');
                    Require(parts.Length==4 && Int(parts[0])==0);
                    int slot=Int(parts[1],1),type=Int(parts[2],1);
                    Require(slot<=36 && type<=2 && slots.TryAdd(slot,(type,Int(parts[3],1))));
                }
                nextBar=slots;
            }
            return;
        }
        Require(packet.Type==143);
        var f=Fields(packet,6);
        long revision=Long(f[1],1), balance=Long(f[2]);
        var rows=ownership.Add(f,6);
        if(rows==null) return;
        if(revision<=Revision) { nextBar=null;nextSkills=null;return; }
        var book=new Dictionary<int,Skill>();
        var active=new Dictionary<int,int>();
        var bindings=new Dictionary<int,Binding>();
        var slotsNow=nextBar??bar;
        var idsNow=nextSkills??effective;
        Require(slotsNow!=null && idsNow!=null);
        foreach(var r in rows)
        {
            Require(r.Length==6);
            if(r[0]=="S")
            {
                var s=new Skill{Root=Int(r[1],1),Id=Int(r[2],1),Rank=Int(r[3]),Flags=Int(r[4],1),Reuse=Long(r[5])};
                Require(bindings.Count==0 && s.Flags<=15 && (s.Flags&7)!=0 && (s.Rank>0 || !s.Effective)
                    && book.TryAdd(s.Id,s) && (!s.Effective || active.TryAdd(s.Root,s.Id)));
            }
            else
            {
                Require(r[0]=="B" && Int(r[1])==0);
                int slot=Int(r[2],1);
                var b=new Binding{Saved=Int(r[3],1),Root=Int(r[4],1),Effective=Int(r[5])};
                active.TryGetValue(b.Root,out int resolved);
                Require(slot<=36 && resolved==b.Effective && slotsNow.TryGetValue(slot,out var entry)
                    && entry.type==1 && entry.id==(resolved==0?b.Saved:resolved) && bindings.TryAdd(slot,b));
                if(book.TryGetValue(b.Saved,out var saved)) Require(saved.Root==b.Root);
            }
        }
        Require(slotsNow.Values.Count(x=>x.type==1)==bindings.Count && active.Values.All(idsNow.Contains));
        foreach(int id in idsNow) Require(book.TryGetValue(id,out var row) && (row.Effective || row.Rank==0));
        bar=slotsNow;effective=idsNow;nextBar=null;nextSkills=null;
        Skills=book;Bindings=bindings;Revision=revision;Balance=balance;
        foreach(var skill in Skills.Values) roots[skill.Id]=skill.Root;
        foreach(var b in bindings.Values) roots[b.Saved]=b.Root;
        if(!publish) return;
        foreach(var skill in Skills.Values)
            if(skill.Effective) SkillReuseTracker.Sample(skill.Root,skill.Reuse);
        ClientSkillBook.SetSkills(active.Values);
        RenderBar();
    }

    internal void RenderBar()
    {
        var ui=UnityEngine.Object.FindAnyObjectByType<SkillShortcutBarUI>(FindObjectsInactive.Include);
        if(!ui || bar==null) return;
        ui.ClearAllShortcuts();
        foreach(var entry in bar)
            ui.LoadShortcut(entry.Key,(ShortcutType)entry.Value.type,entry.Value.id);
    }
    internal bool Allows(int slot,int id) => Ready && Bindings.TryGetValue(slot,out var b) && b.Effective==id && id>0;

    internal void Receive(ClientPacket packet)
    {
        if(packet.Type is 36 or 40 or 143) { ReadOwnership(packet,true); return; }
        Require(packet.Type is 144 or 145);
        var f=Fields(packet,packet.Type==144?7:6);
        int npc=Int(f[1],1);
        string token=f[2];
        Require(token.Length==32 && token.All(Uri.IsHexDigit));
        if(packet.Type==145)
        {
            int id=Int(f[3],1);
            Require(Reasons.ContainsKey(f[4]) && f[4]!="ready");
            long remaining=Long(f[5]);
            if(npc!=pendingNpc || token!=pendingToken || id!=pendingId) return;
            pendingToken=null;
            Balance=remaining;
            string message=SkillPresentation.Name(id)+" - "+Reasons[f[4]]+"  |  SP "+remaining;
            if(ChatManager.Instance) ChatManager.Instance.AddCombatMessage(GameMessageType.System,message);
            NpcHtmlWindow.Instance?.TrainingResult(npc,token,message);
            return;
        }
        long balance=Long(f[3]);
        var rows=options.Add(f,7);
        if(rows==null) return;
        var offers=new List<Offer>();
        int prior=0;
        foreach(var r in rows)
        {
            Require(r.Length==10 && Reasons.ContainsKey(r[9]) && r[9] is not ("learned" or "upgraded"));
            var o=new Offer{Root=Int(r[0],1),Id=Int(r[1],1),Current=Int(r[2]),Rank=Int(r[3],1),
                Level=Int(r[4]),Cost=Long(r[5]),Book=Int(r[6]),Previous=Int(r[7]),Prerequisite=Int(r[8]),Reason=r[9]};
            Require(o.Id>prior);
            prior=o.Id;
            offers.Add(o);
        }
        NpcHtmlWindow.Instance?.TrainingOptions(this,npc,token,balance,offers);
    }
    internal bool Begin(int npc,string token,Offer offer)
    {
        if(this!=Current || Pending || token==pendingToken || offer.Reason!="ready" || offer.Book>0 && ItemPolicy.Protected(offer.Book)) return false;
        pendingNpc=npc;pendingToken=token;pendingId=offer.Id;
        until=Time.realtimeSinceStartupAsDouble+10;
        return true;
    }
}
