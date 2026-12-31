#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Reflection;
using System.Text;
using System.Xml.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using Object=UnityEngine.Object;

[InitializeOnLoad]
static class VisibilityChecks
{
    const string D="Builds/Catalog/", Key="VisibilityChecks", Log=D+"visibility.txt";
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
    static VisibilityChecks()=>EditorApplication.update+=Tick;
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
    static int[] Ids(string dir,string tag)=>Directory.GetFiles(@"C:\GameServer\GameServer\GameServer\Game\Data\"+dir,"*.xml")
        .SelectMany(file=>XDocument.Load(file).Root.Elements(tag)).Select(x=>(int)x.Attribute("id")).ToArray();
    static IEnumerator Tests()
    {
        var c=GameServerConnection.Instance;
        Check(!c.IsConnected,"isolated scene");
        MemoryStream Login(int id,string name)
        {
            var stream=new MemoryStream();
            c.InstallSecure(new GameplayChannel(stream,stream),new System.Collections.Generic.List<ClientPacket>{
                P(7,$"{id}|{name}||0|500|4|0"),P(115,$"1|0|{id}|1|0|500|4|0")},
                new CharacterSummary{Name=name,Race="Human",Gender="Male"});
            return stream;
        }
        var io=Login(42,"Drama");
        LoginManager.Instance.OnLoginSuccessful();
        var inv=Find<InventoryUI>();
        inv.gameObject.SetActive(true);
        var window=Find<SkillsWindowUI>();
        window.gameObject.SetActive(true);
        yield return null;
        yield return null;
        inv.ShowItems();
        var items=inv.ItemVisuals;
        var skills=Field<SkillDatabase>(window,"skillDatabase");
        // Replay the original 255-item catalog with its 14 visual bindings in isolation.
        using var baseline=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes("Tests/PermanentMetadata.json"));
        var legacy=ScriptableObject.CreateInstance<ItemVisualDatabase>();
        Field<System.Collections.Generic.List<ItemVisualAsset>>(legacy,"itemAssets").AddRange(
            Field<System.Collections.Generic.List<ItemVisualAsset>>(items,"itemAssets")
                .Where(a=>a && (a.Definition.ItemId<3000 || a.Definition.ItemId>=3240 && a.Definition.ItemId<=3242)));
        var missing=baseline.RootElement.GetProperty("items").EnumerateArray().Select(r=>r.GetProperty("id").GetInt32())
            .Where(id=>!legacy.TryGet(id,out _)).ToArray();
        var unknown=Ids("Skills","skill").Where(id=>!skills.TryGetSkill(id,out _)).ToArray();
        Check(missing.Length==241&&missing.All(id=>legacy.DisplayItem(id).ItemId==id&&legacy.DisplayItem(id).Icon==RegistryDisplay.Neutral),"all 241 unmapped item IDs");
        Check(unknown.Length==24&&unknown.All(id=>skills.DisplaySkill(id).IsUnresolved&&!skills.DisplaySkill(id).CanActivate&&skills.DisplaySkill(id).Icon),"all 24 unmapped skill IDs");
        Check(items.DisplayItem(1001).ItemName=="Iron Sword"&&items.DisplayItem(1001).Icon!=RegistryDisplay.Neutral,"known item metadata");
        Check(Enumerable.Range(10000,100).Append(10201).All(id=>skills.DisplaySkill(id).IsUnresolved),"free IDs never resolve old bindings");
        var known=SkillClientData.FromMetadata(baseline.RootElement.GetProperty("skills")[0],items.DisplayItem(1001).Icon);
        Check(known.SkillId==10204 && known.DisplayName=="Armor Break  Lv. 1","authoritative skill metadata");
        Field<System.Collections.Generic.List<SkillClientData>>(skills,"skills").Add(known);
        try
        {
        var broken=ScriptableObject.CreateInstance<ItemVisualDatabase>();
        Field<System.Collections.Generic.List<ItemVisualAsset>>(broken,"itemAssets").Add(null);
        Check(broken.DisplayItem(501).Icon==RegistryDisplay.Neutral&&new ItemVisualDefinition().Icon==RegistryDisplay.Neutral,"broken reference and missing item icon");
        Check(new SkillClientData().Icon==RegistryDisplay.Neutral&&RegistryDisplay.DisplaySkill(null,505).IsUnresolved,"missing skill icon and database");
        Object.Destroy(broken);Object.Destroy(legacy);
        InventorySlotUI[] Slots()=>inv.GetComponentsInChildren<InventorySlotUI>(true).Where(x=>x.Item!=null).ToArray();
        InventorySlotUI Slot(int id)=>Slots().Single(x=>x.Item.ObjectId==id);
        Feed(24,"501,2004,7,None;502,2004,4,None;503,1001,1,None;504,3000,1,Chest;505,99991,1,None,true");
        Check(Slots().Length==3&&Slot(501).Item.Quantity==7&&Slot(502).Item.Quantity==4,"distinct objects of one template");
        Check(Slot(501).ShortcutIcon==RegistryDisplay.Neutral&&Slot(501).GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="2004"),"fallback icon and ID");
        Check(Slot(503).ShortcutIcon==items.DisplayItem(1001).Icon,"known item icon");
        inv.ShowItemTooltip(Slot(502).Item,(RectTransform)Slot(502).transform);
        Check(Field<TMP_Text>(ItemTooltipUI.Instance,"descriptionText").text.Contains("x4"),"tooltip uses exact object");
        inv.MoveItem(502,0);
        Check(Slot(502).SlotIndex==0,"move fallback stack");
        inv.ShowQuestItems();Check(Slot(505).Item.IsQuestItem,"unknown quest item");
        inv.ShowItems();
        Check(EquipmentUI.Instance.TryGetSlot(EquipmentSlot.Chest,out var chest)&&chest.ObjectId==504&&chest.ShortcutIcon==RegistryDisplay.Neutral,"equipped snapshot");
        Feed(23,"UNEQUIP|504|3000|Chest");
        Check(!chest.HasItem&&Slot(504).Item.ItemId==3000,"unequip by object ID");
        Feed(23,"EQUIP|504|3000|Chest");
        Check(chest.ObjectId==504&&Slots().All(x=>x.Item.ObjectId!=504),"re-equip unknown");
        Feed(24,"501,2004,11,None;503,1001,1,None");
        Check(Slots().Length==2&&Slot(501).Item.Quantity==11&&!ClientInventory.TryGetItem(502,out _)&&!chest.HasItem,"merge removal and equipment refresh");
        var bar=Find<SkillShortcutBarUI>();
        Feed(36,"0,1,1,10200;0,2,2,2004;0,3,1,10204");
        bool Ref(int slot,int id)=>bar.TryGetShortcut(slot,out var type,out var key)&&key==id;
        Check(Ref(1,10200)&&Ref(2,2004)&&Ref(3,10204),"shortcut snapshot before skill book");
        Check(bar.GetComponentsInChildren<SkillShortcutSlotUI>(true).Count(x=>x.ShortcutIcon==RegistryDisplay.Neutral)==2,"unresolved shortcut icons");
        Feed(40,"10200|10204|10200|10205");
        SkillEntryUI[] Entries()=>window.GetComponentsInChildren<SkillEntryUI>(true).Where(x=>x.gameObject.activeSelf&&x.HasSkill).ToArray();
        Check(Entries().Length==3&&Entries().Single(x=>x.SkillId==10200).ShortcutIcon==RegistryDisplay.Neutral,"learned IDs visible without duplicates");
        var codex=window.GetComponent<SkillCodexPresentation>();
        codex.Select(skills.DisplaySkill(10200));
        Check(Field<TMP_Text>(codex,"skillName").text.Contains("10200")&&Field<TMP_Text>(codex,"metadata").text.Contains("UNAVAILABLE"),"no fabricated target");
        var actor=LocalPlayer.Instance.GetComponent<PlayerInteraction>();
        Check(actor.CanRequestSkill(10204,out _)&&!actor.CanRequestSkill(10200,out _),"activation metadata required");
        long before=io.Length;
        actor.ActivateShortcut(1);actor.ActivateShortcut(2);
        c.SendItemActionRequest(501,EquipmentSlot.Weapon);
        c.SendSkillUseRequest(10200,"Self",0,false);
        Check(io.Length==before,"no wire actions for unresolved shortcuts, direct cast or equipment drag");
        c.SendSkillUseRequest(10204,"Monster",5,false);
        Check(io.Length>before&&BitConverter.ToUInt16(io.ToArray(),(int)before+2)==33,"known learned skill request");
        before=io.Length;c.SendItemActionRequest(503);
        Check(io.Length>before&&BitConverter.ToUInt16(io.ToArray(),(int)before+2)==21,"known item request");
        Feed(40,"10300");
        Check(Entries().Length==1&&Entries()[0].SkillId==10300&&codex.SelectedSkillId==0&&!actor.CanRequestSkill(10204,out _),"replacement clears stale skill and selection");
        Feed(40,"");Check(!Entries().Any()&&Ref(1,10200)&&Ref(3,10204),"empty skill snapshot retains shortcuts");
        Feed(52,"10301|10000");Feed(54,"10302|10000");Feed(52,"10301|9000");
        var buffs=Find<BuffBarUI>();
        int Effects()=>Field<IDictionary>(buffs,"_activeBuffSlots").Count+Field<IDictionary>(buffs,"_activeNegativeSlots").Count;
        Check(Effects()==2&&buffs.GetComponentsInChildren<BuffSlotUI>(true).Count(x=>Field<Image>(x,"_icon").sprite==RegistryDisplay.Neutral)==2,"unknown effects and duration refresh");
        Feed(53,"10301");Feed(55,"10302");Check(Effects()==0,"effect removals");
        bool Row(RectTransform parent,string id)=>parent.GetComponentsInChildren<TMP_Text>(true).Any(t=>t.text.Contains(id))&&parent.GetComponentsInChildren<Image>(true).Any(i=>i.sprite==RegistryDisplay.Neutral);
        TradeWindowUI.EnsureCreated();
        var trade=TradeWindowUI.Instance;
        typeof(TradeWindowUI).GetMethod("RebuildPicker",Flags).Invoke(trade,null);
        Check(Row(Field<RectTransform>(trade,"picker"),"#2004"),"trade inventory fallback");
        var theirs=Field<RectTransform>(trade,"theirs");
        typeof(TradeWindowUI).GetMethod("ItemRow",Flags).Invoke(trade,new object[]{theirs,0,93000,1,0,332,null});
        Check(Row(theirs,"#93000"),"other trade offer row");
        Check(WarehouseWindow.Begin(20006,2),"warehouse opening");
        WarehouseWindow.Receive(P(117,Guid.NewGuid().ToString("N")+"|20006|2|100|701,93001,3,0"));
        var warehouse=Find<WarehouseWindow>();
        Check(Row(Field<RectTransform>(warehouse,"vault"),"#93001")&&Row(Field<RectTransform>(warehouse,"bag"),"#2004"),"warehouse and bag fallback rows");
        WarehouseWindow.Disconnect();
        Feed(24,"");Check(!Slots().Any()&&Ref(2,2004),"item removal retains reference");
        Feed(36,"");Check(!Ref(1,10200)&&!Ref(2,2004),"server shortcut removal");
        Feed(40,"10200");Feed(52,"10301|6000");Feed(36,"0,1,1,10200");Feed(24,"501,2004,2,None");
        c.enabled=false;
        Check(!ClientInventory.Items.Any()&&!ClientSkillBook.HasSkill(10200)&&!Ref(1,10200)&&Effects()==0,"disconnect clear");
        c.enabled=true;Login(74,"Luna");
        Feed(40,"10205");Feed(24,"501,1001,1,None");
        Check(Slot(501).Item.ItemId==1001&&!ClientSkillBook.HasSkill(10200)&&Ref(1,10200)==false,"different character reuses object ID safely");
        }
        finally { Field<System.Collections.Generic.List<SkillClientData>>(skills,"skills").Remove(known); }
    }
}
#endif

