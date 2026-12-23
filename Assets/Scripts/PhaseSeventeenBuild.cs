#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Build.Reporting;
using System.IO;
using System.Linq;

internal static class PhaseSeventeenBuild
{
    [InitializeOnLoadMethod]
    static void Register()=>EditorApplication.update+=Check;
    static void Check()
    {
        const string request="Builds/Phase17/build.request";
        if(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
           EditorApplication.isUpdating || !File.Exists(request)) return;
        File.Delete(request);
        try { Run(); }
        catch(System.Exception e){File.WriteAllText("Builds/Phase17/build-error.txt",e.ToString());}
    }

    public static void Run()
    {
        const string scene="Assets/_Recovery/0.unity";
        string folder="Builds/Phase17/Client-"+System.DateTime.Now.ToString("yyyyMMdd-HHmmss");
        if(Directory.Exists(folder) || !EditorBuildSettings.scenes.Any(s=>s.enabled && s.path==scene))
            throw new System.InvalidOperationException("Build destination exists or scene disabled.");
        Directory.CreateDirectory(folder);
        File.WriteAllText("Builds/Phase17/destination.txt",Path.GetFullPath(folder));
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
            scenes=new[]{scene},locationPathName=folder+"/Aetheia.exe",
            target=BuildTarget.StandaloneWindows64,options=BuildOptions.Development|BuildOptions.DetailedBuildReport});
        File.WriteAllLines("Builds/Phase17/build.txt",new[]{report.summary.result.ToString(),report.summary.totalErrors.ToString(),
            report.summary.totalWarnings.ToString(),report.summary.outputPath,scene}.Concat(report.packedAssets
            .SelectMany(pack=>pack.contents).Select(c=>c.sourceAssetPath).Distinct()));
        if(report.summary.result!=BuildResult.Succeeded) throw new System.Exception("Player build failed.");
    }
}
#endif
