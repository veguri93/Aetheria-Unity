#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Reflection;
using Kind=WorldPointer.Kind;
using Object=UnityEngine.Object;

internal static class MouseChecks
{
    const string Log="Builds/Mouse/checks.txt";
    static int count;
    static void Check(bool ok,string label)
    {
        if(!ok) throw new Exception(label);
        File.AppendAllText(Log,++count+" "+label+"\n");
    }
    static T Field<T>(object host,string field)=>(T)host.GetType().GetField(field,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(host);
    static ClientPacket Packet(ushort id,string data)=>new(id,Encoding.UTF8.GetBytes(data));
    static void Feed(ushort id,string data)=>ClientPacketHandler.Handle(Packet(id,data));
    internal static void Run(GameServerConnection c,InventoryUI inventory)
    {
        Directory.CreateDirectory("Builds/Mouse");
        File.WriteAllText(Log,"Isolated mouse interactions\n");
        Check(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path=="Assets/_Recovery/0.unity","playable scene");
        foreach(Kind kind in Enum.GetValues(typeof(Kind)))
        {
            var texture=WorldPointer.Texture(kind);
            Check(texture && texture.width==32 && texture.height==32 && texture.isReadable && texture.mipmapCount==1,kind+" 32x32 readable");
            var importer=(TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture));
            Check(importer.textureType==TextureImporterType.Cursor && importer.textureCompression==TextureImporterCompression.Uncompressed &&
                  texture.filterMode==FilterMode.Point && texture.GetPixels32().Any(p=>p.a==0) && texture.GetPixels32().Any(p=>p.a>200),kind+" transparent cursor");
            Check(WorldPointer.Hotspot==Vector2.one,kind+" hotspot");
        }
        var manager=GroundItemManager.Instance;
        var input=LocalPlayer.Instance.GetComponent<PlayerInputController>();
        Check(input && manager,"scene wiring");
        manager.Spawn(7001,2003,2,Vector3.zero);
        Check(!manager.Find(7001),"protected ground transfer blocked");
        c.enabled=false;
        void Enter()
        {
            c.enabled=true;
            var wire=new MemoryStream();
            c.InstallSecure(new GameplayChannel(wire,wire),new System.Collections.Generic.List<ClientPacket>{
                Packet(7,"42|Drama||0|500|4|0"),Packet(115,"1|0|42|1|0|500|4|0")},
                new CharacterSummary{Name="Drama",Race="Human",Gender="Male"});
        }
        Enter();
        Vector2 center=new Vector2(Screen.width/2f,Screen.height/2f);
        void Point(Component target)=>WorldPointer.Show(target,center);
        var origin=new Vector3(10000,10000,10000);
        GameObject Actor(float z)
        {
            var obj=new GameObject("Ray fixture",typeof(BoxCollider));
            obj.transform.position=origin+Vector3.forward*z;
            return obj;
        }
        var floor=Actor(1);
        var monster=Actor(4).AddComponent<Monster>();
        monster.SetObjectId(7707);
        var npc=Actor(6).AddComponent<Npc>();
        foreach(var type in new[]{NpcType.Merchant,NpcType.Trainer,NpcType.Teleporter,NpcType.QuestNpc,NpcType.WarehouseKeeper})
        {
            npc.Initialize(7708,20000,"NPC",type);
            Point(npc);
            Check(WorldPointer.Current==Kind.Talk,"talk "+type);
        }
        var remote=Actor(9).AddComponent<RemotePlayer>();
        Point(remote);
        Check(WorldPointer.Current==Kind.Default,"selection only for remote player");
        var ray=new Ray(origin,Vector3.forward);
        Physics.SyncTransforms();
        var nearest=input.Resolve(ray,out _);
        Point(nearest);
        Check(nearest==monster && WorldPointer.Current==Kind.Attack,"near monster ahead of NPC, terrain fallback");
        monster.SetServerHealth(0,100);
        Point(monster);
        Check(WorldPointer.Current==Kind.Default,"dead monster");
        monster.gameObject.SetActive(false);
        Check(input.Resolve(ray,out _)==npc,"next live target after removal");
        npc.gameObject.SetActive(false);
        remote.gameObject.SetActive(false);
        Check(!input.Resolve(ray,out var point) && point.HasValue,"ordinary movement fallback");
        var log=Field<RectTransform>(ChatManager.Instance,"_combatContent");
        int before=log.childCount;
        Feed(28,"721|5001|20|10000|10000|10002");
        Feed(28,"722|1002|1|10000|10000|10003");
        Feed(28,"723|5114|125|10000|10000|10005");
        Feed(28,"724|5000|10000|10000|10006");
        Check(!manager.Find(724) && ItemTooltipUI.StackLabel("Ore",null)=="Ore","missing quantity never invented");
        Physics.SyncTransforms();
        var iron=manager.Find(721);
        Check(iron && iron.Quantity==20 && input.Resolve(ray,out _)==iron,"packet 28 and closest drop collider");
        Point(iron);
        var tip=ItemTooltipUI.Instance;
        var panel=Field<RectTransform>(tip,"groundPanel");
        var label=Field<TMP_Text>(tip,"groundLabel");
        var icon=Field<Image>(tip,"groundIcon");
        Check(WorldPointer.Current==Kind.Pickup && panel.gameObject.activeSelf,"immediate pickup hover");
        Check(label.text=="Iron Ore ×20" && icon.sprite==inventory.ItemVisuals.DisplayItem(5001).Icon,"ground quantity and registry icon");
        Point(iron);
        Check(Field<RectTransform>(tip,"groundPanel")==panel && WorldPointer.Hovered==iron,"reuse same hover");
        Check(!panel.GetComponent<CanvasGroup>().blocksRaycasts && panel.GetComponentsInChildren<Graphic>().All(g=>!g.raycastTarget),"nonblocking panel");
        Point(manager.Find(722));
        Check(label.text=="Steelpoint","switch drops, no quantity one");
        foreach(var corner in new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right})
        {
            WorldPointer.Show(manager.Find(723),Vector2.Scale(corner,new Vector2(Screen.width,Screen.height)));
            Canvas.ForceUpdateCanvases();
            var bounds=new Vector3[4];panel.GetWorldCorners(bounds);
            Check(bounds[0].x>=0 && bounds[0].y>=0 && bounds[2].x<=Screen.width && bounds[2].y<=Screen.height,"edge "+corner);
        }
        Check(label.text=="Greater Weapon Empowerment Scroll (T5) ×125" && !label.isTextTruncated &&
              label.textInfo.lineCount>1 && label.preferredHeight<=label.rectTransform.rect.height+1,"long wrapped name");
        var overlay=new GameObject("UI blocker",typeof(RectTransform),typeof(Image));
        overlay.transform.SetParent(panel.parent,false);
        Canvas.ForceUpdateCanvases();
        Check(input.Blocked(center),"UI priority");
        input.Hover(center);
        Check(WorldPointer.Current==Kind.Default && !panel.gameObject.activeSelf,"UI clears hover");
        Object.Destroy(overlay);
        Point(iron);
        Point(null);
        Check(WorldPointer.Current==Kind.Default && !panel.gameObject.activeSelf,"exit clears panel");
        Point(manager.Find(723));
        Feed(29,"723");
        Check(!manager.Find(723) && !panel.gameObject.activeSelf && WorldPointer.Current==Kind.Default,"other pickup or expiry");
        Point(iron);
        Feed(24,"92,5001,87,None,False,None,EtcItem,0,0,0,0,True,True");
        Check(log.childCount==before && label.text=="Iron Ore ×20","inventory quantity never drives ground feedback");
        Feed(25,"10|Iron Ore");
        TMP_Text Last()=>log.GetChild(log.childCount-1).GetComponent<TMP_Text>();
        Check(Last().text.Contains("failed") && manager.Find(721),"reject retains orb");
        before=log.childCount;
        Feed(29,"721");
        Check(log.childCount==before && !panel.gameObject.activeSelf,"removal alone is silent");
        Feed(25,"9|20 Iron Ore");
        Check(log.childCount==before+1 && Last().text=="You picked up Iron Ore ×20." && !Last().richText,"one committed stack message");
        Feed(25,"9|Steelpoint");
        Check(Last().text=="You picked up Steelpoint." && manager.Find(722),"single confirmation never removes drop");
        Feed(25,"47|Luna|20 Iron Ore");
        Check(Last().text.StartsWith("Luna picked up "),"party recipient distinct");
        Point(manager.Find(722));
        c.enabled=false;
        Check(!manager.Find(722) && !panel.gameObject.activeSelf && WorldPointer.Current==Kind.Default,"disconnect reset");
        Enter();
        Feed(28,"722|5000|50|10000|10000|10003");
        Point(manager.Find(722));
        Check(label.text=="Charcoal ×50","reconnect reused ID");
        c.enabled=false;
        foreach(var obj in new[]{floor,monster.gameObject,npc.gameObject,remote.gameObject})Object.Destroy(obj);
        File.AppendAllText(Log,"PASS\n");
    }
}
#endif