#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

internal sealed class SkillImporter : EditorWindow
{
    const string DatabasePath="Assets/Database/SkillDatabase.asset";
    const string Destination="Assets/Database/SkillIcons";
    string xml=@"C:\GameServer\GameServer\GameServer\bin\Release\net8.0\Game\Data\Skills", art="";
    Vector2 scroll;
    internal sealed class Plan
    {
        internal readonly List<string> report=new();
        internal readonly Dictionary<string,string> files=new(StringComparer.Ordinal);
        internal readonly HashSet<string> conflicts=new(StringComparer.OrdinalIgnoreCase);
        internal readonly HashSet<string> expected=new(StringComparer.Ordinal);
        internal readonly List<string> add=new(), repair=new();
        internal int missing,unused;
        internal static IEnumerable<string> Keys(XElement skill)
        {
            string value=skill.Element("iconKey")?.Value.Trim();
            if(string.IsNullOrEmpty(value)) yield break;
            if(!value.StartsWith("#")) { yield return value; yield break; }
            var table=skill.Elements("table").Single(t=>(string)t.Attribute("name")==value);
            if(table.HasElements)
            {
                foreach(var v in table.Elements("value")) yield return v.Value.Trim();
            }
            else foreach(var v in table.Value.Split((char[])null,StringSplitOptions.RemoveEmptyEntries)) yield return v;
        }
        internal Plan(SkillDatabase db,IEnumerable<string> keys,IEnumerable<string> paths,string dest)
        {
            foreach(var k in keys)
            {
                if(!PublicMetadata.ValidSkillKey(k)) throw new InvalidDataException("Invalid XML icon key: "+k);
                expected.Add(k);
            }
            foreach(string path in paths)
            {
                string key=Path.GetFileNameWithoutExtension(path);
                if(!PublicMetadata.ValidSkillKey(key)) {report.Add("Invalid filename: "+path);continue;}
                if(!files.TryAdd(key,path)) conflicts.Add(key);
            }
            var all=expected.Concat(files.Keys).ToList();
            foreach(var row in db.icons)
            {
                if(row==null || !PublicMetadata.ValidSkillKey(row.key)) {report.Add("Invalid registry entry");continue;}
                all.Add(row.key);
            }
            foreach(var group in all.GroupBy(x=>x,StringComparer.OrdinalIgnoreCase).OrderBy(g=>g.Key,StringComparer.Ordinal))
            {
                var key=group.Key;
                var rows=db.icons.Where(x=>x!=null && x.key==key).ToArray();
                if(rows.Length>1 || group.Distinct().Count()>1) conflicts.Add(key);
                if(conflicts.Contains(key)) { report.Add("Conflict: "+key);continue; }
                bool used=expected.Contains(key);
                if(!used) unused++;
                string status;
                if(rows.Length==1 && rows[0].sprite) status="Preserve";
                else if(!used) status="Unused";
                else
                {
                    var target=dest+"/"+key+".png";
                    if(File.Exists(target) && !AssetDatabase.LoadAssetAtPath<Sprite>(target))
                    {conflicts.Add(key);report.Add("Existing non-sprite: "+target);continue;}
                    if(File.Exists(target) && files.TryGetValue(key,out var source) &&
                       !File.ReadAllBytes(source).SequenceEqual(File.ReadAllBytes(target)))
                    {conflicts.Add(key);report.Add("Different artwork: "+target);continue;}
                    if(!File.Exists(target) && !files.ContainsKey(key)) { missing++;status="Missing"; }
                    else if(rows.Length==0) {add.Add(key);status="Import";}
                    else {repair.Add(key);status="Repair";}
                }
                report.Add(status+"   "+key+(!used && status!="Unused"?"   (unused)":""));
            }
        }

