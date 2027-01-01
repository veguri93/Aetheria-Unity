#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;
using Aetheria.Weapons;
using Stage=SkillDatabase.Stage;

public sealed class SwiftflightPreview : EditorWindow
{
    [MenuItem("Tools/Aetheia/Swiftflight Preview")]
    static void Open()=>GetWindow<SwiftflightPreview>("Swiftflight").minSize=new Vector2(460,540);
    static readonly string[] Modes={"Sequence","Cast","Flight","Impact","Interrupt","Cancel flight"};
    Studio studio;
    float time,cast=.8f,distance=12,speed=24,rate=1,yaw=180,pitch=15,zoom=1;
    bool moving=true,playing=true,loop=true,follow,bright;
    int mode;
    double last;
    void OnEnable()=>last=EditorApplication.timeSinceStartup;
    void OnDisable(){studio?.Dispose();studio=null;}
    void Update()
    {
        double now=EditorApplication.timeSinceStartup;
        if(playing){time+=(float)(now-last)*rate;Repaint();}
        last=now;
    }
    void Replay(){time=0;playing=true;}
    void OnGUI()
    {
        studio??=new Studio();
        GUILayout.Label("Offline simulation   /   Drag to orbit    |    Wheel to zoom",EditorStyles.boldLabel);
        int next=GUILayout.Toolbar(mode,Modes);
        if(next!=mode){mode=next;Replay();}
        distance=EditorGUILayout.Slider("Range",distance,2,24);
        cast=EditorGUILayout.Slider("Cast seconds",cast,.15f,6);
        speed=EditorGUILayout.Slider("Speed (units/s)",speed,6,60);
        rate=EditorGUILayout.Slider("Playback",rate,.04f,1.5f);
        using(new EditorGUILayout.HorizontalScope())
        {
            moving=GUILayout.Toggle(moving,"Moving target");
            bright=GUILayout.Toggle(bright,"Daylight");
            follow=GUILayout.Toggle(follow,"Follow shot");
            loop=GUILayout.Toggle(loop,"Loop");
            if(GUILayout.Button("Replay")) Replay();
            if(GUILayout.Button(playing?"Pause":"Play")) playing=!playing;
            if(GUILayout.Button("Reset view")){zoom=1;yaw=180;pitch=15;}
        }
        float flight=Studio.Duration(distance,speed,moving);
        float end=mode switch {1=>cast,2=>flight,3=>.43f,4=>cast*.6f+.5f,5=>cast+.55f*flight+.5f,_=>cast+flight+.55f};
        if(time>end){time=loop&&playing?0:end;playing&=loop;}
        EditorGUI.BeginChangeCheck();
        time=EditorGUILayout.Slider("Timeline",time,0,end);
        if(EditorGUI.EndChangeCheck())playing=false;
        var rect=GUILayoutUtility.GetRect(1,1,GUILayout.ExpandWidth(true),GUILayout.ExpandHeight(true));
        var e=Event.current;
        if(rect.Contains(e.mousePosition))
        {
            if(e.type==EventType.MouseDrag){yaw+=e.delta.x*.55f;pitch=Mathf.Clamp(pitch+e.delta.y*.4f,-80,80);e.Use();Repaint();}
            if(e.type==EventType.ScrollWheel){zoom=Mathf.Clamp(zoom*Mathf.Exp(.065f*e.delta.y),.24f,4);e.Use();Repaint();}
        }
        if(e.type!=EventType.Repaint || rect.height<2)return;
        studio.Lighting(bright);
        studio.Sample(mode,time,distance,cast,speed,moving,follow,yaw,pitch,zoom);
        studio.Draw(rect);
    }

    internal sealed class Studio:System.IDisposable
    {
        readonly PreviewRenderUtility scene=new();
        readonly Transform archer,enemy,bow;
        readonly SkillVfxClock channel,muzzle,arrow,burst;
        readonly ProjectileWake wake;
        readonly Vector3 rest;
        readonly Transform drawArm,drawForearm,drawHand;
        readonly Transform stringPoint;

