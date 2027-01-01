#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public sealed class BattleResolvePreview : SelfBuffPreview
{
    [MenuItem("Tools/Aetheia/Battle Resolve Preview")]
    static void Open() => GetWindow<BattleResolvePreview>("Battle Resolve").minSize = new Vector2(430,480);

    protected override string VfxKey => "battle_resolve";
}

// Common preview for self buffs whose cast and release use SkillVfxClock.
public abstract class SelfBuffPreview : EditorWindow
{
    protected abstract string VfxKey { get; }
    internal sealed class Stage : System.IDisposable
    {
        readonly PreviewRenderUtility studio = new();
        readonly SkillVfxClock cast, release;
        public readonly float seconds;

        public Stage(string key)
        {
            var db = AssetDatabase.LoadAssetAtPath<SkillDatabase>("Assets/Database/SkillDatabase.asset");
            var model = studio.InstantiatePrefabInScene(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Aetheia/Resources/Prelude/HumanMalePortrait.prefab"));
            model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var animator = model.GetComponentInChildren<Animator>();
            if (animator && animator.runtimeAnimatorController)
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.Rebind();
                animator.Update(.05f);
                var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/Idle.fbx");
                if (idle) idle.SampleAnimation(animator.gameObject,.25f);
                animator.enabled = false;
            }
            cast = Load(db.EffectFor(key,SkillDatabase.Stage.Cast));
            var binding = db.EffectFor(key,SkillDatabase.Stage.Release);
            release = Load(binding);
            seconds = binding.seconds;
            studio.camera.clearFlags = CameraClearFlags.SolidColor;
            studio.camera.backgroundColor = new Color(.107f,.135f,.18f);
            studio.camera.nearClipPlane = .05f;
            studio.camera.farClipPlane = 50;
            studio.ambientColor = Color.gray;
            studio.lights[0].intensity = 1.35f;
            studio.lights[0].transform.rotation = Quaternion.Euler(34,145,0);
            studio.lights[1].intensity = 1.8f;
            studio.lights[1].color = new Color(.57f,.76f,1);
            studio.lights[1].transform.rotation = Quaternion.Euler(20,-48,0);
        }

        SkillVfxClock Load(SkillDatabase.Visual binding) =>
            studio.InstantiatePrefabInScene(binding.prefab).GetComponent<SkillVfxClock>();

        internal void Pose(float age, float duration, bool interrupted, float yaw, float pitch, float distance)
        {
            cast.gameObject.SetActive(age < duration);
            release.gameObject.SetActive(!interrupted && age >= duration && age < duration+seconds);
            cast.Sample(age,duration);
            release.Sample(age-duration,seconds);
            var center = new Vector3(0,.98f,.12f);
            studio.camera.transform.position = center + Quaternion.Euler(-pitch,yaw,0)*Vector3.forward*distance;
            studio.camera.transform.LookAt(center);
            studio.camera.fieldOfView = 34;
        }

        public void Draw(Rect rect)
        {
            studio.BeginPreview(rect,GUIStyle.none);
            studio.Render(true);
            GUI.DrawTexture(rect,studio.EndPreview());
        }
        public void Dispose() => studio.Cleanup();
    }

    Stage stage;
    int mode;
    float age, duration = 1, yaw = 31, pitch = 7, distance = 4;
    double previous;
    bool playing = true, loop = true;
    protected void OnDisable() { stage?.Dispose(); stage = null; }
    protected void OnEnable() => previous = EditorApplication.timeSinceStartup;
    protected void Update()
    {
        double now = EditorApplication.timeSinceStartup;
        if (playing) { age += (float)(now-previous); Repaint(); }
        previous = now;
    }

    protected void OnGUI()
    {
        stage ??= new Stage(VfxKey);
        int choice = GUILayout.Toolbar(mode,new[]{"Sequence","Cast","Release","Interruption"});
        if (choice != mode) { mode = choice; playing = true; age = 0; }
        duration = EditorGUILayout.Slider("Cast seconds",duration,.15f,10);
        float start = mode==2 ? 0 : duration;
        float end = mode==1 ? start : mode==3 ? start*.65f+1 : start+stage.seconds+.35f;
        if (age>end) { age = loop && playing ? 0 : end; playing &= loop; }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Replay")) { age=0; playing=true; }
            if (GUILayout.Button(playing?"Pause":"Play")) playing=!playing;
            loop = GUILayout.Toggle(loop,"Loop");
            if (GUILayout.Button("Reset view")) { yaw=31; pitch=7; distance=4; }
        }
        EditorGUI.BeginChangeCheck();
        age = EditorGUILayout.Slider("Time (seconds)",age,0,end);
        if (EditorGUI.EndChangeCheck()) playing=false;
        GUILayout.Label("Drag to orbit   |   Wheel to zoom   |   Interruption cuts the cast at 65%");
        Rect rect = GUILayoutUtility.GetRect(1,1,GUILayout.ExpandHeight(true),GUILayout.ExpandWidth(true));
        Event e = Event.current;
        if (rect.Contains(e.mousePosition))
        {
            if (e.type==EventType.MouseDrag)
            {
                yaw+=e.delta.x*.55f;
                pitch=Mathf.Clamp(pitch+e.delta.y*.45f,-65,85);
                e.Use(); Repaint();
            }
            if (e.type==EventType.ScrollWheel)
            {
                distance=Mathf.Clamp(distance+e.delta.y*.1f,1.6f,8);
                e.Use(); Repaint();
            }
        }
        if (e.type!=EventType.Repaint || rect.width<2 || rect.height<2) return;
        float sample = mode==1 ? Mathf.Min(age,duration-.0001f) : age;
        if (mode==3 && age>=duration*.65f) sample = duration;
        stage.Pose(sample,start,mode==1 || mode==3,yaw,pitch,distance);
        stage.Draw(rect);
    }
}
#endif





