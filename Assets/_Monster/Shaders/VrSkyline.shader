// 12-10 VR「全境沉浸」远景楼群 + 大地面：一张合并网格，顶点色 = 楼体色，uv.xy = 窗格坐标（列, 层），uv.z = 随机种子，uv.w = 1 立面 / 0 屋顶地面。
// 窗灯按格子哈希点亮（暖黄为主、少量冷白），_Lit 控制整体亮灯程度（进场“亮灯波”用：_LitR = 当前亮到的半径，外圈先亮）；
// 越远越融进地平线的雾色（_Fog），地平线不出现硬边
Shader "Monster/VrSkyline"
{
    Properties
    {
        _Fog ("雾色", Color) = (0.16, 0.08, 0.2, 1)
        _FogNear ("雾起始距离", Float) = 5
        _FogFar ("雾到顶距离", Float) = 75
        _Lit ("亮灯程度", Range(0, 1)) = 1
        _LitR ("亮灯波半径（米，玩家为圆心）", Float) = 1000
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Fog; float _FogNear, _FogFar, _Lit, _LitR;
            CBUFFER_END
            struct A { float4 pos : POSITION; half4 col : COLOR; float4 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; half4 col : COLOR; float4 uv : TEXCOORD0; float3 wp : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.wp = TransformObjectToWorld(i.pos.xyz); o.pos = TransformWorldToHClip(o.wp); o.col = i.col; o.uv = i.uv; return o;
            }
            float Hash(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }
            half4 frag(V i) : SV_Target
            {
                half3 c = i.col.rgb;
                float d = distance(i.wp.xz, _WorldSpaceCameraPos.xz);
                if (i.uv.w > 0.5)
                {
                    float2 g = floor(i.uv.xy), fr = frac(i.uv.xy);
                    float win = step(0.2, fr.x) * step(fr.x, 0.8) * step(0.25, fr.y) * step(fr.y, 0.75);
                    float h = Hash(g + i.uv.z);
                    // 亮灯波：离玩家越远越早亮（_LitR 从远往近收），每扇窗在波前后 1.5m 内随机先后亮起
                    float wave = saturate((d - _LitR) / 1.5 + Hash(g * 1.31 + i.uv.z) * 0.8);
                    float on = step(0.5, h) * _Lit * wave;
                    half3 warm = lerp(half3(1, 0.76, 0.42), half3(0.72, 0.88, 1), step(0.86, Hash(g * 1.7 + i.uv.z)));
                    c = lerp(c, warm * 1.5, win * on);
                    c = lerp(c, c * 0.55, win * (1 - on));
                }
                float fg = saturate((d - _FogNear) / (_FogFar - _FogNear)); fg = fg * fg * (3 - 2 * fg);
                c = lerp(c, _Fog.rgb, fg * 0.94);
                return half4(c, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 pos : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i) { V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.pos = TransformObjectToHClip(i.pos.xyz); return o; }
            half frag(V i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
