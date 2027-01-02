using static SkillBodyBounds;
using UnityEngine;
using UnityEngine.SceneManagement;

// One shared link mesh per effect. Only the endpoints and visual clock change.
[RequireComponent(typeof(MeshRenderer),typeof(MeshFilter))]
public sealed class AdaptiveChains : MonoBehaviour
{
    public bool casting;
    internal const float BreakSeconds=.32f;
    readonly Transform[] joints=new Transform[5];
    readonly Vector3[] offsets=new Vector3[5];
    readonly Vector4[] bases=new Vector4[5],ends=new Vector4[5],normals=new Vector4[5];
    static readonly RaycastHit[] hits=new RaycastHit[48];
    static readonly int Ground=Shader.PropertyToID("_Ground"),Pin=Shader.PropertyToID("_Pin"),
        Normal=Shader.PropertyToID("_FloorNormal"),TimeId=Shader.PropertyToID("_Seconds"),Break=Shader.PropertyToID("_Break");
    MeshRenderer surface;
    MaterialPropertyBlock props;
    Transform actor;
    double started,broken=-1;
    internal int Count {get;private set;}
    internal Vector3 Base(int i)=>bases[i];
    internal Vector3 End(int i)=>ends[i];
    internal int Links(int i)=>(int)ends[i].w;
    internal float Height {get;private set;}
    internal bool Breaking=>broken>=0;
    internal void Release(double now){if(!Breaking)broken=now;}

