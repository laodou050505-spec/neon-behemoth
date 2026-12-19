// 12-10 VR「全境沉浸」远景楼（替身）：城里真实楼模块烘成的立面贴图（Editor/VrImpostorBake.cs）贴在低模上，打光和窗灯规则照 CityToon，
// 远看和城里是同一批楼，只是面数少两个数量级。
//  顶点：uv0 = (图集 u, 竖向参数 t, 段起点 v0, 段高 vs)；uv1 = (t 是否按段重复, 底色图层, 自发光图层, 楼的种子)；uv2 = (每单位 t 几层, 层号偏移)
//  采样 v = v0 + (重复 ? frac(t) : t) × vs；导数用不取 frac 的值，接缝处不跳 mip
//  窗灯：自发光图 α = 窗户编号 → 近处逐窗按“楼 + 层 + 窗”哈希亮灯（和 CityToon 一样约六成亮、亮度不一）；
//        远处（一个贴图像素已经小于一个屏幕像素）换成按楼的平均亮度，头动时窗灯不会一闪一闪
//  _Lit / _LitR：进场亮灯波（外圈先亮）；_Fog：越远越融进地平线雾色
//  _CUT：楼顶外壳的侧面用贴图透明度镂空出真实轮廓（水箱、天线、尖顶）
Shader "Monster/VrSkyline"
{
    Properties
    {
        _Alb ("底色图集", 2DArray) = "" {}
        _Emi ("自发光图集", 2DArray) = "" {}
        _ShadowTint ("暗部色", Color) = (0.56,0.5,0.74,1)
        _MidTint ("中间调", Color) = (0.82,0.78,0.92,1)
        _Glow ("窗灯亮度", Float) = 1
        _LitFrac ("亮灯比例", Range(0,1)) = 0.24
        _GroundY ("地面高度", Float) = 0
        _Fog ("雾色", Color) = (0.16, 0.08, 0.2, 1)
        _FogNear ("雾起始距离", Float) = 3
        _FogFar ("雾到顶距离", Float) = 60
        _Lit ("亮灯程度", Range(0, 1)) = 1
        _LitR ("亮灯波半径（米，玩家为圆心）", Float) = -1000
        [Toggle(_CUT)] _Cut ("镂空", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D_ARRAY(_Alb); SAMPLER(sampler_Alb);
        TEXTURE2D_ARRAY(_Emi); SAMPLER(sampler_Emi);
        CBUFFER_START(UnityPerMaterial)
            half4 _ShadowTint, _MidTint, _Fog; float _GroundY, _Glow, _LitFrac, _FogNear, _FogFar, _Lit, _LitR, _Cut;
        CBUFFER_END
        struct A { float4 pos : POSITION; float3 n : NORMAL; half4 col : COLOR; float4 uv : TEXCOORD0; float4 info : TEXCOORD1; float2 fl : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct V
        {
            float4 pos : SV_POSITION; half4 col : COLOR; float4 uv : TEXCOORD0; nointerpolation float4 info : TEXCOORD1; float2 fl : TEXCOORD2;
            float3 wp : TEXCOORD3; float3 n : TEXCOORD4; UNITY_VERTEX_OUTPUT_STEREO
        };
        V vert(A i)
        {
            V o = (V)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.wp = TransformObjectToWorld(i.pos.xyz); o.pos = TransformWorldToHClip(o.wp);
            o.n = TransformObjectToWorldNormal(i.n); o.col = i.col; o.uv = i.uv; o.info = i.info; o.fl = i.fl; return o;
        }
        float2 AtlasUV(V i, out float2 dx, out float2 dy)
        {
            float vRaw = i.uv.z + i.uv.y * i.uv.w;
            float2 raw = float2(i.uv.x, vRaw);
            dx = ddx(raw); dy = ddy(raw);
            float v = i.uv.z + (i.info.x > 0.5 ? frac(i.uv.y) : saturate(i.uv.y)) * i.uv.w;
            return float2(i.uv.x, v);
        }
        ENDHLSL
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ _CUT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float H1(float x) { return frac(sin(x) * 43758.5453); }
            half4 frag(V i) : SV_Target
            {
                // 航空障碍灯（info.x = 2）：楼顶一小片朝着玩家的面片，红灯慢闪（每盏相位不同），亮灯波到了才亮
                if (i.info.x > 1.5)
                {
                    float2 q = i.uv.xy * 2 - 1; float r = dot(q, q);
                    float blink = smoothstep(0.2, 0.9, sin(_Time.y * 2.2 + i.info.w * 5.3) * 0.5 + 0.5);
                    float dw = distance(i.wp.xz, _WorldSpaceCameraPos.xz);
                    float on = _Lit * saturate((dw - _LitR) / 1.5 + 0.5);
                    clip(1 - r);
                    clip(exp(-r * 30) * 4 + exp(-r * 5) * 0.3 - 0.06);   // 光晕外面直接丢掉，不留方片
                    return half4(half3(1.0, 0.08, 0.05) * (exp(-r * 30) * 4 + exp(-r * 5) * 0.3) * lerp(0.1, 1, blink) * on, 1);
                }
                float2 dx, dy; float2 uv = AtlasUV(i, dx, dy);
                half4 tex = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Alb, sampler_Alb, uv, i.info.y, dx, dy);
                #if defined(_CUT)
                    clip(tex.a - 0.5);
                #endif
                float3 n = normalize(i.n);
                // 三阶色带（同 CityToon，不收阴影：远景不投也不接影子）
                Light main = GetMainLight();
                float ndl = dot(n, main.direction) * 0.5 + 0.5;
                float lit = ndl * 0.9;
                float mid = smoothstep(0.17, 0.23, lit), hi = smoothstep(0.52, 0.58, lit);
                half3 band = lerp(_ShadowTint.rgb, lerp(_MidTint.rgb, half3(1, 1, 1), hi), mid);
                half3 alb = tex.rgb * i.col.rgb;
                // 12-10 用户：参考真实市中心街角夜景，要高级、不要哪儿都亮。真实夜景的规律：
                //   ① 楼身大多是暗的（深蓝灰、去饱和），不是粉彩色的亮墙；
                alb = lerp(dot(alb, half3(0.3, 0.59, 0.11)).xxx, alb, 0.55) * half3(0.78, 0.84, 1.0);
                half3 col = alb * (main.color * band + SampleSH(n) * 0.35) * 0.42;
                float dd = distance(i.wp.xz, _WorldSpaceCameraPos.xz);
                col *= lerp(1.0, 0.45, smoothstep(4, 30, dd));
                // 夜里朝上的面（屋顶、女儿墙压顶）不能是最亮的面：月光从上面来，原来屋顶一圈都发白
                col *= lerp(1.0, 0.5, saturate(n.y));
                //   ② 亮度集中在街面：楼底被店面、路灯照亮（暖色），越往上越暗；12-19 远处对岸收敛楼底暖光避免泛白、加一丝岸边暗脚融雾
                float above = max(0, i.wp.y - _GroundY);
                float nearCity = 1.0 - smoothstep(6.0, 22.0, dd);
                col += alb * half3(1.0, 0.62, 0.32) * 0.48 * exp(-above / 0.085) * nearCity;
                col *= lerp(0.76, 1.0, saturate(above / 0.06 + nearCity * 0.55));
                //   ③ 只有少数地标楼的楼冠被泛光灯打亮（12-10 用户：屋顶一圈白光 —— 原来三成的楼都打，平顶楼的女儿墙就成了一圈亮边；现在只打地标楼）
                float seed = i.info.w;
                if (i.fl.y > 500.5 && H1(seed * 2.9) < 0.6) col += alb * lerp(half3(0.75, 0.85, 1.0), half3(1.0, 0.8, 0.55), step(0.5, H1(seed * 4.1))) * 0.75;

                //   ④ 窗灯只亮两成多，冷暖分开（写字楼冷白、住宅暖黄、偶尔青绿日光灯）
                float d = dd;
                float wave = saturate((d - _LitR) / 1.5 + H1(seed * 7.1) * 0.8) * _Lit;
                // 一个自发光像素在屏幕上占几个像素的倒数（fp > 1 = 一个屏幕像素里有好几个贴图像素）
                float fp = max(length(dx), length(dy)) * 512;
                // 窗户编号按“刚好不小于一个屏幕像素”的那一层 mip 点采样：窗户内部编号一致，头动时不跳
                float lod = clamp(floor(log2(max(fp, 1))), 0, 3);
                half4 ep = SAMPLE_TEXTURE2D_ARRAY_LOD(_Emi, sampler_PointClamp, uv, i.info.z, lod);
                half3 eb = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Emi, sampler_Emi, uv, i.info.z, dx * 0.5, dy * 0.5).rgb;
                // 窗户在屏幕上不到一两个像素（一扇窗约 16 个自发光像素）才换成整栋楼的平均亮度
                float far = smoothstep(6, 12, fp);
                float flo = floor(i.uv.y * i.fl.x) + i.fl.y;
                float wid = round(ep.a * 10) / 10;   // 窗户编号（烘焙时 8 档、间隔 0.1）
                float h1 = H1(wid * 91.7 + (seed + flo * 0.618) * 47.3), h2 = H1(wid * 17.3 + (seed + flo * 0.618) * 93.1);
                // 每栋楼一种主调（冷 / 暖），个别窗户换色
                float bt = H1(seed * 5.7), wt = H1(wid * 33.1 + flo * 7.7 + seed);
                half3 warm = half3(1.0, 0.7, 0.4), cool = half3(0.72, 0.85, 1.0), teal = half3(0.55, 1.0, 0.82);
                half3 wc = bt < 0.45 ? (wt < 0.8 ? cool : warm) : (wt < 0.85 ? warm : (wt < 0.95 ? cool : teal));
                float lum = dot(eb, half3(0.3, 0.59, 0.11));
                float isWin = wid > 0.15 ? 1 : 0;
                float on = step(h1, _LitFrac) * lerp(0.5, 1.1, h2 * h2);
                half3 eNear = lerp(eb, lum * wc * 1.6 * on, isWin);
                // 远处：整栋楼一个平均亮度（不少楼几乎全黑，少数灯多），颜色随楼的主调
                float bl = H1(seed * 3.3); bl = bl * bl;
                half3 eFar = lum * (bt < 0.45 ? cool : warm) * 1.6 * _LitFrac * lerp(0.15, 1.6, bl);
                half3 em = lerp(eNear, eFar, far) * 5 * _Glow * wave;
                col += em;

                float fg = saturate((d - _FogNear) / (_FogFar - _FogNear)); fg = fg * fg * (3 - 2 * fg);
                col = lerp(col, _Fog.rgb, fg);
                return half4(col, 1);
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
            #pragma fragment fragD
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ _CUT
            half fragD(V i) : SV_Target
            {
                #if defined(_CUT)
                    float2 dx, dy; float2 uv = AtlasUV(i, dx, dy);
                    clip(SAMPLE_TEXTURE2D_ARRAY_GRAD(_Alb, sampler_Alb, uv, i.info.y, dx, dy).a - 0.5);
                #endif
                return 0;
            }
            ENDHLSL
        }
    }
}
