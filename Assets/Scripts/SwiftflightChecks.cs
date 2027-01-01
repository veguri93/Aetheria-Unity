#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;
using Stage=SkillDatabase.Stage;

internal static class SwiftflightChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var caps=new EntryCapabilities(false,false,presentation:true,projectiles:true);
        var frames=caps.EntryFrames();
        check(frames.Length==3 && frames[0][2]==146 && frames[1].SequenceEqual(new byte[]{3,0,157,0,1}) &&
              frames[2][2]==110,"157 ordering");
        check(!new EntryCapabilities(false,false,projectiles:true).Projectiles,"requires combat");
        foreach(EntryCapabilities.Stage s in Enum.GetValues(typeof(EntryCapabilities.Stage)))
            check(caps.Classify(158,s)==EntryCapabilities.Route.Presentation,"158 "+s);
        bool Invalid(Action a){try{a();return false;}catch(InvalidDataException){return true;}}
        check(Invalid(()=>new EntryCapabilities(false,false,presentation:true).Classify(158,EntryCapabilities.Stage.Playing)),"legacy routing");
        const string wire="1|launch|42|P,5,1,0|M,39,2,0|10002|10002|0|0|0|12|0|0|24|3000|1|swiftflight";
        ProjectileFrame Parse(string s)=>ProjectileFrame.Parse(new ClientPacket(158,Encoding.UTF8.GetBytes(s)));
        var f=Parse(wire);
        check(f.Id==42 && f.Tracking && f.Speed==24 && f.Lifetime==3000 && f.Aim.x==12 && f.Source.Id==5 && f.Target.Life==2,"launch fields");
        check(!Parse(wire.Replace("|1|swiftflight","|0|swiftflight")).Tracking,"fixed");
        foreach(var actor in new[]{"P,8,1,0","U,6,3,8","M,5,0,0"})
            check(Parse(wire.Replace("M,39,2,0",actor)).Launch,"target "+actor);
        check(!Parse("1|end|42|impact").Launch,"contact");
        foreach(var reason in new[]{"expired","invalid","evaded","fault","shutdown"})
            check(Parse("1|end|42|cancel|"+reason).Reason==reason,reason);
        foreach(var bad in new[]{wire+"|","1|end|0|impact","1|end|42|cancel","1|end|42|cancel|x",
            wire.Replace("1|launch","2|launch"),wire.Replace("24","NaN"),wire.Replace("24","1001"),
            wire.Replace("3000","10001"),wire.Replace("P,5","P,0"),wire.Replace("M,39,2,0","U,3,2,0"),
            wire.Replace("swiftflight","../asset"),wire.Replace("|1|swiftflight","|2|swiftflight")})
            check(Invalid(()=>Parse(bad)),"reject "+bad);
    }
    internal static void Verify(Action<bool,string> Check)
    {
        Run(Check);
        var db=AssetDatabase.LoadAssetAtPath<SkillDatabase>("Assets/Database/SkillDatabase.asset");
        var field=typeof(SkillDatabase).GetField("current",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
        var prior=field.GetValue(null);
        var scene=EditorSceneManager.NewPreviewScene();
        var fx=new SkillVisuals();var views=new ProjectileViews();
        try{
            field.SetValue(null,db);
            GameObject Actor(string name){var g=new GameObject(name);UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(g,scene);return g;}
            var source=Actor("Local").transform;var remote=Actor("Remote").transform;var target=Actor("Victim").transform;
            target.position=Vector3.forward*12;
            ProjectileFrame Shot(int i)=>new ProjectileFrame{Source=new("P",i==2?2:1,1,0),Target=new("M",4,1,0),Id=i,Root=10002,Skill=10002,Speed=24,Lifetime=3000,Origin=Vector3.zero,Aim=Vector3.forward*12,Tracking=true,Key="swiftflight",Received=0};
            foreach(var k in new[]{"iron_ward","battle_resolve","swiftflight"})
              foreach(var st in new[]{Stage.Cast,Stage.Release})Check(db.EffectFor(k,st)?.prefab,k+st);
            var f=Shot(1);
            views.Launch(f,source,target,0);views.Launch(f,source,target,0);Check(views.Count==1,"dedup");
            views.Launch(Shot(2),remote,target,0);Check(views.Count==2,"concurrent local and remote");
            views.Tick(.2);
            var shot=views.Find(1);
            Check(shot.position.z>4.7f && shot.position.z<5.5f,"speed");
            target.position+=Vector3.right*2;views.Tick(.3);Check(shot.position.x>.4f && shot.forward.x>0,"turn");
            views.Tick(.8);Check(views.Count==2 && fx.Count==0,"predicted arrival does not hit");
            views.End(1);views.End(1);Check(views.Count==1,"end once");
            views.Forget(("P",2));Check(views.Count==0,"caster relocation");
            var fixedAim=Shot(3);fixedAim.Tracking=false;
            views.Launch(fixedAim,source,target,0);views.Tick(.5);
            Check(Mathf.Abs(views.Find(3).position.x)<.01f,"fixed aim");
            views.Forget(("M",4));Check(views.Count==0,"target death or teleport");
            var missing=Shot(4);missing.Key="missing";views.Launch(missing,source,target,0);Check(views.Count==0,"missing prefab");
            views.Launch(Shot(5),source,target,0);views.Tick(3);Check(views.Count==0,"expiry");
            views.Launch(Shot(6),source,target,0);target.gameObject.SetActive(false);views.Tick(.01);Check(views.Count==0,"lost target");target.gameObject.SetActive(true);
            views.Launch(Shot(7),source,target,0);views.Clear();Check(views.Count==0,"disconnect");
            var action=new CombatWire.Action{Id=41,Root=10002,Skill=10002,Source=f.Source,Target=f.Target,Duration=800,Elapsed=400,Received=PotionSession.Now};
            void Send(string k){action.Kind=k;fx.Action(action,source,target,"swiftflight");}
            Send("start");Check(fx.Count==1,"channel");fx.End(41);Send("interrupt");Check(fx.Count==0&&views.Count==0,"interrupt");
            action.Id++;Send("complete");Check(fx.Count==1&&views.Count==0,"release without flight");
            fx.Tick(PotionSession.Now+.3);Send("physical");Check(fx.Count==0,"miss");
            action.Flags=1;Send("physical");action.Ordinal++;Send("physical");Check(fx.Count==1,"one hit burst");fx.Tick(PotionSession.Now+.5);Check(fx.Count==0,"impact expiry");
            Send("physical");Check(fx.Count==0,"no delayed duplicate");
            action.Id++;action.Kind="physicalTick";Send("physicalTick");Check(fx.Count==0,"no periodic duplicate");
            views.Launch(Shot(8),remote,target,0);Object.DestroyImmediate(remote.gameObject);views.Tick(.1);
            Check(views.Count==0,"caster disappears");
            views.Interrupted(9);views.Launch(Shot(9),source,target,0);
            Check(views.Count==0,"delayed launch after interruption");
            target.position=Vector3.forward*.3f;
            var near=Shot(10);near.Aim=target.position;
            views.Launch(near,source,target,0);
            Check(views.Find(10).position.z<.3f,"short launch in front of target");
            views.End(10);
            foreach(int range in new[]{4,8,12})
            {
                var shotFrame=Shot(range+20);
                shotFrame.Aim=target.position=Vector3.forward*range;
                double arrival=range/24.0;
                views.Launch(shotFrame,source,target,0);
                views.Tick(arrival*.5);
                var flying=views.Find(shotFrame.Id);
                var wake=flying.GetComponentInChildren<ProjectileWake>();
                Check(wake && wake.GetComponent<MeshFilter>().sharedMesh.vertexCount>0 && wake.GetComponent<Renderer>().enabled,"visible wake "+range);
                views.Hit(shotFrame.Id,arrival);
                views.End(shotFrame.Id);
                Check(!flying && views.Count==0 && views.Fading==1 && wake && !wake.transform.parent,"only detached trail survives strike "+range);
                views.Tick(arrival+.39);
                Check(wake && views.Fading==1,"wake retained "+range);
                views.Tick(arrival+.41);
                Check(!wake && views.Fading==0,"wake retired "+range);
            }
            views.Launch(Shot(33),source,target,0);
            views.Tick(.1);
            var cancelled=views.Find(33).GetComponentInChildren<ProjectileWake>();
            views.End(33);
            Check(!cancelled && views.Fading==0,"no trail after cancellation");
            views.Launch(Shot(34),source,target,0);
            views.Tick(.2);
            views.Hit(34,.5);
            views.Clear();
            Check(views.Fading==0 && !scene.GetRootGameObjects().Any(x=>x.TryGetComponent<ProjectileWake>(out _)),"session clears detached wake");
            Check(scene.GetRootGameObjects().All(x=>!x.TryGetComponent<SkillVfxClock>(out _)),"no orphaned visuals");
        }finally{fx.Clear();views.Clear();field.SetValue(null,prior);EditorSceneManager.ClosePreviewScene(scene);}
    }
}
#endif
