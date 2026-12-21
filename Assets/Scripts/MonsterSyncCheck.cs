#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
static class MonsterSyncCheck
{
    const string D="Builds/Catalog/";
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static int count;
    static GameServerConnection conn;
    static GameplayChannel ch;
    static Monster mob;
    static ClientPacket P(ushort type,string value)=>new ClientPacket(type,Encoding.UTF8.GetBytes(value));
    static MonsterSyncCheck(){EditorApplication.update+=Poll;}
    static void Poll(){
        if(EditorApplication.isCompiling||EditorApplication.isUpdating)return;
        if(!EditorApplication.isPlayingOrWillChangePlaymode && File.Exists(D+"run")){
            File.Delete(D+"run");
            if(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!="Assets/_Recovery/0.unity")return;
            SessionState.SetBool("MonsterSync",true);
            EditorApplication.EnterPlaymode();return;
        }
        if(!EditorApplication.isPlaying||!SessionState.GetBool("MonsterSync",false)||Time.frameCount<10||!GameServerConnection.Instance)return;
        SessionState.SetBool("MonsterSync",false);
        conn=GameServerConnection.Instance;
        count=0;
        File.WriteAllText(D+"monster.txt","Unity Play Mode, simulated frames\n");
        conn.StartCoroutine(Execute());
    }
    static IEnumerator Execute(){
        var iter=Run();
        while(true){
            try{if(!iter.MoveNext()){File.AppendAllText(D+"monster.txt","PASS\n");break;}}
            catch(Exception e){File.AppendAllText(D+"monster.txt",e.ToString());break;}
            yield return iter.Current;
        }
        EditorApplication.ExitPlaymode();
    }
    static void Check(bool ok,string label){
        if(!ok)throw new Exception("Failed "+label);
        File.AppendAllText(D+"monster.txt",++count+" "+label+"\n");
    }
    sealed class Duplex:MemoryStream{
        internal MemoryStream sent=new MemoryStream();
        internal Duplex(params ClientPacket[] packets){
            using(var w=new BinaryWriter(this,Encoding.UTF8,true))
                foreach(var p in packets){w.Write((ushort)(p.Data.Length+2));w.Write(p.Type);w.Write(p.Data);}
            Position=0;
        }
        public override Task WriteAsync(byte[] b,int i,int n,CancellationToken ct)=>sent.WriteAsync(b,i,n,ct);
        public override Task<int> ReadAsync(byte[] b,int i,int n,CancellationToken ct)=>base.ReadAsync(b,i,Math.Min(1,n),ct);
    }
    static void Dispatch(ClientPacket packet){
        GameplayChannel.ValidateGameplay(packet,true,true,ch.MonsterSync);
        typeof(GameServerConnection).GetMethod("DispatchGameplay",Flags).Invoke(conn,new object[]{packet});
    }
    static void Send(ushort id,string data)=>Dispatch(P(id,data));
    static bool Attack=>mob.Animator.GetBool("Attack");
    static bool RunFlag=>mob.Animator.GetBool("Run");
    static IEnumerator Run(){
        var channel=typeof(GameServerConnection).GetField("channel",Flags);
        Check(channel.GetValue(conn)==null&&!conn.IsConnected&&LocalPlayer.Instance&&MonsterManager.Instance,"isolated gameplay scene");
        LocalPlayer.Instance.SetPlayerId(72);
        var io=new Duplex(P(123,"1|3000|0"),P(124,"1|1|0|0"),P(13,"901|20000|5|2|6|90|Goblin||Monster|20000"),P(32,"901|100|100"),
            P(127,"1|P|41|M|901|0|1|0|0|20|0"),P(32,"901|80|100"),new ClientPacket(111,new byte[]{1,0}),P(115,"1|0|72|1|0|0|0|0"));
        ch=new GameplayChannel(io,io);
        var list=ch.EnterAsync(ch.Reader.ReadPacketAsync(),default,true,true).GetAwaiter().GetResult();
        Check(BitConverter.ToString(io.sent.ToArray())=="03-00-7E-00-01-03-00-82-00-01-03-00-7A-00-01-03-00-6E-00-01-03-00-72-00-31","126/130/122/110 then 114 after acceptance");
        Check(ch.MonsterSync&&ch.Potions.Ready&&list.Select(p=>p.Type).SequenceEqual(new ushort[]{13,32,127,32,115}),"fragmented entry, buffered combat, potion and baseline");
        foreach(ushort id in new ushort[]{127,131,126,130,132}){
            bool rejected=false;
            try{GameplayChannel.ValidateGameplay(P(id,""),true,true);}catch(InvalidDataException){rejected=true;}
            Check(rejected,"reject unnegotiated "+id);
        }
        channel.SetValue(conn,ch);
        foreach(var packet in list.Take(4))Dispatch(packet);
        Check(MonsterManager.Instance.TryGetMonster(901,out mob)&&mob.TemplateId==20000&&mob.Animator,"registered Goblin spawn");
        var ai=mob.GetComponent<MonsterAI>();
        bool NoAggro()=>!mob.HasLocalAggro&&typeof(MonsterAI).GetField("_aggroTarget",Flags).GetValue(ai)==null;
        Check(mob.CurrentHp==80&&NoAggro()&&!Attack,"Drama 41 damaging Goblin does not aggro Luna 72");
        Send(12,"901|20000|5|75|100");Send(127,"1|P|41|M|901|500|1|0|0|5|0");Send(32,"901|70|100");
        Check(mob.CurrentHp==70&&NoAggro()&&!Attack,"damage, skill tick and health snapshot preserve observer neutrality");
        Send(131,"1|aggro|901|41");Send(131,"1|end|11|1");Send(131,"1|aggro|901|72|extra");
        Check(NoAggro()&&!Attack,"foreign, unrelated and invalid effect ignored");
        Send(131,"1|aggro|901|72");
        Check(mob.HasLocalAggro&&!Attack,"local acquisition does not start a swing");
        Send(131,"1|aggro|901|0");
        Check(NoAggro(),"release");
        Send(127,"1|M|901|P|41|0|0|0|0|0|0");
        Check(Attack&&NoAggro(),"observed monster miss triggers swing, no victim inference");
        mob.Animator.ResetTrigger("Attack");
        Send(127,"1|M|901|P|72|0|1|0|0|10|0");
        Check(Attack,"subsequent monster hit without animation callback");
        mob.Animator.ResetTrigger("Attack");
        Send(16,"901|20000|10|90|100");
        Check(!Attack&&UnityEngine.Object.FindAnyObjectByType<PlayerStatsUI>().CurrentHp==90,"victim HP from 16 without duplicate trigger");
        Send(127,"1|M|901|P|72|10|1|0|0|5|0");Send(127,"1|M|901|P|72|0|2|0|0|5|0");
        Check(!Attack,"non-basic and malformed strike ignored");
        Send(38,"901|12.5|2|6|135");Check(RunFlag,"movement starts run");
        yield return null;
        Check(mob.transform.position.x>5&&mob.transform.position.x<12.5f,"interpolation");
        yield return new WaitForSeconds(1f);
        Check(!RunFlag&&mob.transform.position.x==12.5f,"arrival stops run");
        Send(38,"901|12.5|2|6|270");yield return null;
        Check(!RunFlag&&Mathf.Abs(Mathf.DeltaAngle(mob.transform.eulerAngles.y,270))<.1f,"stationary yaw without run");
        Send(38,"901|30|2|6|30");Send(131,"1|aggro|901|72");Send(127,"1|M|901|P|72|0|1|0|0|1|0");Send(32,"901|0|100");
        Check(mob.IsDead&&mob.Animator.GetBool("Death")&&!RunFlag&&!Attack&&NoAggro(),"lethal hit clears motion and combat");
        var corpse=mob.transform.position;
        Send(38,"901|40|2|6|60");Send(131,"1|aggro|901|72");Send(127,"1|M|901|P|72|0|1|0|0|1|0");Send(32,"901|90|100");
        yield return null;
        Check(mob.CurrentHp==0&&!Attack&&NoAggro()&&mob.transform.position==corpse,"corpse ignores late packets");
        Send(15,"901");Send(38,"901|40|2|6|60");Send(131,"1|aggro|901|72");
        Check(!mob.gameObject.activeSelf&&NoAggro(),"despawn");
        Send(14,"901|20000|NaN|2|3|10");Check(!mob.gameObject.activeSelf,"reject invalid respawn");
        Send(14,"901|20000|1|2|3|10|Goblin||Monster|20000");Send(32,"901|100|100");
        yield return new WaitForSeconds(3.2f);
        Check(mob.isActiveAndEnabled&&!mob.IsDead&&!mob.Animator.GetBool("Death")&&mob.CurrentHp==100&&!RunFlag&&!Attack&&NoAggro()&&mob.transform.position==new Vector3(1,2,3),"respawn, no stale motion or patrol");
        PlayerDamagePacketHandler.Handle(P(16,"901|20000|10|80|100"));
        Check(Attack,"legacy victim fallback");
        Send(48,"901");Send(127,"1|M|901|P|72|0|1|0|0|1|0");
        Check(!mob.isActiveAndEnabled&&!MonsterManager.Instance.TryGetMonster(901,out _),"permanent removal");
        channel.SetValue(conn,null);ch.Dispose();
    }
}
#endif

