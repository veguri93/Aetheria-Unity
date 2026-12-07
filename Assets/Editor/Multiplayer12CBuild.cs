using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

[InitializeOnLoad]
internal static class Multiplayer12CBuild
{
    const string Folder = "Builds/Multiplayer12C/";
    static Multiplayer12CBuild() { EditorApplication.update += Run; }
    static void Run()
    {
        string flag = Folder + "build.once";
        if (!File.Exists(flag) || EditorApplication.isPlayingOrWillChangePlaymode ||
            EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        File.Delete(flag);
        try {
            File.WriteAllText(Folder+"status.txt","Building");
            string exe = Path.GetFullPath(Folder+"Aetheia.exe");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[]{"Assets/_Recovery/0.unity"}, locationPathName=exe,
                target=BuildTarget.StandaloneWindows64, options=BuildOptions.Development });
            File.WriteAllText(Folder+"status.txt",report.summary.result+" errors="+report.summary.totalErrors);
            if(report.summary.result==BuildResult.Succeeded)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe,"-screen-fullscreen 0 -screen-width 960 -screen-height 600"){WorkingDirectory=Path.GetDirectoryName(exe)});
        } catch(Exception e){File.WriteAllText(Folder+"status.txt",e.ToString());}
    }
}
