using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Animations;
using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using Object=UnityEngine.Object;

[InitializeOnLoad] internal static class DwarfGaitQA {
 const string D="Assets/Aetheia/DwarfPreview/", Q="Temp/DwarfGait/";
 static DwarfGaitQA(){EditorApplication.update+=Run;}
 static void Log(string s)=>File.AppendAllText(Q+"measure.txt",s+"\n");
 static void Run(){
 if(EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isUpdating||EditorApplication.isCompiling||!File.Exists(Q+"measure"))return;
 File.Delete(Q+"measure");
 var stage=UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
 try{
 var p=PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player.prefab"),stage) as GameObject;
 var human=p.GetComponentInChildren<Animator>();var hr=human.GetComponentsInChildren<SkinnedMeshRenderer>();
 human.Rebind();human.Update(0);Log("human "+BoundsOf(hr)+" actor scale "+p.transform.localScale+" rig scale "+human.transform.localScale);
 var dwarf=PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Aetheia/Resources/Characters/Male Dwarf.prefab"),stage) as GameObject;
 dwarf.transform.localScale=human.transform.localScale;
 var a=dwarf.GetComponentInChildren<Animator>(); a.cullingMode=AnimatorCullingMode.AlwaysAnimate;a.applyRootMotion=false;
 var r=a.GetComponentsInChildren<SkinnedMeshRenderer>().OrderBy(v=>v.name).First();
 var graph=PlayableGraph.Create();graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
 try{
 var output=AnimationPlayableOutput.Create(graph,"check",a);graph.Play();
 foreach(var n in new[]{"Idle","Walking"}){
 var clip=AssetDatabase.LoadAssetAtPath<AnimationClip>(D+n+".anim");var cp=AnimationClipPlayable.Create(graph,clip);output.SetSourcePlayable(cp);cp.SetApplyFootIK(false);
 var rows=new List<string>();
 for(int i=0;i<32;i++){
 cp.SetTime(i*clip.length/32.0);graph.Evaluate(0);
 Transform bone(HumanBodyBones b)=>a.GetBoneTransform(b);
 var foot=bone(HumanBodyBones.LeftFoot);var toe=bone(HumanBodyBones.LeftToes);
 var v=toe.position-foot.position;var bound=BoundsOf(new[]{r});if(i==0)Log(n+" "+bound+" clip "+clip.length+" foot-to-toe "+v.ToString("F4"));
 rows.Add(string.Join(",",i,foot.position.y,foot.position.z,Mathf.Atan2(v.y,v.z)*Mathf.Rad2Deg,bound.min.y,bone(HumanBodyBones.LeftLowerLeg).position.y,bone(HumanBodyBones.Hips).position.y));
 }
 File.WriteAllLines(Q+n+".csv",rows);graph.DestroyPlayable(cp);
 }
 }finally{graph.Destroy();}
 }catch(Exception e){Log(e.ToString());}finally{UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(stage);}
 }
 static Bounds BoundsOf(IEnumerable<SkinnedMeshRenderer> rs){var mesh=new Mesh();var bounds=new Bounds();bool first=true;
 foreach(var r in rs){r.BakeMesh(mesh);foreach(var v in mesh.vertices){var w=r.transform.TransformPoint(v);if(first){bounds=new Bounds(w,Vector3.zero);first=false;}else bounds.Encapsulate(w);}}
 Object.DestroyImmediate(mesh);return bounds;}
}
