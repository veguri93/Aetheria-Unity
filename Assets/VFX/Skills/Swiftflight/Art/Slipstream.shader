Shader "Aetheia/Slipstream"
{
    Properties
    {
        [Enum(Channel,0,Flight,1,Launch,2,Contact,3)] _Mode("Stage",Float)=1
        [PerRendererData] _Age("Seconds",Float)=0
        [PerRendererData] _Phase("Progress",Float)=0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite Off Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Mode, _Age, _Phase;
            CBUFFER_END
            struct Out { float4 pos:SV_POSITION; float4 band:TEXCOORD0; float3 data:TEXCOORD1; };
            // Each UV strip is a helix, a moving wavefront or an individual splinter.
            Out vert(float4 u:TEXCOORD0)
            {
                Out o;
                float t=_Age, h=_Phase, x=u.x, edge=u.y, seed=u.z, kind=u.w;
                float a=seed*6.283185, r=0, z=0, opacity=1;
                float envelope=saturate(sin(x*PI));
                float tint=frac(seed*4.37);
                if (_Mode<1.5)
                {
                    bool channel=_Mode<.5;
                    float scale=channel ? .75+.25*h : 1;
                    if(kind==0)
                    {
                        float lengthZ=channel ? .82 : 1.43;
                        z=.012-x*lengthZ;
                        a+=x*(channel ? 10:12.7)+t*(channel ? 7:16)+.48*sin(7*x+t*5+seed*3)+.12*sin(x*22-t*8+seed*6);
                        float swell=channel ? .19-.08*h : .116;
                        r=.012+swell*pow(envelope,.76)*(.87+.16*sin(10*x+seed*8+t*4));
                        r+=edge*.029*envelope;
                        a+=edge*.14;
                        opacity=pow(envelope,.55)*(.79+.21*sin(13*x-t*10+seed*8));
                    }
                    else if(kind==1)
                    {
                        float phase=frac(seed+t*(channel ? 1.25:2.95));
                        float k=channel?1-phase:phase;
                        z=-.038-k*(channel?.67:.84)+edge*.019;
                        r=.031+.142*sqrt(k)+.008*sin(a+4*t);
                        a+=x*2*PI;
                        r+=edge*.007+.005*sin(3*a+t*5);
                        opacity=sin(phase*PI)*(.32+.24*sin(2*a+t*7));
                    }
                    else if(kind==2)
                    {
                        // A close, swept pressure cap around the silver point.
                        a+=x*2*PI+t*8;
                        r=.009+seed*.085+edge*.011;
                        z=-.024-.154*seed*seed+edge*.023;
                        opacity=.22+.19*sin(a*2+seed*3);
                    }
                    else
                    {
                        if(kind==5)
                        {
                            float phase=frac(t*(channel ? 1.16 : 2.47)+seed*15.73);
                            float k=channel?1-phase:phase;
                            a+=t*9+x*.46;
                            r=.038+.113*k+edge*.0047*envelope;
                            z=-.064-k*(channel?.71:1.42)-x*(.046+.12*frac(seed*17));
                            opacity=envelope*sin(phase*PI)*.92;
                        }
                        else {
                        z=-.18-x*1.73;
                        a+=t*5+x*6;
                        r=(.012+.032*(1-x))*(1+.7*edge);
                        opacity=channel ? 0 : .62*envelope*(1-x);
                        }
                    }
                    if(!channel)
                    {
                        // Widen the travelling helix without moving the leading point.
                        r*=2.68;
                        if(kind==0)
                        {
                            r+=edge*.048*envelope;
                            a+=edge*.12;
                            z*=2.04;
                        }
                        if(kind==1)
                        {
                            z=z*2.4+edge*.041;
                            r+=.06+edge*.044;
                            opacity=sin(frac(seed+t*2.95)*PI)*(.74+.23*sin(2*a+t*7));
                        }
                        if(kind==2)
                        {
                            z+=edge*.043;
                            r+=.021+edge*.012;
                            opacity=.83+.16*sin(a*2+seed*3);
                        }
                        if(kind==3 || kind==5) z*=1.56;
                        z/=1.5;
                    }
                    r*=scale;
                    if(channel) opacity*=smoothstep(0,.2,h)*(.24+.76*h);
                }
                else
                {
                    bool hit=_Mode>2.5;
                    float ease=1-pow(1-h,3);
                    if(kind==1)
                    {
                        a+=x*2*PI+t*2;
                        r=(.025+ease*(hit?.58:.31))*(1-.34*seed)+edge*.028*(1-h);
                        z=-.13*seed+edge*.023+.02*sin(a*3+t*7);
                        opacity=(1-h)*(.89+.34*sin(a*3+seed*9));
                    }
                    else
                    {
                        float rnd=frac(seed*31.27);
                        float ray=ease*(.38+.62*rnd)*(hit?.71:.42);
                        float along=x*.84+.16;
                        a+=.3*x+.33*ease;
                        r=ray*along + edge*.029*envelope;
                        a+=edge*.107*envelope;
                        z=ray*(.6-frac(seed*13.47)*1.9)*along-(1-x)*.1;
                        opacity=envelope*(1-h)*1.98;
                    }
                    opacity*=smoothstep(0,.075,h);
                }
                float2 radial=float2(cos(a),sin(a));
                o.pos=TransformObjectToHClip(float3(radial*r,z));
                o.band=float4(edge,opacity,tint,kind);
                o.data=float3(mul((float3x3)UNITY_MATRIX_V,TransformObjectToWorldDir(float3(radial,0))).xy,x);
                return o;
            }
            half4 frag(Out i):SV_Target
            {
                float w=abs(i.band.x);
                float core=exp(-29*w*w), soft=1-smoothstep(.02,1,w);
                float filament=exp(-165*pow(abs(w-.58),2));
                if(i.band.w==0) core+=filament*.5;
                if(i.band.w>=4) core=exp(-6*w*w);
                float light=i.band.y*(.63*core+.23*soft);
                float3 dye=lerp(float3(.003,.82,.21),float3(.06,.93,.86),i.band.z);
                float3 glow=dye*light+float3(.66,.96,1)*pow(saturate(core),5)*i.band.y*.33;
                float alpha=light*.46;
                if(_Mode==1)
                {
                    // Opaque emerald shoulders carry the silhouette on sunlit ground.
                    float falloff=1-smoothstep(.67,1,w);
                    float bright=exp(-5*w*w);
                    float amount=saturate(i.band.y*1.14);
                    if(i.band.w==2) amount*=.42;
                    if(i.band.w==1) amount*=.81;
                    if(i.band.w==0) amount*=.78;
                    float3 pigment=lerp(float3(.002,.29,.11),float3(.01,.56,.48),i.band.z);
                    glow=(pigment*soft+float3(.04,.78,.57)*bright+float3(.7,1,.96)*core*.53)*amount;
                    alpha=falloff*amount;
                    if(i.band.w==2)
                        glow+=float3(.78,1,1)*bright*amount;
                }
                // Only refract on cameras that actually supply an opaque texture.
                if(i.band.w==1 && _CameraOpaqueTexture_TexelSize.z>8)
                {
                    float2 uv=GetNormalizedScreenSpaceUV(i.pos);
                    float distortion=saturate(i.band.y*soft*.36);
                    glow+=SampleSceneColor(saturate(uv+i.data.xy*.003*core))*distortion;
                    alpha+=distortion;
                }
                return half4(glow,saturate(alpha));
            }
            ENDHLSL
        }
    }
}
