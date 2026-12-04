#if UNITY_EDITOR || VALLEY_FIX_CAPTURE
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Unity.Profiling;
using Aetheia.EnvironmentArt;
#if UNITY_EDITOR
using UnityEditor;
#endif

public sealed class ValleyFinalCapture : MonoBehaviour
{
    static string Root => Path.Combine(
#if UNITY_EDITOR
        Environment.CurrentDirectory,
#else
        Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Application.dataPath))),
#endif
        "Backups", "Task9AFix");

#if UNITY_EDITOR
    [InitializeOnLoadMethod]
    static void Load() => EditorApplication.update += EditorTick;
    static void EditorTick()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        string signal = Path.Combine(Root, "verify");
        if (!File.Exists(signal)) return;
        if (!Application.isPlaying)
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode &&
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().path=="Assets/_Recovery/0.unity")
                EditorApplication.EnterPlaymode();
            return;
        }
        if (!Ready()) return;
        File.Delete(signal);
        new GameObject("Temporary final benchmark").AddComponent<ValleyFinalCapture>();
    }
#else
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Begin() => new GameObject("Temporary final benchmark").AddComponent<ValleyFinalCapture>();
#endif
    static bool Ready() => GameServerConnection.Instance && GameServerConnection.Instance.IsConnected &&
        LocalPlayer.Instance && LocalPlayer.Instance.PlayerId > 0 &&
        (!LoginManager.Instance || !LoginManager.Instance.gameObject.activeSelf);
    IEnumerator Start()
    {
        while (!Ready()) yield return null;
        string dir=Path.Combine(Root, Application.isEditor?"after":"player");
        Directory.CreateDirectory(dir);
        Camera cam=Camera.main;
        var rp=UniversalRenderPipeline.asset;
        var w=FindAnyObjectByType<ValleyAtmosphere>();
        var originalMode=w.weather;
        int cascades=rp.shadowCascadeCount;
        var angle=w.sunlightAngles;
        var ao=rp.rendererDataList[0].rendererFeatures.Find(f=>f && f.name=="ScreenSpaceAmbientOcclusion");
        const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public;
        var settings=ao.GetType().GetField("m_Settings",flags).GetValue(ao);
        var down=settings.GetType().GetField("Downsample",flags);
        bool half=(bool)down.GetValue(settings);
        try
        {
            yield return new WaitForSecondsRealtime(4);
            using (var alloc=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame"))
            using (var calls=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count"))
            {
                FrameTiming[] timing=new FrameTiming[1];
                foreach (string phase in new[]{"PriorQuality","Original","Clear","Rain","ClearRepeat"})
                {
                    bool prior=phase=="PriorQuality";
                    rp.shadowCascadeCount=prior?4:cascades;
                    down.SetValue(settings,prior?false:half);
                    w.sunlightAngles=prior?new Vector3(34,-48,0):angle;
                    var mode=phase=="Original"?ValleyAtmosphere.Weather.Original:phase=="Rain"?ValleyAtmosphere.Weather.Rain:ValleyAtmosphere.Weather.Clear;
                    w.weather=mode;
                    File.WriteAllText(Path.Combine(dir,"status"),mode+" warming");
                    double start=Time.realtimeSinceStartupAsDouble,max=0;
                    do { yield return null; max=Math.Max(max,Time.unscaledDeltaTime*1000); }
                    while (Time.realtimeSinceStartupAsDouble-start<10
#if UNITY_EDITOR
                        || ShaderUtil.anythingCompiling
#endif
                    );
                    const int n=300;
                    double[] frames=new double[n],cpu=new double[n],gpu=new double[n],main=new double[n],wait=new double[n],draws=new double[n],gc=new double[n];
                    Vector3 pos=cam.transform.position; Quaternion rot=cam.transform.rotation; int count=GC.CollectionCount(0), focus=0;
                    for(int j=0;j<n;j++){
                        FrameTimingManager.CaptureFrameTimings(); yield return null;
                        frames[j]=Time.unscaledDeltaTime*1000;
                        if(Application.isFocused)focus++;
                        if(FrameTimingManager.GetLatestTimings(1,timing)>0){
                            cpu[j]=timing[0].cpuFrameTime; gpu[j]=timing[0].gpuFrameTime;
                            main[j]=timing[0].cpuMainThreadFrameTime; wait[j]=timing[0].cpuMainThreadPresentWaitTime;
                        }
#if UNITY_EDITOR
                        draws[j]=UnityStats.drawCalls;
#else
                        draws[j]=calls.Valid?calls.LastValue:-1;
#endif
                        gc[j]=alloc.Valid?alloc.LastValue:-1;
                    }
                    var rain=w.GetComponentInChildren<ParticleSystem>();
                    string line=$"{phase}: drift={Vector3.Distance(pos,cam.transform.position):F3}/{Quaternion.Angle(rot,cam.transform.rotation):F2} ssaoHalf={down.GetValue(settings)} median={P(frames,.5):F2} p95={P(frames,.95):F2} p99={P(frames,.99):F2} cpu={P(cpu,.5):F2} gpu={P(gpu,.5):F2} main={P(main,.5):F2} presentWait={P(wait,.5):F2} draws={P(draws,.5)} allocBytes={P(gc,.5)} gc0={GC.CollectionCount(0)-count} MB={Profiler.GetTotalAllocatedMemoryLong()/1048576} warmMax={max:F1} focused={focus}/{n} size={Screen.width}x{Screen.height} pos={cam.transform.position} rot={cam.transform.eulerAngles} cascades={UniversalRenderPipeline.asset.shadowCascadeCount} fog={RenderSettings.fogEndDistance} sunAngles={RenderSettings.sun.transform.eulerAngles} particles={(rain?rain.particleCount:0)} cams={Camera.allCamerasCount}";
                    File.AppendAllText(Path.Combine(dir,"samples.txt"),line+Environment.NewLine);
                    ScreenCapture.CaptureScreenshot(Path.Combine(dir,phase+".png"));
                    yield return new WaitForEndOfFrame(); yield return null;
                }
            }
        }
        finally {rp.shadowCascadeCount=cascades;down.SetValue(settings,half);w.sunlightAngles=angle;w.weather=originalMode;}
        File.WriteAllText(Path.Combine(dir,"status"),"done");
        Destroy(gameObject);
    }
    static double P(double[] a,double q){Array.Sort(a);return a[(int)Math.Ceiling(q*a.Length)-1];}
}
#endif