    // Sample only environment surfaces. Choose the floor nearest foot height under an overhang.
    internal static bool Floor(PhysicsScene physics,Transform root,Vector3 candidate,float reach,out Vector3 point,out Vector3 normal)
    {
        point=normal=default;
        if(!physics.IsValid())return false;
        int n=physics.Raycast(candidate+Vector3.up*reach,Vector3.down,hits,reach*2,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        float best=float.PositiveInfinity;
        for(int i=0;i<n;i++)
        {
            var hit=hits[i];var t=hit.collider.transform;
            if(hit.normal.y<.48f || t.IsChildOf(root) || t.GetComponentInParent<ITargetable>()!=null ||
               t.GetComponentInParent<CharacterController>() || t.GetComponentInParent<Animator>() ||
               t.GetComponentInParent<SkillVfxClock>() || t.GetComponentInParent<GroundItemManager>())continue;
            float delta=Mathf.Abs(hit.point.y-candidate.y);
            if(delta>=best)continue;
            point=hit.point;normal=hit.normal;best=delta;
        }
        return best<float.PositiveInfinity;
    }

    internal void Fit(Transform root,int overrideCount=0,Plane? previewFloor=null)
    {
        actor=root;started=PotionSession.Now;broken=-1;Count=0;
        surface=GetComponent<MeshRenderer>();
        props??=new MaterialPropertyBlock();
        System.Array.Clear(ends,0,5);
        var rig=root.GetComponentInChildren<Animator>();
        Quaternion frame=Quaternion.Euler(0,root.eulerAngles.y,0);
        var dimensions=casting && Bone(rig,HumanBodyBones.LeftHand)?new Bounds(Vector3.zero,Vector3.up*1.8f):Measure(root,frame,rig);
        float h=Height=Mathf.Clamp(dimensions.size.y,.32f,16);
        var hip=Bone(rig,HumanBodyBones.Hips);
        bool low=!hip && dimensions.size.z>h*1.2f;
        int count=casting?2:overrideCount>0?Mathf.Clamp(overrideCount,1,5):low?4:h<1.55f?3:h<2.4f?4:5;
        float width=Mathf.Clamp(dimensions.extents.x,.12f*h,(hip?.24f:.75f)*h);
        float depth=Mathf.Clamp(dimensions.extents.z,.11f*h,(low?2f:.46f)*h);
        float size=Mathf.Clamp(.115f*h,.143f,.36f);
        // Some creature pivots sit inside the body rather than at its feet.
        var origin=root.position+Vector3.up*dimensions.min.y;
        var center=origin+frame*new Vector3(dimensions.center.x,0,dimensions.center.z);
        var relativeCenter=center-origin;
        if(hip) center=origin+Vector3.ClampMagnitude(relativeCenter,.12f*h);
        var bones=hip || casting ? null:root.GetComponentsInChildren<Transform>();
        for(int i=0;i<count;i++)
        {
            if(casting)
            {
                var hand=Bone(rig,i==0?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
                joints[i]=hand?hand:root;
                offsets[i]=hand?Vector3.zero:origin-root.position+frame*new Vector3((i==0?-1:1)*.177f*h,.49f*h,0);
                ends[i].w=1;Count++;continue;
            }
            float angle=(i+(count==3?.25f:.5f))*Mathf.PI*2/count;
            float x=Mathf.Sin(angle),z=Mathf.Cos(angle);
            var outward=frame*new Vector3(x,0,z);
            var wish=center+frame*new Vector3(width*x*.74f, h*(low?.38f:(i%2==0?.52f:.345f)),depth*z*.69f);
            Transform joint=null;
            if(hip)
            {
                joint=i%2==0?hip:Bone(rig,x<0?HumanBodyBones.LeftLowerLeg:HumanBodyBones.RightLowerLeg);
                if(!joint)joint=hip;
                wish=joint.position+outward*(joint==hip?.105f:.052f)*h;
            }
            else
            {
                float best=.42f*h;
                foreach(var bone in bones)
                {
                    if(bone==root || bone.IsChildOf(transform))continue;
                    float y=bone.position.y-origin.y;
                    if(y<.14f*h || y>.62f*h)continue;
                    string label=bone.name.ToLowerInvariant();
                    if(!(label.Contains("leg")||label.Contains("thigh")||label.Contains("shin")||label.Contains("hip")||
                         label.Contains("pelvis")||label.Contains("spine")||label.Contains("knee")||label.Contains("calf")))continue;
                    float d=Vector3.Distance(bone.position,wish);
                    if(d<best){joint=bone;best=d;}
                }
                if(joint)wish=joint.position+outward*.065f*h;
            }
            wish.y=Mathf.Clamp(wish.y,origin.y+.19f*h,origin.y+.6f*h);
            var spread=frame*new Vector3(x*width,0,z*depth)+outward*Mathf.Clamp(.55f*h,.72f,3.9f);
            Vector3 from=default,normal=default;
            bool grounded=false;
            for(int pass=0;pass<4 && !grounded;pass++)
            {
                var candidate=center+spread*(1-pass*.18f);
                if(previewFloor.HasValue)
                {
                    var plane=previewFloor.Value;
                    normal=plane.normal;
                    from=candidate-Vector3.up*(plane.GetDistanceToPoint(candidate)/normal.y);
                    grounded=true;
                }
                else grounded=Floor(root.gameObject.scene.GetPhysicsScene(),root,candidate,Mathf.Max(1.1f,spread.magnitude),out from,out normal);
                grounded &= from.y<wish.y-.06f;
            }
            if(!grounded)continue;
            float length=Vector3.Distance(from,wish);
            int links=Mathf.Clamp(Mathf.RoundToInt(length/size),3,18);
            int slot=Count++;
            joints[slot]=joint?joint:root;
            offsets[slot]=wish-joints[slot].position;
            normals[slot]=normal;
            bases[slot]=new Vector4(from.x,from.y,from.z,length/links);
            ends[slot].w=links;
        }
        surface.GetPropertyBlock(props);
        props.SetVectorArray(Ground,bases);props.SetVectorArray(Normal,normals);
        surface.SetPropertyBlock(props);
        surface.bounds=new Bounds(root.position+Vector3.up*h*.4f,Vector3.one*(4+4*Mathf.Max(h,depth,width)));
        Sample(0,0);
    }

    void LateUpdate()
    {
        if(!actor && transform.parent) Fit(transform.parent);
        if(actor)Sample((float)(PotionSession.Now-started),Breaking?(float)(PotionSession.Now-broken)/BreakSeconds:0);
    }
    internal void Sample(float seconds,float fade)
    {
        for(int i=0;i<Count;i++)
        {
            if(!joints[i])continue;
            var p=joints[i].position+offsets[i];
            if(!casting)
            {
                float pitches=Vector3.Distance(p,Base(i))/bases[i].w;
                if(Mathf.Abs(pitches-ends[i].w)>.8f)ends[i].w=Mathf.Clamp(Mathf.Round(pitches),3,18);
            }
            ends[i]=new Vector4(p.x,p.y,p.z,ends[i].w);
        }
        if(casting)surface.bounds=new Bounds(actor.position,Vector3.one*(Height*3+3));
        surface.GetPropertyBlock(props);
        props.SetVectorArray(Pin,ends);
        props.SetFloat(TimeId,seconds);
        props.SetFloat(Break,Mathf.Clamp01(fade));
        surface.SetPropertyBlock(props);
    }
}