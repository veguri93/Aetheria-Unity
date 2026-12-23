using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// Pure wire decoder. Also used before the Unity scene is admitted.
internal sealed class CombatWire
{
    internal readonly struct Actor
    {
        internal readonly string Kind;
        internal readonly int Id, Owner;
        internal readonly long Life;
        internal (string,int) Key => (Kind,Id);
        internal Actor(string kind,int id,long life,int owner)
        {
            Kind=kind; Id=id; Life=life; Owner=owner;
            Check(kind switch {
                "P" or "M"=>id>0 && owner==0,
                "U"=>id>0 && owner>0 && life>0,
                "X"=>id==0 && owner==0 && life==0,
                _=>false
            });
        }
        internal bool Local(int session)=>Kind=="P" && Id==session;
        internal string Label => Kind switch {
            "X"=>"Unavailable", "U"=>$"Unit #{Id} (owner #{Owner})",
            "M"=>"Monster #"+Id, _=>"Player #"+Id
        };
    }

    internal sealed class Action
    {
        internal Actor Source, Target;
        internal long Sequence, Id, Elapsed;
        internal string Kind;
        internal int Root, Skill, Index, Ordinal, Duration, Flags, HP, MP, CP, Absorbed, Shield;
        internal bool Private;
        internal double Received;
        internal bool Strike=>Kind is "physical" or "physicalTick" or "magic" or "magicTick";
        internal bool Terminal=>Kind is "complete" or "cancel" or "interrupt";
        internal bool Hit=>(Flags&1)!=0;
        internal bool Lethal=>(Flags&8)!=0;
        internal float Progress(double now)=>Duration==0 ? 1 : (float)Math.Clamp((Elapsed+(now-Received)*1000)/Duration,0,1);
    }
    internal sealed class Effect
    {
        internal long Remaining, ActionId;
        internal Actor Source;
        internal int Root, Skill, Index, Stacks, Capacity;
        internal string Kind, Actions;
        internal double Slow, Until;
        internal bool Interrupt;
        internal bool Public=>Kind is "Stun" or "Root" or "Silence" or "Sleep" or "Fear" or "Slow" or "Disarm" or "Taunt";
    }
    internal sealed class State
    {
        internal Actor Actor;
        internal long Revision;
        internal int Mask;
        internal readonly List<Effect> Effects=new();
    }

    static void Check(bool ok)
    {
        if(!ok) throw new InvalidDataException("Invalid combat presentation v1 frame.");
    }
    static readonly CultureInfo Culture=CultureInfo.InvariantCulture;
    static int I(string field,int min=0)
    {
        Check(int.TryParse(field,min<0?NumberStyles.AllowLeadingSign:NumberStyles.None,Culture,out int v)
            && v>=min && field[0]!='+');
        return v;
    }
    static long L(string field,long min=0)
    {
        Check(long.TryParse(field,NumberStyles.None,Culture,out long v) && v>=min);
        return v;
    }
    static Actor Key(string[] f,int start)=>new(f[start],I(f[start+1]),L(f[start+2]),I(f[start+3]));
    internal static Actor Key(string field)
    {
        var f=field.Split(',');
        Check(f.Length==4);
        return Key(f,0);
    }
    static string[] Fields(ClientPacket p,int count)
    {
        Check(p.Data!=null && p.Data.Length>0 && p.Data.Length<=65533);
        foreach(byte b in p.Data) Check(b>=33 && b<=126);
        var f=Encoding.ASCII.GetString(p.Data).Split('|');
        Check(f.Length==count && f[0]=="1");
        return f;
    }

