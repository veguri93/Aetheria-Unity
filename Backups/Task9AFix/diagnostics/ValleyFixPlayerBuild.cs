#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

[InitializeOnLoad]
static class ValleyFixPlayerBuild
{
    const string Dir="Backups/Task9AFix/";
    static ValleyFixPlayerBuild() => EditorApplication.update += Poll;
    static void Poll()
    {
        if (!File.Exists(Dir+"build-player") || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode) {
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
            return;
        }
        File.Delete(Dir+"build-player");
        try {
            File.WriteAllText(Dir+"build-status","Building Windows performance test");
            string exe=Path.GetFullPath("Builds/ValleyFixCheck/Aetheia.exe");
            var r=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
                scenes=new[]{"Assets/_Recovery/0.unity"},locationPathName=exe,target=BuildTarget.StandaloneWindows64,
                options=BuildOptions.Development,extraScriptingDefines=new[]{"VALLEY_FIX_CAPTURE"}
            });
            File.WriteAllText(Dir+"build-status",$"{r.summary.result} errors={r.summary.totalErrors} warnings={r.summary.totalWarnings}");
            if(r.summary.result==BuildResult.Succeeded)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe,"-screen-fullscreen 0 -screen-width 1775 -screen-height 1081"){WorkingDirectory=Path.GetDirectoryName(exe)});
        } catch(Exception e){File.WriteAllText(Dir+"build-status",e.ToString());}
    }
}
#endif

