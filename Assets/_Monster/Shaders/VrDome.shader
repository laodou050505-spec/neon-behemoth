// 12-16 VR 5-1「霓虹穹顶」：罩住整座城的六边形能量穹顶（几乎透明，只有细细的发光棱线 —— 概念图 22/5-1）。
//   网格是一条条细带子（每条 = 六边形的一条棱，按棱的走向展开成有宽度的面），uv.x = 横穿棱的位置（0～1，中间最亮），
//   uv2.x = 这条棱的仰角高度（0 = 地平线，1 = 天顶），uv2.y = 属于哪一片（0～3，四座塔各管一片）。
//   _Grow：开场从地平线往上“长”（0～1.05）；长到的前沿最亮（一道扫上去的光）；_Seam：顶上最后合拢那一圈闪火花
//   _Slice：四片各自的亮度（塔倒了那一片熄灭）；离地平线越近越淡（被雾吃掉），顶上略淡（不压星空）
Shader "Monster/VrDome"
{
    Properties
    {
        [HDR] _Color ("棱线", Color) = (0.55, 0.3, 1.0, 1)
        [HDR] _Edge ("前沿", Color) = (0.6, 1.0, 1.0, 1)
        _Grow ("长到哪（0～1.05）", Float) = 1.05
        _Slice ("四片亮度", Vector) = (1, 1, 1, 1)
        _K ("整体强度", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" }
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
            CBUFFER_START(UnityPerMaterial) half4 _Color, _Edge; float4 _Slice; float _Grow, _K; CBUFFER_END
            float4 _Blackout;
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float2 hs : TEXCOORD1; float3 wp : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.wp = TransformObjectToWorld(v.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.wp);
                o.uv = v.uv; o.hs = v.uv2; return o;
            }
            half4 frag(V i) : SV_Target
            {
                float h = i.hs.x; int s = (int)round(i.hs.y);
                float slice = s == 0 ? _Slice.x : s == 1 ? _Slice.y : s == 2 ? _Slice.z : _Slice.w;
                float across = 1 - abs(i.uv.x * 2 - 1);
                // 12-16 第一版是一条实心洋红粗线，太重：改成“细亮芯 + 很淡的一层晕”，像概念图里的发光丝线
                float core = pow(abs(across), 6), glow = pow(abs(across), 1.6) * 0.5;
                float ln = core + glow;
                float grown = smoothstep(_Grow, _Grow - 0.03, h);               // 前沿以下才有
                float front = exp(-pow((h - _Grow) / 0.035, 2)) * step(h, _Grow + 0.02);   // 前沿一道亮光
                float fadeH = smoothstep(0.02, 0.34, h) * lerp(1.0, 0.6, smoothstep(0.55, 1.0, h));   // 底部慢慢融进地平线的雾
                float flick = 0.85 + 0.15 * sin(_Time.y * 2.3 + h * 40 + s * 1.7);
                // 颜色：下半段偏青、往上过渡到紫（亮芯本身偏白一点）
                half3 col = lerp(half3(0.35, 0.75, 1.0), _Color.rgb, smoothstep(0.1, 0.7, h));
                col = lerp(col, half3(0.9, 0.85, 1.0), core * 0.15);
                half3 c = col * ln * grown * fadeH * flick * slice + _Edge.rgb * ln * front * fadeH * 1.6;
                float bk = smoothstep(_Blackout.w - 0.06, _Blackout.w, distance(i.wp, _Blackout.xyz));
                return half4(c * 2.2 * _K * bk, 0);
            }
            ENDHLSL
        }
    }
}