    internal static Action Event(ClientPacket p)
    {
        var f=Fields(p,18);
        var a=new Action {Sequence=L(f[1],1),Id=L(f[2],1),Elapsed=L(f[3]),Source=Key(f[4]),Target=Key(f[5]),
            Root=I(f[6]),Skill=I(f[7]),Kind=f[8],Index=I(f[9],-1),Ordinal=I(f[10]),Duration=I(f[11]),
            Flags=I(f[12]),Private=f[13]!="-",Received=p.ReceivedAt};
        Check(a.Strike || a.Terminal || a.Kind is "start" or "toggleOn" or "toggleOff" or "heal" or "regen" or "drain" or "transfer" or "resist" or "revive");
        Check(a.Source.Kind!="X" || a.Target.Kind!="X");
        Check((a.Root==0)==(a.Skill==0) && (a.Skill>0 || a.Kind=="physical" && a.Index==-1 && a.Ordinal==1));
        Check((a.Kind=="start" || a.Duration==0) && a.Flags<=15 && (a.Strike ? a.Ordinal>0 && (!a.Lethal || a.Hit) : a.Flags==0));
        if(a.Private)
        {
            a.HP=I(f[13],int.MinValue); a.MP=I(f[14],int.MinValue); a.CP=I(f[15],int.MinValue);
            a.Absorbed=I(f[16]); a.Shield=I(f[17]);
            bool zero=a.HP==0 && a.MP==0 && a.CP==0 && a.Absorbed==0 && a.Shield==0;
            if(a.Strike) Check(a.Hit ? a.HP<=0 && a.MP<=0 && a.CP<=0 :
                a.HP==0 && a.MP==0 && a.CP==0 && a.Absorbed==0);
            else if(a.Kind=="drain") Check(a.MP<=0 && a.HP==0 && a.CP==0);
            else if(a.Kind is "heal" or "regen" or "transfer" or "revive") Check(a.HP>=0 && a.MP>=0 && a.CP>=0);
            else Check(zero);
            Check(a.Strike || a.Absorbed==0 && a.Shield==0);
            Check(a.Shield==0 || (a.Flags&4)!=0);
        }
        else for(int i=14;i<18;i++) Check(f[i]=="-");
        return a;
    }

    State pending;
    int next,pages;
    readonly HashSet<(int,int)> keys=new();
    internal bool Partial=>pending!=null;
    internal State Page(ClientPacket p)
    {
        var f=Fields(p,7);
        long revision=L(f[1],1);
        Actor actor=Key(f[2]);
        int mask=I(f[3]),index=I(f[4]),count=I(f[5],1);
        Check(actor.Kind!="X" && mask<=1023 && index==next && index<count && count<=5462);
        if(index==0)
        {
            pending=new State{Revision=revision,Actor=actor,Mask=mask};
            keys.Clear();
            pages=count;
        }
        Check(pages==count && revision==pending.Revision && pending.Actor.Equals(actor) && pending.Mask==mask);
        var lines=f[6]==""?Array.Empty<string>():f[6].Split(';');
        Check(lines.Length<=12 && (lines.Length>0 || count==1));
        foreach(string line in lines)
        {
            var r=line.Split(',');
            Check(r.Length==15 && r[12] is "All" or "A1" or "A2" or "T" or "Basic" or "Skills");
            Check(double.TryParse(r[13],NumberStyles.Float,Culture,out var slow) && double.IsFinite(slow) && slow>=0);
            Check(r[14] is "0" or "1");
            var e=new Effect{Remaining=L(r[0]),ActionId=L(r[1],1),Source=Key(r,2),Root=I(r[6],1),Skill=I(r[7],1),
                Index=I(r[8],-1),Kind=r[9],Stacks=I(r[10],1),Capacity=I(r[11]),Actions=r[12],Slow=slow,Interrupt=r[14]=="1"};
            Check(e.Public || e.Kind is "DamageOverTime" or "RestoreOverTime" or "Absorb" or "Buff" or "Debuff" or "Resistance" or "Immunity" or "HealOverTime" or "Damage" or "Heal" or "Unknown");
            Check(keys.Add((e.Skill,e.Index)));
            e.Until=p.ReceivedAt+e.Remaining/1000d;
            pending.Effects.Add(e);
        }
        if(++next<pages) return null;
        var result=pending;
        pending=null; next=0;
        return result;
    }

    internal static (string token,string result) Result(ClientPacket p)
    {
        var f=Fields(p,3);
        Check(f[2] is "accepted" or "declined" or "expired" or "stale" or "replaced" or "rejected");
        Check(f[1]=="-" ? f[2]=="stale" : f[1].Length==32 && Guid.TryParseExact(f[1],"N",out _));
        return (f[1],f[2]);
    }
}
