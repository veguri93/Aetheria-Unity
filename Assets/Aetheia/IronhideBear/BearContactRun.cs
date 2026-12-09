#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Animations;
using System;
using System.IO;
using System.Linq;
[InitializeOnLoad,DefaultExecutionOrder(20000)]
public class BearContactRun : MonoBehaviour {
 const string D="Assets/Aetheia/IronhideBear/",Q="Temp/IronhideQA/";
 static BearContactRun(){EditorApplication.update+=Check;EditorApplication.playModeStateChanged+=Restore;}
 static void Check(){if(!File.Exists(Q+"playfeet")||EditorApplication.isCompiling||EditorApplication.isPlayingOrWillChangePlaymode)return;
 File.Delete(Q+"playfeet");var orig=EditorSceneManager.playModeStartScene;SessionState.SetString("BearQAprev",orig?AssetDatabase.GetAssetPath(orig):"");SessionState.SetBool("BearQA",true);
 EditorSceneManager.playModeStartScene=AssetDatabase.LoadAssetAtPath<SceneAsset>(D+"Ironhide Bear Preview.unity");EditorApplication.EnterPlaymode();}
 static void Restore(PlayModeStateChange state){if(state!=PlayModeStateChange.EnteredEditMode||!SessionState.GetBool("BearQA",false))return;
 var p=SessionState.GetString("BearQAprev","");EditorSceneManager.playModeStartScene=string.IsNullOrEmpty(p)?null:AssetDatabase.LoadAssetAtPath<SceneAsset>(p);SessionState.SetBool("BearQA",false);}
 [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
 static void Boot(){if(SessionState.GetBool("BearQA",false))new GameObject("Bear contact test").AddComponent<BearContactRun>();}
 Animator a;SkinnedMeshRenderer skin;Transform[] foot;int[][] indices;int tick,clipIndex;string[] names={"Idle","Walking","Attack"};
 RuntimeAnimatorController controller;StreamWriter w;AnimationClipPlayable cp;PlayableGraph graph; AnimationClip clip;const int steps=241;bool transitions; int transitionTick;Camera cam;
 void Start(){a=FindFirstObjectByType<IronhidePawContact>().GetComponent<Animator>();skin=a.GetComponentInChildren<SkinnedMeshRenderer>();skin.updateWhenOffscreen=true;a.cullingMode=AnimatorCullingMode.AlwaysAnimate;cam=Camera.main;controller=a.runtimeAnimatorController;a.runtimeAnimatorController=null;
 var b=skin.bones;var ws=skin.sharedMesh.boneWeights;foot=new[]{a.GetBoneTransform(HumanBodyBones.LeftFoot),a.GetBoneTransform(HumanBodyBones.RightFoot)};
 indices=foot.Select(f=>Enumerable.Range(0,ws.Length).Where(i=>b[ws[i].boneIndex0].IsChildOf(f)).ToArray()).ToArray();
 w=new StreamWriter(Q+"playfeet.csv");w.AutoFlush=true;w.WriteLine("clip,phase,side,sole,ankle,toe,hip,z,x");Begin();}
 void Begin(){clip=AssetDatabase.LoadAssetAtPath<AnimationClip>((clipIndex==1?D+"Bear ":"Assets/Aetheia/DwarfPreview/")+names[clipIndex]+".anim");graph=PlayableGraph.Create();graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);cp=AnimationClipPlayable.Create(graph,clip);cp.SetApplyFootIK(true);cp.SetApplyPlayableIK(true);AnimationPlayableOutput.Create(graph,"Bear",a).SetSourcePlayable(cp);graph.Play();}
 void Update(){if(w==null)return;if(!transitions){cp.SetTime(clip.length*tick/steps);graph.Evaluate(0);}else{if(transitionTick==5)a.SetBool("Moving",true);if(transitionTick==85)a.SetBool("Moving",false);if(transitionTick==115)a.SetTrigger("Swipe");a.Update(1f/90f);}}
 void LateUpdate(){if(w==null)return;float phase=(float)tick/steps;var v=World(skin);for(int k=0;k<2;k++){var f=foot[k];w.WriteLine(FormattableString.Invariant($"{(transitions?"Controller"+a.GetCurrentAnimatorStateInfo(0).shortNameHash:names[clipIndex])},{phase},{k},{indices[k].Min(j=>v[j].y)},{f.position.y},{f.GetChild(0).position.y},{a.GetBoneTransform(HumanBodyBones.Hips).position.y},{f.position.z},{f.position.x}"));}
 if(!transitions&&tick%30==0)Capture(cam,Q+"verified"+names[clipIndex]+tick+".png");
 if(transitions){if(++transitionTick>270){w.Dispose();w=null;EditorApplication.ExitPlaymode();}return;}
 if(++tick<=steps)return;graph.Destroy();tick=0;if(++clipIndex<3)Begin();else{transitions=true;a.runtimeAnimatorController=controller;a.Rebind();a.Update(0);}} 
 void OnDestroy(){if(graph.IsValid())graph.Destroy();w?.Dispose();} static Vector3[] World(SkinnedMeshRenderer s){
 var mesh=s.sharedMesh;var bones=s.bones;var bind=mesh.bindposes;var w=mesh.boneWeights;var v=mesh.vertices;
 var ms=bind.Select((m,i)=>bones[i].localToWorldMatrix*m).ToArray();
 for(int i=0;i<v.Length;i++){var p=v[i];var b=w[i];v[i]=ms[b.boneIndex0].MultiplyPoint3x4(p)*b.weight0+ms[b.boneIndex1].MultiplyPoint3x4(p)*b.weight1+ms[b.boneIndex2].MultiplyPoint3x4(p)*b.weight2+ms[b.boneIndex3].MultiplyPoint3x4(p)*b.weight3;}return v;}
 static void Capture(Camera cam,string path){var rt=RenderTexture.GetTemporary(560,600,24);var old=RenderTexture.active;var tex=new Texture2D(560,600,TextureFormat.RGB24,false);
 try{cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,560,600),0,0);tex.Apply();File.WriteAllBytes(path,tex.EncodeToPNG());}finally{cam.targetTexture=null;RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);UnityEngine.Object.Destroy(tex);}}
}



#endif
