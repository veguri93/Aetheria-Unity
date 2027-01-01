#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using Object=UnityEngine.Object;

[InitializeOnLoad]
static class CombatChecks
{
    const string D="Builds/Catalog/", Key="CombatChecks", Log=D+"combat.txt";
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static int count;
    static T Field<T>(object x,string name)=>(T)x.GetType().GetField(name,Flags).GetValue(x);
    static T Find<T>() where T:Component => Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);
    static ClientPacket P(ushort id,string text)=>new ClientPacket(id,Encoding.UTF8.GetBytes(text));
    static void Feed(ushort id,string text)=>ClientPacketHandler.Handle(P(id,text));
    static void Check(bool ok,string label)
    {
        if(!ok)throw new Exception("FAIL "+label);
        File.AppendAllText(Log,++count+" "+label+"\n");
    }
    static CombatChecks()=>EditorApplication.update+=Tick;
    static void Tick()
    {
        if(!SessionState.GetBool(Key,false)||!EditorApplication.isPlaying||Time.frameCount<12||!GameServerConnection.Instance)return;
        SessionState.EraseBool(Key);
        GameServerConnection.Instance.StartCoroutine(Run());
    }
    static IEnumerator Run()
    {
        File.WriteAllText(Log,"Recovery scene with isolated packets\n");
        var tests=Tests();
        while(true)
        {
            try{if(!tests.MoveNext()){File.AppendAllText(Log,"PASS\n");break;}}
            catch(Exception e){File.AppendAllText(Log,e.ToString());break;}
            yield return tests.Current;
        }
        EditorApplication.ExitPlaymode();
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
    static IEnumerator Tests()
    {
        var c=GameServerConnection.Instance;
        Check(!c.IsConnected,"isolated recovery scene");
        var chat=ChatManager.Instance;
        var log=Field<RectTransform>(chat,"_combatContent");
        var rows=Field<System.Collections.Generic.Queue<TMP_Text>>(chat,"impacts");
        int Count()=>log.childCount;
        string Last()=>rows.Last().text;
        var dispatch=typeof(GameServerConnection).GetMethod("DispatchGameplay",Flags);
        void Send(ushort id,string text)=>dispatch.Invoke(c,new object[]{P(id,text)});
        void Event(string text)=>Send(127,"1|"+text);
        GameplayChannel Login(int id,string name,bool negotiate)
        {
            var io=new Duplex(P(7,$"{id}|{name}||0|500|4|0"),new ClientPacket(111,new byte[]{1,0}),P(115,$"1|0|{id}|1|0|500|4|0"));
            var channel=new GameplayChannel(io,io);
            var list=channel.EnterAsync(channel.Reader.ReadPacketAsync(),default,false,negotiate).GetAwaiter().GetResult();
            c.InstallSecure(channel,list,new CharacterSummary{Name=name,Race="Human",Gender="Male"});
            return channel;
        }
        var first=Login(41,"Drama",true);
        LoginManager.Instance.OnLoginSuccessful();
        Send(4,"72|Luna||1|500|4");
        Send(4,"901|Vega||2|500|4");
        Send(13,"901|20000|5|2|6|90|Goblin||Monster|20000");
        Send(32,"901|100|100");
        Send(31,"100|100|40|40");
        var health=LocalPlayer.Instance.GetComponent<PlayerHealth>();
        var stats=Find<PlayerStatsUI>();
        Check(MonsterManager.Instance.TryGetMonster(901,out var mob)&&mob.Animator&&first.MonsterSync,"negotiated and actors spawned");
        bool Attack()=>mob.Animator.GetBool("Attack");
        var before=Count();
        Send(88,"ACCEPTED|901|1000|1");
        Check(Count()==before&&mob.CurrentHp==100,"88 alone has no damage");
        Event("P|41|M|901|0|1|0|0|10|0");
        Check(Count()==before+1&&Last().Contains("You -> Goblin")&&Last().Contains("Hit")&&Last().Contains("10 HP"),"basic hit and runtime monster identity");
        Check(mob.CurrentHp==100&&!mob.HasLocalAggro&&!Attack(),"127 never mutates health or aggression");
        Send(12,"901|20000|10|90|100");
        Check(mob.CurrentHp==90&&Count()==before+1,"12 updates HP without echo");
        Event("P|41|M|901|0|0|0|0|0|0");
        Send(88,"ACCEPTED|901|1000|2");Send(25,"56");
        Check(Count()==before+2&&Last().EndsWith("Miss")&&mob.CurrentHp==90,"one basic miss despite 88 and 25");
        before=Count();
        Event("P|41|P|901|96001|1|1|1|5|15");
        Check(Last().Contains("Vega")&&Last().Contains("Critical hit")&&Last().Contains("Shield block")&&Last().Contains("5 HP / 15 CP"),"PvP crit plus block and same numeric ID as monster");
        Send(25,"3|20|Vega");
        Check(Count()==before+1,"outgoing PvP system echo suppressed");
        Event("P|72|P|41|96001|1|0|1|0|10");
        Send(25,"19|Luna|10");
        Check(Count()==before+2&&Last().Contains("Luna -> You")&&Last().Contains("0 HP / 10 CP"),"incoming CP-only hit once");
        Check(stats.CurrentCp==40&&health.CurrentHp==100,"no local CP deduction");
        Send(31,"100|100|30|40");
        Check(stats.CurrentCp==30&&Count()==before+2,"31 authoritative CP");
        Event("P|72|P|901|96001|0|0|0|0|0");
        Check(Last().Contains("Luna -> Vega")&&Last().Contains("Miss"),"remote PvP miss");
        Event("P|72|M|901|0|1|0|0|4|0");Send(32,"901|86|100");
        Check(Last().Contains("Luna -> Goblin")&&!Attack()&&!mob.HasLocalAggro&&mob.CurrentHp==86,"remote player strike without false aggression");
        Check(PlayerManager.Instance.TryGetPlayer(72,out var luna),"remote session lookup");
        var animator=Field<Animator>(luna,"_animator");
        File.AppendAllText(Log,"Remote attack state available "+(animator&&animator.HasState(0,Animator.StringToHash("Base Layer.Attacking")))+"\n");
        Event("M|901|P|72|0|0|0|0|0|0");
        Check(Attack()&&!mob.HasLocalAggro&&Last().Contains("Goblin -> Luna")&&Last().Contains("Miss"),"remote monster miss and swing");
        mob.Animator.ResetTrigger("Attack");
        before=Count();
        Event("M|901|P|41|0|1|0|1|7|0");
        Check(Attack()&&Last().Contains("Shield block")&&health.CurrentHp==100,"monster block presentation");
        mob.Animator.ResetTrigger("Attack");
        Send(16,"901|20000|7|93|100");
        Check(!Attack()&&health.CurrentHp==93&&Count()==before+1,"16 applies health once without double swing");
        Event("M|901|P|41|0|1|0|0|0|0");
        Check(Last().Contains("Hit")&&Last().EndsWith("0 HP"),"zero loss remains a hit without attribution");
        before=Count();
        for(int i=0;i<3;i++)Event("P|41|M|901|0|1|0|0|4|0");
        Check(Count()==before+3,"identical repeated attacks");
        for(int i=0;i<3;i++){Send(12,$"901|20000|2|{84-i*2}|100");Event("P|72|M|901|10205|1|0|0|2|0");}
        Check(Count()==before+6&&Last().Contains("Unknown skill")&&!Last().Contains("10205")&&mob.CurrentHp==80,"periodic 12 before 127 with repeated amounts");
        for(int i=0;i<3;i++){Event("P|41|P|72|96001|1|0|0|4|0");Send(25,"3|4|Luna");}
        Check(Count()==before+9,"multi-hit PvP preserves all events");
        Send(25,"61|Other system text");
        Check(Count()==before+10,"unrelated system message preserved");
        before=Count();
        foreach(string bad in new[]{"P|0|M|901|0|1|0|0|1|0","M|901|M|901|0|1|0|0|2|0","M|901|P|72|1|1|0|0|4|0","P|41|P|72|2|2|0|0|0|0","P|41|P|72|2|1|0|0|-2|0","P|41|P|72|2|1|0|0|2147483648|0","P|41|M|901|0|0|0|0|1|0","U|41|M|901|0|1|0|0|3|0","P|41|M|901|0|1|0|0|1|0|extra"}) Event(bad);
        Check(Count()==before,"malformed or unsupported feedback ignored");
        Send(5,"901");
        Event("P|41|P|901|96001|1|0|0|8|0");Event("P|901|P|41|96001|1|0|0|8|0");
        Check(Count()==before,"departed player never aliases same-ID monster");
        Send(12,"901|20000|80|0|100");Event("P|72|M|901|10205|1|0|0|80|0");
        Check(mob.IsDead&&Count()==before+1&&Last().Contains("80 HP")&&!Attack(),"lethal skill delivered after death snapshot");
        Event("M|901|P|41|0|1|0|0|3|0");
        Check(!Attack()&&Count()==before+1,"dead monster cannot swing");
        Send(15,"901");Event("P|72|M|901|10205|1|0|0|3|0");
        Check(Count()==before+1,"despawn suppresses late impact");
        Send(14,"901|20000|1|2|3|10|Goblin||Monster|20000");Send(32,"901|100|100");
        Event("P|41|M|901|0|1|0|0|3|0");
        Check(!mob.IsDead&&Count()==before+2&&mob.CurrentHp==100,"respawn restores presentation");
        Event("M|901|P|41|0|1|0|0|93|0");
        Check(!health.IsDead,"feedback cannot kill player");
        Send(16,"901|20000|93|0|100");
        Check(health.IsDead&&Count()==before+3,"authoritative lethal 16");
        Send(19,"32|500|4|100|100");Send(115,"1|2|41|2|32|500|4|135");
        Check(!health.IsDead&&health.CurrentHp==100,"paired player respawn");
        for(int i=0;i<135;i++)Event("P|41|M|901|0|1|0|0|1|0");
        Check(rows.Count==128&&rows.Last().transform.GetSiblingIndex()==log.childCount-1,"bounded impact row reuse");
        c.enabled=false;
        Check(!first.Open&&rows.Count==0,"disconnect clears dedicated rows");
        before=Count();Event("P|41|M|901|0|1|0|0|2|0");
        Check(Count()==before,"detached connection ignores late event");
        c.enabled=true;
        var second=Login(88,"Mira",false);
        before=Count();
        Send(12,"901|20000|5|95|100");
        Check(Count()==before+1&&mob.CurrentHp==95,"unnegotiated 12 chat and HP");
        Send(16,"901|20000|4|96|100");
        Check(Count()==before+2&&health.CurrentHp==96&&Attack(),"unnegotiated 16 chat HP and swing");
        Send(25,"56");Send(25,"3|7|Luna");Send(25,"19|Luna|7");
        Check(Count()==before+5,"legacy system messages preserved");
        bool rejected=false;
        try{Event("P|41|M|901|0|1|0|0|2|0");}catch(TargetInvocationException ex)when(ex.InnerException is InvalidDataException){rejected=true;}
        Check(rejected&&rows.Count==0&&!second.MonsterSync,"fresh negotiation rejects stale extension");
        yield return null;
    }
}
#endif

