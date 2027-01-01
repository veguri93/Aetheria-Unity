#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
static class PhaseNineRunner
{
    const string Root = "Builds/Catalog/", Index = "CatalogRun";
    static readonly string[] Keys={"QuestInventoryChecks","EngineeringChecks","OwnedChecks","PresentationChecks","TrainingChecks","CatalogChecks","Aetheia.MovementReplay","MonsterSync","PotionSyncChecks","ProgressionChecks","VisibilityChecks","CombatChecks","EffectsChecks"};
    static readonly string[] Skills={"VisibilityChecks","TrainingChecks","CatalogChecks","PresentationChecks","OwnedChecks","EngineeringChecks","ProgressionChecks","CombatChecks","EffectsChecks"};
    static readonly string[] Defence={"QuestInventoryChecks","TrainingChecks"};
    static readonly string[] Compatibility={"CatalogChecks","TrainingChecks"};
    static PhaseNineRunner() => EditorApplication.update+=Tick;
    static void Tick()
    {
        // ExitPlaymode clears the transition flag before the previous scene has unloaded.
        if(EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isUpdating || EditorApplication.isCompiling) return;
        int i=SessionState.GetInt(Index,-1);
        bool skills=File.Exists(Root+"skills");
        bool compatibility=File.Exists(Root+"compatibility");
        if(i<0)
        {
            if(!File.Exists(Root+"start"))return;
            File.Delete(Root+"start");
            if(SceneManager.GetActiveScene().isDirty) return; EditorSceneManager.OpenScene("Assets/_Recovery/0.unity");
            if(!compatibility && !skills)
            {
                ItemImportChecks.Audit();
                ItemImportChecks.Verify();
                EntryChecks.Run();
            }
            i=0;
        }
        var suites=skills?Skills:compatibility?Compatibility:File.Exists(Root+"defence")?Defence:Keys;
        if(i==suites.Length || i>0 && File.Exists(Root+"only"))
        {
            SessionState.EraseInt(Index);
            File.WriteAllText(Root+"done","done");
            if(UnityEngine.Application.isBatchMode)EditorApplication.Exit(0);
            return;
        }
        if(SceneManager.GetActiveScene().path!="Assets/_Recovery/0.unity")return;
        SessionState.SetInt(Index,i+1);
        if(suites[i]=="PotionSyncChecks") SessionState.SetBool("PotionReplay",true);
        SessionState.SetBool(suites[i],true);
        File.AppendAllText(Root+"stages.txt",suites[i]+"\n");
        EditorApplication.EnterPlaymode();
    }
}
#endif

