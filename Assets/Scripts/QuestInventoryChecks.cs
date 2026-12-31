#if UNITY_EDITOR
using System;
using System.Linq;
using System.Collections;
using System.IO;
using System.Text;
using System.Text.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

[InitializeOnLoad]
static class QuestInventoryChecks
{
    const string D="Builds/Items/", Log=D+"quest.txt";
    static int count;
    static QuestInventoryChecks()=>EditorApplication.update+=Tick;
    static void Tick()
    {
        if(!SessionState.GetBool("QuestInventoryChecks",false) || !EditorApplication.isPlaying ||
           Time.frameCount<12 || !GameServerConnection.Instance)return;
        SessionState.EraseBool("QuestInventoryChecks");
        GameServerConnection.Instance.StartCoroutine(Run());
    }
    static IEnumerator Run()
    {
        Directory.CreateDirectory(D);
        File.WriteAllText(Log,"Isolated quest inventory\n");
        var test=Test();
        while(true)
        {
            try{if(!test.MoveNext()){File.AppendAllText(Log,"PASS\n");break;}}
            catch(Exception e){File.AppendAllText(Log,e.ToString());break;}
            yield return test.Current;
        }
        EditorApplication.ExitPlaymode();
    }
    static void Check(bool ok,string name)
    {
        if(!ok)throw new Exception(name);
        File.AppendAllText(Log,++count+" "+name+"\n");
    }
    static ClientPacket P(ushort id,string text)=>new(id,Encoding.UTF8.GetBytes(text));
    static PublicMetadata Catalog()
    {
        string raw=File.ReadAllText("Tests/PermanentMetadata.json").Replace("\"schema\":1","\"schema\":16,\"entities\":[]");
        using var doc=JsonDocument.Parse(raw);
        var items=doc.RootElement.GetProperty("items");
        string Add(JsonElement row)
        {
            int id=row.GetProperty("id").GetInt32();
            string cat=id==2003?"QuestItem":id==2004?"Spellbook":row.Text("category")=="EtcItem"?"Consumable":row.Text("category");
            string rights=string.Join(",",Enum.GetNames(typeof(ItemRight)).Select(k=>
                "\""+k.ToLowerInvariant()+"\":"+(id!=2003 && (k=="Equip"?row.Text("action")=="Equip":k=="Use"?row.Text("action")=="Use":id!=2006)?"true":"false")));
            return row.GetRawText().Insert(1,"\"itemCategory\":\""+cat+"\",\"isQuestItem\":"+(id==2003?"true":"false")+",\"permissions\":{"+rights+"},");
        }
        // Recast a template only in this in-memory snapshot, keeping its real visual
        // to prove a local currency label cannot grant permissions.
        string json=raw.Replace(items.GetRawText(),"["+string.Join(",",items.EnumerateArray().Select(Add))+"]");
        string file=D+"policy.bin";
        File.WriteAllText(file,raw);
        var cold=EngineeringChecks.Transfer(json);
        var data=PublicMetadata.Fetch(cold,file,default,16).GetAwaiter().GetResult();
        Check(cold.sent.ToArray().Skip(5).All(b=>b==0),"obsolete policy-free cache sends zero digest");
        var warm=EngineeringChecks.Transfer(json,1);
        Check(PublicMetadata.Fetch(warm,file,default,16).GetAwaiter().GetResult().Revision==data.Revision &&
            warm.sent.ToArray().Skip(5).Any(b=>b!=0),"verified category cache hit");
        Check(data.Policies.Count==data.Items.Count && data.Policies[1002].Category==ItemCategory.Weapon,"Steelpoint ordinary despite quest objective");
        foreach(ItemRight right in Enum.GetValues(typeof(ItemRight)))
        {
            Check(!data.Policies[2003].Allows(right),"protected "+right);
            Check(data.Policies[right==ItemRight.Use?2001:1002].Allows(right),"ordinary "+right);
        }
        Check(!data.Policies[2006].Allows(ItemRight.Trade) && !data.Policies[2006].Allows(ItemRight.Drop),"restricted ordinary item");
        var permissive=json.Replace("\"isQuestItem\":true","\"isQuestItem\":false").Replace("\"trade\":false","\"trade\":true");
        using var mismatch=JsonDocument.Parse(permissive);
        var entry=mismatch.RootElement.GetProperty("items").EnumerateArray().Single(r=>r.GetProperty("id").GetInt32()==2003);
        var policy=new ItemPolicy(entry);
        Check(policy.Quest && !policy.Allows(ItemRight.Trade),"category wins conflicting flags");
        return TooltipChecks.Refresh(json,file,data);
    }
    static IEnumerator Test()
    {
        var data=Catalog();
        var c=GameServerConnection.Instance;
        MemoryStream Login()
        {
            var stream=new MemoryStream();
            c.InstallSecure(new GameplayChannel(stream,stream),new System.Collections.Generic.List<ClientPacket>{
                P(7,"42|Drama||0|500|4|0"),P(115,"1|0|42|1|0|500|4|0")},new CharacterSummary{Name="Drama",Race="Human",Gender="Male"},data,true);
            return stream;
        }
        var wire=Login();
        LoginManager.Instance.OnLoginSuccessful();
        var inv=Object.FindAnyObjectByType<InventoryUI>(FindObjectsInactive.Include);
        inv.gameObject.SetActive(true);
        yield return null;
        yield return null;
        string Row(int obj,int id,int qty,bool quest=false)=>$"{obj},{id},{qty},None,{quest},None,EtcItem,0,0,0,0,True,True";
        void Feed(string text)=>InventorySnapshotPacketHandler.Handle(P(24,text));
        string regular=Row(51,1002,1);
        string bag=regular+";"+Row(52,2003,12)+";"+Row(53,2001,4,true);
        InventorySlotUI[] Slots()=>inv.GetComponentsInChildren<InventorySlotUI>().Where(x=>x.Item!=null).ToArray();
        inv.ShowItems();
        int notifications=0;
        void Change()=>notifications++;
        ClientInventory.Changed+=Change;
        Feed(bag);
        ClientInventory.Changed-=Change;
        Check(notifications==1,"one atomic inventory notification");
        Check(inv.VisibleCount==1 && Slots().Single().Item.ItemId==1002,"regular capacity excludes both protected markers");
        inv.ShowQuestItems();
        Check(inv.VisibleCount==2 && Slots().All(x=>x.Item.IsQuestItem && x.ShortcutReferenceId==0),"quest-only grid, no shortcut source");
        Check(Slots().Single(x=>x.Item.ObjectId==52).Item.Quantity==12,"acquisition");
        TooltipChecks.Protected(inv.ItemVisuals,Slots().Single(x=>x.Item.ObjectId==52));
        Check(!ItemPolicy.Actionable(2001) && !ItemPolicy.Actionable(2003),"packet-only and metadata-only protection");
        Check(!ItemPolicy.Actionable(999999),"unknown template closed");
        Check(!InventoryUI.CanDrop(Slots()[0].Item),"drop confirmation blocked");
        Check(!ItemPolicy.Allowed(2003,ItemRight.Trade),"trade picker blocked");
        var vault=new WarehouseSession((_,__)=>throw new Exception("unexpected transfer"));
        bool Open(int mode)=>vault.Begin(5,mode,0) && vault.Snapshot(Guid.NewGuid().ToString("N")+"|5|"+mode+"|100|701,2003,3,0",0);
        Check(Open(1) && vault.Source(52)==null && !vault.Submit(52,2003,1,0),"no warehouse deposit");
        vault=new WarehouseSession((_,__)=>throw new Exception("unexpected withdrawal"));
        Check(Open(2) && vault.Source(701)==null && !vault.Submit(701,2003,1,0),"no warehouse withdrawal");
        Check(MerchantOffer.Parse("1~2003:1~1002:1;2~1002:1~2003:1",inv.ItemVisuals).Count==0,"reject quest cost and product");
        Check(MerchantOffer.Parse("1~1002:1~1001:1",inv.ItemVisuals).Count==1,"ordinary exchange");
        c.SendDropItemRequest(52,1); c.SendItemActionRequest(52); c.SendUnequipItemRequest(52);
        c.SendItemActionRequest(53,EquipmentSlot.Weapon);c.SendShortcutUpdateRequest(0,1,ShortcutType.Item,2003);
        c.SendTradePacket(95,"2|52|1");c.SendWarehouse(118,"abc|1|52|1");c.SendPickupItemRequest(9999);
        Check(wire.Length==0,"no unauthorized frames");
        GroundItemManager.Instance.Spawn(909,2003,1,Vector3.zero);
        Check(!GroundItemManager.Instance.CanPickup(909),"no protected ground pickup");
        Check(ItemPolicy.Lookup(1002).Category==ItemCategory.Weapon,"ground category lookup");
        Feed(regular+";"+Row(52,2003,5,true));
        Check(Slots().Single().Item.Quantity==5,"partial consumption");
        Feed(regular+";"+Row(52,2003,0,true));
        Check(inv.VisibleCount==0 && !ClientInventory.TryGetItem(52,out _),"zero removes row");
        Feed(string.Join(";",Enumerable.Range(0,120).Select(i=>Row(900+i,2003,1,true))));
        Canvas.ForceUpdateCanvases();
        var scroll=Slots()[0].GetComponentInParent<ScrollRect>();
        Check(Slots().Length==120 && scroll && scroll.vertical && scroll.content.rect.height>scroll.viewport.rect.height,"scrollable large quest inventory");
        inv.ShowItems();
        Check(inv.VisibleCount==0 && !Slots().Any(),"no capacity leakage");
        Feed(bag);inv.ShowQuestItems();Feed(regular);
        Check(inv.VisibleCount==0,"absence removes quest items");
        Feed(bag);
        try{Feed(regular+";"+regular);throw new Exception("duplicate accepted");}
        catch(InvalidDataException){Check(ClientInventory.Items.Count==3,"malformed replacement is atomic");}
        Feed("");
        Check(ClientInventory.Items.Count==0 && inv.VisibleCount==0,"empty snapshot clears");
        var tooltips=TooltipChecks.Render(inv.ItemVisuals);
        while(tooltips.MoveNext())yield return tooltips.Current;
        Feed(bag);c.enabled=false;
        Check(ClientInventory.Items.Count==0,"disconnect");
        c.enabled=true;Login();inv.gameObject.SetActive(true);inv.ShowQuestItems();Feed(Row(52,2003,3,true));
        Check(Slots().Single().Item.Quantity==3,"reconnect new snapshot");
        MouseChecks.Run(c,inv);
        var admin=AdminChecks.Run(c,data);
        while(admin.MoveNext())yield return admin.Current;
    }
}
#endif
