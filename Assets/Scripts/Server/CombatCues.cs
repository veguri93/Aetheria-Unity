using System;
using System.Collections.Generic;
using System.Text.Json;
using UnityEngine;
using ActionEvent=CombatWire.Action;
using Key=System.ValueTuple<string,int>;

// Session-scoped hooks. No animation callback or preview sends gameplay requests.
internal sealed class CombatCues
{
    internal readonly struct Cue
    {
        internal readonly ActionEvent Event;
        internal readonly Component Source,Target;
        internal readonly string Animation,Vfx;
        internal readonly CharacterViews.Identity Appearance;
        internal Cue(ActionEvent a,Component source,Component target)
        {
            Event=a; Source=source; Target=target;
            var row=Metadata(a.Skill);
            Animation=row.Text("animationKey"); Vfx=row.Text("vfxKey");
            Appearance=a.Source.Kind is "P" or "U"?GameServerConnection.Instance.Views?.Find(
                a.Source.Kind=="P"?a.Source.Id:a.Source.Owner):null;
        }
    }
    internal event Action<Cue> Published;
    internal event Action<CombatWire.State> EffectsChanged;
    internal event Action<ActionEvent,float,bool> Casting;
    internal event Action<Key> Removed;
    internal readonly SkillVisuals Visuals=new();
    internal void StateChanged(CombatWire.State state)
    {
        Visuals.Snapshot(state,CombatSession.Resolve(state.Actor.Key));
        EffectsChanged?.Invoke(state);
    }
    internal void Forget(Key key) { Visuals.Forget(key); Removed?.Invoke(key); }
    internal static JsonElement Metadata(int skill)=>EquipmentDetails.Catalog is PublicMetadata catalog &&
        catalog.Skills.TryGetValue(skill,out var row)?row:default;

    readonly Dictionary<long,Animator> windups=new();
    internal static bool Play(Animator animator,string state)
    {
        if(!animator || !animator.isActiveAndEnabled || !animator.runtimeAnimatorController || string.IsNullOrEmpty(state)) return false;
        int hash=Animator.StringToHash("Base Layer."+state);
        if(!animator.HasState(0,hash)) return false;
        animator.Play(hash,0,0);
        return true;
    }
    internal void Resume(ActionEvent a,Component source)
    {
        Visuals.Action(a,source,CombatSession.Resolve(a.Target.Key),Metadata(a.Skill).Text("vfxKey"));
        // Seek a compatible clip without publishing a new start, sound or impact.
        var animator=source.GetComponentInChildren<Animator>();
        int hash=Animator.StringToHash("Base Layer.Casting");
        if(animator && animator.isActiveAndEnabled && animator.runtimeAnimatorController && animator.HasState(0,hash))
        {
            animator.Play(hash,0,a.Progress(PotionSession.Now));
            windups[a.Id]=animator;
        }
    }
    internal void Emit(ActionEvent a,Component source,Component target,int owner)
    {
        var cue=new Cue(a,source,target);
        Published?.Invoke(cue);
        Visuals.Action(a,source,target,cue.Vfx);
        if(a.Kind=="start" && source)
        {
            var animator=source.GetComponentInChildren<Animator>();
            if(Play(animator,"Casting")) windups[a.Id]=animator;
        }
        if(a.Kind=="complete" && source)
        {
            var animator=source.GetComponentInChildren<Animator>();
            var body=a.Source.Kind=="P"?cue.Appearance:null;
            string weapon=body==null?null:EquipmentDetails.Item(body.Templates[5]).Text("weaponType");
            var state=cue.Animation==null?null:SkillDatabase.Current?.StateFor(cue.Animation,body?.Key,weapon);
            if(!Play(animator,state) && !Play(animator,"Skill") && Metadata(a.Skill).Text("operateType")=="A1")
                Play(animator,"Attacking");
        }
        if(a.Kind=="interrupt" && source) Play(source.GetComponentInChildren<Animator>(),"Interrupted");
        if(a.Skill==0 && a.Strike)
        {
            if(source is OwnedActor unit) Play(unit.GetComponentInChildren<Animator>(),"Attacking");
            if(source is Monster monster) monster.ShowServerAttack();
            if(source is RemotePlayer player) player.ShowBasicAttack();
        }
        if(a.Strike && a.Hit && !a.Lethal && target) Play(target.GetComponentInChildren<Animator>(),"Hit");
        if(a.Kind=="revive" && target) Play(target.GetComponentInChildren<Animator>(),"Resurrection");
        if(!ChatManager.Instance) return;
        if(a.Kind is "cancel" or "interrupt" or "resist")
        {
            if(a.Source.Local(owner) || a.Target.Local(owner) || a.Source.Owner==owner || a.Target.Owner==owner)
                ChatManager.Instance.AddCombatMessage(GameMessageType.System,SkillPresentation.Name(a.Skill)+
                    (a.Kind=="cancel"?" cancelled.":a.Kind=="interrupt"?" interrupted.":" resisted by "+Label(target,a.Target)+"."));
            return;
        }
        if(!a.Strike && a.Kind is not ("heal" or "regen" or "drain" or "transfer" or "revive")) return;
        if(!a.Strike && a.Private && a.HP==0 && a.MP==0 && a.CP==0 && a.Kind!="revive") return;
        var color=(a.Flags&2)!=0 ? GameMessageType.Critical :
            a.Strike && (a.Target.Local(owner) || a.Target.Owner==owner)?GameMessageType.DamageTaken:
            a.Strike && (a.Source.Local(owner) || a.Source.Owner==owner)?GameMessageType.DamageDealt:GameMessageType.Normal;
        ChatManager.Instance.AddImpact(color,Label(source,a.Source)+" -> "+Label(target,a.Target)+"  "+Describe(a));
    }

