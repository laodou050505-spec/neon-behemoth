// 电站的护盾（12-19 质感升级：告别粗硬线框，改为通透能量薄膜 + 受击点扩散涟漪 + 受损龟裂纹）。
// 低面数的半球罩：平时仅边缘菲涅尔发光 + 极淡扫描带，清晰透出内部变压器；受击时命中点荡开六边形/波纹闪白光环。
Shader "Monster/StationShield"
{
    Properties { _Color ("Color", Color) = (1,0.85,0.3,1) _Crack ("Crack", Float) = 0 _Hit ("Hit", Float) = 0 _Fade ("Fade", Float) = 1 _HitPos ("HitPos", Vector) = (0,0,0,0) }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial) half4 _Color; float _Crack, _Hit, _Fade; float4 _HitPos; CBUFFER_END
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 bary : TEXCOORD0; float3 n : TEXCOORD1; float3 vdir : TEXCOORD2; float id : TEXCOORD3; float3 posWS : TEXCOORD4; float posOSY : TEXCOORD5; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 w = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(w);
                o.bary = float3(v.uv.x, v.uv.y, 1 - v.uv.x - v.uv.y);
                o.n = TransformObjectToWorldNormal(v.normalOS); o.vdir = GetWorldSpaceNormalizeViewDir(w); o.id = v.uv2.x;
                o.posWS = w; o.posOSY = v.positionOS.y;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                float t = _Time.y;
                float e = min(i.bary.x, min(i.bary.y, i.bary.z));
                float gone = step(i.id, _Crack * 0.32);                      // 缺掉的面：只剩微弱断边
                float cracked = step(i.id, _Crack * 0.88) * (1 - gone);      // 裂了的面：显出折线龟裂纹
                float edge = 1 - smoothstep(0.008, 0.028, e);                // 极细能量棱线，平时淡隐不挡内部结构
                float crack = cracked * (1 - smoothstep(0.012, 0.032, abs(i.bary.x - i.bary.y * 0.6 - 0.12 * sin(i.bary.z * 9.0))));
                float fres = pow(1 - saturate(dot(normalize(i.n), i.vdir)), 2.35);
                // 竖向缓慢扫光带 + 贴地发光底环
                float scan = smoothstep(0.14, 0.0, abs(frac(i.posOSY * 0.85 - t * 0.35) - 0.5));
                float baseRing = smoothstep(0.16, 0.0, max(0.0, i.posOSY));
                // 受击点扩散能量涟漪（_Hit 从 1 衰减到 0 时涟漪从命中点向外高速扩散）
                float ripple = 0;
                if (_Hit > 0.01 && _HitPos.w > 0.5)
                {
                    float dist = distance(i.posWS, _HitPos.xyz);
                    float waveR = (1.0 - _Hit) * 0.42;
                    ripple = (1.0 - smoothstep(0.0, 0.075, abs(dist - waveR))) * _Hit;
                }
                float wireVis = saturate(0.16 + fres * 0.45 + _Crack * 0.55 + _Hit * 0.85 + ripple * 1.1);
                float bodyA = (0.035 + 0.48 * fres + scan * 0.10 + baseRing * 0.38) * (1 - gone);
                float a = bodyA + edge * wireVis * lerp(0.58, 0.18, gone) + crack * 0.92 + ripple * 0.72;
                half3 c = lerp(_Color.rgb, half3(1, 0.98, 1), saturate(edge * 0.35 * wireVis + fres * 0.35 + crack * 0.85 + _Hit * 0.65 + ripple * 0.95));
                return half4(c, saturate(a + _Hit * 0.35) * _Fade);
            }
            ENDHLSL
        }
    }
}
