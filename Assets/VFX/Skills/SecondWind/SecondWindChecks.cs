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
using Stage=SkillDatabase.Stage;

internal static class SecondWindChecks
{
    // Isolate packet dispatch and actual prefab instances from the open scene.
    internal static void Verify(Action<bool,string> check)
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException();
        const string key="second_wind";
        var db=AssetDatabase.LoadAssetAtPath<SkillDatabase>("Assets/Database/SkillDatabase.asset");
        check(db.visuals.Count(v=>v.key==key)==2 && db.ArtFor(key),"only two stages, approved icon present");
        foreach(var stage in new[]{Stage.Cast,Stage.Release})
        {
            var v=db.EffectFor(key,stage);
            check(v?.prefab && v.prefab.name=="SecondWind_"+stage && v.prefab.GetComponent<SkillVfxClock>(),stage+" clock");
            check(v.prefab.GetComponent<MeshFilter>().sharedMesh.vertexCount>1000 && v.prefab.GetComponent<Renderer>().sharedMaterial.shader.isSupported,stage+" geometry and shader");
        }
        check(db.EffectFor(key,Stage.Release).seconds==1.5f,"release length");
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
            using var doc=JsonDocument.Parse("{\"vfxKey\":\"second_wind\",\"animationKey\":\"self_buff\",\"operateType\":\"A2\"}");
            typeof(PublicMetadata).GetField("Skills",fields).SetValue(data,new Dictionary<int,JsonElement>{{10009,doc.RootElement}});
            typeof(GameServerConnection).GetField("legacyMetadata",fields).SetValue(conn,data);
            var local=Actor<LocalPlayer>();local.SetPlayerId(1);
            var remote=Actor<RemotePlayer>(false);
            var manager=Actor<PlayerManager>();
            ((Dictionary<int,RemotePlayer>)typeof(PlayerManager).GetField("_remotePlayers",fields).GetValue(manager))[2]=remote;
            int seq=0;
            void Send(int id,string kind,int who=1,int duration=0,int elapsed=0)
            {
                string actor="P,"+who+",1,0";
                string values=who==2?"-|-|-|-|-":(kind=="heal"?"109":"0")+"|0|0|0|0";
                var packet=new ClientPacket(147,Encoding.UTF8.GetBytes($"1|{++seq}|{id}|{elapsed}|{actor}|{actor}|10009|10009|{kind}|-1|0|{duration}|0|{values}"));
                session.Receive(packet);session.Receive(packet);
            }
            var props=new MaterialPropertyBlock();
            foreach(int duration in new[]{400,1000,2400})
            {
                int id=duration;
                Send(id,"start",1,duration,duration/2);
                var cast=local.GetComponentInChildren<SkillVfxClock>();
                check(fx.Count==1 && cast && cast.name.StartsWith("SecondWind_Cast"),"one cast "+duration);
                cast.GetComponent<Renderer>().GetPropertyBlock(props);
                check(Mathf.Abs(props.GetFloat("_Phase")-.5f)<.12f,"server phase "+duration);
                Send(id,"complete");Send(id,"heal");Send(id,"complete");
                var release=local.GetComponentInChildren<SkillVfxClock>();
                check(!cast && fx.Count==1 && release && release.name.StartsWith("SecondWind_Release"),"one release despite heal and duplicate completion "+duration);
                local.transform.position+=Vector3.right;
                check(release.transform.position==local.transform.position,"follows local");
                fx.Tick(PotionSession.Now+1.4);
                check(fx.Count==1,"afterglow retained");
                fx.Tick(PotionSession.Now+1.51);
                check(!release && fx.Count==0,"no persistent aura");
            }
            foreach(string reason in new[]{"interrupt","cancel"})
            {
                int id=reason=="interrupt"?3001:3002;
                Send(id,"start",1,1000);Send(id,reason);Send(id,"complete");
                check(fx.Count==0,"no release after "+reason);
            }
            Send(3003,"start",2,1000);Send(3004,"start",1,1000);
            check(fx.Count==2,"simultaneous local and remote");
            Send(3003,"complete",2);Send(3003,"heal",2);
            remote.transform.position=Vector3.forward*3;
            var effect=remote.GetComponentInChildren<SkillVfxClock>();
            check(effect && effect.name.StartsWith("SecondWind_Release") && effect.transform.position==remote.transform.position,"observer follows remote");
            session.Removed("P",2);check(!effect && fx.Count==1,"remote despawn");
            session.Relocated(1);check(fx.Count==0,"teleport cleanup");
            Send(3005,"start",1,1000);Send(3005,"complete");session.Death("P",1);
            check(fx.Count==0,"death cleanup");
            session.Clear();Send(3006,"start",1,1000);session.Clear();
            check(fx.Count==0 && !local.GetComponentInChildren<SkillVfxClock>(),"disconnect cleanup");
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
