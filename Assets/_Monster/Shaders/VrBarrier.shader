// 12-14 VR 攻击区边缘的隐形屏障（几何见 Game/VrBarrier.cs）。平时完全看不见，只在被碰到的地方亮：
//   · 一次性的碰撞（扔出去的东西 / 碎块撞上）：命中点一闪 + 一圈往外扩的波纹 + 波纹扫过的范围里显出六边形网格，1 秒多淡掉
//   · 持续的碰撞（大招光束顶在屏障上）：命中点常亮，一圈圈涟漪不停往外推，周围一片网格跟着呼吸
// 最多同时 8 处（_HitP：xyz 位置 + w 已过时间；_HitK：x 强度、y 种类 0 一次 / 1 持续、z 寿命）。叠加混合（VR 不透视，没有 α 合成的问题），双面
Shader "Monster/VrBarrier"
{
    Properties { _ColA ("Main", Color) = (0.35,0.92,1,1) _ColB ("Crest", Color) = (1,0.45,0.85,1) _Cell ("Hex cell (m)", Float) = 0.07 }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+20" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial) half4 _ColA, _ColB; float _Cell; CBUFFER_END
            float4 _HitP[8]; float4 _HitK[8]; int _HitN;
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 w : TEXCOORD0; float2 uv : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.w = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.w); o.uv = v.uv;
                return o;
            }
            // 六边形网格：到最近格子边的距离（0 = 在边上）
            float HexEdge(float2 p)
            {
                const float2 r = float2(1, 1.7320508); float2 h = r * 0.5;
                float2 a = fmod(p, r) - h, b = fmod(p - h, r) - h;
                float2 g = dot(a, a) < dot(b, b) ? a : b; g = abs(g);
                return 0.5 - max(dot(g, normalize(r)), g.x);
            }
            half4 frag(V i) : SV_Target
            {
                float hexI = 0, ringI = 0, flashI = 0;
                [loop] for (int k = 0; k < _HitN; k++)
                {
                    float3 hp = _HitP[k].xyz; float age = _HitP[k].w; float str = _HitK[k].x, kind = _HitK[k].y, life = max(_HitK[k].z, 0.01);
                    float d = distance(i.w, hp);
                    if (kind < 0.5)
                    {
                        float u = saturate(age / life), fade = (1 - u) * (1 - u);
                        float r = 0.03 + age * (0.45 + 0.35 * str);
                        float x = (d - r) / (0.018 + 0.02 * u);
                        ringI += exp(-x * x) * fade * str;
                        hexI += saturate(1 - d / (r + 0.03)) * fade * str * 0.8;
                        flashI += exp(-d * d / 0.0036) * saturate(1 - age * 5) * str * 1.5;
                    }
                    else
                    {
                        float fade = saturate(1 - max(0, age - life) * 2.5);   // 光束移开以后 0.4 秒淡掉（C# 把 age 停在 life 之后继续走）
                        float area = saturate(1 - d / 0.34);
                        float wave = pow(saturate(sin(d * 48 - _HitP[k].w * 13)), 5) * area;
                        ringI += wave * 0.9 * fade * str;
                        hexI += area * area * (0.75 + 0.25 * sin(_HitP[k].w * 9)) * fade * str;
                        flashI += exp(-d * d / 0.0025) * 1.6 * fade * str;
                    }
                }
                if (hexI + ringI + flashI < 0.002) discard;
                float e = HexEdge(i.uv / _Cell + 200);
                float edgeL = 1 - smoothstep(0.015, 0.06, e);
                half3 c = _ColA.rgb * (edgeL * hexI * 0.9 + hexI * 0.06) + lerp(_ColA.rgb, _ColB.rgb, 0.45) * ringI * 0.9 + half3(1, 1, 1) * flashI;
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
