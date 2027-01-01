Shader "Aetheia/Ward"
{
    Properties
    {
        _Rime ("Flow", 2D) = "white" {}
        _Aegis ("Etching", 2D) = "black" {}
        [Enum(Mist,0,Motes,1,Shield,2)] _Layer ("Layer", Float) = 0
        [PerRendererData] _Age ("Seconds", Float) = 0
        [PerRendererData] _Phase ("Progress", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Rime); SAMPLER(sampler_Rime);
            TEXTURE2D(_Aegis); SAMPLER(sampler_Aegis);
            CBUFFER_START(UnityPerMaterial)
                float _Layer, _Phase, _Age;
            CBUFFER_END
            struct Varyings
            {
                float4 clipPos : SV_POSITION;
                float3 uv : TEXCOORD0;
                float fade : TEXCOORD1;
            };
            Varyings Vert(float3 p : POSITION, float3 uv : TEXCOORD0)
            {
                Varyings o;
                o.uv = uv;
                o.fade = 1;
                if (_Layer == 1)
                {
                    float h = frac(uv.z + _Age * (.29 + .21 * p.z));
                    float a = p.x + h * 2.1;
                    float3 center = float3(sin(a)*p.y, .06 + h*1.87, cos(a)*p.y);
                    float3 view = TransformWorldToView(TransformObjectToWorld(center));
                    view.xy += (uv.xy-.5)*(.045 + .056*p.z);
                    o.clipPos = mul(UNITY_MATRIX_P, float4(view,1));
                    o.fade = sin(h*PI)*(.55+.45*sin(h*14+p.x));
                }
                else
                {
                    if (_Layer == 2)
                        p.y += .09 * _Phase;
                    else
                        o.fade = smoothstep(.13,.93,abs(dot(normalize(p.xz),normalize(TransformWorldToObject(GetCameraPositionWS()).xz-p.xz))));
                    o.clipPos = TransformObjectToHClip(p);
                }
                return o;
            }
            float3 flow(float2 uv) { return SAMPLE_TEXTURE2D(_Rime,sampler_Rime,uv).rgb; }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.uv.xy;
                float t = _Age;
                float lift = i.fade * smoothstep(0,.23,_Phase) * (.42+.58*_Phase);
                if (_Layer == 0)
                {
                    float2 q = float2(uv.x+uv.y*.24+i.uv.z-t*.072,uv.y*.84-t*.18);
                    float3 n = flow(q);
                    float w = flow(q*2 + n.gb*.21 + float2(t*.13,t*.06)).r;
                    float streak = 1-abs(2*n.r-1);
                    float mist = smoothstep(.35,.84,n.r*.55+w*.45) + .27*pow(saturate(streak),9)*w;
                    float y = uv.y + .24*(n.g-.5);
                    float alpha = .31 * lift * mist * smoothstep(0,.32,uv.y)*(1-smoothstep(.41,.99,y));
                    return half4(lerp(float3(.13,.48,.86),float3(.67,.95,1),w)*alpha,alpha*.74);
                }
                if (_Layer == 1)
                {
                    float2 d = abs(uv-.5);
                    float v = exp(-16*length(d)) + .18*exp(-6*length(d)) + .6*exp(-60*d.x-9*d.y);
                    return half4(.64,.91,1,.32)*v*lift*1.68*(1-smoothstep(.23,.5,length(d)));
                }
                // Mask, silver linework and diffused edge light share one curved shell.
                float3 foil = SAMPLE_TEXTURE2D(_Aegis,sampler_Aegis,uv).rgb;
                float2 d = (uv-float2(.5,.55))*float2(1,1.25);
                float3 n = flow(uv*.94-float2(.04,.22)*t);
                float f = flow(uv*1.8+n.gb*.32+float2(.08,-.28)*t).r;
                float pulse = exp(-95*pow(abs(_Phase-.38),2));
                float radial = length(d);
                float rise = smoothstep(0,.35,_Phase*2.25-radial*.76+.26*(n.r-.5));
                float burn = smoothstep(0,.47,(_Phase-.51)*2.35+.47*(f-.5)+.42*uv.y-.43);
                float show = rise*(1-burn)*(1-smoothstep(.84,1,_Phase));
                float gleam = exp(-110*pow(abs(uv.y-.35*uv.x+ .32-_Phase*1.85),2));
                float field = foil.r * (.12+.29*f+.1*n.r+.14*gleam);
                float lace = foil.g*(.51+.42*f+.36*gleam);
                float haze = foil.b*(.32+.51*n.r) + foil.r*(.11*pow(saturate(1-abs(2*f-1)),7)+.34*burn);
                float3 rgb = field*float3(.09,.37,.65) + lace*float3(.75,.94,1)
                    + haze*float3(.12,.57,1) + pulse*(1-smoothstep(.25,.48,radial))*exp(-10*radial)*float3(.27,.43,.68);
                return half4(rgb*(1+.22*pulse),saturate(field+lace*.62))*show;
            }
            ENDHLSL
        }
    }
}

