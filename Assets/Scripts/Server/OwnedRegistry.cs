using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

// One per admitted session. A later state never creates an actor or changes its owner.
internal sealed class OwnedRegistry
{
    internal static OwnedRegistry Current=>GameServerConnection.Instance?GameServerConnection.Instance.Units:null;
    internal readonly int Owner;
    readonly Dictionary<int,OwnedActor> actors=new();
    readonly Dictionary<int,long> generations=new();
    readonly Dictionary<int,GameObject> models=new();
    readonly List<OwnedActor> mine=new();
    internal IReadOnlyList<OwnedActor> Mine=>mine;
    internal int Count=>actors.Count;
    internal OwnedPanel Panel {get;private set;}
    internal OwnedActor Selected {get;private set;}
    internal event Action<OwnedActor,OwnedFrame> Attempt;
    internal event Action<OwnedActor,string> Ended;
    readonly WorldNameplate plate;
    internal OwnedRegistry(int owner)
    {
        Owner=owner;
        plate=LocalPlayer.Instance.GetComponentInChildren<WorldNameplate>(true);
        if(!plate) plate=UnityEngine.Object.FindAnyObjectByType<WorldNameplate>(FindObjectsInactive.Include);
    }
    internal OwnedActor Find(int id)=>actors.TryGetValue(id,out var a) && a?a:null;
    internal bool Matches(CombatWire.Actor key)=>Find(key.Id) is OwnedActor a && a.Owner==key.Owner && a.Generation==key.Life;
    HashSet<int> party=new();
    internal void SetParty(HashSet<int> sessions)=>party=sessions;
    internal bool Friendly(int session)=>session==Owner || party.Contains(session);

    GameObject Model(int model)
    {
        // Only explicit art-only bindings. Never substitute a combat monster with the same numeric ID.
        if(!models.TryGetValue(model,out var prefab))
        {
            prefab=Resources.Load<GameObject>("OwnedEntities/"+model.ToString(CultureInfo.InvariantCulture));
            models.Add(model,prefab);
        }
        return prefab;
    }
    internal void Receive(ClientPacket packet)
    {
        if(this!=Current) return;
        var f=OwnedFrame.Decode(packet);
        var actor=Find(f.Id);
        generations.TryGetValue(f.Id,out var last);
        if(f.Event=="spawn")
        {
            if(f.Generation<=last)
            {
                if(actor && f.Generation==last && (actor.Owner!=f.Owner || actor.Spawn.Model!=f.Model ||
                    actor.Spawn.Template!=f.Template || actor.Spawn.Kind!=f.Kind || actor.Spawn.Destructible!=f.Destructible))
                    throw new InvalidDataException("Conflicting unit identity.");
                return;
            }
            if(actor) Retire(actor,"Replace");
            if(actors.Count>=2048) throw new InvalidDataException("Unit capacity exceeded.");
            generations[f.Id]=f.Generation;
            actor=new GameObject().AddComponent<OwnedActor>();
            actors.Add(f.Id,actor);
            actor.Initialize(this,f,plate,Model(f.Model));
            if(Owner==f.Owner)
            {
                mine.Add(actor);
                if(!Selected) Selected=actor;
                if(!Panel) Panel=OwnedPanel.Create(this);
                Panel?.Refresh();
            }
            return;
        }
        if(!actor || actor.Generation!=f.Generation) return;
        switch(f.Event)
        {
            case "end": Retire(actor,f.Reason);break;
            case "state":
                if(!actor.Spawn.Mobile && f.Mode!="Assist") throw new InvalidDataException("Invalid stationary mode.");
                actor.Apply(f);
                if(f.Hp==0) Retire(actor,"Death");
                break;
            default:
                if((f.Event=="trigger" && actor.Spawn.Kind!="Trap") || (f.Event=="hit" && actor.Spawn.Kind=="Trap"))
                    throw new InvalidDataException("Invalid unit attempt.");
                if(f.Event!="cast") actor.LastAttempt=f;
                if(CombatSession.Current==null)
                {
                    actor.Legacy(f);
                    Attempt?.Invoke(actor,f);
                }
                break;
        }
    }
    void Retire(OwnedActor actor,string reason)
    {
        actors.Remove(actor.ObjectId);
        CombatSession.Current?.Removed("U",actor.ObjectId);
        mine.Remove(actor);
        if(Selected==actor) Selected=mine.FirstOrDefault();
        Ended?.Invoke(actor,reason);
        actor.Retire(reason);
        if(Panel) Panel.Refresh();
    }
    internal void ForgetOwner(int session)
    {
        foreach(var actor in actors.Values.Where(a=>a.Owner==session).ToArray()) Retire(actor,"Owner");
    }
    internal void Clear()
    {
        if(Panel) { Panel.gameObject.SetActive(false);UnityEngine.Object.Destroy(Panel.gameObject); }
        Panel=null;
        foreach(var actor in actors.Values.ToArray()) if(actor) Retire(actor,"Owner");
        actors.Clear();mine.Clear();party.Clear();Selected=null;
        generations.Clear();models.Clear();Attempt=null;Ended=null;
    }
    internal void Select(OwnedActor actor)
    {
        if(actor && actor.Registry==this && actor.Owner==Owner && actor.Alive)
        {
            Selected=actor;
            if(Panel) Panel.Refresh();
        }
    }
    internal bool CanOrder(OwnedActor actor,string order,ITargetable target,out int kind,out int id)
    {
        kind=id=0;
        if(this!=Current || !actor || actor.Registry!=this || !actor.Alive || actor.Owner!=Owner ||
            !OwnedFrame.Order(order) || !GameServerConnection.Instance.IsConnected || !LocalPlayer.Instance ||
            LocalPlayer.Instance.GetComponent<PlayerHealth>().IsDead) return false;
        if(order=="Dismiss") return target==null;
        if(!actor.Spawn.Mobile) return false;
        if(order!="Attack") return target==null;
        if(target is not Component obj || !obj || !obj.gameObject.activeInHierarchy || target.ObjectId<=0) return false;
        id=target.ObjectId;
        switch(target)
        {
            case RemotePlayer p:
                return !Friendly(id) && PlayerManager.Instance && PlayerManager.Instance.TryGetPlayer(id,out var live) &&
                    live==p && CombatSession.Current?.Status("P",id)?.Mask!=1023;
            case Monster monster:
                kind=1;
                return !monster.IsDead && MonsterManager.Instance && MonsterManager.Instance.TryGetMonster(id,out var known) && known==monster;
            case OwnedActor other:
                kind=3;
                return other.Registry==this && other.Alive && other.Spawn.Destructible && !Friendly(other.Owner);
            default: return false;
        }
    }
    internal bool Submit(OwnedActor actor,string order,ITargetable target=null)
    {
        if(!CanOrder(actor,order,target,out int kind,out int id)) return false;
        string data=FormattableString.Invariant($"1|{actor.ObjectId}|{actor.Generation}|{order}|{kind}|{id}");
        double now=PotionSession.Now;
        long generation=target is OwnedActor unit?unit.Generation:0;
        if(data.Length>96 || actor.LastOrder==data && actor.LastTargetGeneration==generation && now-actor.LastSent<.25) return false;
        actor.LastTargetGeneration=generation;
        actor.LastSent=now;actor.LastOrder=data;
        GameServerConnection.Instance.SendUnitOrder(this,data);
        return true;
    }
}
