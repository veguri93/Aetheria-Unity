#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;
using Stage=SkillDatabase.Stage;

public sealed class SecondWindPreview : EditorWindow
{
    [MenuItem("Tools/Aetheia/Second Wind Preview")]
    static void Open()=>GetWindow<SecondWindPreview>("Second Wind").minSize=new Vector2(470,485);
    static readonly string[] Modes={"Sequence","Cast","Release","Interrupt"};
    static readonly string[] Scenes={"Daylight · grass","Daylight · stone","Dusk"};
    float time, duration=1, rate=1, yaw=180, pitch=15, zoom=1;
    int mode,environment;
    bool playing=true, loop=true;
    double last;
    Studio studio;
    void OnEnable()=>last=EditorApplication.timeSinceStartup;
    void OnDisable(){studio?.Dispose();studio=null;}
    void Update()
    {
        double now=EditorApplication.timeSinceStartup;
        if(playing){time+=(float)(now-last)*rate;Repaint();}
        last=now;
    }
    void Restart(){time=0;playing=true;}
    void OnGUI()
    {
        studio??=new Studio();
        GUILayout.Label("Offline preview     /     Drag to orbit    ·    Scroll to zoom",EditorStyles.boldLabel);
        int next=GUILayout.Toolbar(mode,Modes);
        if(next!=mode){mode=next;Restart();}
        environment=GUILayout.Toolbar(environment,Scenes);
        duration=EditorGUILayout.Slider("Cast seconds",duration,.15f,6);
        rate=EditorGUILayout.Slider("Playback",rate,.05f,2);
        using(new EditorGUILayout.HorizontalScope())
        {
            if(GUILayout.Button("Replay"))Restart();
            if(GUILayout.Button(playing?"Pause":"Play"))playing=!playing;
            loop=GUILayout.Toggle(loop,"Loop");
            if(GUILayout.Button("Front"))yaw=0;
            if(GUILayout.Button("Side"))yaw=90;
            if(GUILayout.Button("Reset view")){yaw=180;pitch=15;zoom=1;}
        }
        float length=mode switch {1=>duration,2=>1.5f,3=>duration*.62f+.6f,_=>duration+1.8f};
        if(time>length){time=playing && loop?0:length;playing&=loop;}
        EditorGUI.BeginChangeCheck();
        time=EditorGUILayout.Slider("Timeline",time,0,length);
        if(EditorGUI.EndChangeCheck())playing=false;
        var rect=GUILayoutUtility.GetRect(1,1,GUILayout.ExpandWidth(true),GUILayout.ExpandHeight(true));
        var e=Event.current;
        if(rect.Contains(e.mousePosition))
        {
            if(e.type==EventType.MouseDrag){yaw+=e.delta.x*.55f;pitch=Mathf.Clamp(pitch+e.delta.y*.4f,-6,70);e.Use();Repaint();}
            if(e.type==EventType.ScrollWheel){zoom=Mathf.Clamp(zoom+e.delta.y*.035f,.32f,2);e.Use();Repaint();}
        }
        if(e.type!=EventType.Repaint)return;
        studio.Sample(time,duration,mode,yaw,pitch,zoom,environment);
        studio.Draw(rect);
    }
    internal sealed class Studio : System.IDisposable
    {
        readonly PreviewRenderUtility scene=new();
        readonly SkillVfxClock cast,release;
        readonly Material floor;
        readonly Texture2D grass,stone;
        internal Studio()
        {
            var db=AssetDatabase.LoadAssetAtPath<SkillDatabase>("Assets/Database/SkillDatabase.asset");
            SkillVfxClock Fx(Stage s)=>scene.InstantiatePrefabInScene(db.EffectFor("second_wind",s).prefab).GetComponent<SkillVfxClock>();
            cast=Fx(Stage.Cast);release=Fx(Stage.Release);
            var body=scene.InstantiatePrefabInScene(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Aetheia/Resources/Prelude/HumanMalePortrait.prefab"));
            body.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
            var anim=body.GetComponentInChildren<Animator>();
            if(anim)
            {
                anim.applyRootMotion=false;anim.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                anim.Rebind();anim.Update(.05f);
                var idle=AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/Idle.fbx");
                if(idle)idle.SampleAnimation(anim.gameObject,.25f);
                anim.enabled=false;
            }
            const string dir="Assets/Aetheia/Environments/ForgottenValley/Textures/";
            grass=AssetDatabase.LoadAssetAtPath<Texture2D>(dir+"Patchy woodland turf.png");
            stone=AssetDatabase.LoadAssetAtPath<Texture2D>(dir+"Limestone lichen.png");
            var ground=new GameObject("Preview ground",typeof(MeshFilter),typeof(MeshRenderer));
            scene.AddSingleGO(ground);
            ground.GetComponent<MeshFilter>().sharedMesh=Resources.GetBuiltinResource<Mesh>("Plane.fbx");
            ground.transform.localScale=Vector3.one*55;
            floor=new Material(Shader.Find("Universal Render Pipeline/Unlit")){hideFlags=HideFlags.HideAndDontSave};
            ground.GetComponent<MeshRenderer>().sharedMaterial=floor;
            floor.mainTextureScale=Vector2.one*6.2f;
            floor.mainTextureOffset=Vector2.one*.232f;
            // Preview-only woodland backdrop, outside the orbit camera's reach.
            const string trees="Assets/Aetheia/Environments/ForgottenValley/Prefabs/";
            var oak=AssetDatabase.LoadAssetAtPath<GameObject>(trees+"Deepwood oak.prefab");
            var fir=AssetDatabase.LoadAssetAtPath<GameObject>(trees+"Ravine spruce.prefab");
            var sedge=AssetDatabase.LoadAssetAtPath<GameObject>(trees+"Woodland sedge.prefab");
            for(int i=0;i<32;i++)
            {
                float a=i*137.508f;
                var rotation=Quaternion.Euler(0,a,0);
                var asset=i%4==0?fir:oak;
                if(!asset)continue;
                var tree=scene.InstantiatePrefabInScene(asset).transform;
                tree.SetPositionAndRotation(rotation*Vector3.forward*(19+i%7*1.55f)-Vector3.up*.32f,rotation);
                tree.localScale=Vector3.one*(.76f+i%5*.11f);
                if(!sedge)continue;
                var tuft=scene.InstantiatePrefabInScene(sedge).transform;
                tuft.SetPositionAndRotation(rotation*Vector3.forward*(2.6f+i%6*.77f),rotation);
                tuft.localScale=Vector3.one*(.37f+.09f*(i%4));
            }
            scene.camera.clearFlags=CameraClearFlags.SolidColor;
            scene.camera.nearClipPlane=.035f;scene.camera.farClipPlane=180;scene.camera.fieldOfView=60;
            scene.lights[0].transform.rotation=Quaternion.Euler(43,216,0);
            scene.lights[1].transform.rotation=Quaternion.Euler(20,-48,0);
            scene.lights[1].color=new Color(.65f,.85f,1);
        }
        internal void Sample(float time,float duration,int mode,float yaw,float pitch,float zoom,int env)
        {
            bool day=env!=2;
            floor.mainTexture=env==1?stone:grass;
            floor.color=day?new Color(1.44f,1.43f,1.4f):new Color(.32f,.39f,.52f);
            scene.camera.backgroundColor=day?new Color(.7f,.83f,.92f):new Color(.09f,.12f,.16f);
            scene.lights[0].intensity=day?1.8f:.32f;
            scene.lights[1].intensity=day?1.6f:.65f;
            float age=mode==2?time:time-duration;
            cast.gameObject.SetActive(mode==1 || mode==0 && time<duration || mode==3 && time<duration*.62f);
            release.gameObject.SetActive((mode==0||mode==2) && age>=0 && age<1.5f);
            cast.Sample(time,duration);release.Sample(Mathf.Max(0,age),1.5f);
            var center=Vector3.up*1.6f;
            scene.camera.transform.position=center+Quaternion.Euler(-pitch,yaw,0)*Vector3.forward*(8*zoom);
            scene.camera.transform.LookAt(center);
        }
        internal void Draw(Rect rect)
        {
            scene.BeginPreview(rect,GUIStyle.none);scene.Render(true);
            GUI.DrawTexture(rect,scene.EndPreview());
        }
        public void Dispose(){scene.Cleanup();DestroyImmediate(floor);}
    }
}
#endif
