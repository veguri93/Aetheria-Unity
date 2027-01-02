#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Stage=SkillDatabase.Stage;

internal static class BindingChainsChecks
{
    // Isolate packet dispatch and actual prefab instances from the open scene.
    internal static void Verify(Action<bool,string> check)
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException();
        const string key="binding_chains";
        var db=AssetDatabase.LoadAssetAtPath<SkillDatabase>("Assets/Database/SkillDatabase.asset");
        check(db.visuals.Count(v=>v.key==key)==2 && db.EffectFor(key,Stage.Persistent).prefab && db.EffectFor(key,Stage.Cast).prefab,"only cast and persistent");
        var scene=EditorSceneManager.NewPreviewScene();
        var restore=new Stack<Action>();
        const BindingFlags fields=BindingFlags.NonPublic|BindingFlags.Instance;
        void Bind(Type type,string name,object value)
        {
            var field=type.GetField(name,BindingFlags.NonPublic|BindingFlags.Static);
            var old=field.GetValue(null);
            restore.Push(()=>field.SetValue(null,old));
            field.SetValue(null,value);
        }
        T Actor<T>(bool singleton=true) where T:Component
        {
            var obj=new GameObject(typeof(T).Name);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(obj,scene);
            var c=obj.AddComponent<T>();
            if(singleton)Bind(typeof(T),"<Instance>k__BackingField",c);
            return c;
        }
        var session=new CombatSession(1);
        var fx=session.Cues.Visuals;
        try
        {
            Bind(typeof(SkillDatabase),"current",db);
            var conn=Actor<GameServerConnection>();
            typeof(GameServerConnection).GetField("<Combat>k__BackingField",fields).SetValue(conn,session);
            var data=(PublicMetadata)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(PublicMetadata));
            using var doc=JsonDocument.Parse("{\"vfxKey\":\"binding_chains\",\"animationKey\":\"binding_cast\",\"operateType\":\"A2\"}");
            typeof(PublicMetadata).GetField("Skills",fields).SetValue(data,new Dictionary<int,JsonElement>{{10011,doc.RootElement}});
            typeof(GameServerConnection).GetField("legacyMetadata",fields).SetValue(conn,data);
            var local=Actor<LocalPlayer>();local.SetPlayerId(1);
            var remote=Actor<RemotePlayer>(false);
            var manager=Actor<PlayerManager>();
            ((Dictionary<int,RemotePlayer>)typeof(PlayerManager).GetField("_remotePlayers",fields).GetValue(manager))[2]=remote;
            int seq=0;
            void Send(int id,string kind,int who=1,int duration=0,int elapsed=0)
            {
                string actor="P,"+who+",1,0";
                string values="0|0|0|0|0";
                var packet=new ClientPacket(147,Encoding.UTF8.GetBytes($"1|{++seq}|{id}|{elapsed}|{actor}|M,4,1,0|10011|10011|{kind}|-1|0|{duration}|0|{values}"));
                session.Receive(packet);session.Receive(packet);
            }
            var mob=Actor<Monster>(false);
            var monsters=Actor<MonsterManager>();
            ((Dictionary<int,Monster>)typeof(MonsterManager).GetField("_monsters",fields).GetValue(monsters))[4]=mob;
            void Page(int revision,string actor,string kind="Root",int ms=3200)
            {
                string row=kind==null?"":$"{ms},{revision+50},P,1,1,0,10011,10011,0,{kind},1,0,All,0,0";
                var packet=new ClientPacket(148,Encoding.UTF8.GetBytes($"1|{revision}|{actor},1,0|{(kind=="Root"?3:0)}|0|1|{row}"));
                // Avoid the open scene's global buff bar in Edit Mode.
                if(actor=="P,1")session.Cues.StateChanged(new CombatWire().Page(packet));
                else session.Receive(packet);
            }
            Send(1,"start",1,1200,400);
            check(fx.Count==1 && local.GetComponentInChildren<AdaptiveChains>().casting,"cast deduplication");
            Send(1,"interrupt");check(fx.Count==0,"interrupt");
            Send(2,"start",1,650);Send(2,"complete");check(fx.Count==0,"resisted cast without Root");
            Page(1,"M,4","Slow");check(fx.Count==0,"wrong effect");
            Page(2,"M,4");
            var effect=mob.GetComponentInChildren<AdaptiveChains>();
            check(effect && fx.Count==1,"confirmed monster root");
            Page(2,"M,4",null);Page(3,"M,4","Root",7200);
            fx.Tick(PotionSession.Now+4);
            check(effect && !effect.Breaking && fx.Count==1,"refresh retains instance and extends lifetime");
            Page(4,"M,4",null);check(effect && effect.Breaking,"cleanse starts break");
            fx.Tick(PotionSession.Now+.4);check(!effect && fx.Count==0,"cleanse cleanup");
            Page(5,"P,1");Page(6,"P,2");check(fx.Count==2,"local and remote");
            session.Relocated(1);check(fx.Count==1,"teleport");
            session.Removed("P",2);check(fx.Count==0,"despawn");
            Page(7,"M,4","Root",750);fx.Tick(PotionSession.Now+.9);
            check(mob.GetComponentInChildren<AdaptiveChains>().Breaking,"short duration");
            fx.Tick(PotionSession.Now+1.3);check(fx.Count==0,"expiry cleanup");
            Page(8,"M,4");session.Death("M",4);check(fx.Count==0,"death");
            Page(9,"P,1");check(fx.Count==1,"reapply");session.Clear();check(fx.Count==0,"disconnect");

