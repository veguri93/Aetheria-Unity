using System.Collections.Generic;
using UnityEngine;

// Session-local, bounded pool. Clear even detached waves when leaving the world.
internal sealed class SignalPool
{
    readonly List<RadiantSignal> free=new(32);
    internal RadiantSignal Take(RadiantSignal template,Transform actor,float radius=0,float seconds=1,double elapsed=0)
    {
        RadiantSignal item=null;
        for(int i=free.Count-1;i>=0;i--)
        {
            if(!free[i]){free.RemoveAt(i);continue;}
            if(free[i].Template!=template || free[i].gameObject.scene!=actor.gameObject.scene)continue;
            item=free[i];free.RemoveAt(i);break;
        }
        if(!item)item=Object.Instantiate(template,actor,false);
        else item.transform.SetParent(actor,false);
        item.Template=template;
        item.gameObject.SetActive(true);
        item.Fit(actor,radius,seconds,elapsed);
        return item;
    }
    internal void Return(RadiantSignal item)
    {
        if(!item)return;
        if(free.Count>=32){SkillVisuals.Retire(item.gameObject);return;}
        item.gameObject.SetActive(false);
        item.transform.SetParent(null,false);
        item.Actor=null;
        free.Add(item);
    }
    internal void Clear()
    {
        foreach(var item in free)if(item)SkillVisuals.Retire(item.gameObject);
        free.Clear();
    }
}