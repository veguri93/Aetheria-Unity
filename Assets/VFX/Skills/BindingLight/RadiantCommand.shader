Shader "Aetheia/Radiant Command"
{
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent+15" "RenderType"="Transparent" "DisableBatching"="True"}
        Pass
        {
            Blend One OneMinusSrcAlpha
            Cull Off ZWrite Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 _Center,_Origin,_Signal;
            struct Out
            {
                float4 pos:SV_POSITION;
                float4 uv:TEXCOORD0;
                float4 tint:TEXCOORD1;
                float2 layer:TEXCOORD2;
            };
            float2 ring(float a){return float2(cos(a),sin(a));}
            float bell(float t){return exp(-t*t);}
            float3 orbit(float angle,float index,float t)
            {
                float2 c=ring(angle);
                float2 tilt=ring(index*1.38+.6*sin(t*2.2+index)+.42);
                float3 v=float3(c.x,c.y*tilt.x,c.y*tilt.y);
                float2 axis=ring(t*.96+index*2.4);
                v.xz=float2(dot(v.xz,axis),dot(v.xz,float2(-axis.y,axis.x)));
                return v;
            }
            Out vert(float3 p:POSITION,float4 data:TEXCOORD0)
            {
                Out o=(Out)0;
                float kind=data.x,index=data.y,seed=data.z,u=p.x,w=p.y;
                float role=_Signal.x,t=_Signal.y,h=_Signal.z,f=_Signal.w;
                bool cast=role==0,wave=role==1,mark=role==3;
                float3 right=UNITY_MATRIX_V[0].xyz, up=UNITY_MATRIX_V[1].xyz;
                float3 center=_Center.xyz,world=center;
                float flash=wave?bell(h*4):mark?bell(t*6):0;
                float pulse=.5+.5*sin(t*6.1);
                float size=_Center.w*(1+.06*pulse+.52*flash);
                float collapse=1-smoothstep(0,.83,f);
                size*=collapse*(cast?.32+.68*smoothstep(0,.9,h):wave?1-smoothstep(.03,.58,h):1);
                float alpha=1,hot=1,red=0,depthFade=1;
                float2 uv=float2(u,w);
                if(kind==0)
                {
                    world+=(right*u+up*w)*size*3;
                    hot=.96+.065*pulse+.13*flash+.21*bell((f-.36)*7);
                    red=mark;
                }
                else if(kind==1)
                {
                    // Offset open filaments in depth. The far side melts into the core.
                    float angle=t*(1.92+index*.28)+index*2.06+u*(3.18+.62*seed);
                    float taper=pow(saturate(sin(PI*u)),.72);
                    float3 a=orbit(angle,index,t),b=orbit(angle+.03,index,t);
                    float3 view=normalize(GetWorldSpaceViewDir(center));
                    // Account for the spiral's rise when projecting each strip. Soften
                    // foreshortened turns rather than flipping the strip normal.
                    float3 across;
                    float distanceFromCore=.74+.78*u+.13*sin(7*u+t*2+index);
                    float3 offset=a*distanceFromCore;
                    offset.y+=.81*(u-.42)+.13*sin(t*2+u*5+index);
                    float3 tangent=(b-a)*distanceFromCore*((3.18+.62*seed)/.03)
                        +a*(.78+.91*cos(7*u+t*2+index))+float3(0,.81+.65*cos(t*2+u*5+index),0);
                    float3 edge=cross(tangent,view);
                    across=edge*rsqrt(dot(edge,edge)+.65);
                    if(mark)
                    {
                        // Asymmetric, inward sweeping traces, with a pale central wisp.
                        float side=index<1?-1:1;
                        float bend=sin(u*PI)*(.75+.16*sin(4*t+index));
                        float x=side*(.13+bend+.43*(1-u))+.22*sin(t*2+u*5);
                        float y=(u-.44)*2.65+.17*sin(t*2+index*4);
                        offset=right*x+up*y+view*(.32*sin(angle));
                        across=normalize(right*side+up*(u-.5)*1.9);
                        red=1;
                        if(index>1)
                        {
                            offset=right*sin(angle)*.78+up*(u-.52)*2.38+view*cos(angle)*.57;
                            across=right;red=0;
                        }
                    }
                    float twist=.78+.2*sin(u*9+t*3+seed*14);
                    world+=size*(offset+across*w*taper*twist*(mark?.44:.42));
                    depthFade=.57+.43*smoothstep(-.72,.5,dot(offset,view));
                    alpha=sqrt(taper);
                    hot=.89+.2*bell((u-frac(t*.84+seed))*7);
                }
                else if(kind==2 || kind==6)
                {
                    float phase=frac(t*.86+seed);
                    float2 d=ring(seed*72+t*.44);
                    float3 axis=right*d.x+up*d.y;
                    float3 side=right*d.y-up*d.x;
                    float r=(.8+phase*.84)*size+f*(1.5+seed)*_Center.w;
                    float lengthwise=kind==6?.19*bell((phase-.51)*7):.075+f*.18;
                    float fade=sin(PI*phase)*(1-f*f);
                    world+=up*size*(phase-.37)+axis*(r+_Center.w*lengthwise*u*fade*(1+f*1.6))+side*w*_Center.w*(kind==6?.023:.047)*fade;
                    alpha=wave?1-smoothstep(.1,.6,h):1;
                    red=mark?seed*.45:0;
                    hot=.99;
                }
                else if(kind==3)
                {
                    float y=lerp(.04+h*.41,1,u);
                    float a=index*1.2566+u*(2.5+seed)+h*3.75+.16*sin(7*u+seed*20+h*4);
                    float r=(1-y*y)*(.71+.44*sin(PI*y))*(.85+.2*sin(index+h*3));
                    world=lerp(_Origin.xyz,center,y);
                    world.xz+=ring(a)*r;
                    world+=normalize(float3(cos(a+.85),.45,sin(a+.85)))*w*(.16+.063*h)*sin(PI*u);
                    alpha=(.64+.36*h)*smoothstep(0,.18,u);
                    hot=.9+.24*bell((u-frac(2*h+seed))*6);
                }
                else
                {
                    float advance=1-pow(saturate(1-h),1.65);
                    float a=(kind==4?u:seed)*TWO_PI;
                    float radius=_Origin.w*advance;
                    float3 d=float3(cos(a),0,sin(a));
                    world=_Origin.xyz;
                    // A sharp crest pulls a wider, rippling veil behind it.
                    float ripple=sin(a*7-h*12)+.48*sin(a*13+h*18);
                    float y=.42+.045*ripple+.065*sin(a*4+index*1.7+h*10);
                    if(kind==4)
                    {
                        float breadth=index==0?.51:.24;
                        float lag=index*(.21+.12*sin(a*6+index+h*13));
                        radius-=min(radius,1)*(breadth*(1-w)+lag);
                        world.y+=y+w*breadth*.47+index*.062+.075*sin(a*8+h*9+w*1.8);
                        uv.x=u*TWO_PI;
                        hot=index==0?1:.92;
                    }
                    else
                    {
                        float scatter=frac(seed*47.81);
                        radius-=scatter*1.17;
                        world.y+=.17+.64*frac(seed*28.9)*sin(h*PI);
                        world+=(normalize(d+up*.38)*u*.074+right*w*.028)*sin(PI*h);
                    }
                    world+=max(0,radius)*d;
                    alpha=(_Origin.w>0)?smoothstep(0,.08,h)*(1-smoothstep(.66,1,h)):0;
                }
                o.pos=TransformWorldToHClip(world);
                o.uv=float4(uv,kind,seed);
                o.layer=float2(index,depthFade);
                o.tint=float4(alpha,hot,red,flash);
                return o;
            }
            half4 frag(Out i):SV_Target
            {
                float2 uv=i.uv.xy;
                // The geometry kind is constant per strip. Round away interpolation noise.
                float k=round(i.uv.z);
                float alpha=i.tint.x,hot=i.tint.y,red=i.tint.z;
                // Linear-space pearl, pale champagne and small amber glints.
                float3 pearl=float3(1.08,1.055,1.01);
                float3 gold=float3(1,.744,.403);
                float3 amber=float3(.86,.451,.16);
                float3 color=pearl;
                float t=_Signal.y,seed=i.uv.w;
                if(k==0)
                {
                    // An elongated luminous knot. Two counter-flowing layers break its silhouette.
                    float2 p=uv*3.38;
                    p.x+=.09*sin(p.y*3-t*3)+.044*sin(p.y*6+t*4);
                    float2 q=p*float2(1.27,.86);
                    float r=length(q);
                    float flow=sin(q.y*8+q.x*4-t*4)+.42*sin(15*q.x-6*q.y+t*3);
                    float shell=r+.088*flow;
                    float heart=exp(-6.5*r*r);
                    float mist=exp(-2.4*shell*shell);
                    float veil=exp(-.72*dot(p,p));
                    float lace=bell((shell-.69)*8)*(.5+.5*sin(6*q.y+t*4));
                    float spine=bell((p.x+.19*sin(4*p.y+t*3))*9)*bell(p.y*1.4);
                    alpha*=saturate(heart+.48*mist+.16*veil+.33*lace+.38*spine);
                    color=lerp(gold,pearl,saturate(.11+1.21*mist+.22*lace));
                    color+=pearl*(.055*heart+.14*spine+.025*veil);
                }
                else if(k==4)
                {
                    float a=uv.x,h=_Signal.z;
                    float drift=.16*sin(9*a+11*h)+.095*sin(17*a-15*h);
                    float crest=bell((uv.y-.67-drift*.43)*7);
                    float fold=bell((uv.y-.15-drift)*5);
                    float wake=bell((uv.y+.42-.24*sin(6*a+12*h))*9);
                    float sheen=.5+.5*sin(11*a+4*uv.y-18*h+.83*sin(16*a+9*h));
                    float body=bell((uv.y-.35)*1.65);
                    alpha*=saturate(.86*crest+.36*fold+.24*wake*sheen+body*(.2+.24*sheen));
                    alpha*=(1-smoothstep(.82,1,abs(uv.y)))*(i.layer.x<.5?1:.38+.29*sheen);
                    color=lerp(gold,pearl,saturate(.12+.76*crest+.45*body-.24*wake));
                    color=lerp(color,amber,.32*wake*sheen);
                }
                else if(k==1||k==3)
                {
                    float u=uv.x;
                    float phase=9*u+seed*18-4*t;
                    float w=uv.y+.22*sin(phase)+.07*sin(phase*2.4+t);
                    float thread=bell(w*6);
                    float secondary=bell((w-.34-.14*sin(phase*1.6))*10);
                    float glint=.5+.5*sin(phase+.73*sin(phase*2));
                    float fog=bell(w*1.85);
                    alpha*=i.layer.y*(1-smoothstep(.71,1,abs(uv.y)))*
                        saturate(.65*thread+.57*secondary*glint+(.31+.22*glint)*fog);
                    color=lerp(gold,pearl,saturate(.19+.74*thread+.24*fog));
                    color=lerp(color,amber,secondary*.56);
                    color=lerp(color,gold,.33*smoothstep(.15,.55,abs(w)));
                    if(red>.5)
                    {
                        float accent=bell((w+.085)*3.8);
                        alpha=saturate(alpha*1.84);
                        color=lerp(float3(.32,.011,.025),float3(.72,.042,.049),glint);
                        color=lerp(color,gold,.58*secondary);
                        color+=accent*float3(.14,.012,.011);
                    }
                }
                else
                {
                    alpha*=bell(uv.x*1.75)*bell(uv.y*2)*.87;
                    color=lerp(pearl,gold,seed*.68);
                }
                return half4(color*alpha*hot,alpha);
            }
            ENDHLSL
        }
    }
}