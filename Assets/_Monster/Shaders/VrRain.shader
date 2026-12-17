// 12-17 VR 下雨：头部周围一个盒子里的细雨丝（只在近处下 —— 远处交给地平线的雾）。
//  网格是 N 条四边形，每条的 uv1 = 随机种子（xyz 在盒子里的初始位置，w = 序号 / N，按 _Amt 控制下几成）；位置全在顶点着色器里算：
//  随时间沿风向下落，再按 _Center（玩家头）为中心在盒子里循环 —— 雨丝相对世界不动（不会跟着转头一起转），走到哪儿都在下。
//  每条雨丝朝相机展开成细长条（像素太细时加宽、同比例变淡，不闪）；离眼太近 / 盒子边缘 / 地面以下淡出。加法混合。
Shader "Monster/VrRain"
{
    Properties
    {
        _Color ("雨丝颜色", Color) = (0.55, 0.6, 0.75, 1)
        _Box ("盒子大小（米）", Vector) = (3.2, 2.4, 3.2, 0)
        _Center ("盒子中心（玩家头，世界）", Vector) = (0, 0, 0, 0)
        _Fall ("下落速度（米/秒）", Float) = 3.2
        _Wind ("风（水平分量，相对下落）", Vector) = (0.25, 0, 0.1, 0)
        _Len ("雨丝长度", Float) = 0.12
        _Wid ("雨丝宽度", Float) = 0.0012
        _Amt ("密度（0～1）", Range(0, 1)) = 1
        _Ground ("地面高度（世界 y）", Float) = 0
        _Alpha ("亮度", Float) = 0.5
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+20" }
        Pass
        {
            Blend One One
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial) half4 _Color; float4 _Box, _Center, _Wind; float _Fall, _Len, _Wid, _Amt, _Ground, _Alpha; CBUFFER_END
            float _Flash;
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 seed : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half a : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float4 s = v.seed; o.uv = v.uv;
                float3 vel = float3(_Wind.x, -1, _Wind.z) * _Fall * (0.85 + 0.3 * frac(s.x * 17.3));
                float3 base = s.xyz * _Box.xyz + vel * _Time.y;
                float3 rel = (frac((base - _Center.xyz) / _Box.xyz + 0.5) - 0.5) * _Box.xyz;
                float3 p = _Center.xyz + rel;
                float3 axis = normalize(vel);
                float3 wp = p - axis * _Len * v.uv.y;                   // uv.y：0 = 雨丝下端（领头），1 = 尾巴
                float dist = length(wp - _WorldSpaceCameraPos);
                float3 side = normalize(cross(axis, _WorldSpaceCameraPos - wp) + 1e-5);
                float grow = max(1.0, dist * 0.9);                       // 远处的雨丝不到一个像素：加宽、同比例变淡
                wp += side * v.uv.x * _Wid * grow;
                float3 e = abs(rel) / _Box.xyz;
                float a = smoothstep(0.3, 0.7, dist) * (1 - smoothstep(0.36, 0.5, max(e.x, e.z))) * (1 - smoothstep(0.38, 0.5, e.y));
                a *= smoothstep(_Ground, _Ground + 0.015, p.y) * step(s.w, _Amt) * lerp(0.45, 1.0, frac(s.z * 13.1)) / grow;
                o.a = a; o.positionCS = TransformWorldToHClip(s.w <= _Amt ? wp : _Center.xyz - float3(0, 1e4, 0));   // 不下的那几成：整条（四个顶点一起）收到一个点上
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half across = 1 - abs(i.uv.x), along = 1 - i.uv.y;
                half k = i.a * across * (0.25 + 0.75 * along) * _Alpha * (1 + _Flash * 1.5);   // 闪电时雨丝被照亮
                return half4(_Color.rgb * k, 0);
            }
            ENDHLSL
        }
    }
}
