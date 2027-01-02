using System.Collections.Generic;
using UnityEngine;
using Key=System.ValueTuple<string,int>;
using Stage=SkillDatabase.Stage;

// Only the accepted 147/148 stream (and the 154 resumed cast) drives these cosmetics.
internal sealed class SkillVisuals
{
    sealed class Instance
    {
        internal Key Source,Target;
        internal long Action,Sequence;
        internal int Skill,Index,Ordinal;
        internal Stage Stage;
        internal GameObject Object;
        internal double Until;
        internal bool Contact;
        internal AdaptiveChains Chains;
        internal RadiantSignal Signal;
        internal long SourceLife;
        internal Transform Follow;
        internal Vector3 Offset;
    }
    readonly SignalPool pool=new();
    readonly List<Instance> live=new();
    readonly HashSet<long> contacts=new();
    readonly Queue<long> recentContacts=new();
    internal int Count=>live.Count;
    internal void Action(CombatWire.Action a,Component caster,Component target,string key)
    {
        if(a.Skill<=0 || string.IsNullOrEmpty(key)) return;
        if(a.Kind=="start") Spawn(caster,key,Stage.Cast,a.Source.Key,a.Target.Key,a.Id,a.Skill,0,0,
            PotionSession.Now+System.Math.Max(0,a.Duration-a.Elapsed)/1000d+1, cast:a, other:target);
        else if(a.Kind=="complete") Spawn(caster,key,Stage.Release,a.Source.Key,a.Target.Key,a.Id,a.Skill,0,0,0,other:target);
        else if(a.Strike ? a.Hit : a.Kind=="revive" ||
            (a.Kind is "heal" or "regen" or "transfer" or "drain") && a.Private && (a.HP!=0 || a.CP!=0 || a.MP!=0))
            Spawn(target,key,Stage.Impact,a.Source.Key,a.Target.Key,a.Id,a.Skill,a.Index,a.Ordinal,0,a.Sequence,other:caster, direct:a.Kind is "physical" or "magic");
    }

    internal void Snapshot(CombatWire.State state,Component actor)
    {
        for(int i=live.Count-1;i>=0;--i)
        {
            var x=live[i];
            if(x.Stage!=Stage.Persistent || x.Target!=state.Actor.Key) continue;
            if(x.Chains && x.Chains.Breaking || x.Signal && (x.Signal.Ending || x.Signal.role==RadiantSignal.Role.Beacon)) continue;
            bool retain=false;
            foreach(var e in state.Effects)
                if(x.Signal ? e.Kind=="Taunt" && x.Skill==e.Skill && x.Source==e.Source.Key && x.SourceLife==e.Source.Life : x.Chains ? e.Kind=="Root" && x.Skill==e.Skill :
                    x.Action==e.ActionId && x.Index==e.Index && x.Skill==e.Skill && x.Source==e.Source.Key)
                { x.Until=e.Until; retain=true; break; }
            if(!actor || state.Mask==1023 || x.Signal && (!retain && state.Effects.Exists(IsTaunt) || x.Signal.Actor!=actor.transform)) Remove(i);
            else if(!retain) Expire(i,PotionSession.Now);
        }
        if(actor && state.Mask!=1023)
        {
            foreach(var e in state.Effects)
                Spawn(actor,CombatCues.Metadata(e.Skill).Text("vfxKey"),Stage.Persistent,e.Source.Key,state.Actor.Key,
                    e.ActionId,e.Skill,e.Index,0,e.Until,effect:e.Kind,life:e.Source.Life);
        }
        SyncBeacons(PotionSession.Now);
    }
    static bool IsTaunt(CombatWire.Effect e)=>e.Kind=="Taunt";

