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
static class TrainingChecks
{
    const string D="Builds/Catalog/", Key="TrainingChecks", Log="Builds/Phase12/training.txt";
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
    static TrainingChecks()=>EditorApplication.update+=Tick;
    static void Tick()
    {
        if(!SessionState.GetBool(Key,false)||!EditorApplication.isPlaying||Time.frameCount<12||!GameServerConnection.Instance)return;
        SessionState.EraseBool(Key);
        GameServerConnection.Instance.StartCoroutine(Run());
    }
    static IEnumerator Run()
    {
        Directory.CreateDirectory("Builds/Phase12");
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
        public override Task<int> ReadAsync(byte[] b,int i,int n,CancellationToken ct)=>base.ReadAsync(b,i,Math.Min(97,n),ct);
    }


    static IEnumerator Tests()
    {
        var c=GameServerConnection.Instance;
        var dispatch=typeof(GameServerConnection).GetMethod("DispatchGameplay",Flags);
        void Send(ushort id,string text)=>dispatch.Invoke(c,new object[]{P(id,text)});
        var caps=new EntryCapabilities(false,false,true,false,true);
        Check(caps.EntryFrames().SelectMany(x=>x).SequenceEqual(new byte[]{3,0,128,0,1,3,0,142,0,1,3,0,110,0,1}),"142 exact and ordered");
        var budget=new SelectionBudget(new EntryCapabilities(true,true,true,true,true));
        budget.Spend(106);
        for(int i=0;i<11;i++){budget.Spend(112);budget.Spend(106);}
        Check(budget.CanSelect && !budget.CanCreate,"32 selection budget includes 142");
        Check(!caps.EntryFrames().Any(b=>b[2]==133),"units disabled");
        void Bad(Action action,string label)
        {
            try{action();}catch(InvalidDataException){Check(true,label);return;}
            throw new Exception("accepted "+label);
        }
        foreach(ushort id in new ushort[]{142,143,144,145})
            Bad(()=>default(EntryCapabilities).Classify(id,EntryCapabilities.Stage.Playing),"unnegotiated "+id);
        foreach(ushort id in new ushort[]{144,145})
            Bad(()=>caps.Classify(id,EntryCapabilities.Stage.Snapshot),"early "+id);
        var accepted=new ClientPacket(111,new byte[]{1,0});
        var sp=P(129,"1|balance|600|0|0");
        var missing=new Duplex(sp,P(40,""),P(36,""),accepted);
        var rejected=new GameplayChannel(missing,missing);
        Bad(()=>rejected.EnterAsync(rejected.Reader.ReadPacketAsync(),default,caps).GetAwaiter().GetResult(),"missing initial 143");
        Check(!rejected.Open,"failed entry closes transport");
        const string token="0123456789abcdef0123456789abcdef";
        var invalid=new TrainingSession();
        foreach(string value in new[]{"","2|1|0|0|1|","1|0|0|0|1|","1|1|-1|0|1|","1|1|0|0|129|","1|1|0|1|2|",
            "1|1|0|0|1|S,1,1,1,16,0","1|1|0|0|1|S,1,1,1,9,-1","1|1|0|0|1|B,0,37,1,1,1",
            "1|1|0|0|1|S,1,1,1,9,0;","1|1|0|0|1|S,1,1,1,9,0;S,1,2,2,9,0",new string('1',4096)})
            Bad(()=>invalid.Receive(P(143,value)),"bad ownership "+value.Length);
        Bad(()=>invalid.Receive(P(145,"1|700|bad|1|book|0")),"invalid token");
        Bad(()=>invalid.Receive(P(145,"1|700|"+token+"|1|unknown|0")),"unknown result");
        Bad(()=>invalid.Receive(P(144,"1|700|"+token+"|0|0|1|1,2,3")),"short offer");
        var pages=new TrainingSession();
        pages.ReadOwnership(P(40,""),false);pages.ReadOwnership(P(36,""),false);
        pages.ReadOwnership(P(143,"1|1|0|0|1|"),false);
        Check(pages.Ready && pages.Skills.Count==0,"empty ownership");
        var twenty=Enumerable.Range(1,20);
        string many=string.Join(";",twenty.Select(i=>$"S,{i},{i},1,9,0"));
        pages.ReadOwnership(P(40,string.Join("|",Enumerable.Range(1,21))),false);
        pages.ReadOwnership(P(143,"1|2|0|0|2|"+many),false);
        Check(!pages.Ready && pages.Revision==1 && pages.Skills.Count==0,"staged multi-page");
        Bad(()=>pages.ReadOwnership(P(143,"1|3|0|1|2|S,21,21,1,9,0"),false),"mixed revision");
        pages.ReadOwnership(P(143,"1|2|0|1|2|S,21,21,1,9,0"),false);
        Check(pages.Skills.Count==21 && pages.Ready,"contiguous ownership");
        var raw=File.ReadAllText("Tests/PermanentMetadata.json");
        using var doc=System.Text.Json.JsonDocument.Parse(raw);
        string sample=doc.RootElement.GetProperty("skills")[0].GetRawText();
        string rank1=sample.Replace("10204","96002").Replace("Armor Break","Strike I").Replace("\"A2\"","\"A1\"");
        string rank2=rank1.Replace("\"id\":96002","\"id\":96003").Replace("\"skillLevel\":1","\"skillLevel\":2")
            .Replace("\"previousSkillId\":null","\"previousSkillId\":96002").Replace("Strike I","Strike II");
        var bytes=Encoding.UTF8.GetBytes(raw.Replace(sample,sample+","+rank1+","+rank2));
        using var sha=System.Security.Cryptography.SHA256.Create();
        var metadata=(PublicMetadata)typeof(PublicMetadata).GetConstructors(Flags)[0].Invoke(new object[]{bytes,sha.ComputeHash(bytes)});
        const string baseBook="S,10100,10100,1,10,0;S,10203,10203,1,12,0";
        const string book=baseBook+";S,96002,96002,1,9,0;B,0,4,96002,96002,96002;B,0,6,10203,10203,10203";
        const string bar="0,4,1,96002;0,5,2,1001;0,6,1,10203";
        Duplex Login()
        {
            var io=new Duplex(sp,P(40,"10100|10203|96002"),P(36,bar),P(143,"1|1|600|0|1|"+book),
                P(7,"41|Drama||0|500|4|0"),accepted,P(115,"1|0|41|1|0|500|4|0"));
            var channel=new GameplayChannel(io,io);
            var frames=channel.EnterAsync(channel.Reader.ReadPacketAsync(),default,caps).GetAwaiter().GetResult();
            c.InstallSecure(channel,frames,new CharacterSummary{Name="Drama",Race="Human",Gender="Male"},metadata);
            return io;
        }
        var wire=Login();
        LoginManager.Instance.OnLoginSuccessful();
        var session=c.Training;
        var window=Find<SkillsWindowUI>();
        window.gameObject.SetActive(true);
        yield return null;
        yield return null;
        var skills=Field<SkillDatabase>(window,"skillDatabase");
        var shortcuts=Find<SkillShortcutBarUI>();
        var actor=LocalPlayer.Instance.GetComponent<PlayerInteraction>();
        Check(session.Ready && session.Skills.Count==3 && ClientSkillBook.HasSkill(96002),"initial 40 36 143");
        Check(skills.DisplaySkill(96002).Description.Contains("Learned")&&skills.DisplaySkill(96002).Description.Contains("Physical"),"manual physical");
        Check(skills.DisplaySkill(10100).Description.Contains("Automatic")&&!actor.CanRequestSkill(10100,out _),"automatic passive");
        Check(skills.DisplaySkill(10203).Description.Contains("Temporary")&&actor.CanRequestSkill(10203,out _),"temporary toggle");
        Check(skills.DisplaySkill(10204).Description.Contains("30000 ms")&&skills.DisplaySkill(10204).Description.Contains("Magical"),"magical and duration");
        Check(skills.DisplaySkill(96002).Icon==RegistryDisplay.Neutral && !skills.DisplaySkill(999999).CanActivate,"missing icon or definition");
        Check(shortcuts.GetSkillId(4)==96002 && session.Bindings[4].Saved==96002,"saved concrete");
        Send(39,"10203|True"); Check(SkillToggleTracker.IsActive(10203),"toggle state");
        Send(37,"96002|8000");Check(SkillReuseTracker.TryGetReuse(96002,out _,out _),"37 reuse");
        Send(24,"801,2004,1,None");
        var npc=new GameObject("Isolated trainer").AddComponent<Npc>();
        npc.Initialize(700,99,"Mentor",NpcType.Trainer);
        var html=NpcHtmlWindow.Instance;
        string Encode(string text)=>Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
        string Page(string key,string action="learnskill 96003")
        {
            npc.transform.position=LocalPlayer.Instance.Position;
            var request=html.Begin(700);
            string markup="<button value=\"Train\" action=\""+action+"\">";
            Send(43,string.Join("|","700","99",Encode(markup),key,request,Encode("Mentor"),Encode("Trainer"),Encode(action),"page"));
            return key;
        }
        string Options(string key,string reason)=>$"1|700|{key}|600|0|1|96002,96003,1,2,10,250,2004,96002,10100,{reason}";
        Button[] Buttons()=>html.GetComponentsInChildren<Button>(true).Where(b=>b.gameObject.activeInHierarchy).ToArray();
        string Label(Button b)=>b.GetComponentInChildren<TMP_Text>(true)?.text??"";
        Button Match(string text)=>Buttons().First(b=>Label(b).Contains(text));
        string Key()=>Guid.NewGuid().ToString("N");
        Page(token);
        Send(144,Options(Key(),"ready"));
        Check(!Buttons().Any(b=>Label(b).Contains("Upgrade")),"stale option ignored");
        Send(144,Options(token,"ready"));
        Check(Match("Upgrade").interactable && Label(Match("Upgrade")).Contains("250 SP")&&Label(Match("Upgrade")).Contains("2004"),"trainer rank price and book");
        Match("Upgrade").onClick.Invoke();Match("Cancel").onClick.Invoke();
        Check(!session.Pending && Match("Upgrade").interactable,"cancel confirmation");
        string noAuth=Page(Key(),"html 1");
        Send(144,Options(noAuth,"ready"));
        Check(!Match("Upgrade").interactable,"no issued action");
        string multiple=Page(Key());
        Send(144,Paging(multiple,0,string.Join(";",twenty.Select(i=>$"{i},{i},0,1,1,0,0,0,0,owned"))));
        Check(!Buttons().Any(b=>Label(b).Contains("Learn")),"partial offers invisible");
        Send(144,Paging(multiple,1,"21,21,0,1,1,0,0,0,0,owned"));
        Check(Match("More skills").interactable,"multi-page options");
        string Paging(string key,int n,string rows)=>$"1|700|{key}|600|{n}|2|{rows}";
        foreach(var reason in TrainingSession.Reasons.Keys.Where(r=>r is not ("ready" or "learned" or "upgraded")))
        {
            string key=Page(Key());
            Send(144,Options(key,reason));
            Check(!Match("Upgrade").interactable && Label(Match("Upgrade")).Contains(TrainingSession.Reasons[reason]),"eligibility "+reason);
        }
        int Count49()
        {
            byte[] b=wire.sent.ToArray();
            int total=0;
            for(int i=0;i<b.Length;i+=BitConverter.ToUInt16(b,i)+2)
                if(BitConverter.ToUInt16(b,i+2)==49 && Encoding.UTF8.GetString(b,i+4,BitConverter.ToUInt16(b,i)-2).EndsWith("|"+Encode("learnskill 96003"))) total++;
            return total;
        }
        void Buy(string key)
        {
            Page(key);Send(144,Options(key,"ready"));
            Match("Upgrade").onClick.Invoke();
            var confirm=Match("Confirm");
            confirm.onClick.Invoke();confirm.onClick.Invoke();
        }
        int before=Count49();
        var refusal=Key();Buy(refusal);
        Check(Count49()==before+1 && session.Pending,"single confirmed 49");
        Check(Encoding.UTF8.GetString(wire.sent.ToArray()).Contains("700|"+refusal+"|"+Encode("learnskill 96003")),"authorized token and concrete ID");
        Send(145,"1|700|"+Key()+"|96003|learned|350");
        Check(session.Pending && !ClientSkillBook.HasSkill(96003),"unrelated result ignored");
        Send(145,"1|700|"+refusal+"|96003|book|600");
        Check(!session.Pending && ClientInventory.TryGetItem(801,out _) && PlayerProgressUI.Instance.SkillPoints==600,"wrong book no mutation");
        var upgraded=Key();Buy(upgraded);
        Check(!ClientSkillBook.HasSkill(96003) && PlayerProgressUI.Instance.SkillPoints==600,"no optimistic effects");
        Send(40,"10100|10203|96003");Send(36,bar.Replace("96002","96003"));
        Check(!session.Ready && shortcuts.GetSkillId(4)==96002,"staged upgrade");
        const string ranks="S,96002,96002,1,1,6000;S,96002,96003,2,9,6000";
        const string binding="B,0,4,96002,96002,96003";
        string updated=baseBook+";"+ranks+";"+binding+";B,0,6,10203,10203,10203";
        Send(143,"1|2|350|0|1|"+updated);
        Check(!ClientSkillBook.HasSkill(96002)&&ClientSkillBook.HasSkill(96003)&&session.Skills[96002].Flags==1,"rank suppression retains ownership");
        Check(shortcuts.GetSkillId(4)==96003 && session.Bindings[4].Saved==96002 && session.Allows(4,96003),"stable shortcut upgrade");
        Check(shortcuts.TryGetShortcut(5,out var type,out var item)&&type==ShortcutType.Item&&item==1001,"unrelated item");
        Check(SkillReuseTracker.TryGetReuse(96003,out var remaining,out var duration)&&remaining>0&&duration==8,"root cooldown preserved");
        Check(!actor.CanRequestSkill(96002,out _)&&actor.CanRequestSkill(96003,out _),"only current rank usable");
        var entry=window.GetComponentsInChildren<SkillEntryUI>(true).First(x=>x.SkillId==96003);
        entry.OnPointerEnter(null);
        Check(Field<TMP_Text>(ItemTooltipUI.Instance,"descriptionText").text.Contains("Rank 2"),"updated skill tooltip");
        entry.OnPointerExit(null);
        Send(145,$"1|700|{upgraded}|96003|upgraded|350");
        Check(!session.Pending && ClientInventory.TryGetItem(801,out _) && PlayerProgressUI.Instance.SkillPoints==600,"result alone cannot debit SP or book");
        Send(129,"1|upgrade|350|-250|96003");Send(24,"");
        Check(!ClientInventory.TryGetItem(801,out _)&&PlayerProgressUI.Instance.SkillPoints==350,"authoritative inventory and SP");
        Send(143,"1|1|600|0|1|"+book);
        Check(session.Revision==2&&shortcuts.GetSkillId(4)==96003,"stale revision");
        Send(40,"10100|96003");
        Send(143,"1|3|350|0|1|S,10100,10100,1,10,0;"+ranks+";"+binding+";B,0,6,10203,10203,0");
        Check(!session.Allows(6,10203) && shortcuts.GetSkillId(6)==10203&&!actor.CanRequestSkill(10203,out _),"removed grant retained disabled");
        Send(40,"10100|10203|96003");Send(143,"1|4|350|0|1|"+updated);
        Check(session.Allows(6,10203)&&actor.CanRequestSkill(10203,out _),"grant restored without 36");
        Send(40,"10100|10203|96003|10204");
        Send(143,"1|5|350|0|1|S,10204,10204,1,10,0;"+updated);
        Check(ClientSkillBook.HasSkill(10204)&&session.Skills[10204].Sources=="Automatic","class advancement snapshot");
        var empty=Page(Key());
        Send(144,$"1|700|{empty}|350|0|1|");
        Check(Field<TMP_Text>(html,"_contentText").text.Contains("No available training"),"empty options");
        var distant=Page(Key());
        Send(144,Options(distant,"ready"));
        Match("Upgrade").onClick.Invoke();
        int writes=Count49();
        npc.transform.position+=Vector3.right*70;
        Match("Confirm").onClick.Invoke();
        Check(!session.Pending && Count49()==writes,"range checked at confirmation");
        foreach(var reason in TrainingSession.Reasons.Keys.Where(r=>r is not ("ready" or "learned" or "upgraded")))
        {
            var key=Key(); Buy(key);
            Send(145,$"1|700|{key}|96003|{reason}|350");
            Check(!session.Pending && Field<TMP_Text>(html,"_contentText").text.Contains(TrainingSession.Reasons[reason])
                && session.Revision==5 && PlayerProgressUI.Instance.SkillPoints==350,"result "+reason);
        }
        var learn=Page(Key(),"learnskill 10205");
        Send(144,$"1|700|{learn}|350|0|1|10205,10205,0,1,1,0,0,0,0,ready");
        Match("Learn ").onClick.Invoke();Match("Confirm").onClick.Invoke();
        Check(session.Pending && !ClientSkillBook.HasSkill(10205),"confirmed learning waits for ownership");
        Send(40,"10100|10203|96003|10204|10205");
        string learned="S,10204,10204,1,10,0;S,10205,10205,1,9,0;"+updated;
        Send(143,"1|6|350|0|1|"+learned);
        Send(145,$"1|700|{learn}|10205|learned|350");
        Check(!session.Pending && ClientSkillBook.HasSkill(10205),"new learned skill");
        Send(36,bar.Replace("96002","96003").Replace("0,4,","0,9,"));
        Send(143,"1|7|350|0|1|"+learned.Replace("B,0,4,","B,0,9,"));
        Check(session.Allows(9,96003) && !session.Allows(4,96003),"bar-only edit without 40");
        SkillToggleTracker.SetActive(96003,true);SkillToggleTracker.SetActive(10203,true);
        Send(37,"10203|8000");
        Send(40,"10100|10203|10204|10200");Send(36,"0,5,2,1001;0,6,1,10203");
        Check(!session.Ready && ClientSkillBook.HasSkill(96003),"correction staged pending ownership");
        Send(143,"1|8|350|0|1|"+baseBook.Replace("1,12,0","1,12,7500")+";S,10204,10204,1,9,0;S,10200,10200,1,10,0;B,0,6,10203,10203,10203");
        Check(!ClientSkillBook.HasSkill(96003) && !actor.CanRequestSkill(96003,out _) && !session.Skills.ContainsKey(96002),"corrected ranks unavailable");
        Check(!session.Bindings.ContainsKey(9) && shortcuts.GetSkillId(9)!=96003,"removed shortcut cleared");
        Check(ClientSkillBook.HasSkill(10204) && ClientSkillBook.HasSkill(10200) && ClientSkillBook.HasSkill(10100),"inherited and new automatic skills");
        Check(session.Allows(6,10203) && shortcuts.GetSkillId(6)==10203,"equipment grant survives");
        Check(!SkillToggleTracker.IsActive(96003) && SkillToggleTracker.IsActive(10203),"only removed toggle cleared");
        Check(SkillReuseTracker.TryGetReuse(10203,out var left,out var full) && left<=7.5f && full==8f,"unrelated reuse retained");
        c.enabled=false;
        Check(c.Training==null&&!ClientSkillBook.HasSkill(96003)&&!SkillReuseTracker.TryGetReuse(96003,out _,out _),"disconnect cleanup");
        c.enabled=true;wire=Login();
        Check(c.Training.Revision==1 && !ReferenceEquals(c.Training,session)&&shortcuts.GetSkillId(4)==96002,"fresh reconnect");
        c.enabled=false;c.enabled=true;
        var legacy=new MemoryStream();
        c.InstallSecure(new GameplayChannel(legacy,legacy),new System.Collections.Generic.List<ClientPacket>{
            P(7,"41|Drama||0|500|4|0"),P(115,"1|0|41|1|0|500|4|0")},new CharacterSummary{Name="Drama",Race="Human",Gender="Male"});
        Send(40,"10204");Send(36,"0,4,1,10204");
        Check(shortcuts.GetSkillId(4)==10204 && ClientSkillBook.HasSkill(10204),"legacy book and shortcuts");
        var legacyPage=Page(Key());
        Match("Train").onClick.Invoke();Match("Confirm").onClick.Invoke();
        Check(Encoding.UTF8.GetString(legacy.ToArray()).Contains(legacyPage+"|"+Encode("learnskill 96003")),"legacy HTML 49");
        c.enabled=false;
    }
}
#endif
