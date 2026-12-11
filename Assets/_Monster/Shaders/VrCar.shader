// 12-11 VR 远景路上的真车（VrTraffic 合批画）：和城里的车同一批模型、同一张色板（车身色 / 车窗 / 车灯格），
// 打光照远景楼（VrSkyline）的规矩：三阶色带、夜里压暗、越远越暗；车头灯 / 尾灯是色板里的自发光格，随进场亮灯波（_Lit / _LitR）点亮；
// 越远越融进地平线雾色（和远景楼、地面同一套 _Fog / _FogNear / _FogFar），远处不会比楼亮出一截。
Shader "Monster/VrCar"
{
    Properties
    {
        _BaseMap ("色板", 2D) = "white" {}
        _EmissionMap ("自发光色板", 2D) = "black" {}
        _Emi ("车灯亮度", Float) = 2.4
        _ShadowTint ("暗部", Color) = (0.32, 0.3, 0.45, 1)
        _MidTint ("中间调", Color) = (0.72, 0.7, 0.8, 1)
        _Fog ("雾色", Color) = (0.16, 0.08, 0.2, 1)
        _FogNear ("雾起始距离", Float) = 3
        _FogFar ("雾到顶距离", Float) = 42
        _Lit ("亮灯", Float) = 1
        _LitR ("亮灯波半径", Float) = -1000
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); TEXTURE2D(_EmissionMap);   // sampler_PointClamp：URP 自带的点采样器
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; half4 _ShadowTint, _MidTint, _Fog; float _Emi, _FogNear, _FogFar, _Lit, _LitR;
            CBUFFER_END
            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 wp : TEXCOORD1; float3 n : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o = (V)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.wp = TransformObjectToWorld(i.pos.xyz); o.pos = TransformWorldToHClip(o.wp);
                o.n = TransformObjectToWorldNormal(i.n); o.uv = i.uv; return o;
            }
            half4 frag(V i) : SV_Target
            {
                half3 alb = SAMPLE_TEXTURE2D(_BaseMap, sampler_PointClamp, i.uv).rgb;
                half3 emi = SAMPLE_TEXTURE2D(_EmissionMap, sampler_PointClamp, i.uv).rgb;
                float3 n = normalize(i.n);
                Light main = GetMainLight();
                float lit = (dot(n, main.direction) * 0.5 + 0.5) * 0.9;
                float mid = smoothstep(0.17, 0.23, lit), hi = smoothstep(0.52, 0.58, lit);
                half3 band = lerp(_ShadowTint.rgb, lerp(_MidTint.rgb, half3(1, 1, 1), hi), mid);
                half3 col = alb * (main.color * band + SampleSH(n) * 0.35) * 0.5;
                float d = distance(i.wp.xz, _WorldSpaceCameraPos.xz);
                col *= lerp(1.0, 0.5, smoothstep(4, 30, d));
                col *= lerp(1.0, 0.6, saturate(n.y));                     // 车顶不当最亮的面（月光从上面来）
                float on = _Lit * saturate((d - _LitR) / 1.5 + 0.5);      // 亮灯波扫过才亮车灯
                col += emi * _Emi * on;
                float fg = saturate((d - _FogNear) / (_FogFar - _FogNear)); fg = fg * fg * (3 - 2 * fg);
                col = lerp(col, _Fog.rgb, fg);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
