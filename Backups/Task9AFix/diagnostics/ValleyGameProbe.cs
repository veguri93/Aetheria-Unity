#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Profiling;
using Unity.Profiling;
using Aetheia.EnvironmentArt;

[InitializeOnLoad]
static class ValleyGameProbeStart
{
    public const string Dir="Backups/Task9AFix/";
    static ValleyGameProbeStart(){EditorApplication.update+=Poll;}
    static void Poll(){
        if(!File.Exists(Dir+"run") || EditorApplication.isCompiling)return;
        if(!Application.isPlaying){
            if(!EditorApplication.isPlayingOrWillChangePlaymode && UnityEngine.SceneManagement.SceneManager.GetActiveScene().path=="Assets/_Recovery/0.unity" && !UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)EditorApplication.EnterPlaymode();
            return;
        }
        if(!GameServerConnection.Instance || !GameServerConnection.Instance.IsConnected || !LocalPlayer.Instance || LocalPlayer.Instance.PlayerId<=0 || (LoginManager.Instance && LoginManager.Instance.gameObject.activeSelf))return;
        File.Move(Dir+"run",Dir+"active");
        new GameObject("Temporary authenticated Game view benchmark").AddComponent<ValleyGameProbe>();
    }
}
public class ValleyGameProbe:MonoBehaviour
{
    const string D=ValleyGameProbeStart.Dir;
    ValleyAtmosphere w; BotanicalFloor grass; Camera cam; Light sun;
    UniversalRenderPipelineAsset rp; int cascades; float scale; ScriptableRendererFeature ao; bool aoActive; float grassRange; bool post; LightShadows shadows; ValleyAtmosphere.Weather oldWeather;
    readonly Dictionary<Renderer,Material[]> originals=new Dictionary<Renderer,Material[]>();
    readonly Dictionary<Material,Material> variants=new Dictionary<Material,Material>();
    Material originalGrass;
    FrameTiming[] timing=new FrameTiming[1];
    ProfilerRecorder gc;
    Material Old(Material mat){
        if(!mat)return mat;
        string key=mat.shader.name=="Aetheia/Botanical Groundcover"?"Botanical":mat.shader.name=="Aetheia/Woodland"?"Woodland":mat.shader.name=="Aetheia/Playable Valley/Ground"?"ValleyGround":null;
        if(key==null)return mat;
        if(!variants.TryGetValue(mat,out var copy)){copy=new Material(mat);copy.shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Editor/FixProbe/"+key+".shader");variants.Add(mat,copy);}
        return copy;
    }
    void BackupShaders(){
        foreach(var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include)){
            var a=r.sharedMaterials;var b=a.Select(Old).ToArray();if(!a.SequenceEqual(b)){originals.Add(r,a);r.sharedMaterials=b;}
        }
        originalGrass=grass.foliage;grass.foliage=Old(originalGrass);
    }
    void ResetMode(){
        if(!w)return;
        foreach(var kv in originals)if(kv.Key)kv.Key.sharedMaterials=kv.Value; originals.Clear();
        if(originalGrass){grass.foliage=originalGrass;originalGrass=null;}
        grass.viewDistance=grassRange;sun.shadows=shadows;rp.shadowCascadeCount=cascades;rp.renderScale=scale;if(ao)ao.SetActive(aoActive);
        cam.GetUniversalAdditionalCameraData().renderPostProcessing=post;w.weather=oldWeather;
    }
    void OnDisable(){ResetMode();gc.Dispose();foreach(var m in variants.Values)Destroy(m);}
    IEnumerator Start(){
        w=FindAnyObjectByType<ValleyAtmosphere>();grass=FindAnyObjectByType<BotanicalFloor>();cam=Camera.main;sun=RenderSettings.sun;rp=UniversalRenderPipeline.asset;
        scale=rp.renderScale;ao=AssetDatabase.LoadAllAssetsAtPath("Assets/Settings/PC_Renderer.asset").OfType<ScriptableRendererFeature>().FirstOrDefault(f=>f.name=="ScreenSpaceAmbientOcclusion");aoActive=ao && ao.isActive;oldWeather=w.weather;grassRange=grass.viewDistance;shadows=sun.shadows;cascades=rp.shadowCascadeCount;post=cam.GetUniversalAdditionalCameraData().renderPostProcessing;
        gc=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame");
        string run=File.ReadAllText(D+"active").Trim();string dir=D+run+"/";Directory.CreateDirectory(dir);
        string[] modes=run=="before"?new[]{"pre9A","Original","Clear","twoCascades","grass36","noPost","noAO","scale80","Rain","ClearRepeat"}:new[]{"Original","Clear","Rain","ClearRepeat"};
        foreach(string mode in modes){
            ResetMode();
            w.weather=mode=="pre9A"||mode=="Original"?ValleyAtmosphere.Weather.Original:mode=="Rain"?ValleyAtmosphere.Weather.Rain:ValleyAtmosphere.Weather.Clear;
            if(mode=="pre9A")BackupShaders();if(mode=="twoCascades")rp.shadowCascadeCount=2;
            if(mode=="scale80")rp.renderScale=.8f;if(mode=="noAO" && ao)ao.SetActive(false);if(mode=="grass36")grass.viewDistance=36;if(mode=="noPost")cam.GetUniversalAdditionalCameraData().renderPostProcessing=false;
            File.WriteAllText(D+"status",run+" "+mode+" warmup");
            double warm=Time.realtimeSinceStartupAsDouble,spike=0;
            do{yield return null;spike=Math.Max(spike,Time.unscaledDeltaTime*1000);}while(Time.realtimeSinceStartupAsDouble-warm<9 || ShaderUtil.anythingCompiling);
            const int N=150;var ms=new double[N];var cpu=new double[N];var gpu=new double[N];var main=new double[N];var wait=new double[N];var alloc=new double[N];var draws=new double[N];int focus=0;
            var pos=cam.transform.position;var rot=cam.transform.rotation;
            int gcBefore=GC.CollectionCount(0);File.WriteAllText(D+"status",run+" "+mode+" sampling");
            for(int j=0;j<N;j++){
                FrameTimingManager.CaptureFrameTimings();yield return null;
                ms[j]=Time.unscaledDeltaTime*1000;draws[j]=UnityStats.drawCalls;alloc[j]=gc.Valid?gc.LastValue:-1;
                if(Application.isFocused)focus++;
                if(FrameTimingManager.GetLatestTimings(1,timing)>0){gpu[j]=timing[0].gpuFrameTime;cpu[j]=timing[0].cpuFrameTime;main[j]=timing[0].cpuMainThreadFrameTime;wait[j]=timing[0].cpuMainThreadPresentWaitTime;}
            }
            string result=$"{mode}: median={P(ms,.5):F2} p95={P(ms,.95):F2} p99={P(ms,.99):F2} cpu={P(cpu,.5):F2} gpu={P(gpu,.5):F2} main={P(main,.5):F2} presentWait={P(wait,.5):F2} draws={P(draws,.5)} allocBytes={P(alloc,.5)} gc0={GC.CollectionCount(0)-gcBefore} MB={Profiler.GetTotalAllocatedMemoryLong()/1048576} warmMax={spike:F1} focused={focus}/{N} size={Screen.width}x{Screen.height} pos={pos} rot={rot.eulerAngles} drift={Vector3.Distance(pos,cam.transform.position):F3}/{Quaternion.Angle(rot,cam.transform.rotation):F2} sky={RenderSettings.skybox.name} sun={sun.intensity:F2} fog={RenderSettings.fogEndDistance} wet={Shader.GetGlobalFloat("_ValleyWetness"):F2} particles={(w.GetComponentInChildren<ParticleSystem>()?.particleCount ?? 0)} cams={Camera.allCamerasCount}";
            File.AppendAllText(dir+"samples.txt",result+Environment.NewLine);
            if(mode=="Original" || mode=="Clear" || mode=="Rain" || mode=="pre9A"){ScreenCapture.CaptureScreenshot(Path.GetFullPath(dir+mode+".png"));yield return new WaitForEndOfFrame();yield return null;}
        }
        ResetMode();File.Delete(D+"active");File.WriteAllText(D+"status",run+" done");Destroy(gameObject);
    }
    static double P(double[] a,double q){Array.Sort(a);return a[(int)Math.Ceiling(q*a.Length)-1];}
}

#endif
