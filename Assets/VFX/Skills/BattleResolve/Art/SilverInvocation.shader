Shader "Aetheia/Silver Invocation"
{
    Properties
    {
        _Rime ("Flow", 2D) = "white" {}
        _Blade ("Etching", 2D) = "black" {}
        [Enum(Mist,0,Motes,1,Blade,2)] _Layer ("Layer", Float) = 0
        [PerRendererData] _Age ("Seconds", Float) = 0
        [PerRendererData] _Phase ("Progress", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "DisableBatching"="True" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Rime); SAMPLER(sampler_Rime);
            TEXTURE2D(_Blade); SAMPLER(sampler_Blade);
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
                        p.xy *= .94 + .06*smoothstep(0,.32,_Phase);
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
                    float alpha = .28 * lift * mist * smoothstep(0,.32,uv.y)*(1-smoothstep(.41,.99,y));
                    return half4(lerp(float3(.34,.43,.57),float3(.91,.96,1),w)*alpha,alpha*.74);
                }
                if (_Layer == 1)
                {
                    float2 d = abs(uv-.5);
                    float v = exp(-16*length(d)) + .18*exp(-6*length(d)) + .6*exp(-60*d.x-9*d.y);
                    return half4(.86,.94,1,.32)*v*lift*1.68*(1-smoothstep(.23,.5,length(d)));
                }
                // Red is the faceted blade, green the engraved edges, blue their penumbra.
                float3 etch = SAMPLE_TEXTURE2D(_Blade,sampler_Blade,uv).rgb;
                float2 p = (uv-.5)*float2(.25,1);
                float3 n = flow(p*1.3 - float2(.04,.21)*t);
                float f = flow(p*3.2 + n.gb*.35 - float2(.08,.42)*t).r;
                float flash = exp(-95*pow(abs(_Phase-.38),2));
                float rise = smoothstep(0,.29,2.55*_Phase - abs(p.y)*.82 + (n.r-.5)*.22);
                float burn = smoothstep(0,.44,(_Phase-.54)*1.75 + (f-.5)*.48 + p.y*.56 - .14);
                float show = rise*(1-burn)*(1-smoothstep(.84,1,_Phase));
                float glint = exp(-120*pow(abs(uv.y+.23-p.x-_Phase*1.85),2));
                float facet = etch.r*(.12+.35*f+.12*n.r+.13*glint+.09*step(.5,uv.x));
                float trim = etch.g*(.43+.39*f+.31*glint);
                float halo = etch.b*(.21+.41*n.r) + etch.r*(.12*pow(saturate(1-abs(2*f-1)),7)+.22*burn);
                float3 rgb = facet*float3(.28,.39,.55) + trim*float3(.84,.93,1)
                    + halo*float3(.45,.66,.94) + flash*.14*exp(-24*length(p))*(1-smoothstep(.08,.12,abs(p.x)));
                return half4(rgb*(1+.16*flash)*( .84 + .16*smoothstep(0,.115,abs(p.y))), saturate(facet+trim*.74))*show;
            }
            ENDHLSL
        }
    }
}

