Shader "Aetheia/Second Wind"
{
    Properties
    {
        [Toggle] _Release("Restorative surge",Float)=0
        [PerRendererData] _Phase("Progress",Float)=0
        [PerRendererData] _Age("Elapsed",Float)=0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+18" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite Off Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Release, _Phase, _Age;
            CBUFFER_END
            struct Out { float4 pos:SV_POSITION; float4 band:TEXCOORD0; float3 detail:TEXCOORD1; };
            float bell(float x) {return exp(-x*x);}
            float2 orbit(float a){return float2(cos(a),sin(a));}
            // The first three strips continue across the cast/release seam.
            Out vert(float4 u:TEXCOORD0)
            {
                Out o;
                float x=u.x,y=u.y,s=u.z,k=u.w;
                bool release=_Release>.5;
                float t=_Age, h=release?1:saturate(_Phase);
                float squeeze=release?smoothstep(0,.21,t):0;
                float turn=2.2*h+4.7*h*h+(release?t*9:0);
                float3 p=float3(0,1.27,0);
                float2 screen=0;
                float zBias=0, alpha=1, blue=0;
                float along=sin(PI*x);
                float pulse=release?bell((t-.215)/.105):0;
                if(k<2)
                {
                    float a=turn+s*2*PI-5.22*x+.25*sin(7*x+s*13+turn);
                    float flow=sin(11*x+turn*2+s*19);
                    float radius=(1.22-.56*h)*(.34+.75*x+.26*along)+.045*flow;
                    float altitude=lerp(1.28,.49+2.04*s,smoothstep(0,1,x))+
                        along*(.36*sin(a*.96+s*8)+.14*cos(5*x+turn)+.38*(s-.33));
                    altitude=max(.205,altitude);
                    float taper=pow(saturate(along),.54);
                    float width=(.161+.032*h)*taper;
                    if(k==1){altitude+=width*(1.18+.33*flow);radius+=.07; width*=.32;blue=1;}
                    p.xz=orbit(a)*(radius+width*y*(.36+.35*sin(a+turn)))*(1-.95*squeeze);
                    p.y=lerp(altitude+width*y,1.27,squeeze);
                    alpha=(.36+.64*taper)*smoothstep(0,.15,h)*(1-squeeze);
                }
                else if(k==2 || k==5)
                {
                    // Faceted light shards with tapered directional wakes.
                    float r=frac(s*43.47), v=frac(s*77.13);
                    float f=frac(s+h*(1.05+.42*v));
                    float a=s*83+turn*.45+f*1.2;
                    float size=.031+.039*r;
                    blue=step(.68,v);
                    float span;
                    if(k==2)
                    {
                        f=lerp(f,1,squeeze);
                        p.xz=orbit(a)*((1-f)*(1.32+.35*r)+.12);
                        p.y=lerp(.06+2.23*frac(s*51.13),1.27,f)+.2*sin(PI*f);
                        alpha=smoothstep(0,.13,h)*sin(PI*f);
                        span=.055+.07*v;
                    }
                    else
                    {
                        f=saturate((t-.16-.49*r)/(.57+.32*v));
                        p.xz=orbit(a+f*.52)*(.31+.65*frac(13.33*s)+.23*f);
                        p.y=.12+f*(1.55+1.53*frac(s*24.42));
                        alpha=sin(PI*f)*(1-smoothstep(1.07,1.49,t));
                        span=.105+.42*r*r;
                        size*=.77;
                    }
                    screen=float2(y*size,(x-.5)*span);
                    float tilt=k==2?a+t*3:.23*cos(a);
                    screen=screen*cos(tilt)+float2(-screen.y,screen.x)*sin(tilt);
                }
                else if(k==3)
                {
                    // Undulating, overlapping wave crests sweeping feet to crown.
                    float f=saturate((t-.16-s*.09)/.68);
                    float a=x*2*PI;
                    float crest=sin(a*3-t*10)+.5*cos(5*a+t*8);
                    float width=s==0?.365:.09;
                    float radius=.54+.34*sin(PI*f)+.058*crest+.08*s;
                    p.xz=orbit(a)*(radius+y*width*.33);
                    p.y=.04+2.43*f+.072*crest+y*width-.26*s+.045*sin(a*6+s*12+t*9);
                    float flow=sin(4*a-t*13+s*18);
                    p.xz*=1+.047*flow;
                    alpha=smoothstep(0,.12,f)*(1-smoothstep(.69,1,f))*(1-.36*s)*(.84+.16*flow);
                    blue=step(.4,s);
                }
                else if(k==4)
                {
                    // Separate ascending wisps describe a rounded body envelope.
                    float a=s*2*PI+x*1.06+t*1.84;
                    float radius=(.37+.24*along+.14*sin(s*35+t*3))*(1+.17*pulse);
                    p.xz=orbit(a+y*.29)*radius;
                    p.y=.03+2.17*x;
                    alpha=along*(.33+.42*pulse)*smoothstep(.05,.22,t)*(1-smoothstep(.77,1.49,t));
                    blue=step(.82,s);
                }
                else
                {
                    // The heart of the converging current, slightly in front of the torso.
                    float rad=.17+.31*h+.48*pulse;
                    screen=float2(2*x-1,y)*rad;
                    zBias=.42;
                    alpha=release?(.47+.86*pulse)*(1-smoothstep(.24,.64,t)):.47*h*h;
                }
                float3 view=TransformWorldToView(TransformObjectToWorld(p));
                view.xy+=screen;
                view.z+=zBias;
                o.pos=mul(UNITY_MATRIX_P,float4(view,1));
                o.band=float4(x,y,k,alpha);
                o.detail=float3(blue,s,turn);
                return o;
            }
            half4 frag(Out i):SV_Target
            {
                float x=i.band.x, y=i.band.y, kind=round(i.band.z), a=saturate(i.band.w);
                float w=abs(y), sky=i.detail.x;
                float3 gold=float3(1,.61,.129), pearl=float3(1.45,1.29,1.03);
                float3 tint=lerp(gold,float3(.28,.68,1.07),sky);
                float3 color;
                float opacity;
                if(kind==6)
                {
                    float2 q=float2(2*x-1,y);
                    float r=length(q);
                    color=gold*.62*bell(r*2.2)+pearl*(bell(r*5)+.41*bell(q.y*27)*bell(q.x*2.7));
                    opacity=bell(r*3.4)*.62;
                }
                else if(kind==2 || kind==5)
                {
                    float d=abs(x*2-1)+w;
                    float shaft=bell(w*3)*smoothstep(0,.7,x)*(1-smoothstep(.83,1,x));
                    color=tint*bell(d*1.25)+pearl*(bell(d*2.6)+shaft);
                    opacity=(1-smoothstep(.5,1,d))*.89;
                }
                else if(kind==4)
                {
                    float haze=bell(y*1.85)*(.66+.34*sin(x*12-_Age*10+i.detail.y*18));
                    color=tint*haze*.68;
                    opacity=haze*.26;
                }
                else
                {
                    float ripple=sin(19*x+i.detail.z*2+i.detail.y*31);
                    float center=abs(y+.105*ripple);
                    float thread=bell((w-.61-.08*ripple)*13);
                    float trace=bell((w-.86+.055*ripple)*22);
                    float sheen=.79+.21*cos(24*x+y*5-i.detail.z*2);
                    float silk=bell(center*2.14);
                    float glint=bell(center*5);
                    float edge=1-smoothstep(.65,1,w);
                    float3 border=lerp(float3(.39,.183,.009),float3(.08,.38,.78),sky);
                    color=border*edge+tint*(silk*.68+thread*.74+trace*.38)+lerp(pearl,float3(.8,1.2,1.45),sky)*(glint*sheen+thread*.22);
                    opacity=edge*.89;
                    if(kind==3){color*=.86;opacity*=.69;}
                }
                return half4(color*a,opacity*a);
            }
            ENDHLSL
        }
    }
}
