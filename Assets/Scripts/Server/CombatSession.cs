using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Actor=CombatWire.Actor;
using ActionEvent=CombatWire.Action;
using State=CombatWire.State;
using Key=System.ValueTuple<string,int>;

internal sealed class CombatSession
{
    internal static CombatSession Current=>GameServerConnection.Instance ? GameServerConnection.Instance.Combat : null;
    internal static bool Blocked(int bits)=>((Current?.Mask??0)&bits)!=0;
    internal static bool Allowed(SkillClientData skill,string target=null,int id=0)
    {
        if(Current==null) return true;
        if(Current.Mask==1023) return false;
        if(skill.OperateType==SkillClientOperateType.T && SkillToggleTracker.IsActive(skill.SkillId)) return true;
        int bit=skill.OperateType switch { SkillClientOperateType.A1=>8, SkillClientOperateType.A2=>16,
            SkillClientOperateType.T=>32,_=>0 };
        if(Blocked(bit) || Blocked(128) && skill.RequiresWeapon) return false;
        if(target==null || !Blocked(256) || skill.Friendly) return true;
        // A single unambiguous taunt source can still be targeted. No automatic retargeting.
        return target=="Player" && Current.ForcedPlayer==id && id>0;
    }
    internal int ForcedPlayer
    {
        get
        {
            if(!states.TryGetValue(local,out var s)) return 0;
            int id=0;
            foreach(var e in s.Effects)
                if(e.Kind=="Taunt" && e.Source.Kind=="P")
                {
                    if(id!=0 && id!=e.Source.Id) return 0;
                    id=e.Source.Id;
                }
            return id;
        }
    }
    internal int Mask {get;private set;}
    internal long Sequence {get;private set;}
    internal int Owner {get;}
    readonly Key local;
    readonly CombatWire wire=new();
    readonly Dictionary<Key,long> life=new(), revisions=new();
    readonly HashSet<Key> dead=new(), retired=new(), confirmed=new();
    bool Scoped=>OwnedRegistry.Current?.Engineering==true;
    internal bool TargetLife(int kind,int id,out long value)
    {
        var key=(kind==0?"P":"M",id);
        return life.TryGetValue(key,out value) && confirmed.Contains(key) && !dead.Contains(key) && !retired.Contains(key);
    }
    internal bool AllowsSource(Key key,long generation)=>!dead.Contains(key) && !retired.Contains(key) &&
        (!life.TryGetValue(key,out long known) || generation==known);
    bool Obsolete(Actor a)=>a.Kind=="U" && OwnedRegistry.Current?.Matches(a)!=true ||
        life.TryGetValue(a.Key,out var old) && (a.Life<old || a.Life==old && retired.Contains(a.Key));

    internal void Recover(EngineeringFrame frame)
    {
        if(this!=Current || !Scoped) return;
        var a=frame.Pending;
        if(a==null)
        {
            foreach(var item in casts)
                if(item.Value.Id==frame.Action)
                {
                    casts.Remove(item.Key);
                    Cues.End(item.Value);
                    break;
                }
            return;
        }
        var key=a.Source.Key;
        if(terminal.Contains(a.Id) || Obsolete(a.Source) || Obsolete(a.Target) ||
            dead.Contains(key) || dead.Contains(a.Target.Key) || !Resolve(key) ||
            (a.Target.Kind!="X" && !Resolve(a.Target.Key))) return;
        if(actions.TryGetValue(a.Id,out var first) && (!a.Source.Equals(first.Source) ||
            a.Root!=first.Root || a.Skill!=first.Skill)) return;
        if(casts.TryGetValue(key,out var old) && old.Id>=a.Id) return;
        if(!Observe(a.Source,false) || !Observe(a.Target,false)) return;
        if(casts.TryGetValue(key,out old)) Cues.End(old);
        casts[key]=a;
        Cues.Resume(a,Resolve(key));
    }
    readonly Dictionary<Key,State> states=new();
    readonly Dictionary<Key,ActionEvent> casts=new();
    readonly Dictionary<long,ActionEvent> actions=new();
    readonly Queue<long> recent=new();
    readonly HashSet<long> terminal=new();
    readonly HashSet<string> results=new(StringComparer.OrdinalIgnoreCase);
    readonly List<Key> expired=new();
    internal readonly CombatCues Cues=new();
    internal State Status(string kind,int id)=>states.TryGetValue((kind,id),out var s)?s:null;
    internal ActionEvent Cast(string kind,int id)=>casts.TryGetValue((kind,id),out var a)?a:null;
    readonly ProjectileViews shots = new();
    internal CombatSession(int owner) {Owner=owner;local=("P",owner);}
    internal void Relocated(int session)
    {
        shots.Forget(("P",session));
        Cues.Visuals.Forget(("P",session));
    }
    bool Matches(Actor actor) => !dead.Contains(actor.Key) && !Obsolete(actor) &&
        life.TryGetValue(actor.Key,out var generation) && generation==actor.Life &&
        (actor.Kind=="U" || confirmed.Contains(actor.Key));

