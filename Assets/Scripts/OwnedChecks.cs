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
static class OwnedChecks
{
    const string D="Builds/Catalog/", Key="OwnedChecks", Log="Builds/Phase15/units.txt";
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
    static OwnedChecks()=>EditorApplication.update+=Tick;
    static void Tick()
    {
        if(!SessionState.GetBool(Key,false)||!EditorApplication.isPlaying||Time.frameCount<12||!GameServerConnection.Instance)return;
        SessionState.EraseBool(Key);
        GameServerConnection.Instance.StartCoroutine(Run());
    }
    static IEnumerator Run()
    {
        Directory.CreateDirectory("Builds/Phase15");File.WriteAllText(Log,"Recovery scene with isolated packets\n");
        var tests=Tests();
        while(true)
        {
            try{if(!tests.MoveNext()){File.AppendAllText(Log,"PASS\n");break;}}
            catch(Exception e){File.AppendAllText(Log,e.ToString());break;}
            yield return tests.Current;
        }
        EditorApplication.ExitPlaymode();
    }
    internal sealed class Duplex:MemoryStream{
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
        void Send(ushort code,string text)=>dispatch.Invoke(c,new object[]{P(code,text)});
        void Bad(Action action,string name)
        {
            try { action(); } catch(InvalidDataException) { Check(true,name);return; }
            throw new Exception("Accepted "+name);
        }
        var all=new EntryCapabilities(true,true,true,true,true,true,true);
        var budget=new SelectionBudget(all);
        budget.Spend(106);
        for(int i=0;i<10;i++){budget.Spend(112);budget.Spend(106);}
        Check(budget.CanSelect && !budget.CanCreate && all.EntryFrames().Length==9,"32 request budget");
        Check(all.EntryFrames().Single(b=>b[2]==133).SequenceEqual(new byte[]{3,0,133,0,1}),"133 exact frame");
        var caps=new EntryCapabilities(false,false,presentation:true,units:true);
        Check(caps.EntryFrames().Select(b=>b[2]).SequenceEqual(new byte[]{133,146,110}),"independent unit and combat capabilities");
        foreach(var stage in new[]{EntryCapabilities.Stage.Snapshot,EntryCapabilities.Stage.AwaitingBaseline,EntryCapabilities.Stage.Playing})
        {
            Check(caps.Classify(134,stage)==EntryCapabilities.Route.Unit,"unit route "+stage);
            Bad(()=>default(EntryCapabilities).Classify(134,stage),"unnegotiated "+stage);
        }
        foreach(ushort id in new ushort[]{133,135}) Bad(()=>caps.Classify(id,EntryCapabilities.Stage.Playing),"inbound "+id);
        string Spawn(int id,long generation,string kind="Creature",int owner=41,int destructible=1)=>
            $"1|spawn|{id}|{generation}|{owner}|11|{kind}|80001|4|500|6|350|80|100|10|20|24000|Assist|{destructible}";
        string State(int id,long gen,string mode="Return")=>$"1|state|{id}|{gen}|10|500|6|10|62|110|5|21|{mode}";
        string End(int id,long gen,string reason)=>$"1|end|{id}|{gen}|{reason}";
        foreach(var v in new[]{"","2|end|1|1|Death","1|end|1|1|Unknown","1|cast|1|1|2|2|4|100","1|cast|1|1|2|3|4|-1",
            "1|trigger|1|1|2|0|3|1","1|hit|1|1|2|0|0|0","1|end|1|1|Owner|",
            Spawn(0,1),Spawn(1,-1),Spawn(1,1,"Beast"),Spawn(1,2,owner:0),Spawn(1,2,destructible:2),
            Spawn(1,2).Replace("24000","86400001"),Spawn(1,2).Replace("80001","0"),Spawn(1,2).Replace("|80|","|120|"),
            Spawn(1,2).Replace("500","NaN"),State(1,1).Replace("500","Infinity"),State(1,1,"Dismiss"),
            State(1,1).Replace("|5|21|","|22|21|"),Spawn(1,2,"Trap").Replace("Assist","Stay"),new string('x',65534)})
            Bad(()=>OwnedFrame.Decode(P(134,v)),"malformed 134 "+v.Substring(0,Math.Min(17,v.Length)));
        Bad(()=>OwnedFrame.Decode(new ClientPacket(134,new byte[]{0xff})),"invalid UTF-8");
        Check(OwnedFrame.Decode(P(134,Spawn(1,long.MaxValue))).Generation==long.MaxValue,"signed 64-bit generation");
        var welcome=P(7,"41|Drama||0|500|4|0");
        var accepted=new ClientPacket(111,new byte[]{1,0});
        var baseline=P(115,"1|0|41|1|0|500|4|0");
        var bad=new Duplex(welcome,P(134,"1|state|77|1"),accepted,baseline);
        var rejected=new GameplayChannel(bad,bad);
        Bad(()=>rejected.EnterAsync(rejected.Reader.ReadPacketAsync(),default,caps).GetAwaiter().GetResult(),"bad entry unit");
        Check(!rejected.Open && c.Units==null,"no partial installation");
        string raw=File.ReadAllText("Tests/PermanentMetadata.json");
        using var doc=System.Text.Json.JsonDocument.Parse(raw);
        string sample=doc.RootElement.GetProperty("skills")[0].GetRawText();
        string Rank(int id,string targets,bool include=true)=>sample.Replace("10204",id.ToString())
            .Replace("\"area\":null","\"area\":{\"shape\":\"Single\",\"targets\":\""+targets+"\",\"radius\":0,\"angle\":0,\"maxTargets\":1,\"includeOwned\":"+(include?"true":"false")+"}");
        string deploy=Rank(97001,"Allies",false).Replace("\"One\"","\"Self\"").Replace("\"name\":\"Debuff\"","\"name\":\"Summon\"");
        var bytes=Encoding.UTF8.GetBytes(raw.Replace(sample,string.Join(",",sample,deploy,Rank(97002,"Allies"),
            Rank(97003,"Enemies").Replace("\"Buff\"","\"Damage\""),Rank(97004,"Monsters"),Rank(97005,"Allies",false))));
        using var sha=System.Security.Cryptography.SHA256.Create();
        var metadata=(PublicMetadata)typeof(PublicMetadata).GetConstructors(Flags)[0].Invoke(new object[]{bytes,sha.ComputeHash(bytes)});
        Duplex Login(bool units=true,bool extended=true)
        {
            var packets=new System.Collections.Generic.List<ClientPacket>{welcome,P(40,"97001|97002|97003|97004|97005")};
            if(units)
            {
                packets.Add(P(134,Spawn(700,101)));
                packets.Add(P(134,Spawn(701,102,"Guardian",72)));
            }
            if(extended) packets.Add(P(148,"1|1|P,41,0,0|0|0|1|"));
            packets.Add(accepted);packets.Add(baseline);
            var io=new Duplex(packets.ToArray());
            var channel=new GameplayChannel(io,io);
            var frames=channel.EnterAsync(channel.Reader.ReadPacketAsync(),default,
                new EntryCapabilities(false,false,units:units,presentation:extended)).GetAwaiter().GetResult();
            c.InstallSecure(channel,frames,new CharacterSummary{Name="Drama",Race="Human",Gender="Male"},metadata);
            return io;
        }
        var wire=Login();
        LoginManager.Instance.OnLoginSuccessful();
        var registry=c.Units;
        var local=registry.Find(700);
        var foreign=registry.Find(701);
        Check(registry.Count==2 && registry.Mine.Count==1 && registry.Selected==local && foreign.Owner==72,"late observer before 111");
        Check(local.Spawn.Template==11 && local.Spawn.Model==80001 && local.Fallback && local.GetComponent<Collider>().isTrigger,"explicit fallback, non-blocking collider");
        Check(local.Remaining>0 && local.Remaining<=24 && local.State.Mp==10 && local.State.Hp==80,"snapshot lifetime and vitals");
        Check(local.transform.position==new Vector3(4,500,6) && Mathf.Abs(Mathf.DeltaAngle(350,local.transform.eulerAngles.y))<.1f,"initial pose");
        Send(134,Spawn(700,101));Check(registry.Find(700)==local && registry.Count==2,"duplicate spawn idempotent");
        Bad(()=>registry.Receive(P(134,Spawn(700,101,owner:72))),"conflicting owner");
        Send(4,"72|Luna||1|500|4");Send(4,"73|Mira||2|500|4");
        Send(13,"901|20000|5|2|6|90|Goblin||Monster|20000");Send(32,"901|100|100");
        Send(31,"100|100|40|40");
        var interaction=LocalPlayer.Instance.GetComponent<PlayerInteraction>();
        var targets=TargetManager.Instance;
        var panel=registry.Panel;
        Check(panel && panel.gameObject.activeInHierarchy && panel.GetComponentsInChildren<Button>().Length==10,"mobile controls and selection");
        Check(!MonsterManager.Instance.TryGetMonster(700,out _) && !PlayerManager.Instance.TryGetPlayer(700,out _),"separate namespace");
        Check(local.GetComponent<WorldNameplate>() && local.GetComponent<WorldNameplate>().Label.text.Contains("Creature"),"fallback world label");
        Check(panel.GetComponent<PersistentUIPosition>().PreferenceKey.Contains("OwnedPanel"),"separate owner HUD drag surface");
        Check(PlayerManager.Instance.TryGetPlayer(72,out var player),"player discovery");
        Check(MonsterManager.Instance.TryGetMonster(901,out var monster),"monster discovery");
        var kinds=new[]{"Creature","Spirit","Companion","Guardian","Support","Turret","Ward","Healer","Rune","Device","Trap"};
        for(int i=0;i<kinds.Length;i++)
        {
            Send(134,Spawn(800+i,200+i,kinds[i]));
            var unit=registry.Find(800+i);
            registry.Select(unit);
            Check(unit.Spawn.Kind==kinds[i] && unit.Spawn.Mobile==(i<5) &&
                panel.GetComponentsInChildren<Button>().Length==(i<5?10:3),"panel "+kinds[i]);
            Check(registry.CanOrder(unit,"Dismiss",null,out _,out _) &&
                registry.CanOrder(unit,"Follow",null,out _,out _)==(i<5),"capabilities "+kinds[i]);
        }
        Check(registry.Mine.Count==12 && registry.Count==13,"simultaneous owned actors");
        Button Btn(string name)=>panel.GetComponentsInChildren<Button>().Single(b=>b.name==name);
        Btn(">").onClick.Invoke();
        Check(registry.Selected==local,"select next wraps");
        Btn("<").onClick.Invoke();
        Check(registry.Selected==registry.Find(810),"select previous wraps");
        registry.Select(local);
        var trap=registry.Find(810);
        Check(!registry.Submit(trap,"Attack",monster) && !registry.Submit(trap,"Return"),"stationary commands denied");
        Send(134,State(810,210,"Assist").Replace("|10|500|","|4|500|"));
        trap.Sample(PotionSession.Now+1);
        Check(trap.transform.position.x==4 && Mathf.Abs(Mathf.DeltaAngle(10,trap.transform.eulerAngles.y))<.1f,"stationary rotation");
        registry.Select(local);
        registry.Select(foreign);
        Check(registry.Selected==local && !registry.Submit(foreign,"Dismiss"),"owner only");
        Send(134,State(700,100));Send(134,End(700,100,"Expired"));
        Check(local.State.Mode=="Assist" && local.Alive,"older state and end ignored");
        interaction.OnOwnedClicked(local);
        Check(ReferenceEquals(targets.CurrentTarget,local),"owned selection");
        var pose=P(134,State(700,101));
        registry.Receive(pose);
        local.Sample(pose.ReceivedAt+.15);
        Check(local.State.Mode=="Return" && local.State.Hp==62 && local.State.MaxHp==110 && local.State.MaxMp==21,"authoritative state");
        Check(local.transform.position.x==10 && Mathf.Abs(Mathf.DeltaAngle(local.transform.eulerAngles.y,10))<.1f,"interpolated endpoint");
        var later=OwnedFrame.Decode(P(134,State(700,101,"Follow").Replace("|10|500|","|16|500|")));
        later.Received=pose.ReceivedAt+.2;local.Apply(later);local.Sample(later.Received+.05);
        Check(Mathf.Abs(local.transform.position.x-13)<.1f && local.State.Mode=="Follow","midpoint follow");
        local.Sample(later.Received+2);
        Check(local.transform.position.x==16,"hold without extrapolation");
        void Reset()=>wire.sent.SetLength(0);
        bool Exact(ushort id,string data)
        {
            var b=wire.sent.ToArray();
            return b.Length==data.Length+4 && BitConverter.ToUInt16(b,0)==data.Length+2 &&
                BitConverter.ToUInt16(b,2)==id && Encoding.UTF8.GetString(b,4,b.Length-4)==data;
        }
        Reset();Btn("Stay").onClick.Invoke();
        Check(Exact(135,"1|700|101|Stay|0|0") && local.State.Mode=="Follow","button sends without predicting mode");
        foreach(string order in new[]{"Follow","Stay","Assist","Defend","Passive","Return","Dismiss"})
        {
            Reset();
            Check(registry.Submit(local,order) && Exact(135,$"1|700|101|{order}|0|0"),"135 "+order);
            Check(!registry.Submit(local,order) && local.Alive && local.State.Mode=="Follow","duplicate and no prediction "+order);
        }
        foreach(var pair in new (int kind,ITargetable target)[]{(0,player),(1,monster),(3,foreign)})
        {
            Reset();
            Check(registry.Submit(local,"Attack",pair.target) && Exact(135,$"1|700|101|Attack|{pair.kind}|{pair.target.ObjectId}"),"attack kind "+pair.kind);
        }
        Reset();
        Check(!registry.Submit(local,"Attack") && !registry.Submit(local,"Attack",trap) && !registry.Submit(local,"Stay",monster)
            && !registry.Submit(local,"attack",player) && wire.sent.Length==0,"invalid orders never sent");
        Check(registry.Submit(trap,"Dismiss") && Exact(135,"1|810|210|Dismiss|0|0") && trap.Alive,"stationary dismiss waits for end");
        Reset();interaction.ActivateSkillFromWindow(97001);
        Check(Exact(33,"97001|2|0|False"),"self deployment numeric target");
        Reset();interaction.ActivateSkillFromWindow(97002);
        Check(Exact(33,"97002|3|700|False"),"friendly owned target");
        Reset();interaction.ActivateSkillFromWindow(97003);interaction.ActivateSkillFromWindow(97004);interaction.ActivateSkillFromWindow(97005);
        Check(wire.sent.Length==0,"hostility monsters-only and opt-out checks");
        interaction.OnOwnedClicked(foreign);Reset();interaction.ActivateSkillFromWindow(97003);
        Check(Exact(33,"97003|3|701|False") && registry.Selected==local,"hostile owned target preserves active command unit");
        Send(77,"0|41|2|41|Drama|72|Luna");
        Check(registry.Friendly(72),"session party membership independent of panel");
        Reset();interaction.ActivateSkillFromWindow(97002);
        Check(Exact(33,"97002|3|701|False") && !registry.Submit(local,"Attack",foreign) && !registry.Submit(local,"Attack",player),"party-owned friendly and attack guard");
        Send(77,"0|41|1|41|Drama");
        Check(!registry.Friendly(72),"party reset");
        Send(134,Spawn(702,103,"Ward",72,0));interaction.OnOwnedClicked(registry.Find(702));Reset();
        interaction.ActivateSkillFromWindow(97003);
        Check(!registry.Submit(local,"Attack",registry.Find(702)) && wire.sent.Length==0,"non-destructible target");
        int published=0,attempts=0;
        CombatCues.Cue last=default;
        var combat=c.Combat;
        combat.Cues.Published+=cue=>{published++;last=cue;};
        registry.Attempt+=(actor,f)=>attempts++;
        const string mine="U,700,101,41",other="U,701,102,72",mob="M,901,0,0",self="P,41,0,0",mineTrap="U,810,210,41";
        long seq=10;
        void Emit(string kind,long action,string from,string to,int flags=0,string hp="0|0|0|0|0",int n=0)
            =>Send(147,$"1|{seq++}|{action}|0|{from}|{to}|97003|97003|{kind}|0|{n}|{(kind=="start"?500:0)}|{flags}|{hp}");
        int before=Count();
        Emit("start",10,mine,mob);
        Send(134,"1|cast|700|101|97003|1|901|500");
        Check(combat.Cast("U",700)?.Id==10 && attempts==0 && published==1 && local.LegacyCast==null,"one extended windup");
        Emit("interrupt",10,mine,mob);
        Check(combat.Cast("U",700)==null,"unit interrupt");
        Emit("start",11,mine,mob);Emit("complete",11,mine,mob);
        Send(134,"1|hit|700|101|97003|1|901|0");
        Check(Count()==before && published==4 && attempts==0 && local.LastAttempt.Event=="hit","attempt is not impact");
        Emit("physical",11,mine,mob,1,"-8|0|0|0|0",1);
        Emit("physical",11,mine,mob,3,"-12|0|0|0|0",2);
        Check(Count()==before+2 && last.Event.Private && last.Source==local && Last().Contains("You") &&
            Last().Contains("-12 HP") && monster.CurrentHp==100,"owner multi-hit attribution without HP mutation");
        Emit("magic",11,mine,other,1,"-2|0|0|5|0",1);
        Check(last.Target==foreign && Last().Contains("Luna") && Last().Contains("Absorbed 5"),"unit to unit AOE and barrier");
        Emit("heal",12,mine,self,0,"4|0|0|0|0");Check(Last().Contains("+4 HP"),"unit healing");
        Emit("regen",13,mine,mine,0,"0|3|0|0|0",1);
        Check(Last().Contains("+3 MP") && local.State.Mp==5,"unit restoration waits for state");
        Emit("magic",14,other,mine,1,"-3|0|0|0|0",1);
        Check(last.Target==local && Last().Contains("-3 HP") && local.State.Hp==62,"private owned target");
        Emit("magic",15,other,mob,1,"-|-|-|-|-",1);
        Check(!last.Event.Private && !Last().Contains(" HP"),"observer amounts remain redacted");
        before=Count();
        Send(134,"1|trigger|810|210|97003|1|901|0");
        Check(Count()==before && trap.LastAttempt.Event=="trigger","trap attempt separate");
        Emit("magic",16,mineTrap,mob,n:1);
        Check(Count()==before+1 && Last().Contains("Miss"),"trap miss");
        const string barrier="5000,7,P,41,0,0,97002,97002,0,Absorb,1,45,All,1,0";
        const string root="5000,8,U,700,101,41,97003,97003,1,Root,1,0,All,1,0";
        Send(148,$"1|30|{mine}|3|0|1|{barrier};{root}");
        Check(combat.Status("U",700).Effects.Count==2 && combat.Status("U",700).Effects[0].Capacity==45 &&
            combat.Mask==0,"private unit effects separate from player");
        Send(148,$"1|31|{other}|3|0|1|{barrier};{root}");
        Check(combat.Status("U",701).Effects.Single().Kind=="Root","foreign public controls only");
        before=published;
        Emit("start",17,"U,700,99,41",mob);Emit("start",18,"U,700,101,72",mob);
        Emit("start",19,"U,799,101,41",mob);
        Check(published==before && combat.Cast("U",700)==null,"stale unknown and forged owner keys");
        interaction.OnOwnedClicked(local);
        Emit("start",20,mine,mob);
        Send(134,Spawn(700,400,"Spirit"));
        var replacement=registry.Find(700);
        Check(replacement!=local && !local.gameObject.activeSelf && targets.CurrentTarget==null &&
            combat.Cast("U",700)==null && combat.Status("U",700)==null,"replacement clears all bindings");
        Check(!registry.Submit(local,"Stay"),"retired callback cannot issue");
        before=published;
        Send(134,State(700,101));Send(134,End(700,101,"Death"));Send(134,Spawn(700,101));
        Emit("magic",20,mine,mob,1,"-2|0|0|0|0",1);
        Check(replacement.Alive && published==before && replacement.State.Hp==80,"older generation ignored");
        Emit("magic",21,"U,700,400,41",mob,1,"-3|0|0|0|0",1);
        Check(last.Source==replacement && published==before+1,"fresh generation combat");
        Send(134,End(700,400,"Death"));Send(134,Spawn(700,400,"Spirit"));
        Check(registry.Find(700)==null,"no same-generation resurrection");
        foreach(string reason in new[]{"Owner","Dismiss","Death","Replace","Expired","Leash","Spent","Shutdown","Fault"})
        {
            int id=1100+(int)seq++;
            Send(134,Spawn(id,id));var actor=registry.Find(id);
            Send(134,End(id,id,reason));
            Check(registry.Find(id)==null && actor.EndReason==reason,"end "+reason);
        }
        Send(5,"72");
        Check(registry.Find(701)==null && registry.Find(702)==null && combat.Status("U",701)==null,"remote owner departure");
        Send(51,"6|500|2|90");Send(115,"1|1|41|2|6|500|2|90");
        Send(134,End(810,210,"Owner"));
        Check(!trap.Alive && registry.Find(800).Alive,"relocation waits for exact retirements");
        Send(31,"0|100|0|40");
        Check(!registry.Submit(registry.Find(800),"Follow"),"dead owner cannot order");
        for(int i=0;i<10;i++) Send(134,End(800+i,200+i,"Owner"));
        Check(registry.Count==0 && !panel.gameObject.activeSelf && ReferenceEquals(Field<OwnedActor>(panel,"bound"),null),"owner death and final UI cleanup");
        Send(19,"11|500|3|27|100");Send(115,"1|2|41|3|11|500|3|135");
        Send(134,Spawn(777,700));
        interaction.OnOwnedClicked(registry.Find(777));
        c.enabled=false;
        Check(c.Units==null && registry.Count==0 && targets.CurrentTarget==null,"disconnect clears actors selection panel");
        yield return null;
        c.enabled=true;wire=Login(true,false);
        Check(c.Units!=registry && c.Units.Find(700).Generation==101,"fresh session lower generation");
        Check(!c.Units.Friendly(72),"no party identity retained on reconnect");
        registry.Receive(P(134,End(700,101,"Expired")));
        Check(c.Units.Find(700).Alive,"stale session ignored");
        attempts=0;c.Units.Attempt+=(a,f)=>attempts++;
        Send(134,"1|cast|700|101|97003|3|701|500");
        Check(c.Units.Find(700).LegacyCast.Skill==97003 && attempts==1,"legacy unit cast");
        Send(134,"1|hit|700|101|97003|3|701|0");
        Check(c.Units.Find(700).LegacyCast==null && attempts==2,"legacy cue without combat damage");
        Object.Destroy(c.Units.Find(701).gameObject);
        yield return null;
        c.enabled=false;c.enabled=true;wire=Login(false,false);
        Check(c.IsConnected,"scene unload before channel teardown");
        Check(c.Units==null && !interaction.CanRequestSkill(97001,out _),"legacy deployment disabled");
        Check(!caps.EntryFrames().Any(f=>f[2]==135),"commands never negotiated");
        c.enabled=false;
    }
}
#endif
