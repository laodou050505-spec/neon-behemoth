// VR 进场的探照灯光柱（12-10）：加色的圆锥，沿光柱越远越淡、边缘柔（按视线和表面法线的夹角），整体强度 _K 由脚本控制淡入淡出。
Shader "Monster/VrBeam"
{
    Properties
    {
        [HDR] _Color ("颜色", Color) = (0.55, 0.65, 0.9, 1)
        _K ("强度", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+6" }
        Pass
        {
            Blend One One
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial) half4 _Color; float _K; CBUFFER_END
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 wp : TEXCOORD0; float3 n : TEXCOORD1; float along : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.wp = TransformObjectToWorld(v.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.wp);
                o.n = TransformObjectToWorldNormal(v.normalOS); o.along = v.uv.y;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                // 12-20 探照灯光锥自然柔化：软化边缘指数(2.8) + 纵深真实平方衰减 + 柔和空气散射，告别塑料硬边光锥
                float3 vd = normalize(GetWorldSpaceViewDir(i.wp));
                float ndv = saturate(abs(dot(normalize(i.n), vd)));
                float edge = pow(ndv, 2.8);
                float along = saturate(i.along);
                float falloff = pow(1.0 - along, 1.85);
                float tip = smoothstep(0.0, 0.08, along);
                float endFade = 1.0 - smoothstep(0.68, 1.0, along);
                float k = _K * edge * (0.12 + 0.88 * falloff) * tip * endFade;
                return half4(_Color.rgb * k * 0.62, 1);
            }
            ENDHLSL
        }
    }
}
