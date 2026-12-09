using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Animations;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.Animations;
using System.Collections.Generic;
using UnityEditor.SceneManagement;
using System;
using System.Linq;
using System.IO;
using System.Globalization;
using Object=UnityEngine.Object;
[InitializeOnLoad] static class BearFootTest {
 const string Q="Temp/IronhideQA/", D="Assets/Aetheia/IronhideBear/";
 static BearFootTest(){EditorApplication.update+=Check;}
 static void Check(){if(!File.Exists(Q+"feet")||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode)return;File.Delete(Q+"feet");try{Run();}catch(Exception ex){File.AppendAllText(Q+"feeterr",ex.ToString());}}
 static void Run(){
 var ctrl=AssetDatabase.LoadAssetAtPath<AnimatorController>(D+"Ironhide Test.controller");
 var src="Assets/Aetheia/DwarfPreview/";
 var st=ctrl.layers[0].stateMachine.states;
 foreach(var state in st){
 string n=state.state.name;
 var clip=AssetDatabase.LoadAssetAtPath<AnimationClip>((n=="Walking"?D+"Bear ":src)+n+".anim");
 state.state.motion=clip;EditorUtility.SetDirty(state.state);
 if(n!="Walking")continue;
 for(int k=0;k<2;k++){
 string side=k==0?"left":"right";
 AnimationUtility.SetEditorCurve(clip,EditorCurveBinding.FloatCurve("",typeof(IronhidePawContact),side+"Lift"),null);
 var curve=new AnimationCurve();
 for(int i=0;i<=100;i++){float phase=i*.01f;float p=Mathf.Repeat(phase-(k==0?.78f:.32f),1f)/(k==0?.46f:.40f);
 curve.AddKey(phase*clip.length,p<1?.12f/2.4577525f*Mathf.Pow(Mathf.Sin(p*Mathf.PI),2):0);}
 AnimationUtility.SetEditorCurve(clip,EditorCurveBinding.FloatCurve("",typeof(IronhidePawContact),side+"Clearance"),curve);
 }}
 using(var scope=new PrefabUtility.EditPrefabContentsScope(D+"Ironhide Bear Test.prefab")){
 var c=scope.prefabContentsRoot.GetComponentInChildren<IronhidePawContact>();var so=new SerializedObject(c);var lines=File.ReadAllLines(Q+"markers");for(int k=0;k<2;k++){
 var ar=so.FindProperty(k==0?"leftPadVertices":"rightPadVertices");var ids=lines[k].Split(',').Select(int.Parse).ToArray();ar.arraySize=ids.Length;for(int i=0;i<ids.Length;i++)ar.GetArrayElementAtIndex(i).intValue=ids[i];}so.ApplyModifiedPropertiesWithoutUndo();}
 AssetDatabase.SaveAssets();}
}