    // One beacon per source generation and skill, regardless of the number of affected monsters.
    void SyncBeacons(double now,bool immediate=false)
    {
        for(int i=live.Count-1;i>=0;i--)
        {
            var b=live[i];
            if(!b.Signal || b.Signal.role!=RadiantSignal.Role.Beacon || b.Signal.Ending)continue;
            bool active=false;
            foreach(var marker in live)
                if(marker.Signal && marker.Signal.role==RadiantSignal.Role.Mark && !marker.Signal.Ending &&
                   marker.Source==b.Source && marker.SourceLife==b.SourceLife && marker.Skill==b.Skill && marker.Until>now)
                {active=true;break;}
            if(!active){if(immediate)Remove(i);else Expire(i,now);}
        }
    }
    void Beacon(RadiantSignal template,Key source,long life,int skill)
    {
        if(!template || CombatSession.Current?.AllowsSource(source,life)==false)return;
        var actor=CombatSession.Resolve(source);
        if(!actor)return;
        for(int i=live.Count-1;i>=0;i--)
        {
            var b=live[i];
            if(!b.Signal || b.Signal.role!=RadiantSignal.Role.Beacon || b.Source!=source || b.Skill!=skill)continue;
            if(b.SourceLife>life)return;
            if(b.SourceLife==life && b.Signal.Actor==actor.transform)
            {b.Signal.EndTime=-1;b.Until=double.PositiveInfinity;return;}
            Remove(i);
        }
        if(live.Count>=128)return;
        var signal=pool.Take(template,actor.transform);
        live.Add(new Instance{Object=signal.gameObject,Signal=signal,Stage=Stage.Persistent,Source=source,
            Target=source,SourceLife=life,Skill=skill,Until=double.PositiveInfinity});
    }

    void Spawn(Component anchor,string key,Stage stage,Key source,Key target,long action,int skill,int index,int ordinal,double until,long sequence=0,CombatWire.Action cast=null,Component other=null,bool direct=false,string effect=null,long life=0)
    {
        if(!anchor || string.IsNullOrEmpty(key)) return;
        var binding=SkillDatabase.Current?.EffectFor(key,stage);
        if(binding==null || !binding.prefab || binding.prefab.scene.IsValid()) return;
        var template=binding.prefab.GetComponent<RadiantSignal>();
        if(template && stage==Stage.Persistent)
        {
            if(template.role!=RadiantSignal.Role.Mark || effect!="Taunt" || target.Item1!="M" || source.Item1!="P" ||
                until<=PotionSession.Now || CombatSession.Current?.AllowsSource(source,life)==false)return;
            for(int i=live.Count-1;i>=0;i--)
            {
                var m=live[i];
                if(!m.Signal || m.Signal.role!=RadiantSignal.Role.Mark || m.Target!=target || m.Skill!=skill)continue;
                if(m.Source!=source || m.SourceLife!=life || m.Signal.Ending){Remove(i);continue;}
                m.Until=until;m.Action=action;
                Beacon(template.sourceBeacon,source,life,skill);
                return;
            }
        }
        if(live.Count>=128)return;
        if(stage==Stage.Persistent && binding.prefab.TryGetComponent<AdaptiveChains>(out _))
        {
            if(effect!="Root" || until<=PotionSession.Now)return;
            // A renewed root may have a new action ID. Preserve stationary anchors.
            for(int i=live.Count-1;i>=0;i--)
            {
                var current=live[i];
                if(!current.Chains || current.Target!=target || current.Skill!=skill)continue;
                if(current.Chains.Breaking){Remove(i);continue;}
                current.Until=until;
                current.Action=action;
                current.Source=source;
                current.Index=index;
                return;
            }
        }
        bool contact=stage==Stage.Impact && binding.prefab.TryGetComponent<ProjectileSocket>(out _);
        if(contact)
        {
            if(!direct || !contacts.Add(action)) return;
            if(recentContacts.Count>=4096) contacts.Remove(recentContacts.Dequeue());
            recentContacts.Enqueue(action);
        }
        foreach(var x in live)
            if(x.Action==action && x.Stage==stage && x.Skill==skill && (x.Index==index &&
               x.Ordinal==ordinal && x.Sequence==sequence && (stage==Stage.Cast || x.Target==target))) return;
        if(stage is Stage.Impact or Stage.Release)
            until=PotionSession.Now+Mathf.Clamp(float.IsNaN(binding.seconds)?2:binding.seconds,.1f,15f);
        if(until<=PotionSession.Now) return;
        if(template)
        {
            float radius=0;
            var row=CombatCues.Metadata(skill);
            if(stage==Stage.Release && row.ValueKind==System.Text.Json.JsonValueKind.Object &&
                row.TryGetProperty("area",out var area) && area.ValueKind==System.Text.Json.JsonValueKind.Object &&
                area.TryGetProperty("radius",out var value) && value.ValueKind==System.Text.Json.JsonValueKind.Number &&
                value.TryGetSingle(out float r) && float.IsFinite(r) && r>0) radius=r;
            var signal=pool.Take(template,anchor.transform,radius,cast==null?binding.seconds:cast.Duration/1000f,
                cast==null?0:cast.Progress(PotionSession.Now)*cast.Duration/1000f);
            live.Add(new Instance{Object=signal.gameObject,Signal=signal,Source=source,Target=target,SourceLife=life,
                Action=action,Skill=skill,Index=index,Stage=stage,Until=until});
            if(stage==Stage.Persistent)Beacon(template.sourceBeacon,source,life,skill);
            return;
        }
        var obj=Object.Instantiate(binding.prefab,anchor.transform,false);
        if(obj.TryGetComponent<ProjectileSocket>(out var socket))
        {
            if(contact) obj.transform.SetParent(null,false);
            socket.Place(anchor.transform,other ? other.transform : null,contact,stage==Stage.Cast);
        }
        if(obj.TryGetComponent<SkillVfxClock>(out var clock))
            clock.Begin(cast==null ? binding.seconds : cast.Duration/1000f,
                cast==null ? 0 : cast.Progress(PotionSession.Now)*cast.Duration/1000f);
        obj.SetActive(true);
        AdaptiveChains chains=null;
        if(stage==Stage.Persistent && obj.TryGetComponent(out chains)) chains.Fit(anchor.transform);
        live.Add(new Instance{Object=obj,Source=source,Target=target,Action=action,Skill=skill,
            Chains=chains,Contact=contact,Follow=contact?anchor.transform:null,Offset=obj.transform.position-anchor.transform.position,
            Index=index,Ordinal=ordinal,Sequence=sequence,Stage=stage,Until=until});
    }

