#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

internal static class TooltipChecks
{
    const string Dir="Builds/Tooltips/";
    static int count;
    static void Check(bool valid,string label)
    {
        if(!valid)throw new Exception(label);
        File.AppendAllText(Dir+"checks.txt",++count+" "+label+"\n");
    }
    static T Field<T>(string name) => (T)typeof(ItemTooltipUI).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(ItemTooltipUI.Instance);
    static TMP_Text Text(string field)=>Field<TMP_Text>(field);
    static RectTransform Root=>(RectTransform)Field<GameObject>("tooltipRoot").transform;
    public static PublicMetadata Refresh(string json,string file,PublicMetadata data)
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(Dir+"checks.txt","Tooltip checks\n");
        var plan=ItemImportChecks.Read();
        Check(plan.Rows.Count==374 && plan.Rows.All(r=>!string.IsNullOrWhiteSpace(r.Description) &&
            new SerializedObject(r.Asset).FindProperty("definition.description").stringValue==r.Description),"all 374 XML descriptions match");
        Check(plan.Changed==0 && plan.New==0 && plan.Registered==374,"repeat synchronization has no pending changes");
        Check(plan.Rows.Single(r=>r.Id==5023).Asset.Definition.AuthoredIcon.name=="thick_fur","Thick Fur after rescan");
        Check(plan.Rows.Single(r=>r.Id==2003).Asset.Definition.AuthoredIcon!=plan.Rows.Single(r=>r.Id==5023).Asset.Definition.AuthoredIcon,"currency artwork distinct");
        string[] expected={"Weapon","Armor","Accessory","Currency","Consumable","Crafting Material","Empowerment Scroll","Quest Item","Spellbook","Recipe","Special Item","Miscellaneous"};
        foreach(ItemCategory c in Enum.GetValues(typeof(ItemCategory)))Check(ItemLabels.Category(c.ToString())==expected[(int)c],"label "+c);
        var row=data.Items[1001].GetRawText();
        string changed=json.Replace(row,row.Replace("\"description\":null","\"description\":\"Updated server description.\""));
        var stream=EngineeringChecks.Transfer(changed);
        var fresh=PublicMetadata.Fetch(stream,file,default,16).GetAwaiter().GetResult();
        Check(fresh.Revision!=data.Revision && fresh.Items[1001].Text("description")=="Updated server description.","description-only revision");
        Check(PublicMetadata.Fetch(EngineeringChecks.Transfer(changed,1),file,default,16).GetAwaiter().GetResult().Revision==fresh.Revision,"updated cache verified");
        return fresh;
    }

    static void Capture(string name)
    {
        var corners=new Vector3[4];
        Root.GetWorldCorners(corners);
        int x=Mathf.Max(0,(int)corners[0].x-5), y=Mathf.Max(0,(int)corners[0].y-5);
        int w=Mathf.Min(Screen.width,(int)corners[2].x+6)-x, h=Mathf.Min(Screen.height,(int)corners[2].y+6)-y;
        var texture=new Texture2D(w,h,TextureFormat.RGB24,false);
        texture.ReadPixels(new Rect(x,y,w,h),0,0);
        texture.Apply();
        File.WriteAllBytes(Dir+name+".png",texture.EncodeToPNG());
        UnityEngine.Object.Destroy(texture);
    }

    public static IEnumerator Render(ItemVisualDatabase db)
    {
        var tip=ItemTooltipUI.Instance;
        var canvas=Root.GetComponentInParent<Canvas>(true).rootCanvas;
        var source=(RectTransform)new GameObject("Tooltip test",typeof(RectTransform)).transform;
        source.SetParent(canvas.transform,false);
        source.sizeDelta=new Vector2(32,32);
        void Show(int id)
        {
            tip.Show(db.DisplayItem(id),source,null);
            Canvas.ForceUpdateCanvases();
        }
        // Allow the previous inventory view to finish processing pointer exits.
        yield return null;
        Show(5114);
        var title=Text("itemNameText");
        var category=Text("itemTypeText");
        var detail=Text("descriptionText");
        var rule=Field<RectTransform>("separatorTop");
        Check(title.text=="Greater Weapon Empowerment Scroll (T5)" && !title.isTextTruncated,"full long name");
        Check(category.text=="Empowerment Scroll" && !detail.text.Contains("%"),"scroll category and plain description");
        Check(detail.text==db.DisplayItem(5114).Description && detail.text.Length>0,"local fallback without metadata");
        Check(!Root.GetComponent<CanvasGroup>().blocksRaycasts && !Root.GetComponentsInChildren<Graphic>().Any(g=>g.raycastTarget),"pointer transparency");
        Check(-category.rectTransform.anchoredPosition.y>=-title.rectTransform.anchoredPosition.y+title.rectTransform.rect.height,"category after name");
        Check(-rule.anchoredPosition.y>=-category.rectTransform.anchoredPosition.y+category.rectTransform.rect.height,"separator below category");
        float width=Root.rect.width;
        yield return new WaitForEndOfFrame();
        if (!Root.gameObject.activeInHierarchy)
        {
            Show(5114);
            yield return new WaitForEndOfFrame();
        }
        Check(Root.gameObject.activeInHierarchy,"scroll visible at end of frame");
        Capture("Scroll");
        Show(5023);
        Check(Root.rect.width<width && category.text=="Crafting Material","adaptive width");
        Check(Field<Image>("itemIcon").sprite==db.DisplayItem(5023).AuthoredIcon,"render Thick Fur sprite");
        yield return new WaitForEndOfFrame();
        Capture("ThickFur");
        Show(1001);
        Check(Text("statsText").text=="Updated server description." && detail.text.Contains("PAtk +1035"),"authoritative description and weapon stats");
        Show(3000);
        Check(detail.text.Contains("Ironbound Set") && detail.text.Contains("Level") && Field<Image>("itemIcon").sprite,"armor, set and safe icon");
        yield return new WaitForEndOfFrame();
        Capture("Armor");
        Show(2001);
        Check(detail.text.Contains("ticks") && detail.text.Contains("Reuse") && Text("statsText").text.Length>0,"potion effect and description");
        yield return new WaitForEndOfFrame();
        Capture("Potion");
        Show(5000);
        yield return new WaitForEndOfFrame();
        Capture("Charcoal");
        WarehouseItemHover.Attach(source.gameObject,5023);
        var hover=source.GetComponent<WarehouseItemHover>();
        hover.OnPointerEnter(null);
        Check(title.text=="Thick Fur" && category.text=="Crafting Material","shared row and shortcut hover");
        WarehouseItemHover.Attach(source.gameObject,0);
        Check(!Root.gameObject.activeSelf,"clearing row hides old tooltip");
        var sample=ItemVisualDefinition.Unresolved(987600);
        void Set(string field,string value)=>typeof(ItemVisualDefinition).GetField(field,BindingFlags.NonPublic|BindingFlags.Instance).SetValue(sample,value);
        Set("description","");
        tip.Show(sample,source,null);
        Check(!rule.gameObject.activeSelf && !detail.gameObject.activeSelf,"no empty description section");
        float height=Root.rect.height;
        Set("itemName","Greater Weapon Empowerment Scroll for the Royal Guard of the Northern Frontier");
        Set("description",string.Concat(Enumerable.Repeat("Burnt hardwood used as fuel in metalworking and crafting. ",12)));
        foreach(var edge in new[]{Vector2.zero,Vector2.one,Vector2.up,Vector2.right})
        {
            source.anchorMin=source.anchorMax=edge;
            source.anchoredPosition=Vector2.zero;
            tip.Show(sample,source,null);
            Canvas.ForceUpdateCanvases();
            var corners=new Vector3[4];Root.GetWorldCorners(corners);
            Check(corners[0].x>=0 && corners[0].y>=0 && corners[2].x<=Screen.width && corners[2].y<=Screen.height,"screen edge "+edge);
        }
        Check(Root.rect.height>height && title.textInfo.lineCount>1 && detail.textInfo.lineCount>4 && !detail.isTextTruncated,"dynamic height and wrapped text");
        Check(title.textInfo.wordInfo.Take(title.textInfo.wordCount).All(w=>title.textInfo.characterInfo[w.firstCharacterIndex].lineNumber==title.textInfo.characterInfo[w.lastCharacterIndex].lineNumber),"whole words");
        tip.Hide();
        UnityEngine.Object.Destroy(source.gameObject);
        File.AppendAllText(Dir+"checks.txt","PASS\n");
    }
    public static void Protected(ItemVisualDatabase db,InventorySlotUI slot)
    {
        var tip=ItemTooltipUI.Instance;
        tip.Show(db.DisplayItem(slot.Item.ItemId),(RectTransform)slot.transform,slot.Item);
        Check(Text("itemTypeText").text=="Quest Item" && Text("descriptionText").text.Contains("Quest use only") && !ItemPolicy.Actionable(slot.Item.ItemId),"protected presentation");
        tip.Hide();

    }
}
#endif