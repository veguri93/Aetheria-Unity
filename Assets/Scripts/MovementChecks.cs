#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;

using UnityEngine;

[InitializeOnLoad]
static class MovementChecks
{
    const string Key = "Aetheia.MovementReplay";
    const string Dir = "Builds/Catalog/";
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static int count;
    static string Result => Dir + "movement.txt";
    static MovementChecks() => EditorApplication.update += Tick;

    [MenuItem("Tools/Aetheia/Run isolated movement checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode ||
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!="Assets/_Recovery/0.unity")
            throw new InvalidOperationException("Open Assets/_Recovery/0.unity in Edit Mode first.");
        Directory.CreateDirectory(Dir);
        SessionState.SetBool(Key,true);
        EditorApplication.EnterPlaymode();
    }
    static void Tick()
    {
        if (!SessionState.GetBool(Key,false) || !EditorApplication.isPlaying || Time.frameCount < 10 || !GameServerConnection.Instance) return;
        SessionState.EraseBool(Key);
        GameServerConnection.Instance.StartCoroutine(Execute());
    }
    static IEnumerator Execute()
    {
        yield return null;
        count = 0;
        File.WriteAllText(Result,"Unity simulated gameplay frames\n");
        try { Replay(); File.AppendAllText(Result,"PASS\n"); }
        catch(Exception e) { File.AppendAllText(Result,e.ToString()); }
        EditorApplication.ExitPlaymode();
    }
    static void Check(bool ok,string label)
    {
        if(!ok) throw new Exception("FAIL "+label);
        File.AppendAllText(Result,++count+" "+label+"\n");
    }
    static ClientPacket P(ushort type,string data) => new ClientPacket(type,Encoding.ASCII.GetBytes(data));
    static void Replay()
    {
        var c = GameServerConnection.Instance;
        var player = LocalPlayer.Instance;
        var movement = player.GetComponent<PlayerMovement>();
        var health = player.GetComponent<PlayerHealth>();
        var network = player.GetComponent<PlayerMovementNetwork>();
        var io = new MemoryStream();
        var ch = new GameplayChannel(io,io);
        var dispatch = typeof(GameServerConnection).GetMethod("DispatchGameplay",Private);
        void Send(ushort id,string data)
        {
            var p = P(id,data);
            GameplayChannel.ValidateGameplay(p,true);
            dispatch.Invoke(c,new object[]{p});
        }
        void Reject(string data,string label)
        {
            try { Send(115,data); }
            catch(TargetInvocationException e) when(e.InnerException is InvalidDataException) { Check(true,label); return; }
            throw new Exception(label);
        }
        bool At(float x,float yaw) => Vector3.Distance(player.transform.position,new Vector3(x,500,4)) < .001f &&
            Mathf.Abs(Mathf.DeltaAngle(player.transform.eulerAngles.y,yaw)) < .01f;
        void Login(GameplayChannel channel,int id,ulong revision)
        {
            c.InstallSecure(channel,new List<ClientPacket>{P(7,$"{id}|Drama||0|500|4|0"),P(115,$"1|0|{id}|{revision}|0|500|4|0")},
                new CharacterSummary{Name="Drama",Race="Human",Gender="Male"});
        }
        var empty=new OwnerPoseState();
        try { empty.Accept(PlayerPose.Decode(P(115,"1|3|42|1|2|500|4|90").Data)); throw new Exception("accepted before baseline"); }
        catch(InvalidDataException) { Check(!empty.CanPublish,"reject before baseline"); }
        Check(!c.IsConnected,"isolated scene");
        Login(ch,42,5);
        var state=(OwnerPoseState)typeof(GameServerConnection).GetField("ownerPose",Private).GetValue(c);
        Check(At(0,0)&&state.Revision==5&&state.CanPublish,"baseline");
        Send(115,"1|3|42|6|2|500|4|90");
        Check(At(2,90)&&state.Revision==6&&c.IsConnected,"stationary standalone correction");
        movement.MoveTo(new Vector3(150,500,4));
        Send(115,"1|3|42|7|3|500|4|125");
        Check(!movement.IsMoving&&At(3,125)&&(Vector3)typeof(PlayerMovement).GetField("_destination",Private).GetValue(movement)==player.transform.position,"moving correction clears destination");
        for(int i=8;i<=27;i++) Send(115,$"1|3|42|{i}|{i}|500|4|180");
        Check(state.Revision==27&&At(27,180)&&c.IsConnected,"20 consecutive forced steps");
        Send(115,"1|3|42|26|99|500|4|0");
        Check(At(27,180)&&state.Revision==27,"stale");
        Send(115,"1|3|42|27|99|500|4|0");
        Check(At(27,180),"duplicate");
        Reject("1|3|43|28|99|500|4|0","wrong owner");
        Reject("1|3|42|28|NaN|500|4|0","invalid coordinate");
        Reject("1|0|42|28|99|500|4|0","second baseline");
        Reject("1|1|42|28|99|500|4|0","unpaired teleport");
        Reject("1|2|42|28|99|500|4|0","unpaired respawn");
        var gate=(System.Threading.SemaphoreSlim)typeof(GameplayChannel).GetField("writer",Private).GetValue(ch);
        gate.Wait();
        Check(!c.SendPlayerMove(player.transform.position,180),"busy writer discards sample");
        Send(115,"1|3|42|28|28|500|4|0");
        gate.Release();
        player.transform.rotation=Quaternion.Euler(0,90,0);
        typeof(PlayerMovementNetwork).GetField("_sendTimer",Private).SetValue(network,1f);
        typeof(PlayerMovementNetwork).GetMethod("Update",Private).Invoke(network,null);
        var bytes=io.ToArray();
        Check(bytes.Length>4 && BitConverter.ToUInt16(bytes,0)==bytes.Length-2 && BitConverter.ToUInt16(bytes,2)==114 &&
            Encoding.ASCII.GetString(bytes,4,bytes.Length-4)=="1|28|28|500|4|90","stationary yaw only, latest 114 revision");
        Send(51,"30|500|4|90");
        Check(!state.CanPublish&&!c.SendPlayerMove(Vector3.zero,0),"51 gates movement");
        Reject("1|2|42|29|30|500|4|90","respawn incompatible with 51");
        Send(115,"1|1|42|29|30|500|4|90");
        Check(state.CanPublish&&At(30,90),"paired teleport");
        Send(51,"31|500|4|45");
        Send(115,"1|3|42|30|31|500|4|45");
        Check(state.CanPublish&&At(31,45),"paired rejected walk");
        health.SetServerHealth(0,100);
        Check(health.IsDead&&!movement.enabled,"death");
        Send(19,"32|500|4|100|100");
        Reject("1|3|42|31|99|500|4|0","correction during respawn");
        Check(!state.CanPublish&&state.Revision==30,"invalid pair preserves gate");
        Send(115,"1|2|42|31|32|500|4|135");
        Check(state.CanPublish&&At(32,135)&&!health.IsDead&&movement.enabled,"respawn");
        var camera=UnityEngine.Object.FindObjectsByType<CameraController>(FindObjectsSortMode.None).First(cam=>{
            var t=(Transform)typeof(CameraController).GetField("_target",Private).GetValue(cam);
            return cam.name=="CameraRoot" && t && t.IsChildOf(player.transform);
        });
        var target=(Transform)typeof(CameraController).GetField("_target",Private).GetValue(camera);
        float before=Vector3.Distance(camera.transform.position,target.position);
        typeof(CameraController).GetMethod("FollowTarget",Private).Invoke(camera,null);
        Check(Vector3.Distance(camera.transform.position,target.position)<before,"camera follows corrected player");
        var remote=new GameObject("Remote replay").AddComponent<RemotePlayer>();
        remote.Initialize(43,"Luna","");
        remote.SetTargetPosition(Vector3.zero,0);
        var previous=typeof(RemotePlayer).GetField("_previous",Private);
        var sample=previous.GetValue(remote);
        sample.GetType().GetField("Time").SetValue(sample,Time.unscaledTimeAsDouble-.25);
        previous.SetValue(remote,sample);
        remote.SetTargetPosition(Vector3.right*10,90);
        typeof(RemotePlayer).GetMethod("Update",Private).Invoke(remote,null);
        Check(Mathf.Abs(remote.transform.position.x-4)<.01f,"remote interpolation at 40%");
        remote.Relocate(PlayerPose.Decode(P(115,"1|1|43|32|60|500|4|180").Data));
        Check(remote.transform.position.x==60&&At(32,135),"remote snap independent");
        UnityEngine.Object.Destroy(remote.gameObject);
        c.enabled=false;
        Check(!ch.Open&&!c.IsConnected&&!c.SendPlayerMove(Vector3.zero,0),"disconnect cleanup");
        c.enabled=true;
        var next=new MemoryStream();
        Login(new GameplayChannel(next,next),77,1);
        Send(115,"1|3|77|2|20|500|4|10");
        Reject("1|3|42|32|99|500|4|0","previous session");
        Check(At(20,10)&&c.SendPlayerMove(player.transform.position,10)&&Encoding.ASCII.GetString(next.ToArray(),4,(int)next.Length-4).StartsWith("1|2|"),"reconnect with lower fresh revision");
    }
}
#endif





