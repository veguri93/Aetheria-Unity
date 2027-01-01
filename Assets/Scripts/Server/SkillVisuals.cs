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
    }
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
            bool retain=false;
            foreach(var e in state.Effects)
                if(x.Action==e.ActionId && x.Index==e.Index && x.Skill==e.Skill && x.Source==e.Source.Key)
                { x.Until=e.Until; retain=true; break; }
            if(!retain || !actor) Remove(i);
        }
        if(!actor) return;
        foreach(var e in state.Effects)
            Spawn(actor,CombatCues.Metadata(e.Skill).Text("vfxKey"),Stage.Persistent,e.Source.Key,state.Actor.Key,
                e.ActionId,e.Skill,e.Index,0,e.Until);
    }

    void Spawn(Component anchor,string key,Stage stage,Key source,Key target,long action,int skill,int index,int ordinal,double until,long sequence=0,CombatWire.Action cast=null,Component other=null,bool direct=false)
    {
        if(!anchor || live.Count>=128 || string.IsNullOrEmpty(key)) return;
        var binding=SkillDatabase.Current?.EffectFor(key,stage);
        if(binding==null || !binding.prefab || binding.prefab.scene.IsValid()) return;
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
        var obj=Object.Instantiate(binding.prefab,anchor.transform,false);
        if(obj.TryGetComponent<ProjectileSocket>(out var socket))
        {
            socket.Place(anchor.transform,other ? other.transform : null,contact,stage==Stage.Cast);
            if(contact) obj.transform.SetParent(null,true);
        }
        if(obj.TryGetComponent<SkillVfxClock>(out var clock))
            clock.Begin(cast==null ? binding.seconds : cast.Duration/1000f,
                cast==null ? 0 : cast.Progress(PotionSession.Now)*cast.Duration/1000f);
        obj.SetActive(true);
        live.Add(new Instance{Object=obj,Source=source,Target=target,Action=action,Skill=skill,
            Index=index,Ordinal=ordinal,Sequence=sequence,Stage=stage,Until=until});
    }

    void Remove(int i)
    {
        var obj=live[i].Object;
        live.RemoveAt(i);
        Retire(obj);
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
        for(int i=live.Count-1;i>=0;--i) if(!live[i].Object || live[i].Until<=now) Remove(i);
    }
    internal void End(long action)
    {
        for(int i=live.Count-1;i>=0;--i) if(live[i].Stage==Stage.Cast && live[i].Action==action) Remove(i);
    }
    internal void Forget(Key key)
    {
        for(int i=live.Count-1;i>=0;--i) if((live[i].Source==key || live[i].Target==key) &&
               !(live[i].Stage==Stage.Impact && live[i].Object && live[i].Object.TryGetComponent<ProjectileSocket>(out _))) Remove(i);
    }
    internal void Clear() { while(live.Count>0) Remove(live.Count-1); contacts.Clear(); recentContacts.Clear(); }
}
