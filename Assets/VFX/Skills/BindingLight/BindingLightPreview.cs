#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using Stage=SkillDatabase.Stage;

public sealed class BindingLightPreview : EditorWindow
{
    [MenuItem("Tools/Aetheia/Binding Light Preview")]
    static void Open()=>GetWindow<BindingLightPreview>("Binding Light").minSize=new Vector2(610,620);
    static readonly string[] Modes={"Full sequence","All succeed","Partly resisted","No targets affected","Cleanse","Staggered expiry","Interrupt","Replacement","Cast only"};
    static readonly string[] Sizes={"Dwarf","Human","Tall"};
    static readonly string[] Monsters={"Mixed","Small","Medium","Large","Four-legged rig"};
    Studio studio;
    int model=1,mode,count=4,monster;
    float time,cast=.5f,duration=5,speed=1,yaw,pitch=23,zoom=1,radius=8;
    bool playing=true,move=true,day=true,pursue=true,loop=true;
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
        GUILayout.Label("Offline Taunt simulation   /   Drag to orbit   /   Scroll to zoom",EditorStyles.boldLabel);
        int next=EditorGUILayout.Popup("Outcome",mode,Modes);
        if(next!=mode){mode=next;Restart();}
        model=EditorGUILayout.Popup("Paladin",model,Sizes);
        monster=EditorGUILayout.Popup("Monster size",monster,Monsters);
        count=EditorGUILayout.IntSlider("Monsters",count,1,15);
        cast=EditorGUILayout.Slider("Casting",cast,.1f,3);
        duration=EditorGUILayout.Slider("Taunt seconds",duration,.5f,15);
        radius=EditorGUILayout.Slider("Radius",radius,3,15);
        speed=EditorGUILayout.Slider("Playback",speed,.1f,2);
        using(new EditorGUILayout.HorizontalScope()){
            move=GUILayout.Toggle(move,"Moving caster");
            pursue=GUILayout.Toggle(pursue,"Moving monsters");
            day=GUILayout.Toggle(day,"Daylight");
            if(GUILayout.Button("Gameplay camera")){yaw=0;pitch=23;zoom=1;}
        }
        using(new EditorGUILayout.HorizontalScope()){
            if(GUILayout.Button("Replay"))Restart();
            if(GUILayout.Button(playing?"Pause":"Play"))playing=!playing;
            loop=GUILayout.Toggle(loop,"Loop");
            GUILayout.Label(studio.Stats);
        }
        float length=mode==8?cast:mode==6?cast+.55f:mode==3?cast+1:cast+duration+.65f;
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
        studio.Sample(mode,count,model,monster,time,cast,duration,radius,move,pursue,day,yaw,pitch,zoom);
        studio.Draw(rect);
    }

    internal sealed class Studio:System.IDisposable
    {
        readonly PreviewRenderUtility scene=new();
        readonly Material floor,clay;
        readonly Transform plane;
        readonly Transform[] actors=new Transform[4];
        readonly AnimationClip[] clips=new AnimationClip[4];
        readonly Animator[] rigs=new Animator[4];
        readonly Transform[] mobs=new Transform[15];
        readonly RadiantSignal[] marks=new RadiantSignal[15];
        readonly RadiantSignal gather,wave,beacon,other;
        readonly Transform second;
        readonly GameObject marker;
        int current=-1,lastType=-1,lastCount=-1;
        public string Stats {get;private set;}
        RadiantSignal Fx(GameObject source)=>scene.InstantiatePrefabInScene(source).GetComponent<RadiantSignal>();
        public Studio()
        {
            var db=AssetDatabase.LoadAssetAtPath<SkillDatabase>("Assets/Database/SkillDatabase.asset");
            marker=db.EffectFor("binding_light",Stage.Persistent).prefab;
            var paired=marker.GetComponent<RadiantSignal>().sourceBeacon.gameObject;
            gather=Fx(db.EffectFor("binding_light",Stage.Cast).prefab);
            wave=Fx(db.EffectFor("binding_light",Stage.Release).prefab);
            beacon=Fx(paired);other=Fx(paired);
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
            for(int i=3;i<4;i++)
            {
                var root=new GameObject("Proportion test rig");scene.AddSingleGO(root);actors[i]=root.transform;
                Part(root.transform,"Spine","Sphere",new Vector3(0,.66f,0),new Vector3(1,.59f,.83f),clay);
                Part(root.transform,"Head","Sphere",new Vector3(0,.83f,.38f),new Vector3(.51f,.34f,.27f),clay);
                for(int j=0;j<4;j++)
                    Part(root.transform,"Leg"+j,"Cube",new Vector3(j%2==0?-.28f:.28f,.27f,j<2?-.26f:.26f),new Vector3(.17f,.54f,.16f),clay);
            }
            second=Object.Instantiate(actors[0]);scene.AddSingleGO(second.gameObject);
            second.position=new Vector3(-2,0,-1);
            other.Fit(second,0,1);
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
        void Setup(int model,int type,int count)
        {
            if(current!=model)
            {
                if(current>=0)actors[Mathf.Min(current,1)].gameObject.SetActive(false);
                current=model;
                var hero=actors[Mathf.Min(model,1)];
                hero.gameObject.SetActive(true);
                hero.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                hero.localScale=Vector3.one*(model==2?1.94f:1.5f);
                gather.Fit(hero,0,1);wave.Fit(hero,8,.62f);beacon.Fit(hero,0,1);
            }
            if(type==lastType && count==lastCount)return;
            for(int i=0;i<15;i++)
            {
                if(mobs[i])DestroyImmediate(mobs[i].gameObject);
                if(marks[i])DestroyImmediate(marks[i].gameObject);
                if(i>=count)continue;
                int size=type==0?(i+1)%3+1:type;
                var mob=mobs[i]=Object.Instantiate(actors[size==4?3:2]);
                scene.AddSingleGO(mob.gameObject);
                mob.localScale=size==4?new Vector3(.9f,1.2f,2.4f):Vector3.one*(size==1?.55f:size==2?.86f:1.29f);
                mob.gameObject.SetActive(true);
                var mark=marks[i]=Fx(marker);mark.Fit(mob,0,1);
            }
            lastType=type;lastCount=count;
        }
        internal void Sample(int mode,int count,int model,int type,float time,float cast,float duration,float radius,bool move,bool pursue,bool day,float yaw,float pitch,float zoom)
        {
            Setup(model,type,count);
            float age=time-cast;
            bool cancelled=mode==6,applied=age>=0 && !cancelled && mode!=3 && mode!=8;
            var hero=actors[Mathf.Min(model,1)];
            float travel=Mathf.Max(age,0);
            if(rigs[Mathf.Min(model,1)] && clips[Mathf.Min(model,1)])
            {
                var clip=clips[Mathf.Min(model,1)];
                clip.SampleAnimation(rigs[Mathf.Min(model,1)].gameObject,Mathf.Repeat(time,clip.length));
                hero.rotation=Quaternion.identity;
            }
            hero.position=move?Vector3.right*Mathf.Sin(travel*1.6f)*.72f:Vector3.zero;
            void Show(RadiantSignal fx,bool on,float t,float end)
            {
                fx.gameObject.SetActive(on && t<end+RadiantSignal.Fade);
                if(fx.gameObject.activeSelf)fx.Sample(t,Mathf.Max(0,t-end)/RadiantSignal.Fade);
            }
            gather.gameObject.SetActive((age<0 || mode==8) && (!cancelled || time<cast*.6f));
            if(gather.gameObject.activeSelf)gather.Sample(time/cast,0);
            wave.gameObject.SetActive(!cancelled && mode!=8 && age>=0 && age<.62f);
            wave.Radius=radius;
            if(wave.gameObject.activeSelf)wave.Sample(age,0);
            float end=mode==4?duration*.4f:duration;
            float swap=duration*.39f;
            second.gameObject.SetActive(mode==7);
            int active=0;
            for(int i=0;i<count;i++)
            {
                var mob=mobs[i];
                float angle=(i+.5f)*Mathf.PI*2/count+.072f;
                float distance=Mathf.Min(radius*.88f,(count>6?4.25f+i%2*1.25f:3.62f));
                float delay=pursue?Mathf.Min(travel,1.6f):0;
                mob.position=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle))*(distance-.52f*delay);
                mob.LookAt(mode==7 && age>swap?second.position:hero.position);
                bool hit=applied && (mode!=2 || i%2==1);
                float until=mode==5?duration*(i+1)/count:end;
                float fresh=mode==7 && age>swap?swap:0;
                Show(marks[i],hit,age-fresh,until-fresh);
                if(hit && age<until)active++;
            }
            Stats=active+" taunted";
            bool replaced=mode==7 && age>=swap;
            Show(beacon,applied && !replaced,age,end);
            Show(other,replaced,age-swap,end-swap);
            floor.color=day?new Color(1.54f,1.52f,1.47f):new Color(.31f,.37f,.42f);
            scene.camera.backgroundColor=day?new Color(.72f,.84f,.92f):new Color(.08f,.09f,.12f);
            scene.lights[0].intensity=day?1.8f:.5f;scene.lights[1].intensity=day?1.5f:.74f;
            var center=Vector3.up*1.84f;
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