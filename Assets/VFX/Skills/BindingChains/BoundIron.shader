Shader "Aetheia/Bound Iron"
{
    Properties
    {
        [PerRendererData] _Phase("Cast progress",Float)=0
        [PerRendererData] _Age("Cast seconds",Float)=0
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest+12" "RenderType"="TransparentCutout" "DisableBatching"="True"}
        Pass
        {
            Cull Off ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 _Ground[5],_FloorNormal[5],_Pin[5];
            float _Seconds,_Break,_Phase;
            struct Out
            {
                float4 pos:SV_POSITION;
                float3 normal:TEXCOORD0;
                float3 view:TEXCOORD1;
                float4 info:TEXCOORD2;
                float2 uv:TEXCOORD3;
            };
            float bell(float x){return exp(-x*x);}
            float2 rot(float a){return float2(cos(a),sin(a));}
            Out vert(float3 p:POSITION,float3 n:NORMAL,float4 data:TEXCOORD0)
            {
                Out o=(Out)0;
                int slot=(int)data.x;
                float link=data.y, kind=data.z, seed=data.w;
                float4 pin=_Pin[slot], foot=_Ground[slot];
                if(pin.w<.5 || (kind==0 && link>=pin.w))return o;
                float t=max(0,_Seconds-.011*slot), fade=_Break;
                float3 world=foot.xyz;
                float size=foot.w;
                float3 normal=float3(0,1,0);
                float pulse=0;
                o.uv=p.xy;
                if(kind==0)
                {
                    size=length(pin.xyz-foot.xyz)/pin.w;
                    float u=(link+.5)/pin.w;
                    float emerge=smoothstep(.03,.26,t);
                    if(emerge*pin.w<link)return o;
                    float3 dir=normalize(pin.xyz-foot.xyz);
                    float3 side=normalize(cross(dir,abs(dir.y)>.98?float3(1,0,0):float3(0,1,0)));
                    float3 rise=cross(dir,side);
                    float twist=link*PI*.5+.52+.13*slot+.07*sin(link*3)+fade*seed*6;
                    float3 w=side*cos(twist)+rise*sin(twist);
                    float3 b=cross(dir,w);
                    float loose=(1-smoothstep(.19,.31,t))*.105+fade*.26;
                    float tightening=bell((t-.31)*26)*.026;
                    world=lerp(foot.xyz,pin.xyz,u);
                    world.y+=(tightening-loose)*sin(PI*u)*length(pin.xyz-foot.xyz);
                    float3 fly=float3(cos(31*seed),.42+seed,sin(31*seed));
                    world+=size*fade*(2.3*fly-float3(0,5*fade,0));
                    world+=(p.x*w+p.y*b+p.z*dir)*size*saturate(emerge*pin.w-link)*(1-smoothstep(.35,1,fade));
                    normal=normalize(n.x*w+n.y*b+n.z*dir);
                    pulse=bell((t-.275-u*.14)*19)+.45*bell((frac(t*.72+.08*slot)-u*.78-.1)*8);
                    o.uv=float2(p.z,n.y);
                }
                else if(kind==1)
                {
                    // Broken radial fissures laid on the ground tangent plane.
                    normal=_FloorNormal[slot].xyz;
                    float3 along=normalize(cross(normal,float3(1,0,0)));
                    float3 across=cross(normal,along);
                    float open=smoothstep(0,.09,t)*(1-smoothstep(0,.66,fade));
                    world+=normal*.016+size*open*(p.x*across+p.z*along);
                    pulse=.36+bell((t-.18)*10)+.17*sin(t*5+slot);
                    o.uv=float2(data.w,p.y);
                }
                else if(kind==2)
                {
                    float f=frac(t*(.88+seed)+seed*27);
                    float strength=(.46+bell((t-.26)*9))*(1-fade);
                    float2 dir=rot(seed*61);
                    world.xz+=dir*size*(.63+f*1.2);
                    world.y+=size*(.12+f*(1+3*seed));
                    world+=size*float3(p.x*.068,p.y*.21,p.x*.065)*sin(PI*f)*strength;
                    pulse=1;
                }
                else
                {
                    // Angular currents winding into each hand.
                    float h=saturate(_Phase), q=p.x;
                    float angle=seed*52+5*h+7*h*h+q*2.6;
                    float radius=(.06+q*(.16+.105*seed))*(.7+.4*h);
                    radius+=.027*sin(floor(q*12)*42+seed*14+_Seconds*10);
                    radius+=p.y*(.012+.019*h)*sin(q*PI);
                    float2 arc=rot(angle)*radius;
                    world=pin.xyz+float3(arc.x,arc.y*cos(seed*7)-q*.13,arc.y*sin(seed*7));
                    world=lerp(pin.xyz,world,smoothstep(0,.18,h));
                    pulse=.52+h*.78+.21*sin(q*14+_Seconds*19);
                }
                o.pos=TransformWorldToHClip(world);
                o.normal=normal;o.view=GetWorldSpaceViewDir(world);
                o.info=float4(kind,pulse,seed,fade);
                return o;
            }
            half4 frag(Out i):SV_Target
            {
                float kind=round(i.info.x),pulse=i.info.y,seed=i.info.z,fade=i.info.w;
                float3 crimson=float3(1.22,.004,.018);
                if(kind==0)
                {
                    float3 n=normalize(i.normal),v=normalize(i.view);
                    float facing=abs(dot(n,v));
                    float bevel=pow(saturate(1-facing),2.3);
                    float light=saturate(dot(n,normalize(float3(.35,.85,-.35))));
                    float glint=pow(saturate(dot(n,normalize(v+float3(.3,.89,-.23)))),12);
                    float flow=.55+.45*sin(_Seconds*5+seed*21+i.uv.x*4);
                    float seam=bell((abs(i.uv.y)-.73)*10);
                    float3 iron=float3(.008,.005,.008)+float3(.052,.038,.041)*light+float3(.21,.125,.115)*glint;
                    float energy=bevel*(.55+.35*flow)+seam*(.27+.18*flow)+pulse*(.095+.66*bevel+.41*seam);
                    clip(.91+sin(seed*57+i.uv.x*13)*.17-fade);
                    return half4(iron+crimson*(energy+fade*.32),1);
                }
                float w=abs(i.uv.y);
                if(kind==1)return half4(crimson*pulse*(.1+bell(w*2.1))+.005,1);
                if(kind==2)return half4(1.8,.036,.019,1);
                return half4(crimson*pulse*(.022+bell(w*2.15))+.004,1);
            }
            ENDHLSL
        }
    }
}