    void Projectile(ProjectileFrame f)
    {
        if (!f.Launch)
        {
            if(f.Reason==null) shots.Contact(f.Id,PotionSession.Now);
            else shots.End(f.Id);
            return;
        }
        if (!Matches(f.Source) || !Matches(f.Target)) return;
        if (actions.TryGetValue(f.Id,out var a) &&
            (a.Skill!=f.Skill || a.Root!=f.Root || !a.Source.Equals(f.Source) ||
             !a.Target.Equals(f.Target) || a.Kind is "cancel" or "interrupt")) return;
        shots.Launch(f,Resolve(f.Source.Key),Resolve(f.Target.Key),PotionSession.Now);
    }
    static BuffBarUI Bar=>UnityEngine.Object.FindAnyObjectByType<BuffBarUI>(FindObjectsInactive.Include);
    internal static Component Resolve(Key key)=>key.Item1=="U"?OwnedRegistry.Current?.Find(key.Item2):
        MonsterFeedbackPacketHandler.Resolve(key.Item1,key.Item2) as Component;
    bool Participant(Actor actor)=>actor.Local(Owner) || actor.Kind=="U" && actor.Owner==Owner;
    bool PrivateUnit(Key key)=>key.Item1=="U" && OwnedRegistry.Current?.Find(key.Item2)?.Owner==Owner;

    internal void Receive(ClientPacket packet)
    {
        if(this!=Current) return;
        switch(packet.Type)
        {
            case 158: Projectile(ProjectileFrame.Parse(packet)); break;
            case 147: Publish(CombatWire.Event(packet)); break;
            case 148:
                var state=wire.Page(packet);
                if(state!=null) Replace(state);
                break;
            case 149:
                var (token,result)=CombatWire.Result(packet);
                if(token=="-" || !results.Add(token)) return;
                if(RespawnWindow.Instance) RespawnWindow.Instance.ResolveOffer(token);
                ChatManager.Instance?.AddCombatMessage(GameMessageType.System,"Resurrection: "+result+".");
                break;
        }
    }

    bool Observe(Actor actor,bool proof=true)
    {
        if(actor.Kind=="X") return true;
        if(actor.Kind=="U" && OwnedRegistry.Current?.Matches(actor)!=true) return false;
        var key=actor.Key;
        if(life.TryGetValue(key,out long old))
        {
            if(Obsolete(actor)) return false;
            if(actor.Life==old)
            {
                if(proof && Resolve(key)) confirmed.Add(key);
                return true;
            }
            Reset(key);
            dead.Remove(key);
        }
        retired.Remove(key);
        confirmed.Remove(key);
        if(proof && Resolve(key)) confirmed.Add(key);
        life[key]=actor.Life;
        return true;
    }
    void Reset(Key key)
    {
        states.Remove(key);
        if(Scoped)
        {
            foreach(var other in casts.Where(p=>p.Key!=key && p.Value.Target.Key==key).ToArray())
            {
                casts.Remove(other.Key);
                Cues.End(other.Value);
            }
        }
        if(casts.Remove(key,out var cast)) Cues.End(cast);
        shots.Forget(key);
        Cues.Forget(key);
        if(key==local)
        {
            Mask=0;
            Bar?.ClearEffects();
        }
    }
    internal void Death(string kind,int id)
    {
        var key=(kind,id);
        if(dead.Add(key)) Reset(key);
        if(key==local) Mask=1023;
    }
    internal void Removed(string kind,int id)
    {
        var key=(kind,id);
        Reset(key);
        if(life.ContainsKey(key)) retired.Add(key);
        confirmed.Remove(key);
        dead.Remove(key);
    }
    internal void Respawn(string kind,int id)
    {
        if(dead.Contains((kind,id))) Removed(kind,id);
    }

    void Replace(State s)
    {
        var key=s.Actor.Key;
        if(revisions.TryGetValue(key,out long last) && s.Revision<=last || !Observe(s.Actor)) return;
        revisions[key]=s.Revision;
        if(key!=local)
        {
            if(!Participant(s.Actor)) s.Effects.RemoveAll(e=>!e.Public);
            if(!Resolve(key)) return;
        }
        if(s.Mask==1023) Death(key.Item1,key.Item2);
        else if(dead.Contains(key)) return;
        if(s.Mask==1023) s.Effects.Clear();
        states[key]=s;
        if(key==local)
        {
            int prior=Mask;
            Mask=s.Mask;
            var actor=LocalPlayer.Instance;
            if(actor)
            {
                if((Mask&1)!=0 && (prior&1)==0) actor.GetComponent<PlayerMovement>()?.Stop();
                if((Mask&(4|256))!=0 && (prior&(4|256))==0) actor.GetComponent<PlayerCombat>()?.StopAttack();
            }
            Bar?.ReplaceCombat(s.Effects);
        }
        Cues.StateChanged(s);
    }

