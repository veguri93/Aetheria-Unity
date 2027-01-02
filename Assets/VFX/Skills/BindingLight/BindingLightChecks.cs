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

internal static class BindingLightChecks
{
    // Isolate packet dispatch and actual prefab instances from the open scene.
    internal static void Verify(Action<bool,string> check)
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException();
        const string key="binding_light";
        var db=AssetDatabase.LoadAssetAtPath<SkillDatabase>("Assets/Database/SkillDatabase.asset");
        check(db.visuals.Count(v=>v.key==key)==3 && db.EffectFor(key,Stage.Persistent).prefab && db.EffectFor(key,Stage.Cast).prefab,"three visual stages");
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
            using var doc=JsonDocument.Parse("{\"area\":{\"radius\":8},\"vfxKey\":\"binding_light\",\"animationKey\":\"self_buff\",\"operateType\":\"A2\"}");
            typeof(PublicMetadata).GetField("Skills",fields).SetValue(data,new Dictionary<int,JsonElement>{{10012,doc.RootElement}});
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
                var packet=new ClientPacket(147,Encoding.UTF8.GetBytes($"1|{++seq}|{id}|{elapsed}|{actor}|{actor}|10012|10012|{kind}|-1|0|{duration}|0|{values}"));
                session.Receive(packet);session.Receive(packet);
            }
            var mob=Actor<Monster>(false);
            var monsters=Actor<MonsterManager>();
            ((Dictionary<int,Monster>)typeof(MonsterManager).GetField("_monsters",fields).GetValue(monsters))[4]=mob;
            var units=(Dictionary<int,Monster>)typeof(MonsterManager).GetField("_monsters",fields).GetValue(monsters);
            for(int n=5;n<19;n++)units[n]=Actor<Monster>(false);
            int rev=0;
            ClientPacket Page(int id,int owner=1,int ms=2800,string kind="Taunt",string category="M",long life=1)
            {
                string row=owner==0?"":$"{ms},{rev+50},P,{owner},{life},0,10012,10012,0,{kind},1,0,All,0,0";
                var packet=new ClientPacket(148,Encoding.UTF8.GetBytes($"1|{++rev}|{category},{id},1,0|{(owner==0?0:256)}|0|1|{row}"));
                session.Receive(packet);
                return packet;
            }
            RadiantSignal On(Component c)=>c.GetComponentInChildren<RadiantSignal>();
            Send(1,"start",1,500);check(fx.Count==1 && On(local),"single cast");
            Send(1,"interrupt");check(fx.Count==0,"interrupt");
            Send(2,"start",1,320);Send(2,"complete");
            var wave=scene.GetRootGameObjects().Select(g=>g.GetComponent<RadiantSignal>()).FirstOrDefault(x=>x && x.role==RadiantSignal.Role.Wave);
            check(fx.Count==1 && wave && wave.Radius==8,"release from metadata once");
            var origin=wave.Position;local.transform.position+=Vector3.right;
            wave.Sample(.17f,0);check(wave.Position==origin,"fixed release origin");
            fx.Tick(PotionSession.Now+.7);
            check(fx.Count==0,"no successful targets");
            Page(2,category:"P");check(!On(remote),"never mark players");
            Page(4,kind:"Root");check(fx.Count==0,"unrelated effect");
            var old=Page(4);
            var first=On(mob);
            check(first && On(local) && fx.Count==2,"first confirmed pair");
            check(first.Size<On(local).Size,"size hierarchy");
            var pos=first.Position;mob.transform.position+=Vector3.left*12;first.Sample(.12f,0);
            check(first.Position.x==pos.x-12,"movement beyond radius");
            Page(4,1,6800);session.Receive(old);fx.Tick(PotionSession.Now+3);
            check(first==On(mob) && !first.Ending && fx.Count==2,"refresh and stale revision");
            for(int id=5;id<19;id++)Page(id);
            check(fx.Count==16 && units.Values.All(m=>On(m)),"fifteen markers share one caster");
            Page(4,2);check(On(remote) && On(local) && fx.Count==17,"different owners");
            Page(5,0);check(On(units[5]).Ending && !On(local).Ending,"individual cleanse");
            for(int id=6;id<19;id++)Page(id,0);
            check(On(local).Ending && !On(remote).Ending,"last marker retires correct source");
            fx.Tick(PotionSession.Now+.45);check(fx.Count==2,"dissolve cleanup");
            Page(4,2,500);fx.Tick(PotionSession.Now+.65);
            check(On(remote).Ending && On(mob).Ending,"short timeout");
            fx.Tick(PotionSession.Now+1.1);check(fx.Count==0,"expiration cleanup");
            Page(4,1);Page(4,2);fx.Tick(PotionSession.Now+.45);
            check(!On(local) && On(remote) && fx.Count==2,"replacement");
            session.Relocated(2);check(fx.Count==0,"teleport");
            Page(4);session.Death("M",4);check(fx.Count==0,"monster death");
            Page(5);session.Removed("M",5);check(fx.Count==0,"despawn");
            Page(6);
            var recycled=On(units[6]);
            Page(6,0);fx.Tick(PotionSession.Now+.5);
            Page(7);check(recycled && On(units[7])==recycled && !recycled.Ending,"reuse without residual fade");
            session.Death("P",1);check(fx.Count==0,"owner death clears association");
            Page(7,1);check(fx.Count==0,"no old caster after death");
            Send(12,"start",2,800);
            check(On(remote) && fx.Count==1,"remote casting");
            Send(12,"cancel",2);check(fx.Count==0,"remote cancellation");
            Page(8,2,life:2);check(fx.Count==0,"unknown replacement generation cannot reuse a known caster");
            Page(8,2);check(fx.Count==2,"confirmed owner after invalid source");
            var light=On(remote);
            remote.transform.position+=Vector3.forward*6;light.Sample(.5f,0);
            check(light.Position.z>5,"beacon follows caster");
            session.Clear();check(fx.Count==0 && !scene.GetRootGameObjects().Any(g=>g.GetComponent<RadiantSignal>()),"disconnect clears pool");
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