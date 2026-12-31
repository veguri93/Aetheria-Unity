#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using Object=UnityEngine.Object;

internal static class AdminChecks
{
    const string Dir="Builds/Admin/",Log=Dir+"checks.txt";
    internal static readonly string RecoveryDirectory=Path.Combine(Application.temporaryCachePath,"GM-Test-"+Guid.NewGuid());
    static string Receipt(Guid id,string state)=>"{\"operation\":\""+id+"\",\"state\":\""+state+"\"}";
    static int n;
    internal static bool Running;
    static void Check(bool ok,string label)
    {
        if(!ok)throw new InvalidOperationException(label);
        File.AppendAllText(Log,++n+" "+label+"\n");
    }
    static byte[] Reply(long seq,string action,string data="null",string code="ok",Guid? id=null)=>
        Encoding.UTF8.GetBytes($"{{\"version\":1,\"seq\":{seq},\"action\":\"{action}\",\"code\":\"{code}\",\"id\":\"{id??Guid.NewGuid()}\",\"data\":{data}}}");
    static string State(int level,bool god=false,bool hidden=false,string exclude=null)
    {
        string rows=string.Join(",",AdminSession.Contract.Where(p=>level>0 && p.Key!=exclude)
            .Select(p=>$"{{\"command\":\"{p.Key}\",\"permission\":\"{p.Value}\"}}"));
        return $"{{\"level\":{level},\"actions\":[{rows}],\"invisible\":{(hidden?"true":"false")},\"invulnerable\":{(god?"true":"false")},\"unlimitedMp\":false,\"worldSettings\":false}}";
    }
    static void Protocol()
    {
        for(int i=0;i<4;i++)
        {
            var sent=new List<string>();
            var test=new AdminSession((_,line)=>sent.Add(line),_=>{},()=>1);
            test.Toggle();
            Check(!test.Open && sent.Single()=="1|1|admin","explicit open "+i);
            test.Receive(Reply(1,"admin",State(i),i==0?"denied":"ok"));
            Check(test.Open==(i>0) && test.Level==i && test.Can("access")== (i==3),"access level "+i);
            if(i!=3)continue;
            foreach(var pair in AdminSession.Contract)Check(test.Can(pair.Key),"advertised "+pair.Key);
            Check(!test.Can("ChangeRace") && !test.Can("ModifyQuest") && !test.Can("WorldSettings") && !test.Can("Maintenance") && !test.Can("PermanentSpawn"),"reserved actions");
            Check(!AdminSession.Valid("heal|kick") && !AdminSession.Valid("admin\n") && !AdminSession.Valid(new string('x',241)),"invalid request characters and length");
            test.Request("invul on");test.Request("invul on");
            Check(sent.Count==2 && !test.God,"pending toggle");
            test.Receive(Reply(3,"invul",State(3,true)));
            test.Receive(Reply(2,"mp",State(3,true)));
            Check(!test.God && test.Busy,"mismatched correlation");
            var confirm=Reply(2,"invul",State(3,true));
            test.Receive(confirm);var audit=test.LastId;
            Check(test.God && !test.Busy,"confirmed toggle");
            test.Request("coords");
            test.Receive(Reply(0,"permissions",State(3,false,true),"changed",Guid.Empty));
            Check(test.Hidden && !test.God && test.Busy && test.Can("teleport"),"chat update during pending");
            test.Receive(Reply(0,"permissions",State(3,true),"changed",Guid.Empty));
            Check(test.God && !test.Hidden && test.Busy,"reveal retains correlation");
            test.Receive(Reply(3,"coords","null","ok",audit));
            Check(test.Busy,"duplicate UUID");
            test.Receive(Reply(3,"coords","null","busy"));
            Check(!test.Busy && test.Status.Contains("busy"),"rejection");
            test.Receive(Reply(0,"permissions",State(2,false,false,"kick"),"changed",Guid.Empty));
            Check(test.Open && !test.Can("kick") && !test.Can("access"),"partial revocation");
            test.Request("admin");
            test.Receive(Reply(0,"permissions",State(0),"changed",Guid.Empty));
            test.Receive(Reply(4,"admin",State(3)));
            Check(!test.Open && !test.Can("admin"),"revocation wins over stale response");
            test.Toggle();int length=sent.Count;test.Tick(double.MaxValue);
            Check(!test.Open && !test.Busy && sent.Count==length,"legacy timeout no retry");
            test.Toggle();test.Receive(new byte[16385]);Check(test.Busy,"oversized response");
            test.Receive(Encoding.UTF8.GetBytes("{"));Check(!test.Open && !test.Busy,"malformed JSON fails closed");
            test.Toggle();test.Receive(Reply(7,"admin",State(3)));
            test.Request("kick Elara fixture");test.Close();test.Toggle();
            Check(!test.Open && test.Busy && sent.Last()=="1|8|kick Elara fixture","close preserves outstanding mutation");
            test.Dispose();test.Toggle();Check(!test.Busy,"disposed session");
        }
        var messages=new List<string>();
        var review=new AdminSession((_,__)=>{},messages.Add,()=>1){OwnerId=42};
        {
            review.Toggle();review.Receive(Reply(1,"admin",State(3)));
            review.Request("teleport territories 1");review.Receive(Reply(2,"teleport","{}"));
            Check(messages.Count==0,"catalog reads do not announce teleportation");
            foreach(string key in new[]{"history","logs","lowerlogs"})
                Check(!review.Can(key) && !review.Request(key) && review.Chat(key) && !review.Busy,"retired "+key);
            messages.Clear();
            review.BindRecovery(RecoveryDirectory,72);
            Check(!review.Request("xp "+new string('x',200)),"once prefix within length limit");
            review.Request("xp 42 1 fixture");
            Guid uuid=review.Operation;
            Check(uuid!=Guid.Empty && File.ReadAllText(Path.Combine(RecoveryDirectory,"gm-72.pending"))=="xp "+uuid,"persist before send");
            review.Receive(Reply(3,"xp","null","ok",Guid.NewGuid()));
            Check(review.Busy && !review.Request("xp 42 1 fixture"),"wrong receipt UUID and double click");
            review.Tick(double.MaxValue);
            Check(!review.Open && messages.Last().Contains(uuid.ToString()),"timeout retains UUID");
            review.Dispose();
            var writes=new List<string>();
            review=new AdminSession((_,line)=>writes.Add(line),messages.Add,()=>1);
            review.BindRecovery(RecoveryDirectory,72);
            Check(review.ReviewAction=="xp" && review.Operation==uuid && writes.Count==0,"reconnect without replay");
            review.Toggle();review.Receive(Reply(1,"admin",State(3)));
            Check(!review.Request("mp on") && !review.Request("status bad"),"uncertain write blocked and invalid UUID rejected");
            review.Request("status "+uuid);
            review.Receive(Reply(2,"status",Receipt(Guid.NewGuid(),"committed")));
            Check(review.Operation==uuid,"unrelated status cannot release");
            review.Request("status "+uuid);
            review.Receive(Reply(3,"status",Receipt(uuid,"unknown")));
            Check(review.Operation==uuid && !review.Request("spawn 1"),"unknown retains hold");
            review.Request("status "+uuid);review.Close();
            review.Receive(Reply(4,"status",Receipt(uuid,"committed")));
            Check(!review.Open && review.Operation==Guid.Empty && review.ReviewAction==null,"closed panel scoped recovery");
            Check(!File.Exists(Path.Combine(RecoveryDirectory,"gm-72.pending")) && writes.Count==4,"receipt removed without retry");
            review.Toggle();review.Receive(Reply(5,"admin",State(3)));
            review.Request("class 42 1 test");
            review.Receive(Reply(6,"class","null","skill-unverified",review.Operation));
            Check(messages.Last().Contains("could not be verified") && review.ReviewAction==null,"unverified is rejection not removal");
            review.Request("xp 42 1 Test");
            Check(writes.Last()=="1|7|once "+review.Operation+" xp 42 1 Test","exact once wire");
            review.Receive(Reply(7,"xp","null","busy",review.Operation));
            Check(review.Request("mp on") && writes.Last()=="1|8|mp on","confirmed failure unlocks and runtime remains unkeyed");
            review.Receive(Reply(8,"mp",State(3).Replace("\"unlimitedMp\":false","\"unlimitedMp\":true")));
            Check(review.FreeMp && messages.Last()=="Unlimited MP enabled.","confirmed MP feedback");
            review.Close();review.Receive(Reply(0,"permissions",State(3,true),"changed",Guid.Empty));
            Check(!review.Open && review.God && !review.FreeMp,"closed panel receives authoritative chat state");
            review.Toggle();review.Receive(Reply(9,"admin",State(3,false,true)));
            Check(review.Hidden && !review.God,"reopen uses new state");
        }
        review.Dispose();
        var typed=new AdminSession((_,__)=>{},messages.Add,()=>1);
        typed.Chat("additem 7 1001 1 Test");
        var typedId=typed.Operation;
        typed.Receive(Reply(1,"additem","null","duplicate",typedId));
        Check(typedId!=Guid.Empty && typed.ReviewAction=="additem","duplicate is not proof of commit");
        typed.Chat("status "+typedId);
        typed.Receive(Reply(2,"status",Receipt(typedId,"committed")));
        Check(!typed.Open && typed.Operation==Guid.Empty,"typed status resolves while closed");
        typed.Chat("additem 7 1001 1 Test");
        Check(!typed.Busy,"rapid typed duplicate suppressed");
        typed.Receive(Reply(0,"permissions",State(0),"changed",Guid.Empty));
        typed.Receive(Reply(0,"admin",State(3)));
        Check(!typed.Open && !typed.Can("admin"),"unsolicited stale open ignored");
        foreach(string outcome in new[]{"ok","busy","unconfirmed"})
        {
            messages.Clear();
            var closed=new AdminSession((_,__)=>{},messages.Add,()=>1){OwnerId=42};
            closed.Toggle();closed.Receive(Reply(1,"admin",State(3)));
            bool painted=false;
            closed.Request("additem 42 1001 1 Test",_=>painted=true,"Granted sword.");
            closed.Close();
            var answer=Reply(2,"additem","null",outcome,closed.Operation);
            closed.Receive(Reply(1,"additem"));closed.Receive(Reply(2,"xp"));
            Check(closed.Busy && messages.Count==0,"closed ignores mismatched "+outcome);
            closed.Receive(answer);closed.Receive(answer);
            Check(!closed.Open && !closed.Busy && !painted && messages.Single().StartsWith(outcome=="ok"?"Granted sword.":AdminSession.Error(outcome)),"closed feedback once "+outcome);
            Check((closed.ReviewAction!=null)==(outcome=="unconfirmed"),"closed uncertainty "+outcome);
            closed.Dispose();
        }
        for(int level=2;level>=0;level--)
        {
            messages.Clear();
            var demote=new AdminSession((_,__)=>{},messages.Add,()=>1);
            demote.Toggle();demote.Receive(Reply(1,"admin",State(3,true,true)));
            bool painted=false;
            demote.Request("access 7 "+level+" Test",_=>painted=true,"Access changed.");
            demote.Receive(Reply(0,"permissions",State(level,false,false,"access"),"changed",Guid.Empty));
            Check(demote.Level==level && demote.Busy && !demote.Can("access") && !demote.God && !demote.Hidden && !demote.FreeMp,"immediate reduction "+level);
            var result=Reply(2,"access",State(3,true,true),"ok",demote.Operation);
            demote.Receive(result);demote.Receive(result);
            Check(!painted && !demote.Busy && demote.Open==(level>0) && demote.Level==level && messages.Count(x=>x=="Access changed.")==1,"safe delayed self demotion "+level);
            Check(!demote.Request("access 7 3 Test") && !demote.Can("access"),"cannot regrant "+level);
            demote.Dispose();int count=messages.Count;
            demote.Receive(result);demote.Receive(Reply(0,"permissions",State(3),"changed",Guid.Empty));
            Check(!demote.Open && demote.Level==0 && messages.Count==count,"stale session isolated "+level);
        }
        var legacy=new AdminSession((_,__)=>{},_=>{},()=>1);
        legacy.Toggle();legacy.Receive(Reply(1,"invalid","null","unavailable",Guid.Empty));
        Check(!legacy.Open && !legacy.Busy,"inactive server");
        try{new ClientPacketReader(new MemoryStream(new byte[]{3,64,156,0})).ReadPacketAsync().GetAwaiter().GetResult();throw new Exception("length");}
        catch(InvalidDataException){Check(true,"156 byte ceiling");}
    }

