#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
static class PhaseNineRunner
{
    const string Root = "Builds/Catalog/", Index = "CatalogRun";
    static readonly string[] Keys={"QuestInventoryChecks","EngineeringChecks","OwnedChecks","PresentationChecks","TrainingChecks","CatalogChecks","Aetheia.MovementReplay","MonsterSync","ReplayPotion","ProgressionChecks","VisibilityChecks","CombatChecks","EffectsChecks"};
    static PhaseNineRunner() => EditorApplication.update+=Tick;
    static void Tick()
    {
        // ExitPlaymode clears the transition flag before the previous scene has unloaded.
        if(EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isUpdating || EditorApplication.isCompiling) return;
        int i=SessionState.GetInt(Index,-1);
        if(i<0)
        {
            if(!File.Exists(Root+"start"))return;
            File.Delete(Root+"start");
            if(SceneManager.GetActiveScene().isDirty) return; EditorSceneManager.OpenScene("Assets/_Recovery/0.unity");
            ItemImportChecks.Audit();
            ItemImportChecks.Verify();
            EntryChecks.Run();
            i=0;
        }
        if(i==Keys.Length || i>0 && File.Exists(Root+"only"))
        {
            SessionState.EraseInt(Index);
            File.WriteAllText(Root+"done","done");
            if(UnityEngine.Application.isBatchMode)EditorApplication.Exit(0);
            return;
        }
        if(SceneManager.GetActiveScene().path!="Assets/_Recovery/0.unity")return;
        SessionState.SetInt(Index,i+1);
        SessionState.SetBool(Keys[i],true);
        File.AppendAllText(Root+"stages.txt",Keys[i]+"\n");
        EditorApplication.EnterPlaymode();
    }
}
#endif

