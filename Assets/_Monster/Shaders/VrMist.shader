// VR 进场的齐腰低雾（12-10）：几层贴地的水平薄片，噪声贴图缓慢流动；_R 以内是清的（雾从脚边往外退），
// 远处 8～16m 渐隐（再往外交给地平线雾色）。每层透明度都低，雾面穿过楼身时看不出一道硬切线。
Shader "Monster/VrMist"
{
    Properties
    {
        _Color ("近处雾色（月光照着的浅蓝灰紫，比熄了灯的城亮）", Color) = (0.38, 0.39, 0.52, 1)
        _Color2 ("远处雾色（地平线方向）", Color) = (0.32, 0.26, 0.36, 1)
        _Noise ("噪声", 2D) = "gray" {}
        _Center ("圆心（世界）", Vector) = (0, 0, 0, 0)
        _R ("清空半径（米）", Float) = 0
        _Alpha ("整体浓度", Range(0, 1)) = 1
        _Far ("远处淡出到（米）", Float) = 16
        _NScale ("噪声缩放（MR 桌上的小城用大倍数）", Float) = 1
        _Sea ("海雾模式（12-17 场景二）：更连贯、越远越浓", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Noise); SAMPLER(sampler_Noise);
            CBUFFER_START(UnityPerMaterial) half4 _Color, _Color2; float4 _Noise_ST, _Center; float _R, _Alpha, _Sea, _Far, _NScale; CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            // layer：x = 这层的浓度，y = 高度（0 = 贴地，1 = 最高一层）
            struct V { float4 positionCS : SV_POSITION; float3 wp : TEXCOORD0; float2 layer : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.wp = TransformObjectToWorld(v.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.wp); o.layer = v.uv;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                // 各层共用同一份噪声（只是高度门槛不同）：低层铺得开，高层只剩最浓的核心 → 一团团下宽上窄、顶部圆的雾堆，中间有清楚的空隙
                float t = _Time.y; float2 xz = i.wp.xz; float2 nz = xz * _NScale; float h = i.layer.y;
                float n1 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, nz * 0.085 + float2(t * 0.005, t * 0.0035)).r;
                float n2 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, nz * 0.26 - float2(t * 0.009, -t * 0.006)).r;
                float nr = n1 * 0.68 + n2 * 0.32;
                float th = lerp(0.40, 0.60, h);
                float dens = smoothstep(th, th + 0.16, nr);
                dens = lerp(dens, smoothstep(th - 0.3, th + 0.15, nr), _Sea);   // 海雾：门槛放低放软，铺成连贯的一层（只有浓淡起伏，不是一块块）
                float d = distance(xz, _Center.xz);
                float clear = smoothstep(_R, _R + 0.6, d);
                float far = lerp(1 - smoothstep(_Far * 0.5, _Far, d), (0.3 + 0.7 * smoothstep(_R, _R + 6, d)) * (1 - smoothstep(26, 41, d)), _Sea);   // 海雾越远越浓（远处的船慢慢隐进雾里）
                float a = _Alpha * i.layer.x * dens * clear * far;
                half3 col = lerp(_Color.rgb, _Color2.rgb, smoothstep(2, lerp(10, 30, _Sea), d)) * lerp(0.8, 1.15, h + dens * 0.3);   // 雾堆顶上被月光照得亮一点
                return half4(col, saturate(a));
            }
            ENDHLSL
        }
    }
}
