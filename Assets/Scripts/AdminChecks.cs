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
            var test=new AdminSession((_,line)=>sent.Add(line),_=>{});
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
        var legacy=new AdminSession((_,__)=>{},_=>{});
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
    const string Info="\"id\":78,\"name\":\"Elara\",\"race\":\"Human\",\"gender\":\"Female\",\"classId\":0,\"level\":42,\"experience\":80124,\"skillPoints\":850,\"access\":0,\"banned\":false,\"muteMs\":0";
    const string Online="{"+Info+",\"account\":62,\"online\":true,\"stats\":{\"might\":32,\"pAtk\":455},\"hp\":833,\"mp\":205,\"cp\":180,\"effects\":[],\"abnormals\":[],\"buffs\":[]}";
    const string Offline="{"+Info+",\"accountId\":62,\"online\":false}";
    public static IEnumerator Run(GameServerConnection connection,PublicMetadata metadata)
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(Log,"Administration fixtures\n");
        Running=true;Protocol();
        var wire=new MemoryStream();
        ClientPacket Packet(ushort type,string data)=>new(type,Encoding.UTF8.GetBytes(data));
        connection.enabled=true;
        connection.InstallSecure(new GameplayChannel(wire,wire),new List<ClientPacket>{
            Packet(7,"42|Tester||-27|0|36|0"),Packet(115,"1|0|42|1|-27|0|36|0")},new CharacterSummary{Name="Tester",Race="Human",Gender="Male"},metadata,true);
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
        void Feed(long seq,string key,string json)=>dispatch.Invoke(connection,new object[]{new ClientPacket(156,Reply(seq,key,json))});
        Feed(1,"admin",State(3));
        yield return new WaitForSecondsRealtime(.6f);
        yield return new WaitForEndOfFrame();
        Check(panel.Visible,"authorized panel");
        RectTransform window=(RectTransform)typeof(AdminPanel).GetField("window",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(panel);
        Button Find(string key)=>window.parent.GetComponentsInChildren<Button>().FirstOrDefault(b=>b.name==key);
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
        Capture("Main");
        Check(LocalPlayer.Instance.GetComponent<PlayerInputController>().Blocked(window.TransformPoint(new Vector3(30,-10))),"panel consumes pointer");
        var drag=window.GetComponentInChildren<DraggableWindow>();
        var ev=new PointerEventData(EventSystem.current){position=window.position};
        var before=window.anchoredPosition;drag.OnBeginDrag(ev);ev.position+=new Vector2(11,7);drag.OnDrag(ev);
        Check((window.anchoredPosition-before).magnitude>5,"drag header");
        window.anchoredPosition=before;
        Click("NPC");Grid(2);
        yield return new WaitForEndOfFrame();Capture("NPC");
        Click("Spawn");
        bool Sent(string cmd)=>Encoding.UTF8.GetString(wire.ToArray()).Contains(cmd);
        Check(Sent("1|2|npcs all 1"),"spawn loads all automatically");
        Feed(2,"npcs","{\"page\":1,\"more\":false,\"rows\":[{\"id\":800,\"name\":\"Wolf\",\"type\":\"Monster\"}]}");Draw();
        Check(Has("Wolf") && Has("#800"),"NPC catalog");
        Input("query","Wolf");Click("Search templates");
        Check(Sent("1|3|npcs Wolf 1"),"name search");
        const string empty="{\"page\":1,\"more\":false,\"rows\":[]}";
        Feed(3,"npcs",empty);Draw();Check(Has("No matches."),"empty response clears rows");
        Input("query","800");Click("Search templates");Check(Sent("1|4|npcs 800 1"),"template ID");
        Feed(4,"npcs",empty);Draw();Input("query","");Click("Search templates");
        Check(Sent("1|5|npcs all 1"),"empty query restores all");Feed(5,"npcs",empty);Draw();
        Click("NPC List");Check(Sent("1|6|npcs all 1"),"NPC list automatic");Feed(6,"npcs",empty);Draw();
        var popup=(RectTransform)window.parent.Find("Admin details");
        Check(popup && popup.GetComponentInChildren<DraggableWindow>() && popup.rect.width==426,"independent secondary window");
        popup.GetComponentInChildren<Button>().onClick.Invoke();Draw();
        Check(!popup.gameObject.activeSelf && panel.Visible,"independent close");
        Click("Server");Grid(1);yield return new WaitForEndOfFrame();Capture("Server");
        Click("Online Players");
        Feed(7,"online","{\"page\":1,\"more\":false,\"rows\":[{\"name\":\"Elara\",\"sessionId\":500,\"level\":42}]}");Draw();
        Click("Elara    /    Lv. 42    /    Session 500");
        Feed(8,"inspect",Online);Draw();
        Check(Has("Account #62") && Has("833") && Has("455"),"online profile");
        yield return new WaitForEndOfFrame();
        Click("Character");Grid(8);Check(Has("Target: Elara"),"pinned character");
        yield return new WaitForEndOfFrame();Capture("Character");
        Click("Set Level");Check(!Find("Apply") && Has("logout"),"offline-only changes");
        Click("Inventory");
        Feed(9,"inventory","{\"page\":1,\"more\":false,\"rows\":[{\"objectId\":551,\"itemId\":1001,\"quantity\":1,\"slot\":\"Weapon\",\"enchantLevel\":0}]}");Draw();
        Check(Has("Iron Sword") && Has("551") && window.parent.GetComponentInChildren<WarehouseItemHover>(),"read-only inventory");
        Click("Ban");Input("reason","Fixture review");Click("Temporary ban");
        Check(Has("60 minutes") && Has("Elara") && Has("Account #62") && !session.Busy,"moderation review");
        Click("Cancel");Check(!session.Busy,"cancel");
        Click("Access Level");Check(Has("Current level"),"administrator role management");
        Click("Add Item");Click("Load offline record");Feed(10,"record",Offline);Draw();
        Click("Add Item");Input("search","1001");Click("Search");
        Check(Has("Iron Sword") && Has("1 matches"),"item search");
        window.parent.GetComponentInChildren<WarehouseItemHover>().GetComponent<Button>().onClick.Invoke();Draw();
        Input("reason","Fixture correction");Click("Grant Iron Sword   #1001");
        Check(Has("Elara") && Has("Fixture correction") && !session.Busy,"grant confirmation");
        Click("Confirm");Feed(11,"record",Offline);
        Check(Encoding.UTF8.GetString(wire.ToArray()).Contains("1|12|additem 78 1001 1 Fixture correction"),"identity preflight then grant");
        Feed(12,"additem","null");Draw();
        Check(session.Busy && !Has("551"),"invalidate old inventory and refresh record");
        Feed(13,"record",Offline);Draw();
        Click("Set XP");Input("xp","80125");Input("reason","Fixture correction");Click("Apply");
        Check(Has("80124 to 80125") && !session.Busy,"absolute XP preview");Click("Cancel");
        Click("Set Class");Check(Has("Class name or ID"),"class search");
        Click("Server");
        Check(!Find("World Settings") && !Find("Maintenance") && !Find("Server Status"),"world settings reserved");
        Click("Main");Click("Teleport");Input("X","1");Input("Y","2");Input("Z","3");Click("Teleport self");
        Check(Has("1 2 3") && !session.Busy,"separate coordinates");Click("Cancel");
        var actor=new GameObject("Fixture NPC").AddComponent<Npc>();
        actor.Initialize(8001,20000,"Keeper",default);
        TargetManager.Instance.SetTarget(actor);
        Click("NPC");Click("Inspect");
        Feed(14,"npc","{\"id\":8001,\"templateId\":20000,\"name\":\"Keeper\",\"type\":\"Merchant\",\"level\":1,\"positionX\":1,\"positionY\":2,\"positionZ\":3,\"isSpawned\":true,\"life\":null,\"hp\":null}");Draw();
        Check(Has("Keeper") && Has("8001") && !Find("Kill without rewards"),"inspect selected NPC");
        Click("Delete runtime instance");
        Check(!Find("Main").interactable && Has("Keeper"),"destructive review blocks underlying controls");
        TargetManager.Instance.ClearTarget(false);Draw();Click("Confirm");
        Check(!session.Busy && !Find("Delete runtime instance") && !Encoding.UTF8.GetString(wire.ToArray()).Contains("delete 8001"),"target changed before confirmation");
        Object.Destroy(actor.gameObject);
        var lastPosition=window.anchoredPosition;Open();Check(!panel.Visible && !session.Open,"command closes");
        Open();Feed(15,"admin",State(3));Draw();
        Check(lastPosition==window.anchoredPosition,"position retained after reopen");
        window.anchoredPosition=new Vector2(99999,-99999);Draw();
        var corners=new Vector3[4];window.GetWorldCorners(corners);
        Check(corners.All(c=>c.x>=0 && c.y>=0 && c.x<=Screen.width && c.y<=Screen.height),"screen clamp");
        session.Receive(Reply(0,"permissions",State(1,false,false,"kill"),"changed",Guid.Empty));Draw();
        Check(!Find("Kill Target") && Has("Lv.1"),"revoked grid action disappears");
        Click("Character");Check(!Find("Access Level") && Find("Select Player"),"access hidden on lower level");
        session.Receive(Reply(0,"permissions",State(0),"changed",Guid.Empty));
        Check(!panel.Visible,"permission notification closes window");
        connection.enabled=false;
        Check(!session.Open && connection.Administration==null,"disconnect cleanup");
        Running=false;File.AppendAllText(Log,"PASS\n");
    }
}
#endif