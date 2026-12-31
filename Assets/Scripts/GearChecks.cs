#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

internal static class GearChecks
{
    const string Log="Builds/Phase10/gear.txt";
    static int count;
    static void Check(bool ok,string label)
    {
        if (!ok) throw new Exception("FAIL "+label);
        File.AppendAllText(Log,++count+" "+label+"\n");
    }
    static T Find<T>() where T:Component => UnityEngine.Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);
    static GameObject Model(CharacterEquipmentVisual visual,int id) =>
        (GameObject)typeof(CharacterEquipmentVisual).GetMethod("FindWeapon",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(visual,new object[]{id});

    internal static void Run(PublicMetadata data,PublicMetadata permanent,CharacterViews views,Action<ushort,string> send,string rating,CharacterEquipmentVisual remote)
    {
        count=0;
        File.WriteAllText(Log,"Phase 10 isolated gameplay\n");
        string Details(int id,int level=1)=>EquipmentDetails.Describe(data,data.Items[id],level);
        Check(Details(3240).Contains("Level 1 (override)") && Details(3240).Contains("Level met"),"T5 explicit override");
        Check(Details(3000).Contains("Ironbound Set") && Details(3000).Contains("Mastery") && Details(3000).Contains("Heavy"),"set and conditional mastery");
        Check(Details(2001).Contains("10 ticks") && Details(2001).Contains("30000") && Details(2001).Contains("30000 ms"),"consumable");
        Check(Details(1001).Contains("PAtk +1035"),"item modifier");
        foreach (var item in data.Items.Values) EquipmentDetails.Describe(data,item,42);
        Check(data.Items.Count==255,"rendered entire catalog");
        var fixture = data.Root.GetRawText().Replace("\"partial\":[]",
            "\"partial\":[{\"pieces\":2,\"skillIds\":[],\"modifiers\":[{\"operation\":\"Add\",\"stat\":\"PDef\",\"value\":5}]}]");
        var bytes = System.Text.Encoding.UTF8.GetBytes(fixture);
        using(var hash=System.Security.Cryptography.SHA256.Create())
        {
            var synthetic=(PublicMetadata)typeof(PublicMetadata).GetConstructors(BindingFlags.NonPublic|BindingFlags.Instance)[0]
                .Invoke(new object[]{bytes,hash.ComputeHash(bytes)});
            Check(EquipmentDetails.Describe(synthetic,synthetic.Items[3000],42).Contains("2 pieces") &&
                EquipmentDetails.Describe(synthetic,synthetic.Items[3000],42).Contains("PDef +5"),"partial bonus");
        }
        Check(data.Items.Values.Any(i=>EquipmentDetails.Describe(data,i,42).Contains("Full set")),"complete bonus");
        using(var doc=JsonDocument.Parse(data.Items[3000].GetRawText().Replace("\"Head\"","\"OffHand\"").Replace("\"isShield\":false","\"isShield\":true")))
            Check(EquipmentDetails.Describe(data,doc.RootElement,1).Contains("Shield"),"shield");
        using(var doc=JsonDocument.Parse(data.Items[3000].GetRawText().Replace("\"Head\"","\"Chest\"").Replace("\"blockedSlots\":[]","\"blockedSlots\":[\"Legs\"]")))
            Check(EquipmentDetails.Describe(data,doc.RootElement,1).Contains("Blocks Legs"),"full armor");
        var db=ScriptableObject.CreateInstance<ItemVisualDatabase>();
        Check(db.DisplayItem(3240).ItemName=="Scarlet Requiem" && db.DisplayItem(3240).Icon,"missing registry entry");
        Check(db.DisplayItem(999999).Icon==RegistryDisplay.Neutral,"missing item");
        UnityEngine.Object.Destroy(db);
        string json=data.Items[1001].GetRawText();
        foreach(var weapon in new[]{"Sword","Blunt","Dagger","Wand","Scepter","TwoHandedSword","TwoHandedBlunt","DualSword","Fist","Bow","Staff","Spear"})
        {
            bool pair=weapon is "DualSword" or "Fist" or "TwoHandedSword" or "TwoHandedBlunt";
            string raw=json.Replace("\"Sword\"","\""+weapon+"\"").Replace("\"requiredLevel\":1","\"requiredLevel\":40");
            if(pair)raw=raw.Replace("\"blockedSlots\":[]","\"blockedSlots\":[\"OffHand\"]").Replace("RightHand","BothHands");
            using var doc=JsonDocument.Parse(raw);
            var text=EquipmentDetails.Describe(data,doc.RootElement,1);
            Check(text.Contains(weapon)&&text.Contains("Too low")&&text.Contains("Blocks OffHand")==pair,weapon+" level and layout");
        }
        foreach(var category in new[]{"Heavy","Light","Robe"})
            Check(data.Items.Values.Any(i=>i.Text("category")=="Armor"&&EquipmentDetails.Describe(data,i,99).Contains(category)),category);
        var local=LocalPlayer.Instance.GetComponent<CharacterEquipmentVisual>();
        var movement=LocalPlayer.Instance.GetComponent<PlayerMovement>();
        for(int id=1001;id<=1006;id++)
            Check(Model(local,id) && Model(remote,id),"authored sockets "+id);
        Check(permanent.Active.Id=="permanent" && permanent.Active.Choices.Count==24,"active permanent equipment metadata");
        foreach(var start in permanent.Active.Classes.Values.Where(c=>c.Parent==null))
        for(int gender=0;gender<=1;gender++)
        {
            var fields140=$"1|observer|99|1|permanent|{start.Race}|{gender}|{start.Id}|42|race/{start.Race}/gender/{gender}|0|0,0,0,0,0,1001,0,0,0,0,0,0,0,0";
            var identity=new CharacterViews.Identity(fields140.Split('|'),41);
            Check(identity.Templates[5]==1001 && EquipmentDetails.Describe(permanent,permanent.Items[1001],identity.Level).Contains("Level met"),
                $"universal gear presentation {start.Race}/{gender}/{start.Id}");
        }
        var templates=Enumerable.Range(3000,14).ToArray();
        var objects=Enumerable.Range(501,14).ToArray();
        templates[5]=1001;
        templates[9]=templates[8];
        string Owner(int v,int mask=0)=>$"1|owner|41|{v}|permanent|0|0|1010|42|race/0/gender/0|{mask}|{string.Join(",",templates)}|{string.Join(",",objects)}|{data.Revision}";
        string Observer(int v,int mask=0)=>$"1|observer|72|{v}|permanent|1|0|1100|42|race/1/gender/0|{mask}|{string.Join(",",templates)}";
        var inventory=Find<InventoryUI>();
        inventory.gameObject.SetActive(true);
        inventory.ShowItems();
        var ui=Find<EquipmentUI>();
        var visuals=inventory.ItemVisuals;
        var originalIcon=visuals.DisplayItem(1001).Icon;
        Check(originalIcon!=RegistryDisplay.Neutral && visuals.DisplayItem(3240).Icon!=originalIcon &&
            visuals.DisplayItem(3240).Icon!=RegistryDisplay.Neutral,"specific icon wins over shared key");
        Check(ItemVisualDefinition.Unresolved(3240).Icon==data.Icon(1001) && data.Icon(1001),"icon key fallback");
        send(140,Owner(3));send(140,Observer(3));
        ui.RefreshFromInventory();
        for(int i=0;i<14;i++)
            Check(ui.TryGetSlot((EquipmentSlot)(i+1),out var slot)&&slot.ItemId==templates[i]&&slot.ObjectId==objects[i]&&views.Find(72).Templates[i]==templates[i],"slot "+(i+1));
        Check(Model(local,1001).activeSelf&&Model(remote,1001).activeSelf,"both bodies armed");
        var owned=new ClientItemInstance(506,1001,1,"Weapon");
        ClientInventory.Add(owned);
        send(23,"UNEQUIP|506|1001|Weapon");
        Check(!owned.IsEquipped && owned.Quantity==1 && owned.ObjectId==506 &&
            Model(local,1001).activeSelf && views.Owner.Objects[5]==506,"legacy instance update cannot split snapshot");
        var tip=ItemTooltipUI.Instance;
        ui.TryGetSlot(EquipmentSlot.Weapon,out var slotUI);
        tip.Show(inventory.ItemVisuals.DisplayItem(1001),(RectTransform)slotUI.transform,owned);
        var description=(TMP_Text)typeof(ItemTooltipUI).GetField("descriptionText",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(tip);
        Check(description.text.Contains("PAtk +1035") && description.text.Contains("Level met"),"metadata in UI tooltip");
        tip.Hide();
        objects[5]=2000;
        send(140,Owner(4));
        Check(views.Owner.Objects[5]==2000 && Model(local,1001).activeSelf,"instance swap");
        objects[2]=objects[6]=templates[2]=templates[6]=0;
        templates[5]=1002;
        send(140,Owner(5,68));send(140,Observer(5,68));
        send(116,"72|1001");send(140,Observer(4,68).Replace("1002","1001"));
        Check(views.Owner.Blocked==68&&views.Find(72).Blocked==68&&!Model(local,1001).activeSelf&&Model(remote,1002).activeSelf,"full armor and paired layout, stale replacement and 116 ignored");
        templates[5]=987654;send(140,Owner(6,68));send(140,Observer(6,68));
        Check(!Model(local,1002).activeSelf&&!Model(remote,1002).activeSelf&&views.Owner.Templates[5]==987654,"missing model removes stale gear");
        Array.Clear(objects,0,14);Array.Clear(templates,0,14);
        send(140,Owner(7));send(140,Observer(7));
        Check(views.Owner.Templates.All(i=>i==0)&&views.Find(72).Templates.All(i=>i==0),"empty layout and unarmed");
        Check(ui.TryGetSlot(EquipmentSlot.Weapon,out var emptyWeapon)&&!emptyWeapon.HasItem &&
            emptyWeapon.GetComponentsInChildren<TMP_Text>(true).Any(t=>t.text=="Unarmed"&&t.gameObject.activeSelf),"unarmed slot presentation");
        GameObject Held(CharacterEquipmentVisual actor) => ((GameObject[])typeof(CharacterEquipmentVisual)
            .GetField("attached",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(actor))[5];
        for(int i=0;i<3;i++)
        {
            templates[5]=3240+i;
            objects[5]=2500+i;
            send(140,Owner(8+i));send(140,Observer(8+i));
            int grip=new[]{1002,1004,1003}[i];
            foreach(var actor in new[]{local,remote})
            {
                var held=Model(actor,templates[5]) ?? Held(actor);
                var art=visuals.DisplayItem(templates[5]);
                var renderer=held ? held.GetComponentInChildren<Renderer>(true) : null;
                File.AppendAllText("Builds/Phase10/attachments.txt",$"{templates[5]} {actor.name} grip {art.GripReference} asset {art.Prefab} held {held} active {held?.activeInHierarchy} bounds {renderer?.bounds.size} original {Model(actor,grip).GetComponentInChildren<Renderer>(true)?.bounds.size}\n");
                Check(held && held.activeInHierarchy && (actor==local || held.transform.parent==Model(actor,grip).transform.parent) &&
                    held.GetComponentInChildren<Renderer>() && held.GetComponentInChildren<Renderer>().bounds.size.sqrMagnitude>0,
                    "mounted "+templates[5]+" on "+actor.name);
            }
        }
        templates[5]=objects[5]=0;
        send(140,Owner(11));send(140,Observer(11));
        Check(!Held(local)&&!Held(remote)&&!Model(local,3242).activeSelf,"clear authored and dynamic attachments");
        var info=Find<CharacterInfoUI>();
        info.gameObject.SetActive(true);
        var fields=rating.Split('|');
        for(int i=3;i<40;i++)
            Check(CharacterInfoUI.Format(i,views.Ratings[i]) switch {
                "-" => i==31,
                var text => text.StartsWith(fields[i],StringComparison.Ordinal)
            },"rating "+i);
        string Change(int v,string speed,string crit,string attack)
        {
            fields[2]=v.ToString();fields[24]=speed;fields[14]=crit;fields[6]=attack;
            return string.Join("|",fields);
        }
        send(141,Change(5,"7.5","0.125","123"));
        Check(movement.PredictionSpeed==7.5f&&CharacterInfoUI.Format(14,views.Ratings[14])=="12.5%"&&views.Ratings[6]==123,"equipment and passive refresh");
        send(141,Change(6,"9","0.5","150"));Check(movement.PredictionSpeed==9,"buff");
        send(141,Change(7,"2.5","0","20"));Check(movement.PredictionSpeed==2.5f,"slow");
        send(141,Change(8,"0","-","0"));send(141,Change(7,"5","0","100"));
        Check(movement.PredictionSpeed==0&&views.Ratings[6]==0&&views.Ratings[14]==null,"zero vs unavailable and stale");
        send(141,Change(9,"-","0","22"));Check(movement.PredictionSpeed==5,"unavailable uses serialized speed");
        if(!info.gameObject.activeInHierarchy) throw new Exception("character information inactive");
        var button=info.transform.Find("Cycle ratings").GetComponent<Button>();
        button.onClick.Invoke();
        var lines=info.transform.Find("Final ratings/Final values").GetComponent<TMP_Text>();
        Check(lines.text.Split('\n').Length==19&&lines.text.Contains("0%"),"first ratings page");
        button.onClick.Invoke();
        Check(lines.text.Split('\n').Length==18&&lines.text.Contains("4902 ms"),"second ratings page");
        button.onClick.Invoke();
        Check(!lines.transform.parent.gameObject.activeSelf,"overview restored");
        send(141,Change(10,"8","0.25","33"));
    }
    internal static void Legacy(Action<ushort,string> send,CharacterEquipmentVisual remote)
    {
        Check(GameServerConnection.Instance.Views==null&&EquipmentDetails.Catalog==null,"session release");
        Check(LocalPlayer.Instance.GetComponent<PlayerMovement>().PredictionSpeed==5,"disconnect resets prediction");
        send(116,"73|1001");Check(Model(remote,1001).activeSelf,"legacy 116 equip");
        send(116,"73|0");Check(!Model(remote,1001).activeSelf,"legacy 116 unequip");
        File.AppendAllText(Log,"PASS\n");
    }
}
#endif
