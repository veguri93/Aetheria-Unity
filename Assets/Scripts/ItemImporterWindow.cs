#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEngine;

internal sealed class ItemImportPlan
{
    internal const string Database="Assets/Database/ItemVisualDatabase.asset";
    internal const string Source=@"C:\GameServer\GameServer\GameServer\Game\Data\Items";
    internal const string Icons="Assets/Database/Icons", Destination="Assets/Database/Imported";
    internal static string Artwork=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"Aetheria Icons","32x32");
    internal sealed class Row
    {
        internal int Id;
        internal string Name,Key,Description,Type,Category,ReviewFile,SourceFile,IconPath,Path;
        internal ItemVisualAsset Asset;
        internal bool Registered,Changed,Missing,Review;
        internal string Status=>
            (!Asset?"New":Changed?"Changed":"Current")+(!Registered && Asset?" · Unregistered":"")+(Review?" / Review icon":"")+(Missing?" · Missing icon":"");
        internal string Preview=>$"{Id}  {Name}  ·  {Category}  ·  {Status}  ·  {Key}  {ReviewFile}{SourceFile}";
    }
    internal readonly List<Row> Rows=new();
    internal readonly List<string> Errors=new();
    internal readonly List<string> Extra=new();
    internal int Duplicates,Invalid,Unregistered,Discovered;
    internal int New=>Rows.Count(x=>!x.Asset);
    internal int Changed=>Rows.Count(x=>x.Changed);
    internal int Missing=>Rows.Count(x=>x.Missing);
    internal int Registered=>Rows.Count(x=>x.Registered);
    internal string Summary=>$"{Discovered} discovered   {Registered} registered   {New} new   {Changed} changed   {Missing} missing icons\n"+
        $"{Duplicates} duplicates   {Invalid} invalid   {Unregistered} unregistered   {Extra.Count} Unity-only";
    internal string Report=>string.Join("\n",new[]{Summary}.Concat(Errors).Concat(Extra).Concat(Rows.Select(x=>x.Preview)));
    readonly ItemVisualDatabase db;
    readonly string icons,dest;
    internal static string FileName(string key)
    {
        if(string.IsNullOrEmpty(key)) return null;
        string file=key.StartsWith("icon.",StringComparison.Ordinal)?key.Substring(5):key;
        if(file.Length==0 || file.Any(c=>!char.IsLetterOrDigit(c) && c!='_' && c!='-' && c!='.'))
            throw new InvalidDataException("Unsafe icon identifier "+key);
        return file+".png";
    }
    internal static Row Parse(XElement e)
    {
        int id=(int)e.Attribute("id");
        string name=(string)e.Attribute("name"), primary=((string)e.Attribute("type")??"").ToLowerInvariant();
        if(id<=0 || string.IsNullOrWhiteSpace(name) || primary is not ("etcitem" or "weapon" or "armor"))
            throw new InvalidDataException("Invalid template "+id);
        var settings=e.Elements("set").ToDictionary(s=>(string)s.Attribute("name"),
            s=>(string)s.Attribute("val")??throw new InvalidDataException("Missing setting value"),StringComparer.OrdinalIgnoreCase);
        string Get(string k)=>settings.TryGetValue(k,out string value)?value:null;
        string body=Get("bodypart")?.ToLowerInvariant(), action=Get("default_action")?.ToUpperInvariant();
        if(body!=null && body is not ("head" or "chest" or "legs" or "gloves" or "feet" or "rhand" or "weapon" or
            "lhand" or "offhand" or "lrhand" or "bothhands" or "neck" or "necklace" or "ear" or "earring" or "finger" or "ring" or "fullarmor" or "hair" or "cape"))
            throw new InvalidDataException($"#{id} unknown body part");
        bool legacy=bool.Parse(Get("quest_item")??"false");
        int taught=int.Parse(Get("teaches_skill_id")??"0");
        bool accessory=body is "neck" or "necklace" or "ear" or "earring" or "finger" or "ring" or "hair" or "cape";
        string equipment=primary=="weapon"?"Weapon":accessory?"Accessory":"Armor";
        string raw=Get("item_category")??(legacy?"QuestItem":primary!="etcitem"?equipment:
            taught>0?"Spellbook":id==2003?"Currency":action=="USE"?"Consumable":"Miscellaneous");
        string cat=Enum.GetNames(typeof(ItemCategory)).FirstOrDefault(s=>s.Equals(raw,StringComparison.OrdinalIgnoreCase));
        if(cat==null || (Get("quest_item")!=null && legacy!=(cat=="QuestItem")) ||
            (primary!="etcitem"?cat!=equipment:cat is "Weapon" or "Armor" or "Accessory") ||
            (cat=="QuestItem" && (body!=null || action is not (null or "NONE") || Get("handler")!=null || taught!=0 || id==2003)) ||
            taught<0 || taught>0 && cat!="Spellbook" || id==2003 && primary=="etcitem" && cat!="Currency")
            throw new InvalidDataException($"#{id} incompatible category {raw}");
        return new Row{Id=id,Name=name,Key=Get("icon")??"",Description=Get("description"),Category=cat,
            Type=Get("weapon_type")??(Get("handler")?.EndsWith("Potion",StringComparison.Ordinal)==true?"Potion":cat)};
    }
    static string DestinationPath(string folder)
    {
        string path=Path.GetFullPath(folder).Replace('\\','/').TrimEnd('/');
        string root=Application.dataPath;
        if(!path.StartsWith(root+"/",StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Select a folder under Assets.");
        for(var d=new DirectoryInfo(path);d!=null && d.FullName.Length>root.Length;d=d.Parent)
            if(d.Exists && (d.Attributes&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Linked destinations are unsupported.");
        return "Assets"+path.Substring(root.Length);
    }
    static IEnumerable<string> Candidates(Row r)
    {
        string exact=FileName(r.Key);
        if(exact==null) yield break;
        // Explicit legacy aliases for shared server keys and hand-authored filenames.
        if(r.Id==2005 && r.Key=="icon.health_potion"){yield return "InstantHealthPotion.png";yield break;}
        if(r.Id==2002 && r.Key=="icon.mana_potion"){yield return "InstantManaPotion.png";yield return "mana_potion.png";yield break;}
        if(r.Id==2006 && r.Key=="icon.mana_potion"){yield return "ManaPotion.png";yield return "ManaRegenerationPotion.png";yield break;}
        yield return exact;
        if(r.Key=="icon.gold") yield return "veyr.png";
        if(r.Key=="icon.health_potion") yield return "HealthPotion.png";
        if(r.Key=="icon.mana_potion") yield return "ManaPotion.png";
        yield return "icon_"+exact;
        if(r.Key=="icon.gold")yield return "Icon_veyr.png";
    }
    static bool InventorySize(string file)
    {
        using var reader=new BinaryReader(File.OpenRead(file));
        return reader.BaseStream.Length>=24 && reader.ReadUInt64()==0x0A1A0A0D474E5089UL &&
            reader.ReadUInt64()==0x524448490D000000UL && reader.ReadUInt64()==0x2000000020000000UL;
    }
    internal void Duplicate(string message){Duplicates++; Errors.Add(message);}
    internal ItemImportPlan(string source,string artwork,string iconFolder,string assetFolder)
    {
        icons=DestinationPath(iconFolder);dest=DestinationPath(assetFolder);
        db=AssetDatabase.LoadAssetAtPath<ItemVisualDatabase>(Database);
        if(!db)throw new InvalidDataException("Missing "+Database);
        var known=new Dictionary<int,ItemVisualAsset>();
        foreach(string guid in AssetDatabase.FindAssets("t:ItemVisualAsset",new[]{"Assets"}))
        {
            var path=AssetDatabase.GUIDToAssetPath(guid);
            var asset=AssetDatabase.LoadAssetAtPath<ItemVisualAsset>(path);
            if(!asset || asset.Definition==null || asset.Definition.ItemId<=0){Errors.Add("Invalid asset "+path);Invalid++;continue;}
            int id=asset.Definition.ItemId;
            if(!known.TryAdd(id,asset)) Duplicate($"Duplicate asset #{id} in {path} and {AssetDatabase.GetAssetPath(known[id])}");
        }
        var refs=new HashSet<ItemVisualAsset>();
        var list=new SerializedObject(db).FindProperty("itemAssets");
        for(int i=0;i<list.arraySize;i++)
        {
            var asset=list.GetArrayElementAtIndex(i).objectReferenceValue as ItemVisualAsset;
            if(!asset){Errors.Add("Broken database reference "+i);Invalid++;}
            else if(!refs.Add(asset)) Duplicate("Duplicate registry reference "+AssetDatabase.GetAssetPath(asset));
        }
        Unregistered=known.Values.Count(a=>!refs.Contains(a));
        var ids=new HashSet<int>();
        foreach(string file in Directory.GetFiles(source,"*.xml").OrderBy(f=>f))
        {
            try
            {
                var root=XDocument.Load(file).Root;
                if(root.Name!="items")throw new InvalidDataException("Expected items root");
                foreach(var item in root.Elements("item"))
                {
                    Discovered++;
                    try
                    {
                        var r=Parse(item);
                        if(!ids.Add(r.Id)){Duplicate("Duplicate XML ID "+r.Id+" in "+file);continue;}
                        known.TryGetValue(r.Id,out r.Asset);
                        r.Registered=r.Asset && refs.Contains(r.Asset);
                        r.Path=r.Asset?AssetDatabase.GetAssetPath(r.Asset):$"{dest}/Item_{r.Id}.asset";
                        if(!r.Asset && (File.Exists(r.Path)||File.Exists(r.Path+".meta")))throw new InvalidDataException("Occupied "+r.Path);
                        bool assigned=r.Asset && r.Asset.Definition.AuthoredIcon;
                        if(assigned && (r.Category=="CraftingMaterial" || r.Category=="EmpowermentScroll"))
                        {
                            var current=Path.GetFileName(AssetDatabase.GetAssetPath(r.Asset.Definition.AuthoredIcon));
                            r.Review=!Candidates(r).Contains(current,StringComparer.OrdinalIgnoreCase);
                            if(r.Review)r.ReviewFile="Kept "+current;
                        }
                        if(!assigned)
                        {
                            foreach(var candidate in Candidates(r))
                            {
                                string target=icons+"/"+candidate;
                                if(File.Exists(target))
                                {
                                    if(!InventorySize(target) || !AssetDatabase.LoadAssetAtPath<Sprite>(target))
                                        throw new InvalidDataException("Check existing sprite "+target);
                                    r.IconPath=target;break;
                                }
                                if(string.IsNullOrWhiteSpace(artwork)) continue;
                                string src=Path.Combine(artwork,candidate);
                                if(!File.Exists(src))continue;
                                if(!InventorySize(src))throw new InvalidDataException("Expected 32×32 PNG "+src);
                                if(File.Exists(target+".meta"))throw new InvalidDataException("Existing meta "+target);
                                r.SourceFile=src;r.IconPath=target;break;
                            }
                        }
                        r.Missing=!assigned && r.IconPath==null;
                        if(r.Asset)r.Changed=Configure(r.Asset,r,null,false) || r.IconPath!=null;
                        Rows.Add(r);
                    }
                    catch(Exception ex){Invalid++;Errors.Add(file+"  "+item.Attribute("id")+"  "+ex.Message);}
                }
            }
            catch(Exception ex){Invalid++;Errors.Add(file+"  "+ex.Message);}
        }
        if(Discovered==0){Errors.Add("No item definitions in "+source);Invalid++;}
        foreach(var pair in known.Where(x=>!ids.Contains(x.Key)))Extra.Add($"Unity-only #{pair.Key} {AssetDatabase.GetAssetPath(pair.Value)}");
        Rows.Sort((a,b)=>a.Id.CompareTo(b.Id));
    }
    static bool Configure(ItemVisualAsset asset,Row r,Sprite sprite,bool apply)
    {
        var serialized=new SerializedObject(asset);
        var def=serialized.FindProperty("definition");
        SerializedProperty At(string field)=>def.FindPropertyRelative(field);
        void Set(string field,string value)
        {
            var prop=At(field);
            if(!string.IsNullOrWhiteSpace(value) && prop.stringValue!=value)prop.stringValue=value;
        }
        if(!r.Asset)At("itemId").intValue=r.Id;
        Set("itemName",r.Name);Set("type",r.Type);Set("itemCategory",r.Category);
        if(At("iconKey").stringValue!=r.Key)At("iconKey").stringValue=r.Key;
        Set("description",r.Description);
        if(sprite && !At("icon").objectReferenceValue) At("icon").objectReferenceValue=sprite;
        if(!serialized.hasModifiedProperties)return false;
        if(apply)
        {
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(asset);
        }
        return true;
    }
    static void Folder(string path)
    {
        if(AssetDatabase.IsValidFolder(path))return;
        string parent=path.Substring(0,path.LastIndexOf('/'));
        Folder(parent);
        if(string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent,Path.GetFileName(path))))
            throw new IOException("Cannot create "+path);
    }
    static Sprite ImportIcon(Row row)
    {
        if(row.IconPath==null)return null;
        if(row.SourceFile!=null && !File.Exists(row.IconPath))
        {
            if(!InventorySize(row.SourceFile)) throw new InvalidDataException(row.SourceFile);
            File.Copy(row.SourceFile,row.IconPath,false);
            AssetDatabase.ImportAsset(row.IconPath,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(row.IconPath);
            importer.textureType=TextureImporterType.Sprite;
            importer.spriteImportMode=SpriteImportMode.Single;
            importer.mipmapEnabled=false;importer.alphaIsTransparency=true;
            importer.textureCompression=TextureImporterCompression.Uncompressed;
            importer.sRGBTexture=true;importer.wrapMode=TextureWrapMode.Clamp;
            importer.filterMode=FilterMode.Bilinear;
            importer.SaveAndReimport();
        }
        var sprite=AssetDatabase.LoadAssetAtPath<Sprite>(row.IconPath);
        if(!sprite || sprite.rect.width!=32 || sprite.rect.height!=32)throw new InvalidDataException("Invalid sprite "+row.IconPath);
        return sprite;
    }
    internal int Apply(bool existing)
    {
        if(Errors.Count!=0 || EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Fix scan issues in Edit Mode first.");
        var rows=Rows.Where(r=>existing?r.Asset && (r.Changed || !r.Registered):!r.Asset || !r.Registered).ToArray();
        if(rows.Length==0)return 0;
        Folder(dest);Folder(icons);
        var so=new SerializedObject(db);
        var list=so.FindProperty("itemAssets");
        foreach(var r in rows)
        {
            bool create=!r.Asset;
            var asset=create?ScriptableObject.CreateInstance<ItemVisualAsset>():r.Asset;
            if(create || existing)
            {
                Configure(asset,r,ImportIcon(r),true);
                if(create)
                {
                    if(File.Exists(r.Path) || File.Exists(r.Path+".meta"))throw new IOException("Occupied "+r.Path);
                    AssetDatabase.CreateAsset(asset,r.Path);
                }
                AssetDatabase.SaveAssetIfDirty(asset);
            }
            if(!r.Registered)list.GetArrayElementAtIndex(list.arraySize++).objectReferenceValue=asset;
        }
        if(so.ApplyModifiedProperties())AssetDatabase.SaveAssetIfDirty(db);
        return rows.Length;
    }
}

internal sealed class ItemImporterWindow : EditorWindow
{
    string source,art,icons,dest,notice;
    string category="All",status="All";
    ItemImportPlan plan;
    Vector2 scroll;
    static readonly string[] Categories=new[]{"All"}.Concat(Enum.GetNames(typeof(ItemCategory))).ToArray();
    static readonly string[] States={"All","New","Changed","Missing icon","Unregistered","Current","Review icon","Errors"};
    const string Prefix="Aetheia.ItemImporter.";
    [MenuItem("Tools/Aetheia/Item Importer")]
    static void Open()=>GetWindow<ItemImporterWindow>("Item Importer");
    void OnEnable()
    {
        minSize=new Vector2(615,430);
        source=EditorPrefs.GetString(Prefix+"XML",ItemImportPlan.Source);
        art=EditorPrefs.GetString(Prefix+"Artwork",Directory.Exists(ItemImportPlan.Artwork)?ItemImportPlan.Artwork:"");
        icons=EditorPrefs.GetString(Prefix+"Icons",ItemImportPlan.Icons);
        dest=EditorPrefs.GetString(Prefix+"Items",ItemImportPlan.Destination);
    }
    void PathField(string id,string label,ref string value)
    {
        GUILayout.BeginHorizontal();
        string next=EditorGUILayout.TextField(label,value);
        if(GUILayout.Button("Browse",GUILayout.Width(72)))
        {
            string path=EditorUtility.OpenFolderPanel(label,value,"");
            if(path!="")next=path;
        }
        if(next!=value){value=next;EditorPrefs.SetString(Prefix+id,value);plan=null;notice=null;}
        GUILayout.EndHorizontal();
    }
    ItemImportPlan Read()=>new(source,art,icons,dest);
    void Scan()
    {
        plan=null;notice=null;
        try {plan=Read();scroll=Vector2.zero;}
        catch(Exception e){notice=e.Message;}
    }
    void Apply(bool sync)
    {
        if(!EditorUtility.DisplayDialog("Review item changes",plan.Summary+"\n"+
            (sync?"Update existing metadata and fill missing sprites?":"Create missing assets and register unlisted items?")+
            "\nFilters only affect the preview. Existing artwork and models are kept.","Apply","Cancel"))return;
        try
        {
            var fresh=Read();
            if(fresh.Report!=plan.Report){plan=fresh;notice="Source changed. Review the new preview.";return;}
            int changed=fresh.Apply(sync);
            Scan();notice=changed+" assets processed.";
        }
        catch(Exception e){plan=null;notice=e.Message;}
    }
    void OnGUI()
    {
        EditorGUILayout.LabelField("ITEM CATALOG",EditorStyles.boldLabel);
        PathField("XML","Server XML source",ref source);
        PathField("Artwork","Artwork source (32×32)",ref art);
        PathField("Icons","Destination icons",ref icons);
        PathField("Items","Destination item assets",ref dest);
        if(!Directory.Exists(art)) EditorGUILayout.HelpBox("Select the approved 32×32 folder. Only existing sprites are available.",MessageType.Warning);
        GUILayout.BeginHorizontal();
        if(GUILayout.Button("Scan and Preview") | GUILayout.Button("Validate Registry")) Scan();
        GUILayout.EndHorizontal();
        if(notice!=null)EditorGUILayout.HelpBox(notice,MessageType.Info);
        if(plan==null)return;
        EditorGUILayout.HelpBox(plan.Summary,plan.Errors.Count>0?MessageType.Error:MessageType.Info);
        GUILayout.BeginHorizontal();
        using(new EditorGUI.DisabledScope(plan.Errors.Count>0 || EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if(GUILayout.Button("Import New Items"))Apply(false);
            if(GUILayout.Button("Synchronize Existing Items"))Apply(true);
        }
        GUILayout.EndHorizontal();
        if(plan==null)return;
        GUILayout.BeginHorizontal();
        category=Categories[EditorGUILayout.Popup(Array.IndexOf(Categories,category),Categories)];
        status=States[EditorGUILayout.Popup(Array.IndexOf(States,status),States)];
        GUILayout.EndHorizontal();
        scroll=EditorGUILayout.BeginScrollView(scroll);
        foreach(var error in plan.Errors)EditorGUILayout.HelpBox(error,MessageType.Error);
        foreach(var warning in plan.Extra)EditorGUILayout.HelpBox(warning,MessageType.Warning);
        foreach(var r in plan.Rows)
            if((category=="All" || r.Category==category) && (status=="All" || r.Status.Contains(status)))
                EditorGUILayout.LabelField(r.Preview,EditorStyles.wordWrappedLabel);
        EditorGUILayout.EndScrollView();
    }
}
#endif
