#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEngine;

internal static class ItemImportChecks
{
    const string Output="Builds/Items/";
    internal static ItemImportPlan Read()=>new(ItemImportPlan.Source,ItemImportPlan.Artwork,ItemImportPlan.Icons,ItemImportPlan.Destination);
    [MenuItem("Tools/Aetheia/Validate imported catalog")]
    internal static void Audit()
    {
        Directory.CreateDirectory(Output);
        var p=Read();
        File.WriteAllText(Output+"registry.txt",p.Report);
        Debug.Log(p.Summary);
    }
    internal static string Bindings(ItemImportPlan p)=>string.Join("\n",p.Rows.Where(r=>r.Asset).Select(r=>{
        var a=r.Asset;
        var d=a.Definition;
        return string.Join("|",r.Id,AssetDatabase.AssetPathToGUID(r.Path),AssetDatabase.GetAssetPath(d.AuthoredIcon),
            AssetDatabase.GetAssetPath(d.Prefab),d.GripReference,d.GroundPosition.ToString("R"),d.GroundRotation.ToString("R"),
            d.GroundScale.ToString("R"),string.IsNullOrWhiteSpace(r.Description)?d.Description:"");
    }));
    internal static void Verify()
    {
        int count=0;
        string log=Output+"import.txt";
        File.WriteAllText(log,"Catalog checks\n");
        void Check(bool pass,string label)
        {
            if(!pass)throw new InvalidDataException(label);
            File.AppendAllText(log,++count+" "+label+"\n");
        }
        var p=Read();
        Check(p.Discovered==374 && p.Registered==374,"full catalog registered");
        Check(p.Duplicates==0 && p.Unregistered==0 && p.Invalid==0 && p.Extra.Count==0 && p.Errors.Count==0,"registry integrity");
        Check(p.New==0 && p.Changed==0,"no further changes");
        Check(p.Rows.All(r=>r.Asset.Definition.CategoryLabel==r.Category && r.Asset.Definition.IconKey==r.Key),"all local categories and keys");
        Check(p.Rows.Single(r=>r.Id==1002).Category=="Weapon","Steelpoint stays a weapon");
        Check(p.Rows.Single(r=>r.Id==5019).Name=="World Tree Essence","5019 identity");
        Check(p.Rows.Count(r=>r.Category=="CraftingMaterial" && r.Asset.Definition.AuthoredIcon)==100,"100 materials");
        Check(p.Rows.Count(r=>r.Category=="EmpowermentScroll" && r.Asset.Definition.AuthoredIcon)==20,"20 scrolls");
        Check(p.Rows.Where(r=>r.Id>=2001 && r.Id<=2006).Count(r=>r.Asset.Definition.AuthoredIcon)==5,"Veyr and four potions");
        Check(p.Rows.Where(r=>r.Missing).All(r=>r.Asset.Definition.Icon==RegistryDisplay.Neutral),"missing artwork fallback");
        Check(ItemImportPlan.FileName("icon.greater_weapon_empowerment_t1")=="greater_weapon_empowerment_t1.png","exact icon key");
        var legacy=XElement.Parse("<item id='99000' name='Sword' type='EtcItem'><set name='quest_item' val='true'/></item>");
        Check(ItemImportPlan.Parse(legacy).Category=="QuestItem","legacy marker overrides name");
        foreach(var val in new[]{"0","Invalid","Weapon","Consumable"})
        {
            var bad=new XElement(legacy);
            bad.Add(new XElement("set",new XAttribute("name","item_category"),new XAttribute("val",val)));
            bool rejected=false;
            try{ItemImportPlan.Parse(bad);}catch(InvalidDataException){rejected=true;}
            Check(rejected,"invalid or conflicting "+val);
        }
        string folder=Output+"DuplicateFixture";
        Directory.CreateDirectory(folder);
        File.WriteAllText(folder+"/items.xml",new XElement("items",legacy,new XElement(legacy)).ToString());
        var conflict=new ItemImportPlan(folder,"",ItemImportPlan.Icons,ItemImportPlan.Destination);
        Check(conflict.Duplicates==1 && conflict.Errors.Count>0,"duplicate ID blocks apply");
        File.AppendAllText(log,"PASS\n");
    }
}
#endif
