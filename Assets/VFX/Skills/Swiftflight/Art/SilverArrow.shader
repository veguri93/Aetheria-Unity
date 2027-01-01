Shader "Aetheia/Fletched Silver"
{
    Properties { [Toggle] _Flight ("Flight highlight",Float)=0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _Flight;
            struct Out { float4 pos:SV_POSITION; float3 normal:TEXCOORD0; float3 view:TEXCOORD1; float4 color:COLOR; };
            Out vert(float3 p:POSITION,float3 n:NORMAL,float4 c:COLOR)
            {
                Out o;
                o.pos=TransformObjectToHClip(p);
                o.normal=TransformObjectToWorldNormal(n);
                o.view=GetWorldSpaceViewDir(TransformObjectToWorld(p));
                o.color=c;
                return o;
            }
            half4 frag(Out i):SV_Target
            {
                float3 n=normalize(i.normal);
                float3 v=normalize(i.view);
                float rim=1-abs(dot(v,n));
                float shine=pow(saturate(abs(dot(n,normalize(v+float3(.34,.78,.52))))),14);
                if(_Flight>.5)
                {
                    float seam=smoothstep(.11,.52,rim);
                    return half4(lerp(float3(.38,.66,.73),float3(1.6,1.85,1.96),seam*.66+.34*i.color.a)+shine*.6,1);
                }
                return half4(i.color.rgb*(.53+.55*abs(n.y)+.26*rim)+float3(.63,.83,1)*shine*i.color.a,1);
            }
            ENDHLSL
        }
    }
}