        internal int Apply(SkillDatabase db,string dest,bool sync)
        {
            int changed=0;
            foreach(string key in sync?repair:add)
            {
                var rows=db.icons.Where(x=>x!=null && string.Equals(x.key,key,StringComparison.OrdinalIgnoreCase)).ToArray();
                if(conflicts.Contains(key) || (sync ? rows.Length!=1 || rows[0].key!=key || rows[0].sprite : rows.Length!=0)) continue;
                string target=dest+"/"+key+".png";
                if(!File.Exists(target))
                {
                    if(!files.TryGetValue(key,out string input) || !File.Exists(input) || File.Exists(target+".meta")) continue;
                    Directory.CreateDirectory(dest);
                    File.Copy(input,target,false);
                    AssetDatabase.ImportAsset(target,ImportAssetOptions.ForceSynchronousImport);
                    if(AssetImporter.GetAtPath(target) is not TextureImporter importer) continue;
                    importer.textureType=TextureImporterType.Sprite;
                    importer.spriteImportMode=SpriteImportMode.Single;
                    importer.alphaIsTransparency=true;
                    importer.mipmapEnabled=false;
                    importer.textureCompression=TextureImporterCompression.Uncompressed;
                    importer.SaveAndReimport();
                }
                var sprite=AssetDatabase.LoadAssetAtPath<Sprite>(target);
                if(!sprite) continue;
                if(changed++==0) Undo.RecordObject(db,"Bind skill icons");
                if(sync) rows[0].sprite=sprite;
                else db.icons.Add(new SkillDatabase.IconBinding{key=key,sprite=sprite});
                db.OnValidate();
                EditorUtility.SetDirty(db);
            }
            if(changed>0 && AssetDatabase.Contains(db)) AssetDatabase.SaveAssetIfDirty(db);
            return changed;
        }
    }
    Plan plan;
    string error;
    [MenuItem("Tools/Aetheia/Skill Importer")]
    static void Open()=>GetWindow<SkillImporter>("Skill Importer");
    void Folder(string label,ref string value)
    {
        GUILayout.Label(label);
        using(new EditorGUILayout.HorizontalScope())
        {
            value=EditorGUILayout.TextField(value);
            if(GUILayout.Button("Browse",GUILayout.Width(70)))
            {
                string path=EditorUtility.OpenFolderPanel(label,value,"");
                if(path.Length>0) {value=path;plan=null;}
            }
        }
    }
    Plan Scan(SkillDatabase db)
    {
        var keys=Directory.EnumerateFiles(xml,"*.xml").SelectMany(f=>XElement.Load(f).Elements("skill")).SelectMany(Plan.Keys);
        var files=art.Length==0?Enumerable.Empty<string>():Directory.EnumerateFiles(art,"*.png",SearchOption.AllDirectories);
        return new Plan(db,keys,files,Destination);
    }
    void OnGUI()
    {
        var db=AssetDatabase.LoadAssetAtPath<SkillDatabase>(DatabasePath);
        if(!db) {EditorGUILayout.HelpBox("Missing "+DatabasePath,MessageType.Error);return;}
        EditorGUI.BeginChangeCheck();
        Folder("Deployed skill XML",ref xml);
        Folder("Approved PNG directory",ref art);
        if(EditorGUI.EndChangeCheck()) plan=null;
        GUILayout.Label("Destination   "+Destination);
        if(GUILayout.Button("Open registry")) Selection.activeObject=db;
        try
        {
            if(GUILayout.Button("Scan and preview / Validate registry")) {plan=Scan(db);error=null;}
            if(plan!=null)
            {
                GUILayout.Label($"Keys {plan.expected.Count}   Missing {plan.missing}   Conflicts {plan.conflicts.Count}   Unused {plan.unused}");
                bool add=GUILayout.Button($"Import new icons ({plan.add.Count})");
                bool sync=GUILayout.Button($"Synchronize missing bindings ({plan.repair.Count})");
                if(add || sync)
                {
                    var next=Scan(db);
                    if(next.report.SequenceEqual(plan.report) && EditorUtility.DisplayDialog("Skill icons","Apply previewed bindings? Existing art is preserved.","Apply","Cancel"))
                        next.Apply(db,Destination,sync);
                    plan=Scan(db);
                }
                scroll=EditorGUILayout.BeginScrollView(scroll);
                foreach(string line in plan.report) GUILayout.Label(line);
                EditorGUILayout.EndScrollView();
            }
        }
        catch(ExitGUIException) { throw; }
        catch(Exception e) {plan=null;error=e.Message;}
        if(error!=null) EditorGUILayout.HelpBox(error,MessageType.Error);
    }
}
#endif
