Shader "Aetheia/Valley/Weather Sky"
{
 Properties { _Horizon("Horizon",Color)=(.66,.75,.8,1) _Overcast("Cloud cover",Range(0,1))=0 }
 SubShader {
 Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
 Cull Off ZWrite Off
 Pass {
 HLSLPROGRAM
 #pragma vertex Vert
 #pragma fragment Frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 struct Varyings { float4 position:SV_POSITION; float3 direction:TEXCOORD0; };
 float4 _Horizon; float _Overcast; float3 _SunDirection;
 Varyings Vert(float4 p:POSITION){Varyings o;o.position=TransformObjectToHClip(p.xyz);o.direction=p.xyz;return o;}
 float Hash(float2 p){float3 q=frac(float3(p.xyx)*.1031);q+=dot(q,q.yzx+33.33);return frac((q.x+q.y)*q.z);}
 float Noise(float2 p){float2 cell=floor(p),u=frac(p);u=u*u*(3-2*u);
 return lerp(lerp(Hash(cell),Hash(cell+float2(1,0)),u.x),lerp(Hash(cell+float2(0,1)),Hash(cell+1),u.x),u.y);}
 half4 Frag(Varyings i):SV_Target {
 float3 ray=normalize(i.direction);float elevation=saturate(ray.y);
 half3 sky=lerp(_Horizon.rgb,lerp(half3(.12,.32,.58),half3(.20,.25,.30),_Overcast),sqrt(elevation));
 float2 uv=ray.xz/(.16+elevation)*2.25+_Time.y*float2(.002,.00065);
 float billow=.56*Noise(uv)+.27*Noise(uv*2.13+8)+.12*Noise(uv*4.29)+.05*Noise(uv*8.6);
 float cloud=smoothstep(lerp(.55,.23,_Overcast),lerp(.74,.54,_Overcast),billow)*smoothstep(.015,.16,elevation);
 float facing=saturate(dot(ray,normalize(_SunDirection)));
 half3 vapor=lerp(half3(.72,.76,.80)+half3(.36,.23,.10)*pow(facing,5),half3(.27,.31,.35)+.25*billow,_Overcast);
 sky=lerp(sky,vapor,cloud);
 sky+=half3(1,.72,.42)*(pow(facing,48)*.52+smoothstep(.99979,.99992,facing)*3)*(1-cloud)*(1-_Overcast);
 return half4(sky,1); }
 ENDHLSL
 } } }
