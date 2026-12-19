// 瀑布水帘：水纹贴图沿下落方向往下流（uv.y 随时间滚动，可平铺），
// 颜色和透明度走顶点色 —— 起点和河面同色、几乎透明（叠在河面上接得上），翻过崖口变白变实，落到地基下沿渐隐进雾
Shader "Monster/CityFall"
{
    Properties
    {
        _BaseMap ("水纹（rgb 亮度，a 疏密）", 2D) = "white" {}
        _Speed ("下流速度", Float) = 0.6
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-9" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial) float4 _BaseMap_ST; float _Speed; CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; half fog : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS; o.uv = TRANSFORM_TEX(v.uv, _BaseMap); o.color = v.color; o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                // 两层不同速度的水纹叠起来，不会一眼看出是同一张图在滚
                half4 a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv + float2(0, -_Time.y * _Speed));
                half4 b = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv * float2(1.7, 0.8) + float2(0.37, -_Time.y * _Speed * 1.45));
                half s = saturate(a.r * 0.6 + b.r * 0.5);
                half3 c = i.color.rgb * lerp(0.78, 1.12, s);
                half al = i.color.a * lerp(0.62, 1, saturate(a.a * 0.6 + b.a * 0.5));
                return half4(MixFog(c, i.fog), al);
            }
            ENDHLSL
        }
    }
}
