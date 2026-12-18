// 12-16 VR「全境沉浸」的天空（用户：每个场景的天空都要好看，不能糊弄）。MR 仍用 DuskSky（透视画面上盖一层半透明色），VR 是全不透明的真天空。
// 分层画（从后往前）：
//   ① 渐变：地平线 → 天顶走一条长曲线（整片天都有过渡，不是 15° 以内就到顶色）；月亮那一侧大范围略亮
//   ② 城市光污染：贴着地平线一层指数衰减的光晕（_Glow），外加一条极窄的亮线 —— 城市在“照亮”天空
//   ③ 星星：大小两层，疏密随大尺度噪声变化（像一条淡淡的星带），越靠近地平线越被光污染吞掉；极轻的闪烁
//   ④ 月亮：月面明暗（噪声当月海）+ 边缘略暗 + 两层月晕；_Sun.a = 0 的场景没有月亮（阴天）
//   ⑤ 云：按透视投到一块天花板平面上（近处大、往地平线越挤越密），噪声扭曲 + 三层叠加出自然的云形；
//      云底被城市的光从下面照亮（越低越亮），厚处暗、薄边亮，月亮旁边的薄边一道银边；云会挡住星星和月亮
// 每个场景的颜色 / 云量 / 云的拉伸（卷云）/ 月亮大小由 VrMood 传进来（DuskSky 组件建材质）
Shader "Monster/VrSky"
{
    Properties
    {
        _Zenith ("Zenith", Color) = (0.006,0.008,0.03,1) _Horizon ("Horizon", Color) = (0.07,0.055,0.16,1) _Ground ("Ground", Color) = (0.008,0.009,0.028,1)
        _Glow ("City glow", Color) = (0.12,0.06,0.18,1)
        _Sun ("Moon", Color) = (0.7,0.8,1,0.4) _SunDir ("Moon dir", Vector) = (0,0.35,1,0) _MoonSize ("Moon radius (rad)", Float) = 0.02
        _Fade ("Fade", Float) = 1 _Stars ("Stars", Float) = 1
        _Cloud ("Cloud noise", 2D) = "gray" {} _CloudLit ("Cloud lit", Color) = (0.25,0.15,0.3,1) _CloudDark ("Cloud dark", Color) = (0.02,0.02,0.05,1)
        _CloudAmt ("Cloud threshold", Float) = 0.5 _Seed ("Cloud seed", Float) = 0 _CloudScale ("Cloud scale", Float) = 0.11 _CloudStretch ("Cloud stretch", Float) = 1
        _Band ("Star band", Float) = 0.5 _Haze ("Horizon haze", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Background+10" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Cloud); SAMPLER(sampler_Cloud);
            CBUFFER_START(UnityPerMaterial)
                half4 _Zenith, _Horizon, _Ground, _Glow, _Sun, _CloudLit, _CloudDark; float4 _SunDir, _Cloud_ST;
                float _Seed, _MoonSize, _Fade, _Stars, _CloudAmt, _CloudScale, _CloudStretch, _Band, _Haze;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = float4(v.positionOS.xy, 0.5, 1);
                float4 wp = mul(UNITY_MATRIX_I_VP, o.positionCS);
                o.dir = wp.xyz / wp.w - GetCameraPositionWS();
                return o;
            }
            float N(float2 uv) { return pow(SAMPLE_TEXTURE2D(_Cloud, sampler_Cloud, uv).r, 0.4545); }   // 噪声图按 sRGB 导入（MR 天幕定稿在用，不改导入）：采样后还原成原始数值
            // 12-18 无极点、无接缝 3D 方向球面噪声（用三轴平滑权重融合 _Cloud 贴图，彻底消除 atan2 导致的 -π/+π 竖缝与天顶极点放射状拉丝）
            float N3(float3 p)
            {
                float3 n = abs(normalize(p));
                float3 w = pow(n, 4.0);
                w /= max(w.x + w.y + w.z, 1e-4);
                float nx = N(p.yz * 0.35 + float2(0.17, 0.53));
                float ny = N(p.xz * 0.35 + float2(0.41, 0.29));
                float nz = N(p.xy * 0.35 + float2(0.73, 0.11));
                return nx * w.x + ny * w.y + nz * w.z;
            }
            float Hash(float3 p) { return frac(sin(dot(p, float3(12.9898, 78.233, 37.719))) * 43758.5453); }
            // 一层星星：方向切成小格，每格按随机数决定有没有一颗（位置在格里随机偏一点）
            float StarLayer(float3 d, float cells, float keep, float size)
            {
                float3 q = d * cells, c = floor(q), f = frac(q) - 0.5;
                float r = Hash(c), r2 = frac(r * 91.7), r3 = frac(r * 53.13);
                float3 off = (float3(r2, r3, frac(r2 * 7.31)) - 0.5) * 0.5;
                float tw = 0.88 + 0.12 * sin(_Time.y * (1.3 + r3 * 2.0) + r * 60.0);   // 极轻的闪烁（慢、幅度小，不是一闪一闪）
                return step(keep, r) * smoothstep(size * (0.6 + 0.6 * r2), 0.0, length(f - off)) * (0.35 + 0.65 * r2) * tw;
            }
            float H1(float x) { return frac(sin(x * 127.1 + 311.7) * 43758.5453); }
            float2 H2(float2 p) { return frac(sin(float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)))) * 43758.5453); }
            float Cel(float x) { x = saturate(x); return (floor(x * 3.0) + smoothstep(0.42, 0.58, frac(x * 3.0))) / 3.0; }   // 卡通三阶
            // 12-18 无缝 3D 方向夜空地平云堆（用方向向量代替 atan2，零 -π/+π 竖直撕裂缝、零极点拉丝）
            float4 Bank(float3 dir, float h, float n, float base, float amp, float seed, float prob)
            {
                float2 flat = normalize(dir.xz + float2(1e-5, 0));
                float ca = cos(_Time.y * 0.0006), sa = sin(_Time.y * 0.0006);
                float2 rf = float2(flat.x * ca - flat.y * sa, flat.x * sa + flat.y * ca);
                float3 sp = float3(rf.x, h * 0.85, rf.y);
                float n1 = N3(sp * 1.15 + float3(seed * 0.37, 0.25, -seed * 0.19));
                float n2 = N3(sp * 2.65 + float3(-seed * 0.51, 0.62 + h * 1.2, seed * 0.23));
                float n3 = N3(sp * 5.40 + float3(seed * 0.17, 0.35 + h * 2.1, -seed * 0.41));
                float top = base + amp * (n1 * 0.55 + n2 * 0.32 + n3 * 0.13) * saturate(prob * 1.25);
                if (top <= 0.01) return 0;
                float m = smoothstep(top + 0.024, top - 0.026, h);
                float depth = saturate((top - h) / max(0.05, top));
                float wisp = n2 * 0.6 + n3 * 0.4;
                return float4(m, depth, wisp, top);
            }
            half3 BankCol(float4 b, float h, float moonSide)
            {
                float below = exp(-max(h, 0.0) * 6.5);                    // 城市光污染从下方漫射照亮云底
                float rim = (1.0 - smoothstep(0.01, 0.14, b.y)) * (0.35 + 0.65 * moonSide);
                float sh = smoothstep(0.12, 0.88, 0.18 + 0.52 * below + 0.34 * rim + 0.18 * b.z - 0.18 * b.y);
                return lerp(_CloudDark.rgb, _CloudLit.rgb, 0.22 + 0.72 * sh) + _Glow.rgb * below * 0.24 * _Haze;
            }
            float _Flash; float4 _FlashL;   // 12-17 闪电（全局量）：亮度 0～1；xyz = 闪电方向，w = 这一道的随机种子
            float Tri(float x) { return abs(frac(x) - 0.5) * 2.0 - 0.5; }
            half4 frag(V i) : SV_Target
            {
                float3 d = normalize(i.dir); float h = d.y, hp = max(h, 0.0);
                float3 md = normalize(_SunDir.xyz); float sd = dot(d, md), sdp = saturate(sd);
                bool hasMoon = _Sun.a > 0.001 && md.y > 0.0;
                float az = atan2(d.x, d.z);

                // ① 渐变：地平线 → 天顶一条长曲线；月亮那一侧大范围略亮
                half3 col = lerp(_Horizon.rgb, _Zenith.rgb, pow(saturate(hp / 0.7), 0.5));
                col += _Sun.rgb * _Sun.a * (pow(sdp, 4.0) * 0.05 + pow(sdp, 16.0) * 0.05);
                // 太阳在地平线下（黄昏）：那一侧地平线一团暖色余晖，越往两边越淡
                float sideK = saturate(dot(normalize(float3(d.x, 0.0001, d.z)), normalize(float3(md.x, 0.0001, md.z))) * 0.5 + 0.5);
                col += _Sun.rgb * _Sun.a * pow(sideK, 3.0) * exp(-hp * 5.0) * 0.5 * step(md.y, 0.0);

                // ② 城市光污染 + 地平线薄霭：用无缝 3D 方向采样，零竖缝与极点拉伸
                float hz = N3(d * 1.4 + float3(_Time.y * 0.002, 0, -_Time.y * 0.001)) * 0.6 + 0.7;
                col += _Glow.rgb * (exp(-hp * 7.0) * 0.55 * hz + exp(-hp * 38.0) * 0.55) * _Haze;

                // ③ 星星：疏密与银河星带全用 3D 方向向量采样（彻底根治仰头看天顶时的放射状拉伸与接缝线）
                float3 bandN = normalize(float3(0.35, 0.55, 0.76));
                float bandK = exp(-pow(dot(d, bandN) / 0.2, 2.0)) * _Band;
                float bandTex = N3(d * 2.4 + float3(0.31, 0.73, 0.19)) * N3(d * 5.2 + float3(0.73, 0.11, 0.47));
                float clump = N3(d * 1.1 + float3(0.17, 0.29, 0.61)) * 1.3 + bandK * 1.6;
                float vis = smoothstep(0.03, 0.35, h);
                float stars = (StarLayer(d, 70.0, 0.978, 0.22) * 1.5 + StarLayer(d, 160.0, 0.955, 0.26) * 0.6 * clump + StarLayer(d, 300.0, 0.94, 0.3) * 0.3 * (bandK * 2.5 + 0.1)) * vis;
                half3 bandCol = lerp(_Zenith.rgb, _Sun.rgb, 0.35) * 0.9 + 0.02;
                half3 starCol = half3(0.85, 0.9, 1.0);

                // ④ 月亮：柔边、月海、边缘略暗、两层月晕
                float moon = 0; half3 moonCol = 0; float haloK = 0;
                if (hasMoon)
                {
                    float3 t1 = normalize(cross(md, float3(0, 1, 0))), t2 = cross(t1, md);
                    float2 mu = float2(dot(d, t1), dot(d, t2)) / _MoonSize;
                    float r = length(mu);
                    moon = smoothstep(1.0, 0.86, r) * step(0.0, sd);
                    float maria = N(mu * 0.18 + 0.41) * 0.6 + N(mu * 0.47 + 0.13) * 0.4;
                    moonCol = _Sun.rgb * (1.15 - smoothstep(0.45, 0.65, maria) * 0.28) * (1.0 - 0.25 * r * r);
                    float ang = acos(saturate(sd)) / _MoonSize;                 // 以月亮半径为单位的角距离
                    haloK = (exp(-(ang - 1.0) * 1.4) * 0.3 + exp(-ang * 0.22) * 0.07 + exp(-ang * 0.06) * 0.018) * _Sun.a * step(1.0, ang);
                }

                // ⑤ 云（12-17 重做。用户：天上的云不好看 —— 原来是噪声扭曲出来的大片粉色拖影，没有体积、边发糊，看不出是云）
                //   A. 地平线云堆（侧面看的积云，远近两排）：顶上一团团圆鼓鼓的云朵（大团 + 小团叠出花菜边），底边坐在远景楼群后面；
                //      云底被城市的光照亮、顶边被月光勾一道亮边，大团之间一道深色折线（一朵压一朵，动画里的画法）；远排淡、融进雾
                //   B. 头顶散云：一簇簇圆团拼的积云（投到天花板平面上），边干脆、明暗三阶、圆团交界一道折线
                float prob = saturate((0.62 - _CloudAmt) * 3.2);              // 云量（场景参数：阈值越小云越多）
                float2 flatD = normalize(float2(d.x, d.z) + 1e-5), flatM = normalize(float2(md.x, md.z) + 1e-5);
                float moonSide = pow(saturate(dot(flatD, flatM) * 0.5 + 0.5), 2.0) * _Sun.a;
                float4 bn = Bank(d, h, 34.0, 0.075, 0.13, 3.1 + _Seed, saturate(prob * 1.2 + 0.3));
                float4 bf = Bank(float3(d.z, d.y, -d.x), h, 52.0, 0.045, 0.07, 9.7 + _Seed, saturate(prob * 1.3 + 0.45));
                // 12-18 天顶云层同样采用柔和 3D 方向噪声 + 天花板透视融合，仰望 90° 完全自然无拉丝
                float2 q = d.xz / (hp + 0.55) * _CloudScale * 1.65 + _Time.y * float2(0.003, 0.0012) + _Seed;
                float cn = N(q * 0.65) * 0.50 + N(q * 1.45 + 0.37) * 0.28 + N3(d * 3.4 + float3(_Seed * 0.3, _Time.y * 0.002, 0.19)) * 0.22;
                float ov = smoothstep(0.56 - prob * 0.16, 0.74 - prob * 0.12, cn) * smoothstep(0.14, 0.38, h) * 0.72;
                float ovShade = smoothstep(0.25, 0.85, cn * 0.7 + exp(-hp * 2.8) * 0.3 + moonSide * 0.2);
                half3 ovCol = lerp(_CloudDark.rgb, _CloudLit.rgb, 0.25 + 0.65 * ovShade);
                // 云堆的颜色
                half3 bnCol = BankCol(bn, h, moonSide);
                half3 bfCol = lerp(BankCol(bf, h, moonSide), _Horizon.rgb + _Glow.rgb * 0.6 * _Haze, 0.45);
                // 12-17 贴着地平线的云底融进地平线的霾（空气透视）：云堆底边不再是一道压在地平线上的深色硬线（海雾关尤其明显）
                half3 hzCol = _Horizon.rgb + _Glow.rgb * 0.8 * _Haze; float hzK = exp(-hp / 0.035);
                bnCol = lerp(bnCol, hzCol, hzK * 0.75); bfCol = lerp(bfCol, hzCol, hzK * 0.85);
                float dens = max(max(bn.x, bf.x), ov);

                // 合成：星星、星带、月亮都在云后面
                col += bandCol * bandK * (bandTex * 1.3 + 0.12) * vis * _Stars * (1.0 - dens);
                col += starCol * stars * _Stars * (1.0 - dens);
                col += _Sun.rgb * haloK * (1.0 - dens * 0.6);
                col = lerp(col, moonCol, moon * (1.0 - dens * 0.95));
                col = lerp(col, bfCol, bf.x * 0.93);
                col = lerp(col, ovCol, ov * 0.94);
                col = lerp(col, bnCol, bn.x * 0.97);
                // ⑥ 闪电（12-17 场景三雷暴）：云从里面亮起来 —— 按云本来的明暗成比例提亮（三阶色带还在，不是一片平涂），闪电那一侧亮得多；天也整体发白一下
                float2 flatF = normalize(_FlashL.xz + 1e-5);
                float faz = atan2(flatF.x, flatF.y), sdF = _FlashL.w;
                float dirF = pow(saturate(dot(flatD, flatF) * 0.5 + 0.5), 3.0);
                col += (col * half3(2.0, 2.2, 3.0) + half3(0.02, 0.025, 0.05)) * _Flash * dens * (0.2 + 0.8 * dirF);
                col += half3(0.12, 0.13, 0.22) * _Flash * exp(-hp * 3.0) * (0.2 + dirF);
                // 电光：闪电方位一道折线，从云里劈到地平线，中途分一个叉（画在所有云前面；更低的部分被远景楼挡住）
                if (_Flash > 0.4)
                {
                    float top = 0.24 + 0.1 * frac(sdF * 3.7), bk = smoothstep(0.4, 0.75, _Flash) * step(0.0, h);
                    float off = 0.022 * Tri(h * 9.0 + sdF) + 0.01 * Tri(h * 27.0 + sdF * 2.3) + 0.004 * Tri(h * 71.0 + sdF * 5.1);
                    float da = az - faz - off; da -= 6.2831853 * round(da / 6.2831853);
                    float hb = top * 0.55, side = frac(sdF * 7.9) > 0.5 ? 1.0 : -1.0;
                    float db = da - side * (hb - h) * 0.35 - 0.006 * Tri(h * 43.0 + sdF * 3.3);
                    float main = (1.0 - smoothstep(top * 0.8, top, h));
                    float br = step(h, hb) * smoothstep(hb * 0.25, hb * 0.6, h) * 0.6;
                    col += (half3(1.0, 1.0, 1.25) * (exp(-pow(da / 0.0035, 2.0)) * main + exp(-pow(db / 0.0026, 2.0)) * br) * 2.4
                          + half3(0.45, 0.5, 1.0) * (exp(-abs(da) / 0.02) * main + exp(-abs(db) / 0.015) * br) * 0.4) * bk;
                }
                // 地平线以下：融进雾里的地面
                col = h >= 0 ? col : lerp(_Horizon.rgb + _Glow.rgb * 1.1 * _Haze, _Ground.rgb, smoothstep(0.0, -0.12, h));
                return half4(col * _Fade, _Fade);
            }
            ENDHLSL
        }
    }
}
