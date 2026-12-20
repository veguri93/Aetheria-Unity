#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEngine;

// Editor-only comparison. Never imported as a database or read by gameplay.
internal static class AetheiaRegistryCheck
{
    const string Root = @"C:\GameServer\GameServer\GameServer\Game\Data";
    const string Output = "Builds/Visibility/Registry.txt";

    static Dictionary<int,XElement> Read(string folder, string element, List<string> log)
    {
        var result = new Dictionary<int,XElement>();
        foreach (var file in Directory.GetFiles(Path.Combine(Root,folder),"*.xml").OrderBy(x=>x))
        foreach (var row in XDocument.Load(file).Root.Elements(element))
        {
            int id = (int)row.Attribute("id");
            if (!result.TryAdd(id,row)) log.Add($"Duplicate server {element} {id} in {file}");
        }
        return result;
    }

    static void Compare(List<string> log, string key, string local, string remote)
    {
        if (!string.Equals(local, remote, StringComparison.OrdinalIgnoreCase))
            log.Add($"Conflict {key} | Unity {local} | XML {remote}");
    }

    static void Reference(List<string> log, string key, SerializedProperty property, bool required)
    {
        if (property.objectReferenceValue) return;
        if (property.objectReferenceEntityIdValue != default) log.Add("Broken reference " + key);
        if (required) log.Add("Missing " + key);
    }

    [MenuItem("Tools/Aetheia/Validate item and skill registries")]
    public static void Run()
    {
        var log = new List<string>();
        var items = Read("Items","item",log);
        var skills = Read("Skills","skill",log);
        var itemIds = new HashSet<int>();
        var skillIds = new HashSet<int>();
        var db = AssetDatabase.LoadAssetAtPath<ItemVisualDatabase>("Assets/Database/ItemVisualDatabase.asset");
        if (!db) log.Add("Missing item registry");
        else
        {
            var entries = new SerializedObject(db).FindProperty("itemAssets");
            for (int i=0;i<entries.arraySize;i++)
            {
                var asset = entries.GetArrayElementAtIndex(i).objectReferenceValue as ItemVisualAsset;
                if (!asset || asset.Definition == null) { log.Add("Broken item entry index " + i); continue; }
                var def = new SerializedObject(asset).FindProperty("definition");
                int id = asset.Definition.ItemId;
                if (!itemIds.Add(id)) log.Add("Duplicate Unity item " + id);
                Reference(log,"item icon " + id,def.FindPropertyRelative("icon"),true);
                Reference(log,"ground prefab " + id,def.FindPropertyRelative("prefab"),false);
                if (!items.TryGetValue(id,out var row)) { log.Add("Unity-only item " + id); continue; }
                Compare(log,"item name " + id,def.FindPropertyRelative("itemName").stringValue,(string)row.Attribute("name"));
                string Setting(string name) => (string)row.Elements("set").FirstOrDefault(x=>(string)x.Attribute("name")==name)?.Attribute("val");
                string type = Setting("weapon_type");
                if (Setting("handler")?.EndsWith("Potion",StringComparison.Ordinal)==true) type="Potion";
                if (type!=null) Compare(log,"item type " + id,asset.Definition.Type,type);
            }
        }
        var book = AssetDatabase.LoadAssetAtPath<SkillDatabase>("Assets/Database/SkillDatabase.asset");
        if (!book) log.Add("Missing skill registry");
        else
        {
            var seen=new HashSet<int>();
            var entries=new SerializedObject(book).FindProperty("skills");
            for(int i=0;i<entries.arraySize;i++)
            {
                var def=entries.GetArrayElementAtIndex(i);
                var skill=book.Skills[i];
                if(skill==null){log.Add("Broken skill entry index "+i);continue;}
                int id=skill.SkillId;
                if(!seen.Add(id))log.Add("Duplicate Unity skill "+id);
                Reference(log,"skill icon "+id,def.FindPropertyRelative("icon"),true);
                if(skill.Archived){log.Add("Archived Unity skill "+id);continue;}
                skillIds.Add(id);
                if(!skills.TryGetValue(id,out var row)){log.Add("Unity-only skill "+id);continue;}
                Compare(log,"skill name "+id,def.FindPropertyRelative("displayName").stringValue,(string)row.Attribute("name"));
                Compare(log,"target "+id,skill.TargetType.ToString(),(string)row.Element("targetType"));
                Compare(log,"operation "+id,skill.OperateType.ToString(),(string)row.Element("operateType"));
            }
        }
        void Coverage(string kind, IEnumerable<int> ids, HashSet<int> present)
        {
            var missing=ids.Except(present).OrderBy(x=>x).ToArray();
            log.Add($"{kind} {ids.Count()-missing.Length}/{ids.Count()} registered");
            log.Add($"Missing {kind} definitions and registry icons ({missing.Length}) | "+string.Join(", ",missing));
        }
        Coverage("item",items.Keys,itemIds);
        Coverage("skill",skills.Keys,skillIds);
        foreach(string name in new[]{"Player","RemotePlayer"})
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/"+name+".prefab");
            var visual=prefab ? prefab.GetComponentInChildren<CharacterEquipmentVisual>(true) : null;
            if(!visual){log.Add("Missing equipment component "+name);continue;}
            var bindings=new SerializedObject(visual).FindProperty("_weapons");
            var mapped=new HashSet<int>();
            for(int i=0;i<bindings.arraySize;i++)
            {
                var entry=bindings.GetArrayElementAtIndex(i);
                int id=entry.FindPropertyRelative("ItemId").intValue;
                if(!entry.FindPropertyRelative("Model").objectReferenceValue)log.Add($"Broken model {name} {id}");
                else if(!mapped.Add(id))log.Add($"Duplicate model {name} {id}");
                if(!items.TryGetValue(id,out var row)||(string)row.Attribute("type")!="Weapon") log.Add($"Conflict weapon mapping {name} {id}");
            }
            foreach(var item in items.Where(x=>(string)x.Value.Attribute("type")=="Weapon"&&!mapped.Contains(x.Key)))
                log.Add($"Missing weapon model {name} {item.Key}");
        }
        log.Add("No worn armor mapping in CharacterEquipmentVisual | "+items.Count(x=>(string)x.Value.Attribute("type")=="Armor")+" armor templates");
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        File.WriteAllLines(Output,log);
        Debug.Log("Registry comparison written to "+Output);
    }
}
#endif
