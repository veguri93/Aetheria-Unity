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
    // Exercise the runtime packet path in a preview scene without opening a connection.
    static void ImpactSequence(UnityEngine.SceneManagement.Scene scene,Action<bool,string> check)
    {
        const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
        var restore=new System.Collections.Generic.Stack<Action>();
        T Actor<T>() where T:Component
        {
            var g=new GameObject(typeof(T).Name);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(g,scene);
            return g.AddComponent<T>();
        }
        T Manager<T>() where T:Component
        {
            var field=typeof(T).GetField("<Instance>k__BackingField",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
            var old=field.GetValue(null);
            restore.Push(()=>field.SetValue(null,old));
            var value=Actor<T>();field.SetValue(null,value);return value;
        }
        var session=new CombatSession(1);
        try
        {
            var conn=Manager<GameServerConnection>();
            typeof(GameServerConnection).GetField("<Combat>k__BackingField",flags).SetValue(conn,session);
            var catalog=(PublicMetadata)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(PublicMetadata));
            using var json=System.Text.Json.JsonDocument.Parse("{\"vfxKey\":\"swiftflight\"}");
            typeof(PublicMetadata).GetField("Skills",flags).SetValue(catalog,new System.Collections.Generic.Dictionary<int,System.Text.Json.JsonElement>{{10002,json.RootElement}});
            typeof(GameServerConnection).GetField("legacyMetadata",flags).SetValue(conn,catalog);
            Manager<LocalPlayer>().SetPlayerId(1);
            var players=Manager<PlayerManager>();
            var remote=Actor<RemotePlayer>();
            remote.transform.position=Vector3.left*2;
            ((System.Collections.Generic.Dictionary<int,RemotePlayer>)typeof(PlayerManager).GetField("_remotePlayers",flags).GetValue(players))[2]=remote;
            var monster=Actor<Monster>();monster.SetObjectId(4);
            Manager<MonsterManager>().AddMonster(monster);
            var model=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/monster.prefab");
            NpcAppearance.AddInteractionShape(monster.gameObject,model);
            var capsule=monster.GetComponent<CapsuleCollider>();
            var large=Actor<Monster>();
            large.transform.position=Vector3.forward*6;
            var box=large.gameObject.AddComponent<BoxCollider>();
            box.center=Vector3.up*.06f;
            box.size=new Vector3(2.32f,2.8f,4.3f);
            var contact=Actor<ProjectileSocket>();
            contact.Place(large.transform,LocalPlayer.Instance.transform,true,false);
            check(contact.transform.position.y>1 && contact.transform.position.y<2.8f &&
                contact.transform.position.z<6 && contact.transform.position.z>4.5f,"torso contact for oversized ground-centered box");
            var shots=(ProjectileViews)typeof(CombatSession).GetField("shots",flags).GetValue(session);
            GameObject[] Bursts()=>scene.GetRootGameObjects().Where(o=>o.name.StartsWith("Swiftflight_Impact") && o.activeSelf).ToArray();
            int seq=0;
            ClientPacket Packet(ushort type,string data)=>new(type,Encoding.UTF8.GetBytes(data));
            void Event(int id,int caster,string kind,int bits=0)
            {
                bool strike=kind=="physical";
                string values=caster==1?((bits&1)==0?"0":"-15")+"|0|0|0|0":"-|-|-|-|-";
                var packet=Packet(147,$"1|{++seq}|{id}|0|P,{caster},1,0|M,4,1,0|10002|10002|{kind}|{(strike?0:-1)}|{(strike?1:0)}|{(kind=="start"?800:0)}|{bits}|{values}");
                session.Receive(packet);session.Receive(packet);
            }
            double Launch(int id,int caster=1)
            {
                Event(id,caster,"start");Event(id,caster,"complete");
                var p=monster.transform.position;
                var packet=Packet(158,FormattableString.Invariant($"1|launch|{id}|P,{caster},1,0|M,4,1,0|10002|10002|{(caster==1?0:-2)}|0|0|{p.x}|0|{p.z}|24|3000|1|swiftflight"));
                session.Receive(packet);session.Receive(packet);
                return packet.ReceivedAt;
            }
            void Contact(int id)=>session.Receive(Packet(158,$"1|end|{id}|impact"));
            void Drain(){session.Cues.Visuals.Tick(PotionSession.Now+1);shots.Tick(PotionSession.Now+1);}
            void Motion(Vector3 goal)
            {
                MonsterMovePacketHandler.Handle(Packet(38,FormattableString.Invariant($"4|{goal.x}|0|{goal.z}|180")));
                monster.UpdateServerMovement(1f/60);
            }
            var velocities=new[]{Vector3.zero,Vector3.back,Vector3.back,Vector3.back,Vector3.forward,Vector3.right,Vector3.left,Vector3.back,Vector3.right,Vector3.back};
            monster.transform.position=Vector3.forward*11;
            int total=0;
            for(int i=0;i<10;i++)
            {
                int id=100+i;
                var start=Launch(id);
                var goal=monster.transform.position;
                var arrow=Vector3.zero;
                Vector3 velocity=velocities[i]*4;
                for(int j=1;j<=60;j++)
                {
                    if(i==6 && j==7)velocity=Vector3.right*4;
                    goal+=velocity/60;
                    Motion(goal);
                    arrow=Vector3.MoveTowards(arrow,goal,24f/60);
                    shots.Tick(start+j/60d);
                    if(arrow==goal)break;
                }
                check(shots.Count==1 && Bursts().Length==0,"no predicted explosion "+id);
                if(i%2==0)
                {
                    Contact(id);Contact(id);
                    check(!shots.Find(id).gameObject.activeSelf && Bursts().Length==0,"contact alone hides travel "+id);
                }
                Event(id,1,"physical",1);
                Event(id,1,"physical",1);
                Contact(id);
                var impacts=Bursts();total+=impacts.Length;
                check(impacts.Length==1 && shots.Count==0,"single confirmed burst "+id);
                check(shots.Fading==1,"confirmed wake "+id);
                for(int j=0;j<7;j++)
                {
                    goal+=velocity/60;
                    Motion(goal);
                    session.Cues.Visuals.Tick(PotionSession.Now+j/60d);
                }
                var center=monster.transform.TransformPoint(capsule.center);
                var side=Vector3.ProjectOnPlane(-center,Vector3.up).normalized;
                float clearance=Vector3.Dot(impacts.Single().transform.position-center,side)-capsule.radius;
                check(clearance>=0,$"near surface at 117 ms {id} clearance={clearance:F3}");
                Drain();
            }
            check(total==10,"ten confirmed hits, ten bursts");
            monster.transform.position=Vector3.forward*7;
            Launch(120);Launch(121,2);
            check(shots.Count==2,"two concurrent casters");
            Event(120,1,"physical",1);Event(121,2,"physical",1);
            check(Bursts().Length==2 && shots.Fading==2,"two casters, independent bursts and trails");
            Drain();
            for(int i=0;i<4;i++){
                Launch(130+i);Event(130+i,1,"physical",i%2);Contact(130+i);
                check(Bursts().Length==i%2,"alternate miss and hit "+i);Drain();
            }
            Launch(140);session.Receive(Packet(158,"1|end|140|cancel|evaded"));
            check(shots.Count==0 && shots.Fading==0 && Bursts().Length==0,"cancel no burst");
            shots.Tick(Launch(141)+3.1);
            check(shots.Count==0 && Bursts().Length==0,"expiration no burst");
            Launch(144);Contact(144);
            shots.Tick(PotionSession.Now+.6);
            check(shots.Count==0 && Bursts().Length==0 && shots.Fading==0,"contact without strike times out silently");
            Launch(145);Contact(145);Event(145,1,"physical");
            check(shots.Count==0 && Bursts().Length==0 && shots.Fading==0,"contact before miss");
            Launch(146);Event(146,1,"physical",1);
            var frozen=Bursts().Single().transform;
            var point=frozen.position;
            session.Removed("M",4);
            monster.transform.position+=Vector3.right;
            session.Cues.Visuals.Tick(PotionSession.Now+.1);
            check(frozen && frozen.position==point,"retired target cannot drag an existing burst");
            Drain();
            session.Clear();
            Launch(142);Motion(Vector3.forward*6);
            MonsterHealthChangedPacketHandler.Handle(Packet(12,"4|0|100"));
            Event(142,1,"physical",9);Contact(142);
            monster.DespawnFromServer();
            check(Bursts().Length==1,"health before lethal 147 and immediate despawn");
            Drain();check(Bursts().Length==0 && shots.Fading==0,"cleanup");
        }
        finally{session.Clear();while(restore.Count>0)restore.Pop()();}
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
            if(!Application.isPlaying) ImpactSequence(scene,Check);
            Check(scene.GetRootGameObjects().All(x=>!x.TryGetComponent<SkillVfxClock>(out _)),"no orphaned visuals");
        }finally{fx.Clear();views.Clear();field.SetValue(null,prior);EditorSceneManager.ClosePreviewScene(scene);}
    }
}
#endif