    void Expire(int i,double now)
    {
        var x=live[i];
        if(x.Signal && x.Stage==Stage.Persistent && !x.Signal.Ending)
        {
            x.Signal.EndTime=now;x.Until=now+RadiantSignal.Fade;return;
        }
        if(!x.Chains || x.Chains.Breaking){Remove(i);return;}
        x.Chains.Release(now);
        x.Until=now+AdaptiveChains.BreakSeconds;
    }
    void Remove(int i)
    {
        var x=live[i];
        live.RemoveAt(i);
        if(x.Signal)pool.Return(x.Signal);else Retire(x.Object);
    }
    internal static void Retire(GameObject obj)
    {
        if(!obj) return;
        obj.SetActive(false);
#if UNITY_EDITOR
        if(!Application.isPlaying && UnityEditor.SceneManagement.EditorSceneManager.IsPreviewSceneObject(obj))
        {
            Object.DestroyImmediate(obj);
            return;
        }
#endif
        Object.Destroy(obj);
    }
    internal void Tick(double now)
    {
        bool changed=false;
        for(int i=live.Count-1;i>=0;--i)
        {
            var x=live[i];
            if(!x.Object || x.Signal && !x.Signal.Actor){Remove(i);changed=true;continue;}
            if(x.Until<=now) { Expire(i,now);changed=true;continue; }
            // LateUpdate runs after monster interpolation. Keep the incoming orientation
            // independent of the hit animation, actor scale, rotation and destruction.
            if(!x.Follow) continue;
            var point=x.Follow.position+x.Offset;
            if(!x.Follow.gameObject.activeInHierarchy || (point-x.Object.transform.position).sqrMagnitude>4)
                x.Follow=null;
            else x.Object.transform.position=point;
        }
        if(changed)SyncBeacons(now);
    }
    internal void End(long action)
    {
        for(int i=live.Count-1;i>=0;--i) if(live[i].Stage==Stage.Cast && live[i].Action==action) Remove(i);
    }
    internal void Forget(Key key)
    {
        for(int i=live.Count-1;i>=0;--i)
        {
            var x=live[i];
            if(x.Target!=key && (x.Source!=key || x.Chains)) continue;
            if(!x.Contact) Remove(i);
            else if(x.Target==key) x.Follow=null;
        }
        SyncBeacons(PotionSession.Now,true);
    }
    internal void Clear() { while(live.Count>0) Remove(live.Count-1); pool.Clear(); contacts.Clear(); recentContacts.Clear(); }
}