    static void Capture(string file)
    {
        var texture=ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Dir+file+".png",texture.EncodeToPNG());
        Object.Destroy(texture);
    }
    public static IEnumerator Run(GameServerConnection connection,PublicMetadata metadata)
    {
        var gameView=typeof(UnityEditor.EditorWindow).Assembly.GetType("UnityEditor.GameView");
        var view=UnityEditor.EditorWindow.GetWindow(gameView);
        var index=gameView.GetProperty("selectedSizeIndex",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
        object original=index.GetValue(view);
        try
        {
            var run=Verify(connection,metadata);
            while(run.MoveNext())yield return run.Current;
        }
        finally {index.SetValue(view,original);Running=false;}
    }
    static IEnumerator Verify(GameServerConnection connection,PublicMetadata metadata)
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(Log,"Administration fixtures\n");
        Running=true;Protocol();
        void Size(int width)=>UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)width,(uint)(width*9/16),"Aetheia GM fixture");
        Size(1920);
        yield return null;yield return null;
        var wire=new MemoryStream();
        ClientPacket Packet(ushort type,string data)=>new(type,Encoding.UTF8.GetBytes(data));
        connection.enabled=true;
        connection.InstallSecure(new GameplayChannel(wire,wire),new List<ClientPacket>{
            Packet(7,"42|Tester||-27|0|36|0"),Packet(115,"1|0|42|1|-27|0|36|0")},new CharacterSummary{Id=42,Name="Tester",Race="Human",Gender="Male"},metadata,true);
        var bag=Object.FindAnyObjectByType<InventoryUI>();
        if(bag)bag.gameObject.SetActive(false);
        var cameraRig=Object.FindAnyObjectByType<CameraController>();
        if(cameraRig)cameraRig.transform.position=LocalPlayer.Instance.transform.position;
        void Open()=>connection.SendChatMessage(ChatType.General,"//admin");
        Open();
        byte[] frame=wire.ToArray();
        Check(frame.Length==13 && BitConverter.ToUInt16(frame,0)==11 && BitConverter.ToUInt16(frame,2)==155 &&
            Encoding.UTF8.GetString(frame,4,9)=="1|1|admin","chat to gameplay frame");
        var session=connection.Administration;
        var panel=connection.GetComponent<AdminPanel>();
        var dispatch=typeof(GameServerConnection).GetMethod("DispatchGameplay",BindingFlags.NonPublic|BindingFlags.Instance);
        void Feed(long seq,string key,string json)=>dispatch.Invoke(connection,new object[]{new ClientPacket(156,Reply(seq,key,json,"ok",AdminSession.Durable(key)?session.Operation:(Guid?)null))});
        Feed(1,"admin",State(3));
        yield return new WaitForSecondsRealtime(.6f);
        yield return new WaitForEndOfFrame();
        Check(panel.Visible,"authorized panel");
        RectTransform window=(RectTransform)typeof(AdminPanel).GetField("window",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(panel);
        Button Find(string key)=>window.parent.GetComponentsInChildren<Button>().LastOrDefault(b=>b.name==key);
        void Click(string key)
        {
            var button=Find(key);
            if(!button || !button.interactable)throw new Exception("Missing button "+key);
            button.onClick.Invoke();
            typeof(AdminPanel).GetMethod("LateUpdate",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(panel,null);
            Canvas.ForceUpdateCanvases();
        }
        void Input(string key,string value)=>window.parent.GetComponentsInChildren<TMP_InputField>().Single(t=>t.name==key).text=value;
        bool Has(string word)=>window.parent.GetComponentsInChildren<TMP_Text>().Any(t=>t.text.Contains(word));
        void Draw(){typeof(AdminPanel).GetMethod("LateUpdate",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(panel,null);Canvas.ForceUpdateCanvases();}
        void Grid(int rows)
        {
            var cells=window.GetComponentsInChildren<Button>().Where(b=>b.transform.parent==window && b.GetComponent<RectTransform>().anchoredPosition.y<=-59).ToArray();
            Check(cells.Length==rows*3 && cells.GroupBy(b=>b.GetComponent<RectTransform>().anchoredPosition.y).All(g=>g.Count()==3),"three columns x "+rows);
            Check(window.rect.width==334 && window.rect.height==88+27*rows,"compact bounds "+rows);
        }
        Grid(4);Check(Has("Unlimited MP OFF") && Has("Invincible OFF"),"power state labels");
        Check(Screen.width==1920 && Screen.height==1080,"native 1920 x 1080, got "+Screen.width+" x "+Screen.height);
        Capture("Main");
        Check(AdminPanel.ConsumesWheel(window.TransformPoint(new Vector3(8,-20))) && !AdminPanel.ConsumesWheel(new Vector2(1,1)),"wheel isolated to GM rectangle");
        Check(LocalPlayer.Instance.GetComponent<PlayerInputController>().Blocked(window.TransformPoint(new Vector3(30,-10))),"panel consumes pointer");
        var drag=window.GetComponentInChildren<DraggableWindow>();
        var ev=new PointerEventData(EventSystem.current){position=window.position};
        var before=window.anchoredPosition;drag.OnBeginDrag(ev);ev.position+=new Vector2(11,7);drag.OnDrag(ev);
        Check((window.anchoredPosition-before).magnitude>5,"drag header");
        window.anchoredPosition=before;
        Click("NPC");Grid(2);
        yield return new WaitForEndOfFrame();Capture("NPC");
        Click("Spawn");
        bool Sent(string cmd)=>System.Text.RegularExpressions.Regex.Replace(Encoding.UTF8.GetString(wire.ToArray()),@"\|once [0-9a-f-]{36} ","|").Contains(cmd);
        long seq=1;
        void Answer(string key,string data)
        {
            Check(session.Busy && Sent("1|"+(seq+1)+"|"+key),"pending "+key+" "+(seq+1));
            Feed(++seq,key,data);Draw();
            if(!session.Open)throw new Exception(session.Status+" at "+seq);
        }
        void Pick(string prefix)=>Click(window.parent.GetComponentsInChildren<Button>().First(b=>b.name.StartsWith(prefix,StringComparison.Ordinal)).name);
        const string empty="{\"page\":1,\"more\":false,\"rows\":[],\"total\":1,\"matches\":0}";
        const string wolf="{\"page\":1,\"more\":false,\"total\":1,\"matches\":1,\"rows\":[{\"id\":800,\"name\":\"White Wolf\",\"level\":14,\"type\":\"Monster\",\"supported\":true,\"spawn\":true,\"delete\":true,\"kill\":true,\"respawn\":true,\"inspect\":true}]}";
        Check(Sent("1|2|npcs list all id asc 1"),"spawn loads all automatically");
        Answer("npcs",wolf);
        Check(Has("Wolf") && Has("#800"),"NPC catalog");
        Input("query","White Wolf");Click("Search templates");
        Check(Sent("1|3|npcs list all id asc 1 White Wolf"),"multiword name search");
        Answer("npcs",empty);Check(Has("No matches."),"empty response clears rows");
        Input("query","800");Click("Search templates");Check(Sent("1|4|npcs list all id asc 1 800"),"template ID");
        Answer("npcs",empty);Input("query","");Click("Search templates");
        Check(Sent("1|5|npcs list all id asc 1"),"empty query restores all");Answer("npcs",empty);
        Click("NPC List");Check(Sent("1|6|npcs list all id asc 1"),"NPC list automatic");Answer("npcs",wolf);
        var popup=(RectTransform)window.parent.Find("Admin details");
        Check(popup && popup.GetComponentInChildren<DraggableWindow>() && popup.rect.width==426,"independent secondary window");
        yield return new WaitForEndOfFrame();Capture("Templates");
        Check(AdminPanel.ConsumesWheel(popup.TransformPoint(new Vector3(20,-35))) &&
            LocalPlayer.Instance.GetComponent<PlayerInputController>().Blocked(popup.TransformPoint(new Vector3(20,-35))),"secondary consumes wheel and click");
        Pick("#800");Check(Has("Selected template") && !session.Busy,"list to spawn without execution");
        void CloseDetail(){popup.GetComponentInChildren<Button>().onClick.Invoke();Draw();}
        CloseDetail();Check(!popup.gameObject.activeSelf && panel.Visible,"independent close");
        Click("Server");Check(Find("Announce") && Find("Online Players") && !Find("Admin Logs") && !Find("Check Status"),"server tab no historical controls");Check(window.rect.height==115,"compact server tab");yield return new WaitForEndOfFrame();Capture("Server");
        Click("Online Players");
        Answer("online","{\"page\":1,\"more\":false,\"rows\":[{\"name\":\"Elara\",\"sessionId\":500,\"level\":42}]}");
        Pick("Elara    /    Lv.");
        Answer("inspect","{\"id\":78,\"name\":\"Elara\"}");
        const string online="{\"id\":78,\"section\":\"general\",\"online\":true,\"content\":{\"name\":\"Elara\",\"race\":\"Human\",\"gender\":\"Female\",\"level\":42,\"classId\":1000,\"className\":\"Human Fighter\",\"access\":0,\"accountId\":62,\"xp\":80124,\"sp\":850,\"banned\":false,\"muteMs\":0,\"position\":{\"x\":1,\"y\":2,\"z\":3,\"rotationY\":0},\"guild\":{\"name\":\"Knights\",\"role\":\"Member\"},\"stats\":{\"might\":32,\"pAtk\":455},\"resources\":{\"hp\":833,\"mp\":205,\"cp\":180}}}",offline="{\"id\":78,\"section\":\"general\",\"online\":false,\"content\":{\"name\":\"Elara\",\"race\":\"Human\",\"gender\":\"Female\",\"level\":42,\"classId\":1000,\"className\":\"Human Fighter\",\"access\":0,\"accountId\":62,\"xp\":80124,\"sp\":850,\"banned\":false,\"muteMs\":0,\"position\":{\"x\":1,\"y\":2,\"z\":3,\"rotationY\":0},\"guild\":{\"name\":\"Knights\",\"role\":\"Member\"},\"stats\":null,\"resources\":null}}",self="{\"id\":42,\"section\":\"general\",\"online\":true,\"content\":{\"name\":\"Tester\",\"race\":\"Human\",\"gender\":\"Female\",\"level\":42,\"classId\":1000,\"className\":\"Human Fighter\",\"access\":3,\"accountId\":75,\"xp\":80124,\"sp\":850,\"banned\":false,\"muteMs\":0,\"position\":{\"x\":1,\"y\":2,\"z\":3,\"rotationY\":0},\"guild\":{\"name\":\"Knights\",\"role\":\"Member\"},\"stats\":{\"might\":32,\"pAtk\":455},\"resources\":{\"hp\":833,\"mp\":205,\"cp\":180}}}";
        Answer("character",online);
        Check(Has("Account #62") && Has("833") && Has("455"),"online profile");
        yield return new WaitForEndOfFrame();Capture("Profile");
        Click("Character");Grid(8);Check(Has("Target: Elara"),"pinned character");
        yield return new WaitForEndOfFrame();Capture("Character");
        Click("Set Level");Check(Find("Apply") && Has("Current level"),"online correction");
        Click("Inventory");
        const string bagJson="{\"id\":78,\"online\":true,\"section\":\"inventory\",\"content\":{\"page\":1,\"more\":false,\"rows\":[{\"objectId\":551,\"itemId\":1001,\"name\":\"Iron Sword\",\"quantity\":1,\"enchantLevel\":0,\"equipped\":true,\"slot\":\"Weapon\",\"protectedQuest\":false}]}}";
        Answer("character",bagJson);
        Check(Has("Iron Sword") && Has("551") && popup.GetComponentInChildren<WarehouseItemHover>(),"read-only inventory");
        yield return new WaitForEndOfFrame();Capture("Inventory");
        Click("Moderation");Input("reason","Fixture review");Click("Temporary ban");
        Check(Has("60 minutes") && Has("Elara") && Has("Account #62") && !session.Busy,"moderation review");
        Click("Cancel");Check(!session.Busy,"cancel");
        Click("Access Level");Check(Has("Current level"),"administrator role management");
        Click("Inspect");Click("Reload profile");Answer("character",offline);
        Check(Has("Offline: live"),"offline unavailable");
        Click("Give Item");Input("search","1001");Click("Search");
        Check(Has("Iron Sword") && Has("1 match"),"item search");
        popup.GetComponentInChildren<WarehouseItemHover>().GetComponent<Button>().onClick.Invoke();Draw();
        yield return new WaitForEndOfFrame();Capture("Items");
        Input("search","NoMatch");Draw();
        Check(!Find("Grant Iron Sword   #1001") && !session.Busy,"hidden item grant cleared on typing");
        Input("search","1001");Click("Search");Click("Entry");
        Pick("Category    /");Click("Currency");
        Check(!Find("Grant Iron Sword   #1001") && !Find("Entry"),"category excludes selected item");
        Pick("Category    /");Click("All");
        Check(!Find("Grant Iron Sword   #1001"),"cleared grant not restored by filter");
        Click("Entry");
        Input("reason","Fixture correction");Click("Grant Iron Sword   #1001");
        Check(Has("Elara") && Has("Fixture correction") && !session.Busy,"grant confirmation");
        Click("Confirm");Answer("character",offline);
        Check(Sent("|additem 78 1001 1 Fixture correction"),"identity preflight then grant");
        Answer("additem","null");Check(session.Busy && !Has("551"),"invalidate old inventory and refresh record");
        Answer("character",online);Answer("character",bagJson);
        Click("XP");Input("xp","80125");Input("reason","Fixture correction");Click("Apply");
        Check(Has("80125") && !session.Busy,"absolute XP preview");Click("Confirm");Answer("character",online);
        Check(Sent("|setxp 78 80125 Fixture correction"),"server absolute XP");Answer("setxp","{\"characterId\":78,\"online\":true,\"reselect\":false}");Answer("character",online);
        Click("Set Class");Check(Has("Class name or ID"),"class search");
        Click("Server");Check(!Find("World Settings") && !Find("Maintenance") && !Find("Server Status"),"world settings reserved");
        Click("Main");Click("Teleport");
        const string regions="{\"page\":1,\"total\":1,\"more\":false,\"rows\":[{\"key\":35,\"name\":\"West Reach\",\"count\":1,\"categories\":[]}]}";
        const string categories="{\"total\":1,\"rows\":[{\"category\":\"Town\",\"label\":\"Towns\",\"count\":1}]}";
        const string locations="{\"page\":1,\"matches\":1,\"more\":false,\"rows\":[{\"id\":88,\"name\":\"Test Location\",\"category\":\"Town\",\"territory\":\"West Reach\",\"territoryKey\":35,\"description\":\"Training square\",\"x\":10,\"y\":0,\"z\":5,\"rotation\":90,\"self\":true,\"character\":true}]}";
        const string detail="{\"id\":88,\"name\":\"Test Location\",\"category\":\"Town\",\"territory\":\"West Reach\",\"territoryKey\":35,\"description\":\"Training square\",\"x\":10,\"y\":0,\"z\":5,\"rotation\":90,\"self\":true,\"character\":true}";
        var regionPage=regions.Replace("\"more\":false","\"more\":true").Replace("\"total\":1","\"total\":51")
            .Replace("\"categories\":[]}]", "\"categories\":[]},"+string.Join(",",Enumerable.Range(101,9).Select(i=>"{\"key\":"+i+",\"name\":\"Region "+i+"\",\"count\":10,\"categories\":[]}"))+"]");
        Answer("teleport",regionPage);Answer("teleport",categories);Answer("teleport",locations);
        Check(Sent("|teleport categories all") && Sent("|teleport list all all 1"),"dynamic territories and categories");
        Pick("Territory /");Check(Has("Region 109") && Find("Next"),"ten territories and pagination");Pick("West Reach");Answer("teleport",categories);Answer("teleport",locations);
        Input("travelQuery","Test Location");Pick("Category    /");Pick("Towns (");
        Check(Sent("|teleport list 35 Town 1 Test Location"),"multiword and territory key");Answer("teleport",locations);
        Pick("#88");Answer("teleport",detail);Check(Has("Training square"),"destination info");
        yield return new WaitForEndOfFrame();Capture("Destinations");
        Click("Selected character");Input("reason","Travel assistance");Click("Teleport player");Click("Confirm");
        Check(Sent("|teleport character 78 88 Travel assistance"),"travel by stable character ID");
        Answer("teleport","{\"characterId\":78,\"destinationId\":88}");
        Pick("#88");Answer("teleport",detail);Click("Self");Click("Teleport self");Click("Confirm");
        Check(Sent("|teleport self 88"),"self destination ID");Answer("teleport","{\"characterId\":42,\"destinationId\":88}");
        Click("Coordinates");Input("X","1");Input("Y","2");Input("Z","3");Click("Teleport self");
        Check(Has("1 2 3") && !session.Busy,"separate coordinates");Click("Confirm");
        Check(Sent("|teleport 1 2 3"),"manual route");Answer("teleport","null");
        yield return new WaitForSecondsRealtime(10.1f);
        var actor=new GameObject("Fixture NPC").AddComponent<Npc>();
        actor.Initialize(8001,20000,"Keeper",default);
        TargetManager.Instance.SetTarget(actor);
        Click("NPC");Click("Inspect");
        const string keeper="{\"id\":8001,\"templateId\":20000,\"name\":\"Keeper\",\"type\":\"Merchant\",\"level\":1,\"positionX\":1,\"positionY\":2,\"positionZ\":3,\"isSpawned\":true,\"life\":null,\"hp\":null,\"generation\":4294967300,\"delete\":true,\"kill\":false,\"respawn\":false}";
        Answer("npc",keeper);
        Check(Has("Keeper") && Has("8001") && !Find("Kill without rewards"),"inspect selected NPC");
        Click("Delete runtime instance");
        Check(!Find("Main").interactable && Has("Keeper"),"destructive review blocks underlying controls");
        TargetManager.Instance.ClearTarget(false);Draw();Click("Confirm");
        Check(!session.Busy && !Find("Delete runtime instance") && !Sent("delete 8001"),"target changed before confirmation");
        Object.Destroy(actor.gameObject);
        Click("Spawn");Answer("npcs",wolf);Pick("#800");
        Input("spawnPos","5 6 7");Input("yaw","90");Check(Has("Selected template"),"spawn selection retained");
        yield return new WaitForEndOfFrame();Capture("Spawn");
        Click("Spawn at coordinates");Click("Confirm");
        Check(Sent("|spawn 800 5 6 7 1 90"),"explicit rotation");
        Answer("spawn","[8001]");
        Answer("npc","{\"id\":8001,\"templateId\":800,\"name\":\"White Wolf\",\"type\":\"Monster\",\"level\":1,\"positionX\":1,\"positionY\":2,\"positionZ\":3,\"isSpawned\":true,\"life\":null,\"hp\":100,\"generation\":4294967300,\"delete\":true,\"kill\":true,\"respawn\":false,\"maxHp\":100,\"dead\":false}");
        yield return new WaitForEndOfFrame();Capture("Runtime");
        Click("Kill without rewards");Click("Confirm");Check(Sent("|kill npc 8001 4294967300"),"generation kill");
        Answer("kill","null");Answer("npc","{\"id\":8001,\"templateId\":800,\"name\":\"White Wolf\",\"type\":\"Monster\",\"level\":1,\"positionX\":1,\"positionY\":2,\"positionZ\":3,\"isSpawned\":false,\"life\":null,\"hp\":null,\"generation\":4294967300,\"delete\":true,\"kill\":false,\"respawn\":true,\"dead\":true,\"pending\":true}");
        Click("Respawn retained monster");Click("Confirm");Check(Sent("|respawn 8001 4294967300"),"generation respawn");
        Answer("respawn","null");Answer("npc",keeper.Replace("4294967300","4294967301"));
        Click("Delete runtime instance");Click("Confirm");Check(Sent("|delete 8001 4294967301"),"new generation");
        session.Receive(Reply(++seq,"delete","null","stale"));Draw();
        Check(!session.Busy && !Find("Delete runtime instance"),"stale action clears and never retries");
        Input("entity","8001");Click("Look up runtime ID");Answer("npc",keeper.Replace("4294967300","null"));
        Check(!Find("Delete runtime instance"),"no generation no action");
        Click("Character");Check(Has("Target: Elara"),"NPC selection leaves character pinned");
        Click("Database");
        const string directory="{\"page\":1,\"total\":30,\"online\":1,\"matches\":11,\"more\":true,\"rows\":[{\"id\":78,\"name\":\"Elara\",\"race\":\"Human\",\"gender\":\"Female\",\"level\":42,\"classId\":1000,\"className\":\"Human Fighter\",\"access\":0,\"online\":true,\"lastLogin\":null}]}";
        Answer("directory",directory);Check(Has("Registered 30") && Has("Online 1"),"authorized counts");
        yield return new WaitForEndOfFrame();Capture("Database");
        Click("Next");Check(Sent("|directory all name asc 2"),"directory pagination");Answer("directory",directory.Replace("\"page\":1","\"page\":2"));
        Input("lookup","Ela");Pick("Status    /");Click("online");Check(Sent("|directory online name asc 1 Ela"),"partial online");Answer("directory",directory);
        Input("lookup","78");Pick("Status    /");Click("offline");Check(Sent("|directory offline name asc 1 78"),"offline ID");Answer("directory","{\"page\":1,\"total\":30,\"online\":1,\"matches\":0,\"more\":false,\"rows\":[]}");
        Check(Has("No results.") && Has("Target: Elara"),"refresh keeps selected ID");
        Click("Select Self");Answer("character",self);
        Click("SP");Input("sp","0");Input("reason","Test reset");Click("Apply");Click("Confirm");Answer("character",self);
        Check(Sent("|setsp 42 0 Test reset"),"level 3 self SP zero");
        Answer("setsp","{\"characterId\":42,\"online\":true,\"reselect\":false}");Answer("character",self);
        Click("Rename");Input("rename","Renamed");Input("reason","Testing rename");Click("Rename");
        Check(Has("Fresh login required"),"rename warning");Click("Confirm");Answer("character",self);
        Answer("rename","{\"characterId\":42,\"online\":true,\"reselect\":true}");Check(!Has("Target: Tester"),"self rename clears invalid identity");
        Click("Inventory");Answer("directory",directory);Pick("Elara  #78");Answer("character",online);
        Check(session.Busy && Sent("1|"+(seq+1)+"|character 78 inventory 1"),"resume original action");
        Answer("character",bagJson);popup.GetComponentInChildren<WarehouseItemHover>().GetComponent<Button>().onClick.Invoke();Draw();
        Input("reason","Fixture removal");Click("Unequip and remove");Check(Has("unequip"),"explicit removal");Click("Confirm");Answer("character",online);
        Check(Sent("|removeitem 78 551 1 unequip Fixture removal"),"remove by instance");
        Answer("removeitem","{\"characterId\":78,\"online\":true,\"reselect\":false}");Answer("character",online);Answer("character",bagJson);
        yield return new WaitForSecondsRealtime(10.1f);
        Click("Equipment");Answer("character","{\"id\":78,\"section\":\"equipment\",\"online\":true,\"content\":{\"page\":1,\"more\":false,\"rows\":[{\"objectId\":551,\"itemId\":1001,\"name\":\"Iron Sword\",\"quantity\":1,\"enchantLevel\":0,\"equipped\":true,\"slot\":\"Weapon\",\"protectedQuest\":false}]}}");Check(Has("Weapon"),"equipment page");
        Click("Warehouse");Answer("character","{\"id\":78,\"section\":\"warehouse\",\"online\":true,\"content\":{\"page\":1,\"more\":false,\"rows\":[{\"objectId\":551,\"itemId\":1001,\"name\":\"Iron Sword\",\"quantity\":1,\"enchantLevel\":0,\"equipped\":false,\"slot\":\"None\",\"protectedQuest\":false}]}}");Check(Has("551"),"warehouse page");
        Click("Quests");Answer("character","{\"id\":78,\"section\":\"quests\",\"online\":true,\"content\":{\"page\":1,\"more\":false,\"rows\":[{\"questId\":5,\"stage\":2,\"status\":\"Completed\",\"variablesJson\":\"{}\"}]}}");Check(Has("Completed"),"quests page");
        Click("Effects");Answer("character","{\"id\":78,\"section\":\"effects\",\"online\":true,\"content\":{\"page\":1,\"more\":false,\"rows\":[{\"kind\":\"abnormal\",\"skillId\":10200,\"remainingMs\":null}]}}");Check(Has("abnormal"),"effects page");
        Click("Skills");Answer("character","{\"id\":78,\"section\":\"skills\",\"online\":true,\"content\":{\"page\":1,\"more\":false,\"rows\":[{\"id\":10205,\"root\":10205,\"name\":\"Fixture\",\"rank\":1,\"permanent\":true,\"automatic\":false,\"temporary\":true,\"effective\":true}]}}");Check(Has("temporary"),"skills page");
        int skillId=metadata.Skills.Keys.First();
        Click("Give Skill");Input("skillSearch",skillId.ToString());Click("Search");Click("Entry");
        yield return new WaitForEndOfFrame();Capture("GrantSkill");
        bool SkillAction()=>popup.GetComponentsInChildren<Button>().Any(btn=>btn.name=="Give Skill");
        Input("skillSearch","NoMatch");Draw();
        Check(!SkillAction() && !Find("Entry"),"hidden skill grant cleared on typing");
        Input("skillSearch",skillId.ToString());Click("Search");Click("Entry");
        Check(SkillAction(),"visible skill selected again");
        Input("reason","Training fixture");Click("Give Skill");Click("Confirm");Answer("character",online);
        Check(Sent("|grantskill 78 "+skillId+" Training fixture"),"grant concrete skill");
        Answer("grantskill","null");Answer("character",online);
        var skillsJson="{\"id\":78,\"section\":\"skills\",\"online\":true,\"content\":{\"page\":1,\"more\":false,\"rows\":[{\"id\":"+skillId+",\"root\":"+skillId+",\"name\":\"Fixture\",\"rank\":1,\"permanent\":true,\"automatic\":false,\"temporary\":false,\"effective\":true}]}}";
        Answer("character",skillsJson);
        Input("ownedSkill","NoMatch");Click("Filter this page");Check(!Find("Entry") && Has("No skill matches"),"skill page filtering");
        Input("ownedSkill",skillId.ToString());Click("Filter this page");Check(Find("Entry"),"skill page ID lookup");Click("Clear filter");
        yield return new WaitForEndOfFrame();Capture("Skills");
        Click("Entry");Click("Give Skill");
        Check(!SkillAction(),"removal selection cannot become a grant");
        Click("Skills");Answer("character",skillsJson);
        Click("Entry");Input("reason","Undo fixture");Click("Remove Skill");Click("Confirm");Answer("character",online);
        Check(Sent("|removeskill 78 "+skillId+" Undo fixture"),"remove permanent skill");
        Answer("removeskill","null");Answer("character",online);Answer("character",skillsJson.Replace("true,\"automatic","false,\"automatic"));
        Check(!Find("Entry"),"no removal of non-permanent skill");
        Click("Change Sex");Input("reason","Test identity");Click("Change gender");Click("Confirm");Answer("character",online);
        Check(Sent("|gender 78 Male Test identity"),"gender ID request");Answer("gender","{\"characterId\":78,\"online\":true,\"reselect\":false}");Answer("character",online.Replace("Female","Male"));
        Click("Set Class");Input("classFilter","Paladin");Click("Filter classes");
        Input("reason","Fixture branch");Pick("Paladin   #1010");Click("Confirm");Answer("character",online);
        Check(Sent("|class 78 1010 Fixture branch"),"active class by ID");
        Answer("class","null");Answer("character",online.Replace("Human Fighter","Paladin").Replace("\"classId\":1000","\"classId\":1010"));
        Check(Has("Paladin"),"profile refresh after class mutation");
        yield return new WaitForSecondsRealtime(10.1f);
        Check(session.Request("class 78 1010 Test"),"class validation request");
        session.Receive(Reply(++seq,"class","null","skill-unverified",session.Operation));Draw();
        Check(session.Busy && Sent("1|"+(seq+1)+"|character 78 general"),"unverified class requests inspection");
        Answer("character",online);Answer("character",skillsJson);
        Check(!session.Busy && Has("Fixture"),"unverified refreshes authoritative skill list");
        Click("Database");Check(Sent("|directory offline name asc 1 78"),"directory filters retained after edit");Answer("directory",directory);
        var lookup=popup.GetComponentsInChildren<TMP_InputField>().Single(f=>f.name=="lookup");
        lookup.text="Ela";Check(!session.Busy,"no per-key directory traffic");
        lookup.onSubmit.Invoke("Ela");Draw();Check(session.Busy && Sent("|directory offline name asc 1 Ela"),"Enter submits page one");Answer("directory",directory);
        Click("Clear search");Answer("directory",directory);
        Click("Skills");Answer("character",skillsJson);
        Input("ownedSkill","Fixture");Click("Search permanent skills");
        for(int i=1;i<=4;i++)
            Answer("character",skillsJson.Replace("\"page\":1","\"page\":"+i).Replace("\"more\":false","\"more\":true").Replace("\"permanent\":true","\"permanent\":false"));
        Check(Has("Partial results") && !Find("Entry") && !session.Busy,"four-page cap and temporary omission");
        Click("Continue search");Answer("character",skillsJson.Replace("\"page\":1","\"page\":5"));
        Check(Find("Entry") && Has("Reached last page"),"permanent skill on fifth page");
        Click("Back to page");Click("Set Level");Click("Back");Answer("character",skillsJson);
        Check(Has("Refresh Skills"),"inspection restored on Back");
        Click("Main");Click("Teleport");
        Check(Sent("1|"+(seq+1)+"|teleport list 35 Town 1 Test Location"),"teleport filters retained");
        Answer("teleport",locations);Pick("Territory /");Click("All Territories");
        var allCategories=new[]{"Town","Village","HuntingZone","Dungeon","RaidZone","Castle","World"};
        Answer("teleport","{\"total\":500,\"rows\":["+string.Join(",",allCategories.Select(c=>"{\"category\":\""+c+"\",\"label\":\""+c+"\",\"count\":"+(c=="Town"?80:70)+"}"))+"]}");
        string block=string.Join(",",Enumerable.Range(100,5).Select(i=>"{\"id\":"+i+",\"name\":\"Town "+i+"\",\"territory\":\"West Reach\"}"));
        string many="{\"page\":1,\"matches\":500,\"more\":true,\"rows\":["+block+"]}";
        Answer("teleport",many);Check(Has("Matches 500") && Find("Next"),"large destination page");
        Pick("Category    /");Check(Has("HuntingZone (70)") && Has("World (70)"),"all seven categories with counts");Pick("Category    /");
        Click("Next");Answer("teleport",many.Replace("\"page\":1","\"page\":2"));
        Check(Has("Page 2"),"destination second page");
        Click("Character");Click("Database");Answer("directory",directory);Pick("Status    /");Click("all");Answer("directory",directory);
        foreach(int w in new[]{2560,1600,1280,1920})
        {
            Size(w);
            for(int retry=0;retry<12 && Screen.width!=w;retry++)yield return null;
            yield return null;yield return new WaitForEndOfFrame();
            Check(Screen.width==w && Screen.height==w*9/16,"native size "+w+" actual "+Screen.width);
            foreach(var rect in new[]{window,popup})
            {
                var bounds=new Vector3[4];rect.GetWorldCorners(bounds);
                Check(bounds.All(c=>c.x>=0 && c.y>=0 && c.x<=Screen.width && c.y<=Screen.height),"window bounds "+w);
            }
            Check(window.position.x+window.rect.width<=popup.position.x ||
                popup.position.x+popup.rect.width<=window.position.x,"distinct panels after resize "+w);
            Capture("Database"+w);
        }
        Click("Set Level");Input("level","99");Input("reason","Fixture test");Click("Apply");
        Check(Find("Confirm") && !session.Busy,"pending review before Escape");
        var escape=typeof(AdminPanel).GetMethod("Escape",BindingFlags.NonPublic|BindingFlags.Instance);
        escape.Invoke(panel,null);Draw();
        Check(!session.Busy && Find("Apply") && !Find("Confirm"),"Escape cancels review without sending");
        Click("Database");Answer("directory",directory);
        Click("Clear selection");Answer("directory",directory);Check(!Has("Target: Elara"),"explicit clear");
        Click("Database");CloseDetail();Answer("directory",directory);Check(!popup.gameObject.activeSelf,"closed directory ignores late page");
        var lastPosition=window.anchoredPosition;Open();Check(!panel.Visible && !session.Open,"command closes");
        Open();Feed(++seq,"admin",State(3));Draw();
        Check(lastPosition==window.anchoredPosition,"position retained after reopen");
        yield return new WaitForSecondsRealtime(10.1f);
        Check(session.Request("xp 78 1 Fixture"),"submit uncertain fixture once");
        Guid uncertainId=session.Operation;
        session.Receive(Reply(++seq,"xp","null","unconfirmed",uncertainId));Draw();
        Open();Answer("admin",State(3));
        Click("Server");Click("Check Status");
        Check(Sent("|status "+uncertainId),"status uses original UUID");
        Answer("status",Receipt(uncertainId,"unknown"));
        Check(session.ReviewAction=="xp" && !session.Request("additem 78 1 1 Test"),"unknown retains write lock");
        Click("Check Status");Answer("status",Receipt(uncertainId,"committed"));
        Check(session.ReviewAction==null && !session.Busy,"committed clears stale inspection");
        Check(Encoding.UTF8.GetString(wire.ToArray()).Split(new[]{" xp 78 1 Fixture"},StringSplitOptions.None).Length==2,"no duplicate XP");
        window.anchoredPosition=new Vector2(99999,-99999);Draw();
        var corners=new Vector3[4];window.GetWorldCorners(corners);
        Check(corners.All(c=>c.x>=0 && c.y>=0 && c.x<=Screen.width && c.y<=Screen.height),"screen clamp");
        session.Receive(Reply(0,"permissions",State(1,false,false,"kill"),"changed",Guid.Empty));Draw();
        Check(!Find("Kill Target") && Has("Lv.1"),"revoked grid action disappears");
        Click("Character");Check(!Find("Access Level") && Find("Database"),"access hidden on lower level");
        session.Receive(Reply(0,"permissions",State(0),"changed",Guid.Empty));
        Check(!panel.Visible,"permission notification closes window");
        var chat=ChatManager.Instance;
        var content=(RectTransform)typeof(ChatManager).GetField("_combatContent",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(chat);
        var incident=Guid.NewGuid();
        long size=wire.Length;
        foreach(string outcome in new[]{"Skill removed successfully.","Correction pending.","Automatic correction failed.","Automatic correction could not be confirmed. Recovery required.","No correction reported."})
        {
            string notice="[Suspicious] Character Tester possessed unauthorized skill 97003. "+outcome+" ["+incident+"]";
            dispatch.Invoke(connection,new object[]{Packet(25,"61|"+notice)});
            var row=content.GetChild(content.childCount-1).GetComponent<TMP_Text>();
            Check(!panel.Visible && !row.richText && row.text==notice,"private System Chat UUID "+outcome);
        }
        Check(wire.Length==size,"notifications never rebroadcast");
        connection.enabled=false;
        Check(!content.GetComponentsInChildren<TMP_Text>().Any(t=>t.text.Contains(incident.ToString())),"private rows cleared at disconnect");
        Check(!session.Open && connection.Administration==null,"disconnect cleanup");
        Running=false;File.AppendAllText(Log,"PASS\n");
    }
}
#endif
