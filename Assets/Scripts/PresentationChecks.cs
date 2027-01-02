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
static class PresentationChecks
{
    const string D="Builds/Catalog/", Key="PresentationChecks", Log="Builds/Phase14/presentation.txt";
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
    static PresentationChecks()=>EditorApplication.update+=Tick;
    static void Tick()
    {
        if(!SessionState.GetBool(Key,false)||!EditorApplication.isPlaying||Time.frameCount<12||!GameServerConnection.Instance)return;
        SessionState.EraseBool(Key);
        GameServerConnection.Instance.StartCoroutine(Run());
    }
    static IEnumerator Run()
    {
        Directory.CreateDirectory("Builds/Phase14");File.WriteAllText(Log,"Recovery scene with isolated packets\n");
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
        int Count()=>rows.Count;
        string Last()=>rows.Last().text;
        var dispatch=typeof(GameServerConnection).GetMethod("DispatchGameplay",Flags);
        void Send(ushort id,string text)=>dispatch.Invoke(c,new object[]{P(id,text)});
        void Bad(Action action,string label)
        {
            try{action();}catch(InvalidDataException){Check(true,label);return;}
            throw new Exception("Unexpected acceptance "+label);
        }
        const string me="P,41,0,0", remote="P,72,0,0", mobKey="M,901,0,0", unknown="X,0,0,0";
        const string zero="0|0|0|0|0", hidden="-|-|-|-|-";
        string Page(long rev,int mask,string effects="",string actor=me,int index=0,int total=1)=>
            $"1|{rev}|{actor}|{mask}|{index}|{total}|{effects}";
        string Row(int index,string kind,int remaining=60000,int action=1,int cap=0,string policy="All")=>
            $"{remaining},{action},{remote},96002,96003,{index},{kind},2,{cap},{policy},0.6,1";
        var caps=new EntryCapabilities(false,true,presentation:true);
        Check(caps.EntryFrames().Select(x=>x[2]).SequenceEqual(new byte[]{126,130,146,110}),"opt-in order without units");
        Check(caps.EntryFrames()[2].SequenceEqual(new byte[]{3,0,146,0,1}),"binary 146");
        var budget=new SelectionBudget(new EntryCapabilities(true,true,true,true,true,true));
        budget.Spend(106);
        for(int i=0;i<11;i++){budget.Spend(112);budget.Spend(106);}
        Check(budget.CanSelect && !budget.CanCreate,"combined budget reserves selection and 110");
        foreach(ushort id in new ushort[]{146,147,148,149})
            Bad(()=>default(EntryCapabilities).Classify(id,EntryCapabilities.Stage.Playing),"legacy unsolicited "+id);
        Bad(()=>caps.Classify(146,EntryCapabilities.Stage.Playing),"wrong direction");
        var success=new ClientPacket(111,new byte[]{1,0});
        var spawn=P(7,"41|Drama||0|500|4|0");
        var baseline=P(115,"1|0|41|1|0|500|4|0");
        foreach(var wrong in new[]{Page(1,0,"",remote),Page(1,0,Row(1,"Buff"),me,0,2)})
        {
            var bad=new Duplex(spawn,P(148,wrong),success,baseline);
            var rejected=new GameplayChannel(bad,bad);
            Bad(()=>rejected.EnterAsync(rejected.Reader.ReadPacketAsync(),default,caps).GetAwaiter().GetResult(),"missing or incomplete owner");
            Check(!rejected.Open,"fail closed");
        }
        string Basic(long seq)=>$"1|{seq}|99|0|{me}|{mobKey}|0|0|physical|-1|1|0|7|-9|0|-5|3|8";
        foreach(var v in new[]{"",Basic(1).Substring(2),Basic(0),Basic(1).Replace("|99|","|0|"),Basic(1).Replace(me,"P,0,0,0"),
            Basic(1).Replace(me,"M,41,-1,0"),Basic(1).Replace(me,"U,41,2,0"),Basic(1).Replace(me,"X,1,0,0"),
            Basic(1).Replace("physical","unknown"),Basic(1).Replace("|7|","|16|"),Basic(1).Replace("|-9|","|-|"),
            Basic(1).Replace("|7|","|0|"),Basic(1)+"|",Basic(1).Replace("|7|","|7|+"),Basic(1).Replace("|-9|","|9|")})
            Bad(()=>CombatWire.Event(P(147,v)),"bad event "+v.Length);
        Bad(()=>CombatWire.Event(new ClientPacket(147,new byte[]{255})),"non-ASCII");
        foreach(var v in new[]{Page(1,1024),Page(1,0,"",unknown),Page(1,0,"",me,1,2),Page(0,0),
            Page(1,0,Row(1,"Root")+";"+Row(1,"Root")),Page(1,0,Row(1,"NoSuchEffect")),
            Page(1,0,Row(1,"Slow").Replace("0.6","NaN")),Page(1,0,Row(1,"Root",policy:"Invalid")),
            Page(1,0,Row(1,"Root",-1)),Page(1,0,string.Join(";",Enumerable.Range(0,13).Select(i=>Row(i,"Buff"))))})
            Bad(()=>new CombatWire().Page(P(148,v)),"bad status "+v.Length);
        foreach(var v in new[]{"1|-|accepted","1|oops|stale","2|-|stale","1|-|other"})
            Bad(()=>CombatWire.Result(P(149,v)),"bad result");
        Check(CombatWire.Result(P(149,"1|-|stale")).result=="stale","invalid GUID dash");
        Check(CombatWire.Event(P(147,Basic(1).Replace(me,"U,71,2,41"))).Source.Owner==41,"unit attribution parsed only");
        Duplex Login()
        {
            var io=new Duplex(spawn,P(148,Page(1,0)),success,baseline);
            var channel=new GameplayChannel(io,io);
            var initial=channel.EnterAsync(channel.Reader.ReadPacketAsync(),default,caps).GetAwaiter().GetResult();
            c.InstallSecure(channel,initial,new CharacterSummary{Name="Drama",Race="Human",Gender="Male"});
            return io;
        }
        var wire=Login();
        LoginManager.Instance.OnLoginSuccessful();
        var session=c.Combat;
        Check(session.Status("P",41)?.Revision==1,"initial owner before 111");
        Send(4,"72|Luna||1|500|4"); Send(13,"901|20000|5|2|6|90|Goblin||Monster|20000");
        Send(32,"901|100|100");Send(31,"100|100|40|40");Send(34,"70|80");
        var stats=Find<PlayerStatsUI>();
        var actor=LocalPlayer.Instance;
        var movement=actor.GetComponent<PlayerMovement>();
        var health=actor.GetComponent<PlayerHealth>();
        Check(MonsterManager.Instance.TryGetMonster(901,out var mob),"runtime discovery");
        Check(session.Status("P",72)==null,"no inferred observer snapshot");
        int cues=0;
        bool denied=false;
        CombatCues.Cue latest=default;
        session.Cues.Published+=cue=>{cues++;latest=cue;};
        session.Cues.Casting+=(a,t,b)=>denied=b;
        var before=Count();
        Send(147,Basic(2));
        Check(Count()==before+1 && Last().Contains("Critical") && Last().Contains("Shield prevented 8") &&
            Last().Contains("Absorbed 3") && Last().Contains("-9 HP") && Last().Contains("-5 CP"),"detailed blocked crit");
        Send(147,Basic(2));Send(127,"1|P|41|M|901|0|1|1|1|9|5");Send(25,"56");
        Check(cues==1 && Count()==before+1 && mob.CurrentHp==100,"dedup sequence legacy and system");
        Send(12,"901|20000|9|91|100");
        Check(mob.CurrentHp==91 && Count()==before+1,"12 vitals only");
        long seq=3;
        void Emit(string kind,long id,string to=mobKey,int flags=0,string values=zero,int n=0,string from=me,int duration=0)
            =>Send(147,$"1|{seq++}|{id}|0|{from}|{to}|96002|96003|{kind}|0|{n}|{duration}|{flags}|{values}");
        Emit("start",101,duration:750);
        var cast=session.Cast("P",41);
        Check(cast.Id==101 && cast.Duration==750 && latest.Animation==null,"missing cast clip safe");
        Check(Mathf.Approximately(cast.Progress(cast.Received+.375),.5f) && cast.Progress(cast.Received+2)==1,"cast progress uses ms");
        Send(148,Page(4,512));session.Tick();
        Check(denied && session.Cast("P",41)==cast,"blocked continuation waits for terminal");
        Emit("complete",101);Check(session.Cast("P",41)==null && Count()==before+1,"completion is not impact");
        Emit("magic",101,mobKey,1,"-8|0|0|0|0",1);
        Emit("magic",101,mobKey,1,"-8|0|0|0|0",2);
        Emit("magic",101,remote,1,"-5|0|0|0|0",1);
        Check(Count()==before+4 && Last().Contains("Luna") && latest.Event.Id==101,"same action multi-hit area targets");
        Emit("physical",102,n:1);Check(Last().Contains("Miss"),"physical miss");
        Emit("physicalTick",103,me,1,"0|0|0|10|0",1,remote);
        Check(Last().Contains("Absorbed 10") && !Last().Contains("Miss"),"fully absorbed tick");
        Emit("magicTick",103,me,1,"-7|0|-2|0|0",2,remote);
        Check(Last().Contains("Magical tick #2"),"periodic ordinal");
        Emit("heal",104,me,0,"10|0|0|0|0");
        Check(Last().Contains("+10 HP"),"applied heal");
        int messages=log.childCount;
        Send(25,"18|10");
        Check(log.childCount==messages,"legacy 18 heal echo suppressed");
        Emit("regen",105,me,0,"0|5|2|0|0",1);
        Check(Last().Contains("+5 MP") && Last().Contains("+2 CP"),"periodic MP CP");
        Emit("drain",106,remote,0,"0|-9|0|0|0");Check(Last().Contains("-9 MP"),"mana loss");
        Emit("transfer",106,me,0,"0|7|0|0|0");Check(Last().Contains("+7 MP"),"actual transfer");
        Emit("transfer",107,me,0,"3|0|0|0|0");Check(Last().Contains("+3 HP"),"life leech");
        Check(health.CurrentHp==100 && stats.CurrentMp==70 && stats.CurrentCp==40,"presentation never mutates resources");
        before=Count();
        Emit("heal",108,me);Emit("resist",109);Emit("toggleOn",110,me);Emit("toggleOff",111,me);
        Check(Count()==before && latest.Event.Kind=="toggleOff","no attempted effect gain or false damage");
        Check(log.GetComponentsInChildren<TMP_Text>(true).Any(t=>t.text.Contains("resisted")),"resist system feedback");
        Emit("start",112,duration:0);Emit("cancel",112,unknown);
        Check(session.Cast("P",41)==null,"zero cast and missing anchor cancellation");
        Emit("start",113,duration:500);Emit("interrupt",114);
        Check(session.Cast("P",41)?.Id==113,"unrelated interrupt");
        Emit("interrupt",113);Check(session.Cast("P",41)==null,"matching interrupt");
        int afterTerminal=cues;
        Emit("complete",113);
        Check(cues==afterTerminal,"late completion cannot activate interrupted skill");
        Send(147,$"1|{seq++}|200|0|{mobKey}|{me}|0|0|physical|-1|1|0|0|{zero}");
        Check(mob.Animator.GetBool("Attack") && Last().Contains("Miss"),"monster swing on authoritative miss");
        Emit("magic",115,mobKey,1,hidden,1,remote);
        Check(!latest.Event.Private && !Last().Contains(" HP"),"observer impact without start or amounts");
        Emit("start",117,me,from:remote,duration:1000);
        Check(session.Cast("P",72)?.Id==117,"remote windup");
        Emit("cancel",117,me,from:remote);
        Check(session.Cast("P",72)==null,"remote windup cancelled");
        Emit("physical",116,me,1,"-2|0|0|0|0",1,unknown);
        Check(Last().Contains("Unavailable"),"redacted endpoint");
        var bar=Find<BuffBarUI>();
        BuffSlotUI[] Slots()=>bar.GetComponentsInChildren<BuffSlotUI>(true).Where(x=>x.gameObject.activeSelf).ToArray();
        long rev=100;
        void State(int bits,string effects="")=>Send(148,Page(++rev,bits,effects));
        var firstPage=string.Join(";",Enumerable.Range(0,12).Select(i=>Row(i,"Buff")));
        Send(148,Page(++rev,3,firstPage,me,0,2));
        Check(Slots().Length==0 && session.Mask==512,"partial state invisible");
        Send(148,Page(rev,3,Row(12,"Root"),me,1,2));
        Check(Slots().Length==13 && session.Mask==3,"complete pages replace");
        State(3,Row(0,"Absorb",cap:70)+";"+Row(1,"Root"));
        Check(Slots().Length==2 && session.Status("P",41).Effects[0].Capacity==70 && Slots().All(x=>x.Stacks==2),"independent slots capacity stacks");
        Send(131,"1|add|96003|2|Stun|5000|1|72");Send(52,"96003|5000");Send(55,"96003");
        Check(Slots().Length==2,"no aggregate duplicates");
        Send(148,Page(rev-1,0));Check(session.Mask==3,"per-actor revision high water");
        State(3,Row(1,"Root",action:2));
        Check(Slots().Length==1 && session.Status("P",41).Effects.Single().ActionId==2,"dispel and reapplication");
        movement.MoveTo(Vector3.one);var yaw=actor.transform.eulerAngles.y;
        movement.LookAt(actor.Position+Vector3.right);
        Check(!movement.IsMoving && actor.transform.eulerAngles.y==yaw && !c.SendPlayerMove(Vector3.zero,0),"movement and rotation denied");
        Send(115,"1|3|41|2|4|500|5|90");Check(Mathf.Abs(actor.Position.x-4)<.1f,"forced correction while rooted");
        Send(115,"1|3|41|1|9|500|5|0");Check(Mathf.Abs(actor.Position.x-4)<.1f,"stale correction");
        foreach(string kind in new[]{"Stun","Sleep","Fear","Silence","Root","Disarm","Slow","Taunt","Buff","Debuff","Immunity","Resistance","RestoreOverTime","DamageOverTime","HealOverTime"})
        {
            State(0,Row(0,kind));Check(session.Mask==0 && Slots().Single().Kind==kind,"no guessed mask "+kind);
        }
        State(127,Row(0,"Fear")+";"+Row(1,"Sleep"));
        Check(CombatSession.Blocked(64) && CombatSession.Blocked(4),"potion and attack lockout");
        State(16,Row(1,"Silence",policy:"A2"));
        Check(CombatSession.Blocked(16)&&!CombatSession.Blocked(8|4|64),"overlap resolves to silence");
        State(256,Row(0,"Taunt"));
        Check(session.ForcedPlayer==72,"hostile choice restricted");
        State(0,Row(0,"Slow",0));session.Tick();
        Check(Slots().Length==0 && session.Status("P",41).Effects.Count==0,"expired countdown");
        State(0);Check(session.Mask==0 && Slots().Length==0,"cleanse restores controls");
        Send(148,Page(7,3,Row(1,"Root")+";"+Row(0,"Absorb",cap:40),remote));
        Check(session.Status("P",72).Effects.Single().Public && session.Mask==0,"observer private filtering and independent replay");
        using var data=System.Text.Json.JsonDocument.Parse(File.ReadAllText("Tests/PermanentMetadata.json"));
        var sample=data.RootElement.GetProperty("skills")[0].GetRawText();
        foreach(var pair in new[]{("A1",8),("A2",16),("T",32)})
        {
            using var row=System.Text.Json.JsonDocument.Parse(sample.Replace("\"A2\"","\""+pair.Item1+"\""));
            var skill=SkillClientData.FromMetadata(row.RootElement,null);
            State(pair.Item2);Check(!CombatSession.Allowed(skill),"blocked mode "+pair.Item1);
            State(0);Check(CombatSession.Allowed(skill),"released "+pair.Item1);
        }
        using var equipped=System.Text.Json.JsonDocument.Parse(sample.Replace("\"weaponType\":\"None\"","\"weaponType\":\"Sword\""));
        State(128);
        Check(!CombatSession.Allowed(SkillClientData.FromMetadata(equipped.RootElement,null)) &&
            CombatSession.Allowed(SkillClientData.FromMetadata(data.RootElement.GetProperty("skills")[0],null)),"weapon only disarm");
        State(0);
        foreach(string name in new[]{"Single","Self","SelfCircle","TargetCircle","Cone","Line","Party"})
        {
            string target=name switch {"Single" or "TargetCircle"=>"One","Self"=>"Self","Party"=>"Party",_=>"Area"};
            var area=new {shape=name,targets="Enemies",radius=3,angle=90,maxTargets=5};
            var fields=System.Text.Json.JsonSerializer.Deserialize<System.Collections.Generic.Dictionary<string,object>>(sample);
            fields["area"]=area;
            fields["targetType"]=target;
            fields["castRange"]=10;
            using var row=System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(fields));
            var entry=SkillClientData.FromMetadata(row.RootElement,null);
            Check(entry.CanActivate && entry.SelfAnchor==(target!="One") && entry.Description.Contains("Range 10") &&
                  entry.Description.Contains(name+" - "), "skill targeting and tooltip "+name);
        }
        Send(148,Page(++rev,3,Row(1,"Root"),mobKey));
        Emit("physical",120,mobKey,9,"-91|0|0|0|0",1);
        Check(Last().Contains("Lethal") && !mob.IsDead,"lethal cue is not death authority");
        Send(12,"901|20000|91|0|100"); Check(mob.IsDead,"authoritative monster death");
        Send(15,"901");Check(session.Status("M",901)==null,"despawn cleanup");
        Send(14,"901|20000|4|500|6|0");
        before=Count(); Emit("physical",121,mobKey,1,"-1|0|0|0|0",1);
        Check(Count()==before,"old life discarded");
        Emit("physical",122,"M,901,1,0",1,"-1|0|0|0|0",1);
        Check(Count()==before+1,"respawned monster");
        Send(31,"0|100|0|40");Send(18,"Village");State(1023);
        Check(health.IsDead && session.Mask==1023,"dead lock");
        var dialog=RespawnWindow.Instance;
        string Offer()
        {
            string key=Guid.NewGuid().ToString("N");Send(131,"1|offer|"+key+"|72|10500|30000");return key;
        }
        var old=Offer();var next=Offer();
        Send(149,"1|"+old+"|replaced");
        Check(Field<string>(dialog,"token")==next,"superseded result leaves replacement");
        foreach(string reason in new[]{"expired","declined","rejected","stale","replaced"})
        {
            string key=Offer();
            var button=Field<Button>(dialog,reason=="declined"?"decline":"accept");
            long prior=wire.sent.Length;
            button.onClick.Invoke();button.onClick.Invoke();
            Check(wire.sent.Length==prior+40 && dialog.PendingToken==key,"one reply "+reason);
            Send(149,"1|"+key+"|"+reason);
            Check(dialog.PendingToken==null && health.IsDead,"result "+reason);
        }
        string yes=Offer();Field<Button>(dialog,"accept").onClick.Invoke();
        Send(19,"11|500|3|27|100");Send(115,"1|2|41|3|11|500|3|135");
        Send(31,"27|100|11|40");Send(34,"13|80");
        Send(149,"1|"+yes+"|accepted");Send(149,"1|"+yes+"|stale");
        Check(dialog.PendingToken==null && health.CurrentHp==27 && stats.CurrentMp==13 && stats.CurrentCp==11,"accepted after resources and duplicate stale");
        Emit("revive",123,"P,41,1,0",0,"27|13|11|0|0",0,remote);
        Send(148,Page(++rev,0,"","P,41,1,0"));
        Check(session.Mask==0 && Last().Contains("Revival") && health.CurrentHp==27,"revive new life");
        State(3,Row(1,"Stun"));Check(session.Mask==0,"older actor newer revision");
        c.enabled=false;Check(CombatSession.Current==null && !CombatSession.Blocked(1023) && Slots().Length==0,"disconnect cleanup");
        c.enabled=true;Login();
        Check(c.Combat!=session && c.Combat.Status("P",41).Revision==1,"fresh session accepts lower revision");
        session.Receive(P(148,Page(999,3)));Check(c.Combat.Mask==0,"old channel ignored");
        c.enabled=false;
        yield break;
    }
}
#endif
