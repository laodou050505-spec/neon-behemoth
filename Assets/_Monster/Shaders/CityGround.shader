// 城区地面（MR 用）：只画马路 / 楼底人行道 / 港口水面，其余全透明露出真实桌面；
// 同时接住楼的影子（shadow catcher）——透明处只叠一层半透明的影子颜色，楼就像真的立在桌上。
//  - _BaseMap：rgb 路面颜色，a = 有没有路（边缘渐隐已经烘进 a）
//  - 有路的地方：路面 × 卡通光照（暗部偏紫）；没路的地方：只在影子里输出 _ShadowColor × _ShadowAlpha
Shader "Monster/CityGround"
{
    Properties
    {
        _BaseMap ("路网（a=有路）", 2D) = "black" {}
        _ShadowTint ("路面暗部色", Color) = (0.42,0.36,0.62,1)
        _ShadowColor ("投影颜色", Color) = (0.1,0.06,0.16,1)
        _ShadowAlpha ("投影浓度", Range(0,1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            // 11-13 用户：城市地面不要闪。地面是一张贴在草地 / 桌垫上方 2～3mm 的半透明片，头显深度精度有限时会和下面那层抢着显示：
            // 给它一个最小的深度偏移（往眼睛方向挪一个深度单位），和下面那层打平时永远是它赢；偏移量小于它和上面物件的间距，不会盖住路面上的东西
            Offset -1, -1
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial) float4 _BaseMap_ST; half4 _ShadowTint, _ShadowColor; half _ShadowAlpha; CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; half fog : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            float _Wet, _RainAmt; half4 _WetSky;   // 12-17 天气（全局量，VrWeather 设）：路面湿度 0～1、雨量 0～1、湿路面反射的天色
            // 12-17 雨点打在湿路面上的小涟漪：每 4.5cm 一格，七成的格子里有一圈不断扩散、变淡的细环（像素太大时淡出，远处不闪）
            float RippleK(float2 p, float fwp)
            {
                float2 c = floor(p / 0.045), f = p - (c + 0.5) * 0.045;
                float h = frac(sin(dot(c, float2(127.1, 311.7))) * 43758.5453);
                float2 o = (float2(frac(h * 7.13), frac(h * 3.71)) - 0.5) * 0.025;
                float ph = frac(_Time.y * 1.3 + h), r = ph * 0.014, dd = length(f - o), w = max(0.0012, fwp);
                return exp(-(dd - r) * (dd - r) / (w * w)) * (1 - ph) * step(h, 0.45) * saturate(1 - fwp / 0.004);
            }
            V vert(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz); o.positionCS = p.positionCS; o.positionWS = p.positionWS; o.uv = TRANSFORM_TEX(v.uv, _BaseMap); o.fog = ComputeFogFactor(p.positionCS.z); return o; }
            half4 frag(V i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                Light m = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half lit01 = m.shadowAttenuation;
                half3 road = t.rgb * lerp(_ShadowTint.rgb, m.color, lerp(0.45, 1, lit01));
                // 12-17 下雨路湿：底色压暗、掠射角反射天色、雨点涟漪（MR 里 _Wet = 0，不变）
                if (_Wet > 0)
                {
                    float3 vd = normalize(_WorldSpaceCameraPos - i.positionWS); half fres = 0.025 + 0.5 * pow(1 - saturate(vd.y), 4);
                    road = road * (1 - 0.4 * _Wet) + _WetSky.rgb * (fres * 0.8 * _Wet + RippleK(i.positionWS.xz, fwidth(i.positionWS.x)) * _RainAmt * 0.9);
                }
                half sa = (1 - lit01) * _ShadowAlpha;
                half a = t.a + (1 - t.a) * sa;
                half3 c = (road * t.a + _ShadowColor.rgb * sa * (1 - t.a)) / max(a, 1e-3);
                return half4(MixFog(c, i.fog), a);
            }
            ENDHLSL
        }
    }
}