            var root=Actor<MeshFilter>(false).transform;
            root.position=new Vector3(6400,100,6000);
            var leg=Actor<BoxCollider>(false).transform;
            leg.name="Leg";leg.SetParent(root,false);leg.localPosition=new Vector3(.16f,.78f,.15f);
            var rig=Actor<AdaptiveChains>(false);
            var plane=new Plane(new Vector3(.2f,1,0),root.position);
            for(int i=1;i<=5;i++){
                rig.Fit(root,i,plane);
                check(rig.Count==i && Mathf.Abs(plane.GetDistanceToPoint(rig.Base(0)))<.001f,"sloped fit "+i);
            }
            var foot=rig.Base(0);var pin=rig.End(0);
            leg.position+=Vector3.up*.05f;rig.Sample(1,0);
            check(rig.Base(0)==foot && rig.End(0)!=pin,"animated joint and stationary ground");
            var slab=Actor<BoxCollider>(false);slab.size=new Vector3(10,.4f,10);
            slab.transform.position=root.position-Vector3.up*.2f;
            Physics.SyncTransforms();
            var physics=scene.GetPhysicsScene();
            check(AdaptiveChains.Floor(physics,root,root.position,2,out var hit,out _) && Mathf.Abs(hit.y-100)<.001f,"elevated ground");
            slab.transform.rotation=Quaternion.Euler(0,0,16);Physics.SyncTransforms();
            check(AdaptiveChains.Floor(physics,root,root.position+Vector3.right,2,out hit,out var normal) && hit.y>100.2f && normal.x<0,"slope ray");
            slab.transform.rotation=Quaternion.identity;
            var stair=Actor<BoxCollider>(false);stair.transform.position=root.position+Vector3.right+Vector3.up*.05f;stair.size=new Vector3(.8f,.5f,3);
            mob.transform.position=root.position+Vector3.right;
            mob.gameObject.AddComponent<BoxCollider>().size=Vector3.one*.2f;Physics.SyncTransforms();
            check(AdaptiveChains.Floor(physics,root,root.position+Vector3.right+Vector3.up*.20f,2,out hit,out _) && Mathf.Abs(hit.y-100.3f)<.001f,"step excludes actor");
        }
        finally
        {
            session.Clear();
            while(restore.Count>0)restore.Pop()();
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
#endif