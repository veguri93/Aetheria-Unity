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
static class EffectsChecks
{
    const string D="Builds/Catalog/", Key="EffectsChecks", Log=D+"effects.txt";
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
    static EffectsChecks()=>EditorApplication.update+=Tick;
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
        var dispatch=typeof(GameServerConnection).GetMethod("DispatchGameplay",Flags);
        void Send(ushort id,string text)=>dispatch.Invoke(c,new object[]{P(id,text)});
        void Event(string text)=>Send(131,"1|"+text);
        Duplex io=null;
        GameplayChannel Login(int id,string name,bool negotiate)
        {
            io=new Duplex(P(7,$"{id}|{name}||0|500|4|0"),new ClientPacket(111,new byte[]{1,0}),P(115,$"1|0|{id}|1|0|500|4|0"));
            var channel=new GameplayChannel(io,io);
            var list=channel.EnterAsync(channel.Reader.ReadPacketAsync(),default,false,negotiate).GetAwaiter().GetResult();
            c.InstallSecure(channel,list,new CharacterSummary{Name=name,Race="Human",Gender="Male"});
            return channel;
        }
        var first=Login(41,"Drama",true);
        LoginManager.Instance.OnLoginSuccessful();
        Check(BitConverter.ToString(io.sent.ToArray())=="03-00-7E-00-01-03-00-82-00-01-03-00-6E-00-01-03-00-72-00-31","126 and 130 centralized, summons off");
        Send(4,"72|Luna||1|500|4");
        Send(13,"901|20000|5|2|6|90|Goblin||Monster|20000");
        Send(32,"901|100|100");
        Send(31,"100|100|40|40");
        var player=LocalPlayer.Instance;
        var health=player.GetComponent<PlayerHealth>();
        var stats=Find<PlayerStatsUI>();
        var bar=Find<BuffBarUI>();
        var dialog=RespawnWindow.Instance;
        var log=Field<RectTransform>(ChatManager.Instance,"_combatContent");
        string Last()=>log.GetChild(log.childCount-1).GetComponent<TMP_Text>().text;
        BuffSlotUI[] Slots()=>bar.GetComponentsInChildren<BuffSlotUI>(true).Where(x=>x.gameObject.activeSelf).ToArray();
        BuffSlotUI Slot(int i)=>Slots().Single(x=>x.Index==i);
        void Add(int i,string kind,int duration=60000,int stacks=1,int source=72)=>Event($"add|99001|{i}|{kind}|{duration}|{stacks}|{source}");
        void End(int i)=>Event($"end|99001|{i}");
        var positive=Field<Transform>(bar,"_buffContainer");
        var negative=Field<Transform>(bar,"_negativeContainer");
        foreach(var kind in new[]{"Buff","RestoreOverTime","Absorb","Immunity","Resistance","DamageOverTime","Debuff","Stun","Sleep","Root","Silence","Fear","Slow","Disarm","Taunt"})
        {
            Add(0,kind);
            var expected=new[]{"Buff","RestoreOverTime","Absorb","Immunity","Resistance"}.Contains(kind);
            Check(Slots().Length==1&&Slot(0).Kind==kind&&Slot(0).transform.parent==(expected?positive:negative),kind+" placement");
            End(0);
        }
        Check(player.GetComponent<PlayerMovement>().enabled&&health.CurrentHp==100&&stats.CurrentCp==40,"no local control or resource prediction");
        Add(0,"DamageOverTime",30000,2);
        Send(54,"99001|30000");
        Add(2,"Slow",5000);
        Send(54,"99001|30000");
        Check(Slots().Length==2&&Slot(0).Stacks==2&&Slot(2).RemainingSeconds<=5,"independent indexed effects and no aggregate duplicate");
        var a=Slot(0);
        Check(Field<Image>(a,"_icon").sprite==RegistryDisplay.Neutral&&a.SourceId==72&&AdvancedEffects.PlayerLabel(72)=="Luna","neutral fallback and source identity");
        Check(Field<TMP_Text>(a,"timer").text.Contains("x2")&&Field<TMP_Text>(a,"header").text=="DoT","stack and timer captions");
        a.OnPointerEnter(null);
        Check(Field<TMP_Text>(ItemTooltipUI.Instance,"descriptionText").text.Contains("Luna"),"source tooltip");
        a.OnPointerExit(null);
        Add(0,"DamageOverTime",45000,3,41);
        Check(a==Slot(0)&&a.Stacks==3&&a.SourceId==41&&a.RemainingSeconds>40,"refresh in place uses server stacks and new source");
        Add(0,"Root",8000);
        Check(a==Slot(0)&&a.Kind=="Root"&&a.Stacks==1&&a.RemainingSeconds<=8,"same key replacement");
        Send(55,"99001");Check(Slots().Length==2,"legacy remove cannot delete indexed siblings");
        End(2);End(2);Check(Slots().Length==1&&Slot(0)==a,"independent idempotent removal");
        End(0);Send(55,"99001");Check(!Slots().Any(),"final end and aggregate end");
        Send(52,"99001|5000");Check(Slots().Length==1&&Slot(-1).Kind==null,"standalone legacy icon");
        Add(1,"Buff");Send(52,"99001|50000");Send(53,"99001");
        Check(Slots().Length==1&&Slot(1).Kind=="Buff","indexed event supersedes early aggregate");
        Add(7,"Absorb");End(7);End(1);
        Check(!Slots().Any(),"simultaneous ends");
        using (var fixture=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes("Tests/PermanentMetadata.json")))
        {
            var entries=Field<System.Collections.Generic.List<SkillClientData>>(Field<SkillDatabase>(bar,"_skillDatabase"),"skills");
            var art=Find<InventoryUI>().ItemVisuals.DisplayItem(1001).Icon;
            var known=SkillClientData.FromMetadata(fixture.RootElement.GetProperty("skills")[0],art);
            entries.Add(known);
            try
            {
                Event("add|10204|0|Buff|5000|1|41");
                Check(art!=RegistryDisplay.Neutral && Field<Image>(Slot(0),"_icon").sprite==art,"registered icon");
                Event("end|10204|0");
            }
            finally { entries.Remove(known); }
        }
        Add(0,"Fear",100);
        yield return new WaitForSecondsRealtime(.16f);
        Check(Slot(0).RemainingSeconds==0&&Slots().Length==1,"timer reaches zero without inventing removal");
        End(0);
        var n=log.childCount;
        Event("resist|99001|2|901");Check(Last().Contains("resisted")&&Last().Contains("#901"),"resistance");
        Event("interrupt|96001");Check(Last().Contains("interrupted")&&!Last().Contains("96001"),"interruption");
        Event("strip|99009|41|0");Check(Last().Contains("removed 0"),"strip zero");
        Event("strip|99009|41|2");Check(Last().Contains("removed 2")&&log.childCount==n+4,"shared dispel and cleanse feedback");
        Event("add|99001|8|Slow|500|1|41");Event("add|99001|0|Slow|500|0|41");Event("add|99001|0|Unknown|500|1|41");
        Event("add|99001|0|Slow|500|1|0");Event("strip|4|2|-1");Event("interrupt|7|x");
        Check(!Slots().Any()&&log.childCount==n+4,"malformed frames ignored");
        Event("aggro|901|41");
        Check(MonsterManager.Instance.TryGetMonster(901,out var mob)&&mob.HasLocalAggro,"aggression acquisition");
        Event("aggro|901|0");Check(!mob.HasLocalAggro,"aggression release");
        Send(127,"1|P|41|M|901|0|1|0|0|8|0");
        Check(Last().Contains("8 HP")&&mob.CurrentHp==100&&!mob.HasLocalAggro,"127 remains presentation only");
        string Token()=>Guid.NewGuid().ToString("N");
        void Offer(string key,int ms=15000,int source=72)=>Event($"offer|{key}|{source}|10500|{ms}");
        Button Accept()=>Field<Button>(dialog,"accept");
        Button Decline()=>Field<Button>(dialog,"decline");
        void Reset(){io.sent.SetLength(0);io.sent.Position=0;}
        bool Exact(int id,string body)
        {
            byte[] b=io.sent.ToArray();
            return b.Length==body.Length+4&&b[0]==body.Length+2&&b[1]==0&&b[2]==id&&b[3]==0&&Encoding.ASCII.GetString(b,4,b.Length-4)==body;
        }
        Reset();Offer(Token());Check(!Accept(),"alive character ignores offer");
        Send(31,"0|100|0|40");Send(18,"Village");
        Check(dialog.gameObject.activeSelf&&health.IsDead,"village prompt");
        Offer("invalid");Offer(Token(),0);Offer(Token(),5000,41);
        Check(!Accept(),"invalid token duration and self offer rejected");
        string old=Token(), next=Token();
        Offer(old);
        var stale=Accept();
        Check(stale&&Decline()&&dialog.GetComponentsInChildren<TMP_Text>().Any(t=>t.text.Contains("Luna")),"resolvable source and choices");
        Check(Field<TMP_Text>(dialog,"countdown").text.Contains("remaining"),"offer countdown");
        Offer(next,15000,999);
        stale.onClick.Invoke();Offer(old);
        Check(!stale.interactable&&io.sent.Length==0&&Field<string>(dialog,"token")==next,"old callback and replay cannot replace new offer");
        Check(dialog.GetComponentsInChildren<TMP_Text>().Any(t=>t.text.Contains("#999")),"missing source fallback");
        var no=Decline();no.onClick.Invoke();no.onClick.Invoke();Offer(next);
        Check(Exact(132,"1|"+next+"|0")&&!Accept()&&health.IsDead&&dialog.gameObject.activeSelf,"decline once, village stays available");
        Reset();
        Offer(Token(),100);
        var late=Accept();
        yield return new WaitForSecondsRealtime(.18f);
        late.onClick.Invoke();
        var sent = io.sent.ToArray();
        bool replied=false;
        for(int offset=0; offset<sent.Length; offset+=2+BitConverter.ToUInt16(sent,offset))
        {
            int type=BitConverter.ToUInt16(sent,offset+2);
            File.AppendAllText(Log,"During timeout packet "+type+"\n");
            if(type==132)replied=true;
        }
        File.AppendAllText(Log,"After expiry button active "+(Accept()!=null)+"\n");
        Check(!Accept()&&!replied,"expired offer cannot send");
        Reset();
        var yesToken=Token().ToUpperInvariant();Offer(yesToken);
        var yes=Accept();var pos=player.transform.position;
        yes.onClick.Invoke();yes.onClick.Invoke();
        Check(Exact(132,"1|"+yesToken+"|1")&&!Accept(),"accept preserves token case exact framing once");
        Check(health.IsDead&&health.CurrentHp==0&&stats.CurrentCp==0&&player.transform.position==pos&&dialog.gameObject.activeSelf,"silent server rejection leaves dead state and village");
        Offer(Token());Check(Accept(),"new offer after unconfirmed reply");
        Accept().onClick.Invoke();
        Send(19,"11|500|3|27|100");
        Check(!dialog.gameObject.activeSelf&&!Accept()&&!health.IsDead&&health.CurrentHp==27&&stats.CurrentHp==27,"partial authoritative respawn HP");
        Check(!c.SendPlayerMove(Vector3.zero,0),"pose gate after 19");
        Send(115,"1|2|41|2|11|500|3|135");
        Send(31,"27|100|11|40");Send(34,"13|80");
        Check(stats.CurrentCp==11&&stats.CurrentMp==13&&Vector3.Distance(player.transform.position,new Vector3(11,500,3))<.01f&&Mathf.Abs(Mathf.DeltaAngle(player.transform.eulerAngles.y,135))<.1f,"paired pose and resource packets");
        Check(c.SendPlayerMove(player.transform.position,135),"movement resumes on revision 2");
        Send(31,"0|100|0|40");Send(18,"Village");Offer(Token());var other=Accept();
        Reset();dialog.RespawnVillage();other.onClick.Invoke();
        Check(Exact(17,"Village")&&!Accept()&&health.IsDead,"village wins and waits for server");
        Send(19,"20|500|3|100|100");Send(115,"1|2|41|3|20|500|3|0");
        Check(!health.IsDead&&health.CurrentHp==100&&!dialog.gameObject.activeSelf,"village completion");
        Add(1,"Stun");Send(31,"0|100|0|40");Send(18,"Village");Offer(Token());var delayed=Accept();
        c.enabled=false;
        Check(!first.Open&&!Slots().Any()&&!Accept()&&!dialog.gameObject.activeSelf,"disconnect clears registry and pending offer");
        c.enabled=true;var second=Login(94,"Mira",false);
        Reset();delayed.onClick.Invoke();
        Check(io.sent.Length==0&&!Accept()&&!Slots().Any(),"different character cannot reply through stale callback");
        bool rejected=false;
        try{Offer(Token());}catch(TargetInvocationException ex)when(ex.InnerException is InvalidDataException){rejected=true;}
        Check(rejected&&!second.MonsterSync,"unnegotiated 131 rejected");
        Send(54,"99001|10000");Check(Slots().Length==1&&Slot(-1).Kind==null,"legacy-only negative effect survives reconnect");
        Send(55,"99001");Check(!Slots().Any(),"legacy-only removal");
        yield return null;
    }
}
#endif

