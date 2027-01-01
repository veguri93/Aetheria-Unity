using UnityEngine;

// Positions stay in world space even when the arrow turns. No particle simulation or physics.
[RequireComponent(typeof(MeshFilter),typeof(MeshRenderer))]
public sealed class ProjectileWake : MonoBehaviour
{
    const int Capacity=48;
    const float History=.32f;
    internal const float FadeSeconds=.4f;
    readonly Vector3[] path=new Vector3[Capacity], vertices=new Vector3[Capacity*2], tangent=new Vector3[Capacity*2];
    readonly float[] times=new float[Capacity];
    readonly Vector2[] coords=new Vector2[Capacity*2];
    readonly int[] indices=new int[(Capacity-1)*6];
    int count;
    Mesh mesh;
    MeshRenderer surface;
    MaterialPropertyBlock props;
    static readonly int Fade=Shader.PropertyToID("_Fade");

    void Init()
    {
        mesh=new Mesh{name="Wind path",hideFlags=HideFlags.HideAndDontSave};
        mesh.MarkDynamic();
        GetComponent<MeshFilter>().sharedMesh=mesh;
        surface=GetComponent<MeshRenderer>();
        props=new MaterialPropertyBlock();
        for(int i=0;i<Capacity-1;i++)
        {
            int v=i*2,k=i*6;
            indices[k]=v;indices[k+1]=v+1;indices[k+2]=v+2;
            indices[k+3]=v+2;indices[k+4]=v+1;indices[k+5]=v+3;
        }
    }

    internal void ResetPath()=>count=0;
    internal void Record(Vector3 point,float age)
    {
        int skip=0;
        while(skip<count && times[skip]<age-History) skip++;
        if(skip==0 && count==Capacity) skip=1;
        if(skip>0)
        {
            count-=skip;
            System.Array.Copy(path,skip,path,0,count);
            System.Array.Copy(times,skip,times,0,count);
        }
        if(count>0 && (path[count-1]-point).sqrMagnitude<.00001f)return;
        if(count>1 && age-times[count-2]<.012f) count--;
        path[count]=point;times[count++]=age;
    }

    internal void Draw(float fade=0)
    {
        if(!mesh)Init();
        surface.enabled=count>1 && fade<1;
        if(!surface.enabled)return;
        float span=Mathf.Max(.001f,times[count-1]-times[0]);
        for(int i=0;i<count;i++)
        {
            int j=i*2;
            vertices[j]=vertices[j+1]=transform.InverseTransformPoint(path[i]);
            tangent[j]=tangent[j+1]=transform.InverseTransformDirection(
                (path[Mathf.Min(i+1,count-1)]-path[Mathf.Max(0,i-1)]).normalized);
            float u=(times[i]-times[0])/span;
            coords[j]=new Vector2(u,-1);coords[j+1]=new Vector2(u,1);
        }
        mesh.SetVertices(vertices);
        mesh.SetNormals(tangent);
        mesh.SetUVs(0,coords);
        mesh.SetTriangles(indices,0,(count-1)*6,0,false);
        Bounds b=new Bounds(vertices[0],Vector3.one);
        for(int j=2;j<2*count;j+=2)b.Encapsulate(vertices[j]);
        b.Expand(1.1f);
        mesh.bounds=b;
        Dissolve(fade);
    }
    internal void Dissolve(float fade)
    {
        if(!surface)return;
        props.SetFloat(Fade,fade);
        surface.SetPropertyBlock(props);
    }
    void OnDestroy()
    {
        if(!mesh)return;
        if(Application.isPlaying)Destroy(mesh);else DestroyImmediate(mesh);
    }
}
