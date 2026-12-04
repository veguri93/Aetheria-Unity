Shader "Aetheia/Valley/Rain"
{
 SubShader { Tags {"Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline"}
 Pass { Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
 HLSLPROGRAM
 #pragma vertex Vert
 #pragma fragment Frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 struct Vertex { float4 p:POSITION; float2 uv:TEXCOORD0; };
 struct Varyings { float4 p:SV_POSITION; float2 uv:TEXCOORD0; };
 Varyings Vert(Vertex v){Varyings o;o.p=TransformObjectToHClip(v.p.xyz);o.uv=v.uv;return o;}
 half4 Frag(Varyings i):SV_Target {float2 radial=abs(i.uv*2-1);half alpha=saturate(1-dot(radial,radial));
 return half4(.60,.72,.83,alpha*alpha*.40);}
 ENDHLSL
 } } }
