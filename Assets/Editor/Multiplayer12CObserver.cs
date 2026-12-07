using System;
using System.IO;
using System.Text;
using System.Globalization;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
internal static class Multiplayer12CObserver
{
    static double next;
    static string previous;
    static Multiplayer12CObserver(){ EditorApplication.update += Sample; }
    static void Sample()
    {
        if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup < next) return;
        next = EditorApplication.timeSinceStartup + .12;
        var c=GameServerConnection.Instance;
        var p=LocalPlayer.Instance;
        var line=new StringBuilder();
        if (!c || !c.IsConnected || !p) line.Append("pre-game");
        else {
            line.Append("owner ").Append(p.PlayerId).Append(' ').Append(p.Name).Append(' ').Append(Pose(p.transform));
            foreach(var r in UnityEngine.Object.FindObjectsByType<RemotePlayer>(FindObjectsSortMode.None)){
                var a=r.GetComponentInChildren<Animator>();
                line.Append(" | remote ").Append(r.PlayerId).Append(' ').Append(r.PlayerName).Append(' ').Append(Pose(r.transform));
                if(a && a.runtimeAnimatorController) line.Append(" Moving=").Append(a.GetBool("Moving"));
            }
        }
        var value=line.ToString();
        if (value==previous) return;
        previous=value;
        File.AppendAllText("Builds/Multiplayer12C/observer.txt",DateTime.UtcNow.ToString("HH:mm:ss.fff")+" "+value+Environment.NewLine);
    }
    static string Pose(Transform t)=>string.Format(CultureInfo.InvariantCulture,"({0:F2},{1:F2},{2:F2}) yaw={3:F1}",t.position.x,t.position.y,t.position.z,t.eulerAngles.y);
}
