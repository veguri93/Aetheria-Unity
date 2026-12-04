Shader "Aetheia/Playable Valley/Ground" {
Properties { _BaseMap("Habitat mask",2D)="white"{} _Meadow("Woodland",2D)="white"{} _Dirt("Gravel",2D)="white"{} [Normal] _EarthNormal("Earth relief",2D)="bump"{} }
SubShader { Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
Pass { Tags {"LightMode"="UniversalForwardOnly"}
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#pragma multi_compile_fog
#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
#pragma multi_compile_fragment _ _SHADOWS_SOFT
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
struct V {float4 vertex:POSITION;float3 normal:NORMAL;float2 uv:TEXCOORD0;};
struct F {float4 clip:SV_POSITION;float3 pos:TEXCOORD0;float3 n:TEXCOORD1;half fog:TEXCOORD2;};
F vert(V v){F o;o.pos=TransformObjectToWorld(v.vertex.xyz);o.clip=TransformWorldToHClip(o.pos);o.n=TransformObjectToWorldNormal(v.normal);o.fog=ComputeFogFactor(o.clip.z);return o;}
#include "ValleyAir.hlsl"
sampler2D _BaseMap,_Meadow,_Dirt,_EarthNormal;
half4 frag(F i):SV_Target {float2 p=i.pos.xz+float2(150,95);float3 mask=tex2D(_BaseMap,p/500).rgb;
half3 moss=tex2D(_Meadow,p/5.8).rgb*half3(.65,.66,.53);
half3 dirt=tex2D(_Dirt,p/3.3).rgb*half3(.79,.68,.55);
half3 rock=tex2D(_Dirt,(p+i.pos.y*.49)/7).rgb*half3(.72,.75,.77);
half3 col=lerp(lerp(moss,dirt,mask.r),rock,mask.g)*(.79+.31*mask.b);
half3 n=normalize(i.n);
float4 shadow=TransformWorldToShadowCoord(i.pos);
#if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
shadow=ComputeScreenPos(TransformWorldToHClip(i.pos));
#endif
Light l=GetMainLight(shadow);
if (_ValleySurfaceDetail>0) {
    float2 uv=float2(.80*p.x-.60*p.y,.60*p.x+.80*p.y);
    half patch=smoothstep(.28,.74,tex2D(_Meadow,uv/32).g+.23);
    half3 leaf=tex2D(_Meadow,uv/3.9+.37).rgb*half3(.67,.65,.51);
    half3 trail=tex2D(_Dirt,uv/2.4+.51).rgb*half3(.79,.69,.56);
    half wear=smoothstep(.08,.91,mask.r+(patch-.5)*.15);
    half3 detailColor=lerp(lerp(lerp(moss,leaf,patch*.73),lerp(dirt,trail,patch*.58),wear),rock,mask.g);
    col=lerp(col,detailColor*(.82+.27*mask.b),_ValleySurfaceDetail);
    half3 relief=UnpackNormal(tex2D(_EarthNormal,p/2.65));
    float3 tangent=SafeNormalize(float3(1,0,0)-n*n.x);
    n=normalize(n+(tangent*relief.x+cross(tangent,n)*relief.y)*(.22+.22*wear)*_ValleySurfaceDetail);
}
half damp=_ValleyWetness*(.38+.62*mask.r);
col*=1-.24*damp;
half3 h=SafeNormalize(l.direction+GetWorldSpaceNormalizeViewDir(i.pos));
half sheen=pow(saturate(dot(n,h)),32)*damp*.18;
half3 lit=col*SampleSH(n)+(col*saturate(dot(n,l.direction))+sheen)*l.color*l.shadowAttenuation;
return half4(MixFog(ValleyAir(lit,i.pos,l.direction),i.fog),1);}
ENDHLSL }
UsePass "Universal Render Pipeline/Lit/ShadowCaster"
UsePass "Universal Render Pipeline/Lit/DepthOnly"
} }