using System.Collections.Generic;
using UnityEngine;
using Key=System.ValueTuple<string,int>;

// The travel clock is cosmetic. Only the combat stream can report a hit.
internal sealed class ProjectileViews
{
    sealed class Flight
    {
        internal ProjectileFrame Frame;
        internal Transform Source, Target, View;
        internal ProjectileWake Wake;
        internal Vector3 Position, Offset, Previous;
        internal float Travel, Height;
        internal double Last, ContactUntil;
    }
    readonly List<Flight> live=new();
    readonly List<(ProjectileWake wake,double start)> fading=new();
    internal int Fading=>fading.Count;
    readonly HashSet<long> seen=new();
    readonly Queue<long> recent=new();
    internal int Count=>live.Count;
    internal Transform Find(long id)
    {
        foreach(var flight in live) if(flight.Frame.Id==id) return flight.View;
        return null;
    }

    bool Remember(long id)
    {
        if(!seen.Add(id)) return false;
        if(recent.Count>=4096) seen.Remove(recent.Dequeue());
        recent.Enqueue(id);
        return true;
    }

    internal void Launch(ProjectileFrame f,Component caster,Component target,double now)
    {
        if(!caster || !target || live.Count>=512 || now-f.Received>=f.Lifetime*.001 || !Remember(f.Id) || Find(f.Id)) return;
        var binding=SkillDatabase.Current?.EffectFor(f.Key,SkillDatabase.Stage.Projectile);
        if(binding==null || !binding.prefab || binding.prefab.scene.IsValid()) return;
        var start=binding.prefab.TryGetComponent<ProjectileSocket>(out _)
            ? ProjectileSocket.Origin(caster.transform,f.Aim-f.Origin) : f.Origin;
        var forward=f.Aim-f.Origin;
        // A close target may be nearer than the tip of a fully drawn arrow.
        var axis=forward.normalized;
        float excess=Vector3.Dot(start-f.Origin,axis)-forward.magnitude*.8f;
        if(excess>0) start-=axis*excess;
        var obj=Object.Instantiate(binding.prefab,caster.transform,false);
        obj.transform.SetParent(null,false);
        obj.transform.SetPositionAndRotation(start,ProjectileSocket.Facing(forward));
        if(obj.TryGetComponent<SkillVfxClock>(out var clock))
            clock.Begin(f.Lifetime*.001f,(float)(now-f.Received));
        obj.SetActive(true);
        var flight=new Flight {Frame=f,Source=caster.transform,Target=target.transform,View=obj.transform,
            Height=ProjectileSocket.Height(target.transform),Position=f.Origin,Previous=start,Offset=start-f.Origin,Last=f.Received};
        flight.Wake=obj.GetComponentInChildren<ProjectileWake>();
        if(flight.Wake)flight.Wake.Record(start,0);
        live.Add(flight);
        Move(flight,now);
    }
    static void Move(Flight x,double now)
    {
        var f=x.Frame;
        Vector3 aim=f.Tracking ? x.Target.position : f.Aim;
        float step=(float)System.Math.Max(0,now-x.Last)*f.Speed;
        x.Last=now;
        var next=Vector3.MoveTowards(x.Position,aim,step);
        x.Travel+=Vector3.Distance(x.Position,next);
        x.Position=next;
        float remaining=Vector3.Distance(next,aim);
        float blend=x.Travel/Mathf.Max(.001f,remaining+x.Travel);
        var point=next+Vector3.Lerp(x.Offset,Vector3.up*x.Height,blend);
        var dir=point-x.Previous;
        var orientation=x.View.rotation;
        if(dir.sqrMagnitude>1e-7f)
            orientation=Quaternion.Slerp(orientation,Quaternion.FromToRotation(x.View.forward,dir)*orientation,
                1-Mathf.Exp(-55*step/f.Speed));
        x.View.SetPositionAndRotation(point,orientation);
        x.Previous=point;
        if(x.Wake)
        {
            x.Wake.Record(point,(float)(now-x.Frame.Received));
            x.Wake.Draw();
        }
    }
    internal void Tick(double now)
    {
        for(int i=fading.Count-1;i>=0;i--)
        {
            var item=fading[i];
            float age=(float)(now-item.start)/ProjectileWake.FadeSeconds;
            if(!item.wake || age>=1)
            {
                if(item.wake)SkillVisuals.Retire(item.wake.gameObject);
                fading.RemoveAt(i);
            }
            else item.wake.Dissolve(Mathf.Max(0,age));
        }
        for(int i=live.Count-1;i>=0;i--)
        {
            var x=live[i];
            if(!x.View || !x.Source || !x.Target || !x.Source.gameObject.activeInHierarchy ||
               !x.Target.gameObject.activeInHierarchy || now-x.Frame.Received>=x.Frame.Lifetime*.001)
                Remove(i);
            else if(x.ContactUntil==0) Move(x,now);
            else if(now>=x.ContactUntil) Remove(i);
        }
    }
    void Remove(int i)
    {
        var view=live[i].View;
        live.RemoveAt(i);
        if(!view) return;
        SkillVisuals.Retire(view.gameObject);
    }
    // 158 contact stops travel immediately. Retain hidden wake samples briefly
    // for a following 147. Neither contact nor timeout can create a burst.
    internal void Contact(long id,double now)
    {
        foreach(var x in live)
        {
            if(x.Frame.Id!=id || x.ContactUntil!=0 || !x.View) continue;
            x.ContactUntil=now+.5;
            x.View.gameObject.SetActive(false);
            return;
        }
    }
    // A successful 147 strike may leave only the wake. Contact alone also covers misses.
    internal void Hit(long action,double now)
    {
        for(int i=live.Count-1;i>=0;i--)
        {
            var x=live[i];
            if(x.Frame.Id!=action)continue;
            if(x.Wake && x.Target && x.View && fading.Count<128)
            {
                var last=(x.Frame.Tracking?x.Target.position:x.Frame.Aim)+Vector3.up*x.Height;
                x.Wake.Record(last,(float)(now-x.Frame.Received));
                x.Wake.Draw();
                x.Wake.transform.SetParent(null,true);
                fading.Add((x.Wake,now));
            }
            Remove(i);
            return;
        }
    }
    internal void End(long action)
    {
        for(int i=live.Count-1;i>=0;i--) if(live[i].Frame.Id==action) { Remove(i); return; }
    }
    internal void Interrupted(long id)
    {
        Remember(id);
        End(id);
    }
    internal void Forget(Key actor)
    {
        for(int i=live.Count-1;i>=0;i--)
            if(live[i].Frame.Source.Key==actor || live[i].Frame.Target.Key==actor) Remove(i);
    }
    internal void Clear()
    {
        while(live.Count>0) Remove(live.Count-1);
        foreach(var item in fading) if(item.wake) SkillVisuals.Retire(item.wake.gameObject);
        fading.Clear();
        seen.Clear();
        recent.Clear();
    }
}
