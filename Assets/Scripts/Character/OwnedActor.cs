using System;
using System.Collections.Generic;
using UnityEngine;

// A presentation shell, deliberately outside MonsterManager and the NPC behaviours.
public sealed class OwnedActor : MonoBehaviour, ITargetable
{
    internal OwnedFrame Spawn { get; private set; }
    internal OwnedFrame State { get; private set; }
    internal OwnedRegistry Registry { get; private set; }
    internal long Generation=>Spawn.Generation;
    internal int Owner=>Spawn.Owner;
    internal bool Fallback { get; private set; }
    internal bool Alive=>isActiveAndEnabled && State.Hp>0 && Registry.Find(ObjectId)==this;
    internal double Remaining=>Math.Max(0,Spawn.Received+Spawn.Remaining/1000d-PotionSession.Now);
    public int ObjectId=>Spawn.Id;
    internal System.Text.Json.JsonElement Definition;
    internal EngineeringFrame Availability;
    public string Name=>(Definition.Text("name")??Spawn.Kind)+" #"+ObjectId;
    internal bool Supports(string order)
    {
        if(Definition.ValueKind==System.Text.Json.JsonValueKind.Undefined) return Spawn.Mobile || order=="Dismiss";
        int bit=Array.IndexOf(OwnedPanel.Orders,order);
        return bit>=0 && (Definition.GetProperty("commands").GetInt32() & (1<<bit))!=0;
    }
    internal event Action<int,int,bool> Vitals;
    internal string LastOrder;
    internal double LastSent;
    internal long LastTargetGeneration;
    internal OwnedFrame LegacyCast,LastAttempt;
    internal string EndReason;
    SpriteRenderer marker;
    Animator animator;
    bool moving,hasMoving;
    readonly Queue<OwnedFrame> poses=new();
    OwnedFrame previous;
    const double Delay=.15;

    internal void Initialize(OwnedRegistry registry,OwnedFrame spawn,WorldNameplate plate,GameObject prefab)
    {
        Spawn=State=previous=spawn;
        Registry=registry;
        gameObject.name="Owned "+Name;
        transform.SetPositionAndRotation(spawn.Position,Quaternion.Euler(0,spawn.Yaw,0));
        var hit=gameObject.AddComponent<CapsuleCollider>();
        hit.isTrigger=true;
        hit.height=spawn.Mobile?1.45f:1;
        hit.radius=.44f;
        hit.center=Vector3.up*(hit.height*.5f);
        if(prefab)
        {
            var model=Instantiate(prefab,transform,false);
            animator=model.GetComponentInChildren<Animator>();
            if(animator && animator.runtimeAnimatorController)
            {
                animator.applyRootMotion=false;
                foreach(var p in animator.parameters)
                    if(p.name=="Moving" && p.type==AnimatorControllerParameterType.Bool) hasMoving=true;
            }
        }
        else
        {
            Fallback=true;
            marker=new GameObject("Missing model "+spawn.Model,typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            marker.transform.SetParent(transform,false);
            marker.transform.localPosition=hit.center;
            marker.sprite=RegistryDisplay.Neutral;
            marker.transform.localScale=Vector3.one*(.72f/marker.sprite.bounds.size.x);
            Deselect();
        }
        if(plate)
        {
            var label=WorldNameplate.AddPresentation(gameObject,plate);
            label.SetInfo(Name,OwnerLabel+(Fallback?" / Missing model #"+spawn.Model:""));
        }
    }
    internal string OwnerLabel=>Owner==Registry.Owner?"You":AdvancedEffects.PlayerLabel(Owner);
    internal void Apply(OwnedFrame next)
    {
        if(next.Position!=State.Position || next.Yaw!=State.Yaw)
        {
            if(poses.Count==0 && next.Received-previous.Received>Delay*2)
            {
                previous=State;
                poseStart=next.Received-Delay;
            }
            if(poses.Count>=32) {previous=poses.Dequeue();poseStart=previous.Received;}
            poses.Enqueue(next);
        }
        bool changed=next.Hp!=State.Hp || next.MaxHp!=State.MaxHp;
        State=next;
        if(changed) Vitals?.Invoke(next.Hp,next.MaxHp,false);
    }
    double poseStart;
    internal void Sample(double now)
    {
        double render=now-Delay;
        while(poses.Count>0 && poses.Peek().Received<=render)
        {
            previous=poses.Dequeue();
            poseStart=previous.Received;
        }
        var next=poses.Count==0?previous:poses.Peek();
        double start=poseStart>0?poseStart:previous.Received;
        float t=next.Received<=start?1:Mathf.Clamp01((float)((render-start)/(next.Received-start)));
        var position=Vector3.Lerp(previous.Position,next.Position,t);
        bool walking=Spawn.Mobile && position!=transform.position;
        transform.SetPositionAndRotation(position,Quaternion.Euler(0,Mathf.LerpAngle(previous.Yaw,next.Yaw,t),0));
        if(hasMoving && animator && moving!=walking) animator.SetBool("Moving",walking);
        moving=walking;
    }
    internal void Legacy(OwnedFrame frame)
    {
        LegacyCast=frame.Event=="cast"?frame:null;
        CombatCues.Play(animator,frame.Event=="cast"?"Casting":"Skill");
    }
    void Update()
    {
        if(poses.Count>0 || moving) Sample(PotionSession.Now);
        if(LegacyCast!=null && PotionSession.Now>=LegacyCast.Received+LegacyCast.Windup/1000d)
        {
            LegacyCast=null;
            if(animator && animator.runtimeAnimatorController && animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Casting"))
                CombatCues.Play(animator,"Idle");
        }
    }
    void LateUpdate()
    {
        if(marker && Camera.main) marker.transform.rotation=Camera.main.transform.rotation;
    }
    public void Select() { if(marker) marker.color=new Color(1,.83f,.38f); }
    public void Deselect() { if(marker) marker.color=Owner==Registry.Owner?new Color(.53f,1,.88f):Color.white; }
    internal void Retire(string reason)
    {
        EndReason=reason;
        LegacyCast=LastAttempt=null;
        poses.Clear();
        if(TargetManager.Instance && ReferenceEquals(TargetManager.Instance.CurrentTarget,this))
            TargetManager.Instance.ClearTarget(false);
        Vitals=null;
        gameObject.SetActive(false);
        Destroy(gameObject);
    }
}
