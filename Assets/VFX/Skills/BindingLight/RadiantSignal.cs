using UnityEngine;

// Geometry stays shared. The shader builds each current in world space, independent of actor scale.
[RequireComponent(typeof(MeshFilter),typeof(MeshRenderer))]
public sealed class RadiantSignal : MonoBehaviour
{
    public enum Role { Gather, Wave, Beacon, Mark }
    public Role role;
    public RadiantSignal sourceBeacon;
    internal const float Fade=.38f;
    internal RadiantSignal Template;
    internal Transform Actor;
    internal double StartTime,EndTime;
    internal bool Ending=>EndTime>=0;
    internal float Radius,Size;
    static readonly int Center=Shader.PropertyToID("_Center"),Origin=Shader.PropertyToID("_Origin"),
        Params=Shader.PropertyToID("_Signal");
    MaterialPropertyBlock block;
    MeshRenderer mesh;
    Transform head;
    WorldNameplate plate;
    float top,headRest,height,duration;
    Vector3 origin,center;
    internal Vector3 Position=>center;
    internal void Fit(Transform actor,float radius,float seconds,double elapsed=0)
    {
        Actor=actor;StartTime=PotionSession.Now-elapsed;EndTime=-1;
        Radius=radius;duration=Mathf.Max(.001f,seconds);
        mesh=GetComponent<MeshRenderer>();
        block??=new MaterialPropertyBlock();
        var rig=actor.GetComponentInChildren<Animator>();
        head=SkillBodyBounds.Bone(rig,HumanBodyBones.Head);
        plate=actor.GetComponentInChildren<WorldNameplate>();
        var b=SkillBodyBounds.Measure(actor,Quaternion.Euler(0,actor.eulerAngles.y,0),rig);
        height=Mathf.Clamp(b.size.y,.3f,25);
        top=b.max.y;
        if(!head && rig)
        {
            // Generic creature rigs often have no humanoid avatar.
            foreach(var bone in rig.GetComponentsInChildren<Transform>())
            {
                if(!bone.name.EndsWith("Head",System.StringComparison.OrdinalIgnoreCase))continue;
                float y=bone.position.y-actor.position.y;
                if(y<b.min.y+.45f*height || y>top+.1f*height)continue;
                head=bone;break;
            }
        }
        headRest=head?head.position.y-actor.position.y:0;
        Size=role==Role.Mark?Mathf.Clamp(.098f+.034f*height,.13f,.215f):Mathf.Clamp(.236f+.054f*height,.29f,.43f);
        origin=actor.position;
        if(role==Role.Wave)transform.SetParent(null,true);
        Sample((float)elapsed,0,true);
    }
    void LateUpdate()
    {
        double now=PotionSession.Now;
        if(Actor)Sample((float)(now-StartTime),Ending?(float)(now-EndTime)/Fade:0);
    }
    internal void Sample(float time,float fade,bool reset=false)
    {
        if(role!=Role.Wave || reset)
        {
            origin=Actor.position;
            float y=origin.y+top;
            if(head)y+=Mathf.Clamp(head.position.y-origin.y-headRest,-height*.12f,height*.24f);
            if(plate && plate.Visible)y=Mathf.Max(y,plate.AnchorPosition.y+Mathf.Clamp(.37f*plate.ReadabilityScale,.32f,.95f));
            center=new Vector3(origin.x,y+Size*1.9f+.18f,origin.z);
            if(head)center+=Vector3.ClampMagnitude(Vector3.ProjectOnPlane(head.position-origin,Vector3.up),height*.21f);
        }
        float reach=role==Role.Wave?Mathf.Max(height+3,Radius+2):height+3;
        mesh.bounds=new Bounds(origin,Vector3.one*reach*2);
        block.SetVector(Center,new Vector4(center.x,center.y,center.z,Size));
        block.SetVector(Origin,new Vector4(origin.x,origin.y,origin.z,Radius));
        block.SetVector(Params,new Vector4((int)role,time,Mathf.Clamp01(time/duration),Mathf.Clamp01(fade)));
        mesh.SetPropertyBlock(block);
    }
}
