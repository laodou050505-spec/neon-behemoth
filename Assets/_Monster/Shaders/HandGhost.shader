// 示范手（12-09 玩中学：提示让你试某一招时，目标旁边浮出一只半透明的青色巨兽之手循环演示动作）。
// 和巨兽之手同一个带骨骼模型，只换这个着色器：全息青、边缘亮中间淡、一条慢慢往上扫的亮线；不写深度。
// 输出预乘 α（Blend One OneMinusSrcAlpha）：MR 透视合成按 α 混合，非预乘的叠加发光在头显里会看不见（见头显自查清单）。
Shader "Monster/HandGhost"
{
    Properties
    {
        _Color ("颜色", Color) = (0.45, 1, 0.95, 1)
        _Alpha ("整体透明度", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+20" }
        // 先只写深度（不出颜色）：后面的全息层只画最外面那层表面，不会把手里面的骨甲、指节层层叠出来变成一团气泡
        Pass
        {
            Name "GhostDepth"
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite On ColorMask 0 Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 pos : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.cs = TransformObjectToHClip(v.pos.xyz); return o; }
            half4 frag(V i) : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "Ghost"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off ZTest LEqual
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color; half _Alpha;
            CBUFFER_END
            struct A { float4 pos : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs : SV_POSITION; float3 wp : TEXCOORD0; float3 wn : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.wp = TransformObjectToWorld(v.pos.xyz); o.wn = TransformObjectToWorldNormal(v.n);
                o.cs = TransformWorldToHClip(o.wp);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                float3 N = normalize(i.wn), Vd = normalize(GetWorldSpaceViewDir(i.wp));
                half fres = 1 - saturate(abs(dot(N, Vd)));
                half scan = smoothstep(0.012, 0.0, abs(frac(i.wp.y * 6 - _Time.y * 0.6) - 0.5) * 0.17);
                half a = saturate(0.1 + 0.8 * fres * fres + scan * 0.25) * _Alpha;
                half3 c = _Color.rgb * (0.55 + 0.9 * fres + scan * 0.6);
                return half4(c * a, a);
            }
            ENDHLSL
        }
    }
}