        readonly Material ground;
        internal void Lighting(bool day)
        {
            scene.camera.backgroundColor=day?new Color(.7f,.83f,.92f):new Color(.09f,.12f,.16f);
            ground.color=day?new Color(1.52f,1.53f,1.49f):new Color(.38f,.47f,.55f);
        }
        internal Studio()
        {
            var floor=new GameObject("Preview terrain",typeof(MeshFilter),typeof(MeshRenderer));
            scene.AddSingleGO(floor);
            floor.GetComponent<MeshFilter>().sharedMesh=Resources.GetBuiltinResource<Mesh>("Plane.fbx");
            floor.transform.localScale=Vector3.one*70;
            ground=new Material(Shader.Find("Universal Render Pipeline/Unlit")) {hideFlags=HideFlags.HideAndDontSave};
            ground.mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Aetheia/Environments/ForgottenValley/Textures/Trail gravel and loam.png");
            ground.mainTextureScale=Vector2.one*18;
            floor.GetComponent<MeshRenderer>().sharedMaterial=ground;
            var db=AssetDatabase.LoadAssetAtPath<SkillDatabase>("Assets/Database/SkillDatabase.asset");
            SkillVfxClock Fx(Stage stage)=>scene.InstantiatePrefabInScene(db.EffectFor("swiftflight",stage).prefab).GetComponent<SkillVfxClock>();
            channel=Fx(Stage.Cast);muzzle=Fx(Stage.Release);arrow=Fx(Stage.Projectile);burst=Fx(Stage.Impact);
            wake=arrow.GetComponentInChildren<ProjectileWake>();
            if(wake)
            {
                // Scrubbing past a hit hides the arrow independently of the fading wake.
                PrefabUtility.UnpackPrefabInstance(arrow.gameObject,PrefabUnpackMode.OutermostRoot,InteractionMode.AutomatedAction);
                wake.transform.SetParent(null,false);
            }
            var human=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Aetheia/Resources/Prelude/HumanMalePortrait.prefab");
            archer=scene.InstantiatePrefabInScene(human).transform;
            enemy=scene.InstantiatePrefabInScene(human).transform;
            archer.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
            enemy.rotation=Quaternion.Euler(0,180,0);
            var idle=AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/Idle.fbx");
            foreach(var actor in new[]{archer,enemy})
            {
                var anim=actor.GetComponentInChildren<Animator>();
                if(!anim)continue;
                anim.applyRootMotion=false;
                anim.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                anim.Rebind();anim.Update(.05f);
                if(idle)idle.SampleAnimation(anim.gameObject,.25f);
                anim.enabled=false;
            }
            bow=scene.InstantiatePrefabInScene(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Items/Blackthrone dagger/Aetheria_Sunspire_Bow.prefab")).transform;
            bow.SetParent(archer,false);
            bow.localRotation=Quaternion.Euler(0,-90,0);
            bow.localPosition=new Vector3(-.12f,1.32f,.58f);
            // Pose only the isolated preview clone. Never animate the gameplay rig.
            var bones=archer.GetComponentsInChildren<Transform>(true);
            Transform Bone(string name)=>System.Array.Find(bones,b=>b.name=="mixamorig:"+name || b.name==name);
            var arm=Bone("LeftArm");
            var forearm=Bone("LeftForeArm");
            var hand=Bone("LeftHand");
            drawArm=Bone("RightArm");
            drawForearm=Bone("RightForeArm");
            drawHand=Bone("RightHand");
            if(arm && forearm && hand)
            {
                var axis=new Vector3(.18f,-.08f,1).normalized;
                arm.rotation=Quaternion.FromToRotation(forearm.position-arm.position,axis)*arm.rotation;
                forearm.rotation=Quaternion.FromToRotation(hand.position-forearm.position,axis)*forearm.rotation;
                bow.position=hand.position+axis*.055f;
            }
            stringPoint=bow.GetComponent<AetheriaBowStringDriver>().DrawControl;
            rest=stringPoint.localPosition;
            scene.camera.clearFlags=CameraClearFlags.SolidColor;
            scene.camera.backgroundColor=new Color(.09f,.12f,.16f);
            scene.camera.nearClipPlane=.035f;scene.camera.farClipPlane=180;scene.camera.fieldOfView=34;
            scene.ambientColor=Color.gray;
            scene.lights[0].intensity=1.6f;
            scene.lights[0].transform.rotation=Quaternion.Euler(32,216,0);
            scene.lights[1].intensity=1.7f;
            scene.lights[1].color=new Color(.56f,.82f,1);
            scene.lights[1].transform.rotation=Quaternion.Euler(20,-48,0);
        }

        // Seekable mock timeline only. Gameplay exclusively consumes server outcomes.
        static Vector3 Target(float d,float t,bool moving)=>new(moving?1.35f*Mathf.Sin(2*t):0,1,d);
        static float Trace(float d,float speed,bool moving,float until,out Vector3 point,out Vector3 dir)
        {
            point=Vector3.up;dir=Vector3.forward;
            float t=0;
            while(t<until)
            {
                float dt=Mathf.Min(.01f,until-t);
                var delta=Target(d,t+dt,moving)-point;
                dir=delta.normalized;
                if(delta.magnitude<=speed*dt)return t+delta.magnitude/speed;
                point+=dir*speed*dt;t+=dt;
            }
            return t;
        }
        internal static float Duration(float d,float s,bool m)=>Trace(d,s,m,6,out _,out _);
        static void Show(SkillVfxClock fx,bool on,float age,float length,Vector3 pos,Quaternion rot)
        {
            fx.gameObject.SetActive(on);
            if(!on)return;
            fx.transform.SetPositionAndRotation(pos,rot);
            fx.Sample(age,length);
        }
        internal void Sample(int mode,float time,float d,float cast,float speed,bool moving,bool follow,float yaw,float pitch,float zoom)
        {
            float flight=Duration(d,speed,moving);
            float t=mode==2?Mathf.Min(time,flight-.0001f):mode==3?flight+time:time-cast;
            bool interrupted=mode==4 && time>=cast*.6f;
            bool cancelled=mode==5 && t>=flight*.55f;
            bool draw=mode==1 || t<0 && !interrupted;
            float progress=draw?Mathf.Clamp01(time/cast):1;
            stringPoint.position=stringPoint.parent.TransformPoint(rest)-Vector3.forward*.32f*(interrupted?0:progress);
            if(drawArm && drawForearm && drawHand)
            {
                var span=stringPoint.position-drawArm.position;
                float a=Vector3.Distance(drawArm.position,drawForearm.position);
                float b=Vector3.Distance(drawHand.position,drawForearm.position);
                float c=Mathf.Max(.01f,span.magnitude);
                float along=Mathf.Clamp((a*a+c*c-b*b)/(2*c),-a,a);
                var elbow=span.normalized*along+Vector3.ProjectOnPlane(new Vector3(.75f,-.28f,-1),span).normalized*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
                drawArm.rotation=Quaternion.FromToRotation(drawForearm.position-drawArm.position,elbow)*drawArm.rotation;
                drawForearm.rotation=Quaternion.FromToRotation(drawHand.position-drawForearm.position,stringPoint.position-drawForearm.position)*drawForearm.rotation;
            }
            var start=ProjectileSocket.Origin(archer,Vector3.forward);
            if(!draw) stringPoint.localPosition=rest;
            var target=Target(d,Mathf.Clamp(t,0,flight),moving);
            enemy.position=target-Vector3.up;
            Trace(d,speed,moving,Mathf.Clamp(t,0,flight),out var point,out var dir);
            point+=Vector3.Lerp(start-Vector3.up,Vector3.zero,Mathf.Clamp01(t/flight));
            var facing=ProjectileSocket.Facing(dir);
            bool active=!interrupted && !cancelled && mode!=1 && mode!=4;
            Show(channel,draw,progress*cast,cast,start,Quaternion.identity);
            Show(muzzle,active && mode!=2 && mode!=3 && t>=0 && t<.21f,t,.21f,start,Quaternion.identity);
            Show(arrow,active && t>=0 && t<flight,t,3,point,facing);
            if(wake)
            {
                float stop=Mathf.Min(t,flight);
                wake.ResetPath();
                if(active && mode!=3 && t>0 && t<flight+ProjectileWake.FadeSeconds)
                {
                    for(int i=19;i>=0;i--)
                    {
                        float sample=Mathf.Max(0,stop-i/60f);
                        Trace(d,speed,moving,sample,out var p,out _);
                        p+=Vector3.Lerp(start-Vector3.up,Vector3.zero,sample/flight);
                        wake.Record(sample>=flight?target:p,sample);
                    }
                }
                wake.Draw(Mathf.Max(0,t-flight)/ProjectileWake.FadeSeconds);
            }
            Show(burst,active && t>=flight && t<flight+.38f,t-flight,.38f,target-dir*.29f,facing);
            var center=new Vector3(0,1.6f,0);
            float radius=8;
            scene.camera.fieldOfView=follow?34:60;
            if(follow)
            {
                center=draw || interrupted?new Vector3(0,1.18f,.38f):t>=flight?target:point-dir*.57f;
                radius=draw || interrupted?4.25f:t>=flight?3.6f:2.65f;
            }
            scene.camera.transform.position=center+Quaternion.Euler(-pitch,yaw,0)*Vector3.forward*(radius*zoom);
            scene.camera.transform.LookAt(center);
        }
        internal void Draw(Rect rect)
        {
            scene.BeginPreview(rect,GUIStyle.none);scene.Render(true);
            GUI.DrawTexture(rect,scene.EndPreview());
        }
        public void Dispose(){scene.Cleanup();DestroyImmediate(ground);}
    }
}
#endif
