#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using Stage=SkillDatabase.Stage;

public sealed class BindingChainsPreview : EditorWindow
{
    [MenuItem("Tools/Aetheia/Binding Chains Preview")]
    static void Open()=>GetWindow<BindingChainsPreview>("Binding Chains").minSize=new Vector2(510,560);
    static readonly string[] Models={"Small - Dwarf","Human","Large - Grizzly","Four-legged rig","Custom rig"};
    static readonly string[] Modes={"Sequence","Cast","Applied","Resisted","Cleanse","Expiry","Interrupt"};
    Studio studio;
    int model=1,mode,count=4;
    float time,cast=1,duration=5,speed=1,yaw=12,pitch=23,zoom=1,slope;
    Vector3 dimensions=new Vector3(1,2,1);
    bool playing=true,animated=true,day=true,auto=true,loop=true;
    double last;
    void OnEnable()=>last=EditorApplication.timeSinceStartup;
    void OnDisable(){studio?.Dispose();studio=null;}
    void Update()
    {
        double now=EditorApplication.timeSinceStartup;
        if(playing){time+=(float)(now-last)*speed;Repaint();}
        last=now;
    }
    void Restart(){time=0;playing=true;}
    void OnGUI()
    {
        studio??=new Studio();
        GUILayout.Label("Offline simulation   /   Drag to orbit   -   Scroll to zoom",EditorStyles.boldLabel);
        int next=GUILayout.Toolbar(model,Models);
        if(next!=model){model=next;Restart();}
        if(model==4)
        {
            dimensions.x=EditorGUILayout.Slider("Width",dimensions.x,.35f,4);
            dimensions.y=EditorGUILayout.Slider("Height",dimensions.y,.55f,5);
            dimensions.z=EditorGUILayout.Slider("Depth",dimensions.z,.4f,5);
        }
        next=GUILayout.Toolbar(mode,Modes);
        if(next!=mode){mode=next;Restart();}
        using(new EditorGUILayout.HorizontalScope()){
            auto=GUILayout.Toggle(auto,"Automatic chain count");
            using(new EditorGUI.DisabledScope(auto))count=EditorGUILayout.IntSlider(count,1,5);
        }
        cast=EditorGUILayout.Slider("Cast seconds",cast,.15f,4);
        duration=EditorGUILayout.Slider("Root seconds",duration,.4f,15);
        slope=EditorGUILayout.Slider("Slope (degrees)",slope,-20,20);
        speed=EditorGUILayout.Slider("Playback",speed,.1f,2);
        using(new EditorGUILayout.HorizontalScope()){
            animated=GUILayout.Toggle(animated,"Animate");day=GUILayout.Toggle(day,"Daylight");
            if(GUILayout.Button("Flat"))slope=0;
            if(GUILayout.Button("Slope"))slope=12;
            if(GUILayout.Button("Gameplay camera")){yaw=12;pitch=23;zoom=1;}
        }
        using(new EditorGUILayout.HorizontalScope()){
            if(GUILayout.Button("Replay"))Restart();
            if(GUILayout.Button(playing?"Pause":"Play"))playing=!playing;
            loop=GUILayout.Toggle(loop,"Loop");
            GUILayout.Label(studio.Stats);
        }
        float length=mode switch{1=>cast,2=>duration+.6f,3=>cast+.8f,4=>cast+duration*.4f+.6f,5=>.95f,6=>cast*.6f+.6f,_=>cast+duration+.65f};
        if(time>length){time=playing&&loop?0:length;playing&=loop;}
        EditorGUI.BeginChangeCheck();
        time=EditorGUILayout.Slider("Timeline",time,0,length);
        if(EditorGUI.EndChangeCheck())playing=false;
        var rect=GUILayoutUtility.GetRect(1,1,GUILayout.ExpandWidth(true),GUILayout.ExpandHeight(true));
        var e=Event.current;
        if(rect.Contains(e.mousePosition)){
            if(e.type==EventType.MouseDrag){yaw+=e.delta.x*.5f;pitch=Mathf.Clamp(pitch+e.delta.y*.4f,2,76);e.Use();Repaint();}
            if(e.type==EventType.ScrollWheel){zoom=Mathf.Clamp(zoom+e.delta.y*.034f,.35f,2f);e.Use();Repaint();}
        }
        if(e.type!=EventType.Repaint)return;
        studio.Sample(model,mode,time,cast,duration,auto?0:count,dimensions,slope,animated,day,yaw,pitch,zoom);
        studio.Draw(rect);
    }