    static string Label(Component obj,CombatWire.Actor actor)=>obj is OwnedActor unit?unit.Name+" ("+unit.OwnerLabel+")":
        obj is LocalPlayer?"You":
        obj is ITargetable t && !string.IsNullOrWhiteSpace(t.Name)?t.Name:actor.Label;
    internal static string Describe(ActionEvent a)
    {
        string text=a.Skill==0?"Basic attack":SkillPresentation.Name(a.Skill);
        text+="  "+(a.Kind switch {
            "magic"=>"Magical", "physical"=>"Physical", "magicTick"=>"Magical tick",
            "physicalTick"=>"Physical tick", "heal"=>"Heal", "regen"=>"Restoration tick",
            "drain"=>"Mana drain","transfer"=>"Transfer","revive"=>"Revival", _=>a.Kind });
        if(a.Ordinal>0 && a.Skill>0) text+=" #"+a.Ordinal;
        if(a.Strike) text+=!a.Hit?" Miss":(a.Flags&2)!=0?" Critical hit":" Hit";
        if((a.Flags&4)!=0) text+=" / Shield block";
        if(a.Private)
        {
            if(a.HP!=0) text+=$" {a.HP:+0;-0} HP";
            if(a.MP!=0) text+=$" {a.MP:+0;-0} MP";
            if(a.CP!=0) text+=$" {a.CP:+0;-0} CP";
            if(a.Absorbed>0) text+=$" / Absorbed {a.Absorbed}";
            if(a.Shield>0) text+=$" / Shield prevented {a.Shield}";
        }
        if(a.Lethal) text+=" / Lethal";
        return text;
    }

