// 12-18 总部巨型 LED 大屏与受击故障着色器：
//   纯 GPU 算效（零额外 Pass / 零 RT），稳保 Pico Space Pro 90 帧：
//   · 常态：高清设计画面 + 细微 LED 像素扫描线 + 警戒呼吸；
//   · _Glitch (0..1)：水平扫描带撕裂 + RGB 偏色花屏 + 噪点雪花条；
//   · _Damage (0..1)：以受击点 _HitUV 为中心扩散局部黑屏坏块 + 蜘蛛网裂纹 + 坏区闪烁电弧；
//   · _Off (0..1)：彻底熄灭发黑，仅保留暗玻璃反光；兼容结局熄灯波 _Blackout。
Shader "Monster/ScreenGlitch"
{
    Properties
    {
        _MainTex ("主画面", 2D) = "black" {}
        _Color ("色调", Color) = (1,1,1,1)
        _Glitch ("花屏强度", Range(0, 1)) = 0
        _Damage ("损坏程度", Range(0, 1)) = 0
        _Off ("熄灭", Range(0, 1)) = 0
        _Alarm ("警戒脉冲", Range(0, 1)) = 0
        _HitUV ("受击中心UV", Vector) = (0.5, 0.5, 0, 0)
        _Blackout ("熄灯波", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+5" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                float _Glitch;
                float _Damage;
                float _Off;
                float _Alarm;
                float4 _HitUV;
                float4 _Blackout;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 posWS : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };

            float Hash21(float2 p)
            {
                p = frac(p * float2(234.34, 435.345));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            V vert(A v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float2 uv = i.uv;
                float t = _Time.y;

                // 兼容结局熄灯波
                float bo = _Blackout.w > 0.001 ? smoothstep(_Blackout.w - 0.15, _Blackout.w, distance(i.posWS.xz, _Blackout.xz)) : 1.0;
                float off = saturate(_Off + (1.0 - bo));

                // 持续受损时会偶发抖动闪烁脉冲
                float dmgPulse = _Damage > 0.05 ? step(0.84 - _Damage * 0.25, Hash21(float2(floor(t * 14.0), 7.1))) * _Damage : 0.0;
                float g = saturate(_Glitch + dmgPulse * 0.65);

                // 1) 水平扫描带撕裂偏移
                float bandY = floor(uv.y * 22.0);
                float bandRnd = Hash21(float2(bandY, floor(t * 24.0)));
                float tearMask = step(1.0 - g * 0.55, bandRnd);
                float xShift = (bandRnd - 0.5) * 0.18 * g * tearMask;
                float2 uvG = float2(frac(uv.x + xShift), uv.y);

                // 2) RGB 通道错位偏色采样
                float rgbSplit = (0.004 + 0.022 * g + 0.008 * _Damage) * (0.4 + 0.6 * tearMask);
                half r = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uvG + float2(rgbSplit, 0)).r;
                half gC = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uvG).g;
                half b = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uvG - float2(rgbSplit, 0)).b;
                half3 col = half3(r, gC, b) * _Color.rgb;

                // 3) 彩色信号雪花条（花屏瞬间）
                if (g > 0.05)
                {
                    float snowBand = step(0.88 - g * 0.25, Hash21(float2(floor(uv.y * 45.0), floor(t * 30.0))));
                    float grain = Hash21(floor(uv * float2(120.0, 90.0)) + floor(t * 24.0));
                    half3 glitchCol = lerp(half3(0.15, 0.95, 1.0), half3(1.0, 0.22, 0.72), grain);
                    col = lerp(col, glitchCol * (0.6 + 0.6 * grain), snowBand * g * 0.72);
                }

                // 4) 局部黑屏坏块 + 蜘蛛网裂纹（以受击中心 _HitUV 向四周扩散）
                float2 hitUV = _HitUV.xy;
                float2 dv = uv - hitUV;
                float dist = length(dv);
                if (_Damage > 0.01)
                {
                    // LED 模块化坏块（按 14×18 像素块整块黑掉或偏色闪烁）
                    float2 cell = floor(uv * float2(14.0, 18.0));
                    float2 cellCenter = (cell + 0.5) / float2(14.0, 18.0);
                    float cDist = length(cellCenter - hitUV);
                    float cRnd = Hash21(cell + 13.7);
                    float deadThresh = _Damage * 0.92 - cDist * 1.15;
                    float isDead = step(cRnd, deadThresh);
                    float isFlicker = step(cRnd, deadThresh + 0.14) * (1.0 - isDead);
                    float flick = step(0.45, Hash21(cell + floor(t * 18.0)));
                    // 坏块边缘偶然亮起青/粉漏电像素行
                    half3 deadCol = half3(0.018, 0.02, 0.028);
                    float leak = step(0.88, Hash21(cell + floor(t * 9.0))) * isDead * (1.0 - off);
                    deadCol += lerp(half3(0.15, 0.85, 1.0), half3(1.0, 0.25, 0.65), cRnd) * leak * 0.45;
                    col = lerp(col, deadCol, saturate(isDead + isFlicker * flick * 0.85));

                    // 锐利钢化玻璃蜘蛛网细裂纹（按弧长控 1-2px 细锐折线，告别粗白晕）
                    float ang = atan2(dv.y, dv.x);
                    float zig = sin(dist * 58.0) * 0.035 + cos(dist * 97.0) * 0.018;
                    float a1 = abs(sin((ang + zig + 0.35) * 4.0)) * dist;
                    float a2 = abs(cos((ang - zig * 0.8 + 0.9) * 3.0)) * dist;
                    float ray = (1.0 - smoothstep(0.0018, 0.0045, a1)) + (1.0 - smoothstep(0.0015, 0.0038, a2)) * 0.8;
                    float ring = (1.0 - smoothstep(0.0015, 0.0038, abs(dist - 0.11 * _Damage))) * 0.75
                               + (1.0 - smoothstep(0.0012, 0.0032, abs(dist - 0.22 * _Damage))) * 0.55;
                    float crackMask = smoothstep(0.008, 0.025, dist) * (1.0 - smoothstep(_Damage * 0.42, _Damage * 0.68 + 0.06, dist));
                    float crack = saturate((ray + ring) * crackMask);
                    col = lerp(col, half3(0.015, 0.015, 0.02), crack * 0.92);
                    col += half3(0.75, 0.92, 1.0) * crack * (1.0 - off * 0.65) * 0.42;
                }

                // 5) 常态 LED 微细扫描线 + 警戒呼吸提亮
                float scan = 0.94 + 0.06 * sin(uv.y * 420.0);
                float pulse = _Alarm > 0.5 ? (0.94 + 0.14 * sin(t * 4.5)) : 1.0;
                col *= scan * pulse;

                // 6) 熄灭态（深暗玻璃面板 + 微斜反光 + 隐约玻璃碎裂痕）
                half3 offCol = half3(0.022, 0.025, 0.038) + half3(0.04, 0.05, 0.07) * smoothstep(0.6, 1.0, uv.x * 0.6 + uv.y * 0.7);
                if (_Damage > 0.05)
                {
                    float angO = atan2(dv.y, dv.x);
                    float ao = abs(sin((angO + sin(dist * 58.0) * 0.035 + 0.35) * 4.0)) * dist;
                    float crO = (1.0 - smoothstep(0.0015, 0.0035, ao)) * (1.0 - smoothstep(0.35, 0.58, dist));
                    offCol += half3(0.18, 0.22, 0.28) * crO;
                }
                col = lerp(col, offCol, off);

                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