    internal sealed class Studio:System.IDisposable
    {
        readonly PreviewRenderUtility scene=new();
        readonly AdaptiveChains hands,chains;
        readonly SkillVfxClock clock;
        readonly Material floor,clay;
        readonly Transform plane;
        readonly Transform[] actors=new Transform[5];
        readonly AnimationClip[] clips=new AnimationClip[3];
        readonly Animator[] rigs=new Animator[3];
        int current=-1,previousCount=-1;
        float previousSlope;
        Vector3 previousSize;
        public string Stats=>chains.Count+" chains - "+chains.Height.ToString("F2")+" m";
        public Studio()
        {
            var db=AssetDatabase.LoadAssetAtPath<SkillDatabase>("Assets/Database/SkillDatabase.asset");
            AdaptiveChains Fx(Stage stage)=>scene.InstantiatePrefabInScene(db.EffectFor("binding_chains",stage).prefab).GetComponent<AdaptiveChains>();
            hands=Fx(Stage.Cast);chains=Fx(Stage.Persistent);clock=hands.GetComponent<SkillVfxClock>();
            floor=new Material(Shader.Find("Universal Render Pipeline/Unlit")){hideFlags=HideFlags.HideAndDontSave};
            floor.mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Aetheia/Environments/ForgottenValley/Textures/Trail gravel and loam.png");
            floor.mainTextureScale=Vector2.one*45;
            clay=new Material(Shader.Find("Universal Render Pipeline/Lit")){hideFlags=HideFlags.HideAndDontSave,color=new Color(.45f,.41f,.36f)};
            plane=Part(null,"Terrain","Plane",Vector3.zero,Vector3.one*45,floor);
            scene.camera.clearFlags=CameraClearFlags.SolidColor;
            scene.camera.nearClipPlane=.035f;scene.camera.farClipPlane=160;scene.camera.fieldOfView=60;
            scene.lights[0].transform.rotation=Quaternion.Euler(38,205,0);
            scene.lights[1].transform.rotation=Quaternion.Euler(22,-32,0);
            string[] models={"Assets/Aetheia/Resources/Characters/Male Dwarf.prefab","Assets/Aetheia/Resources/Prelude/HumanMalePortrait.prefab","Assets/Aetheia/IronhideBear/Ironhide Bear Test.prefab"};
            string[] idle={"Assets/Aetheia/DwarfPreview/Idle.anim","Assets/Animations/Idle.fbx","Assets/Aetheia/IronhideBear/Bear Idle.anim"};
            for(int i=0;i<3;i++)
            {
                var actor=scene.InstantiatePrefabInScene(AssetDatabase.LoadAssetAtPath<GameObject>(models[i]));
                actor.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                actor.SetActive(true);
                actors[i]=actor.transform;
                clips[i]=AssetDatabase.LoadAssetAtPath<AnimationClip>(idle[i]);
                var anim=rigs[i]=actor.GetComponentInChildren<Animator>();
                if(i<2)
                {
                    var player=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player.prefab").GetComponentInChildren<Animator>();
                    actor.transform.localScale=player.transform.localScale;
                    if(i==1 && anim){anim.avatar=player.avatar;anim.runtimeAnimatorController=player.runtimeAnimatorController;}
                }
                if(anim){anim.applyRootMotion=false;anim.cullingMode=AnimatorCullingMode.AlwaysAnimate;anim.Rebind();anim.Update(0);}
            }
            for(int i=3;i<5;i++)
            {
                var root=new GameObject("Proportion test rig");scene.AddSingleGO(root);actors[i]=root.transform;
                Part(root.transform,"Spine","Sphere",new Vector3(0,.66f,0),new Vector3(1,.59f,.83f),clay);
                Part(root.transform,"Head","Sphere",new Vector3(0,.83f,.38f),new Vector3(.51f,.34f,.27f),clay);
                for(int j=0;j<4;j++)
                    Part(root.transform,"Leg"+j,"Cube",new Vector3(j%2==0?-.28f:.28f,.27f,j<2?-.26f:.26f),new Vector3(.17f,.54f,.16f),clay);
            }
            foreach(var actor in actors)actor.gameObject.SetActive(false);
        }
        Transform Part(Transform parent,string name,string mesh,Vector3 p,Vector3 scale,Material material)
        {
            var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
            scene.AddSingleGO(go);go.transform.SetParent(parent,false);
            go.transform.localPosition=p;go.transform.localScale=mesh=="Sphere"?scale*.5f:scale;
            go.GetComponent<MeshFilter>().sharedMesh=Resources.GetBuiltinResource<Mesh>(mesh+".fbx");
            go.GetComponent<MeshRenderer>().sharedMaterial=material;
            return go.transform;
        }
        void Pose(int m,float t)
        {
            if(m<3)
            {
                if(rigs[m] && clips[m])clips[m].SampleAnimation(rigs[m].gameObject,Mathf.Repeat(t,clips[m].length));
                actors[m].SetPositionAndRotation(Vector3.zero,Quaternion.identity);
            }
            else
            {
                for(int j=0;j<4;j++)
                {
                    var leg=actors[m].GetChild(2+j);
                    float swing=Mathf.Sin(4*t+j*3);
                    leg.localRotation=Quaternion.Euler(swing*8,0,0);
                    leg.localPosition=new Vector3(leg.localPosition.x,.27f,(j<2?-.26f:.26f)+swing*.032f);
                }
                actors[m].GetChild(0).localPosition=Vector3.up*(.66f+.025f*Mathf.Sin(4*t));
            }
        }
        internal void Sample(int m,int mode,float time,float cast,float duration,int count,Vector3 dimensions,float slope,bool animated,bool day,float yaw,float pitch,float zoom)
        {
            bool casting=mode==1||mode!=2&&mode!=5&&time<cast;
            bool cut=mode==6 && time>=cast*.6f;
            var actor=actors[m];
            bool reset=m!=current || count!=previousCount || slope!=previousSlope || previousSize!=dimensions;
            if(reset)
            {
                if(current>=0)actors[current].gameObject.SetActive(false);
                current=m;previousCount=count;previousSlope=slope;previousSize=dimensions;
                actor.gameObject.SetActive(true);
                if(m>=3)actor.localScale=m==3?new Vector3(.8f,1.25f,2.36f):dimensions;
                plane.rotation=Quaternion.Euler(0,0,slope);
                Pose(m,0);
                chains.Fit(actor,count,new Plane(plane.up,Vector3.zero));
                actors[1].gameObject.SetActive(true);
                Pose(1,0);hands.Fit(actors[1]);
            }
            bool showCaster=casting && mode!=2 && mode!=5;
            actors[1].gameObject.SetActive(showCaster||m==1);
            if(m!=1)actor.gameObject.SetActive(!showCaster);
            Pose(showCaster?1:m,animated?time:0);
            hands.gameObject.SetActive(casting&&!cut);
            clock.Sample(time,cast);hands.Sample(time,0);
            float age=mode==5?duration-.4f+time:mode==2?time:time-cast;
            float end=mode==4?duration*.4f:duration;
            chains.gameObject.SetActive(!casting && mode!=3 && mode!=6 && age>=0 && age<end+AdaptiveChains.BreakSeconds);
            chains.Sample(Mathf.Max(0,age),(age-end)/AdaptiveChains.BreakSeconds);
            floor.color=day?new Color(1.54f,1.52f,1.47f):new Color(.31f,.37f,.42f);
            scene.camera.backgroundColor=day?new Color(.72f,.84f,.92f):new Color(.08f,.09f,.12f);
            scene.lights[0].intensity=day?1.8f:.5f;scene.lights[1].intensity=day?1.5f:.74f;
            var center=Vector3.up*1.6f;
            scene.camera.transform.position=center+Quaternion.Euler(-pitch,yaw,0)*Vector3.forward*(8*zoom);
            scene.camera.transform.LookAt(center);
        }
        internal void Draw(Rect rect)
        {
            scene.BeginPreview(rect,GUIStyle.none);scene.Render(true);GUI.DrawTexture(rect,scene.EndPreview());
        }
        public void Dispose(){scene.Cleanup();DestroyImmediate(floor);DestroyImmediate(clay);}
    }
}
#endif