    long shown;
    float fraction;
    string caption;
    internal void Progress(ActionEvent a,double now,bool local,bool blocked)
    {
        float progress=a.Progress(now);
        Casting?.Invoke(a,progress,blocked);
        if(local)
        {
            fraction=progress;
            shown=a.Id;
            caption=SkillPresentation.Name(a.Skill)+(blocked?"   Blocked":progress>=1?"   Awaiting result":$"   {progress:P0}");
        }
    }
    internal void End(ActionEvent a)
    {
        Visuals.End(a.Id);
        if(shown==a.Id) shown=0;
        if(windups.Remove(a.Id,out var animator) && animator && animator.isActiveAndEnabled &&
            animator.runtimeAnimatorController && animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Casting"))
            Play(animator,"Idle");
    }
    internal void Clear()
    {
        shown=0;
        preview=null;
        windups.Clear();
        Visuals.Clear();
        Published=null; EffectsChanged=null; Casting=null; Removed=null;
    }

    // Flat, informational footprints only. Never enumerate actors inside them.
    internal readonly struct Footprint
    {
        internal readonly string Shape;
        internal readonly float Range,Radius,Angle;
        internal Footprint(JsonElement row)
        {
            var area=row.GetProperty("area");
            Shape=area.Text("shape")??(row.Text("targetType")=="Self"?"Self":"Single");
            Range=row.GetProperty("castRange").GetSingle();
            Radius=area.ValueKind==JsonValueKind.Object?area.GetProperty("radius").GetSingle():0;
            Angle=area.ValueKind==JsonValueKind.Object?area.GetProperty("angle").GetSingle():0;
        }
        internal Vector3 Point(float t)
        {
            if(Shape=="Line")
            {
                var left=Vector3.left*Radius;
                var end=Vector3.forward*Range;
                return t<.25f ? left+end*(4*t) : t<.5f ? end+left*(3-8*t) :
                    t<.75f ? -left+end*(3-4*t) : left*(8*t-7);
            }
            bool cone=Shape=="Cone";
            return Quaternion.Euler(0,cone?(t-.5f)*Angle:t*360,0)*Vector3.forward*
                (cone || Shape=="Single" ? Range:Radius);
        }
    }
    SkillEntryUI preview;
    Footprint shape;
    internal void Preview(SkillEntryUI entry)
    {
        var row=Metadata(entry.SkillId);
        if(row.ValueKind!=JsonValueKind.Object || entry.Skill==null || !entry.Skill.CanActivate) return;
        preview=entry;
        shape=new Footprint(row);
    }
    internal void HidePreview(SkillEntryUI entry) { if(preview==entry) preview=null; }
    internal void UpdatePreview()
    {
        if(preview && (!preview.isActiveAndEnabled || !ClientSkillBook.HasSkill(preview.SkillId))) preview=null;
    }
    internal void Draw()
    {
        if(Event.current.type!=EventType.Repaint || (shown==0 && !preview)) return;
        var tint=GUI.color;
        if(shown!=0)
        {
            var box=new Rect(Screen.width*.5f-155,Screen.height*.72f,310,26);
            GUI.color=new Color(.09f,.075f,.065f,.93f);
            GUI.DrawTexture(box,Texture2D.whiteTexture);
            GUI.color=new Color(.55f,.37f,.13f);
            GUI.DrawTexture(new Rect(box.x+2,box.y+2,306*fraction,22),Texture2D.whiteTexture);
            GUI.color=Color.white;
            GUI.Label(box,caption,new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,richText=false});
        }
        if(preview && LocalPlayer.Instance && Camera.main)
        {
            var camera=Camera.main;
            var caster=LocalPlayer.Instance.transform;
            Vector3 origin=caster.position;
            var target=TargetManager.Instance?.CurrentTarget as Component;
            GUI.color=new Color(1,.79f,.35f,.84f);
            if(shape.Shape is "Single" or "TargetCircle")
            {
                if(target) Segment(camera,origin,target.transform.position);
                if(target && shape.Shape=="TargetCircle") origin=target.transform.position;
            }
            if(shape.Shape=="Self" || shape.Shape=="TargetCircle")
            {
                // Center marker for self, cast range for target-centered areas.
                float extent=shape.Shape=="Self"?.35f:shape.Range;
                for(int i=0;i<48;i++)
                    Segment(camera,caster.position+Quaternion.Euler(0,i*7.5f,0)*Vector3.forward*extent,
                        caster.position+Quaternion.Euler(0,(i+1)*7.5f,0)*Vector3.forward*extent);
            }
            if(shape.Shape!="TargetCircle" || target)
            {
                Vector3 first=origin+caster.rotation*shape.Point(0);
                Vector3 previous=first;
                for(int i=1;i<=48;i++)
                {
                    var next=origin+caster.rotation*shape.Point(i/48f);
                    Segment(camera,previous,next);
                    previous=next;
                }
                if(shape.Shape=="Cone") {Segment(camera,origin,first);Segment(camera,origin,previous);}
            }
        }
        GUI.color=tint;
    }
    static void Segment(Camera camera,Vector3 a,Vector3 b)
    {
        var p=camera.WorldToScreenPoint(a);
        var q=camera.WorldToScreenPoint(b);
        if(p.z<=camera.nearClipPlane || q.z<=camera.nearClipPlane) return;
        var delta=new Vector2(q.x-p.x,p.y-q.y);
        if(delta.sqrMagnitude<.01f) return;
        var origin=new Vector2(p.x,Screen.height-p.y);
        var matrix=GUI.matrix;
        GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg,origin);
        GUI.DrawTexture(new Rect(origin.x,origin.y,delta.magnitude,2),Texture2D.whiteTexture);
        GUI.matrix=matrix;
    }
}
