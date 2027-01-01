Shader "Aetheia/Wind Wake"
{
    Properties { [PerRendererData] _Fade("Dissipation",Float)=0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite Off Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _Fade;
            struct Out {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
            Out vert(float3 p:POSITION,float3 tangent:NORMAL,float2 uv:TEXCOORD0)
            {
                Out o;
                float3 view=TransformWorldToView(TransformObjectToWorld(p));
                float3 dir=mul((float3x3)UNITY_MATRIX_V,TransformObjectToWorldDir(tangent));
                float2 side=float2(-dir.y,dir.x)/max(.001,length(dir.xy));
                float width=(.058+.205*uv.x)*(1+.58*_Fade);
                view.xy+=side*width*uv.y;
                o.pos=mul(UNITY_MATRIX_P,float4(view,1));
                o.uv=uv;
                return o;
            }
            half4 frag(Out i):SV_Target
            {
                float t=i.uv.x, f=_Fade;
                float u=i.uv.y+.14*sin(t*15-5*f);
                float r=abs(u);
                float strand=abs(r-.48-.19*sin(18*t+4*f));
                float edge=1-smoothstep(.69,1,abs(i.uv.y));
                float fade=edge*smoothstep(0,.29,t-f*.69)*(1-smoothstep(.84,1,t))*(1-smoothstep(.01,1,f));
                float body=exp(-7*r*r);
                float fil=exp(-180*strand*strand);
                float3 col=float3(.003,.49,.26)*body+float3(.44,1,.94)*exp(-65*r*r)+float3(.008,.84,.63)*fil*.57;
                return half4(col*fade,fade*saturate(.34*edge+.58*body+.42*fil));
            }
            ENDHLSL
        }
    }
}