    void Publish(ActionEvent a)
    {
        if(a.Sequence<=Sequence) return;
        Sequence=a.Sequence;
        if(Obsolete(a.Source) || Obsolete(a.Target)) return;
        if(a.Kind=="start" && (terminal.Contains(a.Id) || casts.TryGetValue(a.Source.Key,out var running) && running.Id>=a.Id)) return;
        if(actions.TryGetValue(a.Id,out var first))
        {
            if(first.Root!=a.Root || first.Skill!=a.Skill || a.Kind=="start" ||
                a.Source.Kind!="X" && first.Source.Kind!="X" && !first.Source.Equals(a.Source)) return;
        }
        else
        {
            if(recent.Count>=4096)
            {
                var oldest=recent.Dequeue();
                actions.Remove(oldest);
                terminal.Remove(oldest);
            }
            actions.Add(a.Id,a);
            recent.Enqueue(a.Id);
        }
        var key=a.Source.Key;
        var victim=a.Target.Key;
        if(!Observe(a.Source) || !Observe(a.Target)) return;
        var source=Resolve(key);
        var target=Resolve(victim);
        bool gone=dead.Contains(key) || source is Monster {IsDead:true};
        bool down=dead.Contains(victim) || target is Monster {IsDead:true};
        if(a.Terminal)
        {
            if(!terminal.Add(a.Id)) return;
            if(casts.TryGetValue(key,out var current))
            {
                if(current.Id!=a.Id) return;
                casts.Remove(key);
                Cues.End(current);
            }
        }
        if(gone && a.Kind is not ("physicalTick" or "magicTick" or "regen")) return;
        if(down && !a.Lethal && a.Kind!="start" && !a.Terminal) return;
        if(a.Kind=="start" && source)
        {
            if(casts.TryGetValue(key,out var previous)) Cues.End(previous);
            casts[key]=a;
        }
        if(!source && !target) return;
        if(!Participant(a.Source) && !Participant(a.Target))
        {
            a.Private=false;
            a.HP=a.MP=a.CP=a.Absorbed=a.Shield=0;
        }
        if(a.Kind is "interrupt" or "cancel") shots.Interrupted(a.Id);
        else if(a.Kind is "physical" or "magic")
        {
            if(a.Hit) shots.Hit(a.Id,PotionSession.Now);
            else shots.End(a.Id);
        }
        // Monster health can arrive before its lethal strike. The matching corpse
        // still supplies a contact point, but must never restart a hit reaction.
        Cues.Emit(a,gone?null:source,down && !a.Lethal?null:target,Owner);
        if(a.Lethal && victim.Item1!="X" && victim!=local) Death(victim.Item1,victim.Item2);
    }

    internal void Tick()
    {
        OwnedRegistry.Current?.Tick();
        double now=PotionSession.Now;
        expired.Clear();
        foreach(var pair in states)
        {
            var key=pair.Key;
            if(key!=local && Outside(key)) { expired.Add(key); continue; }
            var s=pair.Value;
            for(int i=s.Effects.Count-1;i>=0;i--)
            {
                var e=s.Effects[i];
                if(e.Until>now) continue;
                s.Effects.RemoveAt(i);
                if(key==local) Bar?.EndEffect(e.Skill,e.Index);
                Cues.StateChanged(s);
            }
        }
        foreach(var key in expired) Reset(key);
        expired.Clear();
        foreach(var pair in casts)
        {
            var a=pair.Value;
            if(pair.Key!=local && Outside(pair.Key) || now-a.Received>a.Duration/1000d+10)
                expired.Add(pair.Key);
            else Cues.Progress(a,now,pair.Key==local,(Status(pair.Key.Item1,pair.Key.Item2)?.Mask&512)!=0);
        }
        foreach(var key in expired)
            if(casts.Remove(key,out var cast)) Cues.End(cast);
        shots.Tick(now);
        Cues.Visuals.Tick(now);
    }
    bool Outside(Key key)
    {
        // Engineering scope includes both endpoints and is invalidated by 148/154.
        if(Scoped || PrivateUnit(key)) return false;
        var actor=Resolve(key);
        if(!actor || !LocalPlayer.Instance) return true;
        var d=actor.transform.position-LocalPlayer.Instance.Position;
        return d.x*d.x+d.z*d.z>64*64;
    }
    internal void Clear()
    {
        shots.Clear();
        Cues.Clear();
        states.Clear(); casts.Clear(); life.Clear(); dead.Clear(); retired.Clear(); confirmed.Clear(); revisions.Clear();
        actions.Clear(); recent.Clear(); terminal.Clear(); results.Clear(); Mask=0;
    }
}