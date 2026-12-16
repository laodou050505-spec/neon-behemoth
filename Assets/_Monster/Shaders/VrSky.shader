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
        _CloudAmt ("Cloud threshold", Float) = 0.5 _CloudScale ("Cloud scale", Float) = 0.11 _CloudStretch ("Cloud stretch", Float) = 1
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
                float _MoonSize, _Fade, _Stars, _CloudAmt, _CloudScale, _CloudStretch, _Band, _Haze;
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

                // ② 城市光污染 + 地平线薄霭：一层指数衰减的光晕，加一条贴着楼顶的亮带；霭里有缓慢的横向起伏（不是一条死线）
                float hz = N(float2(az * 0.6, hp * 3.0) + _Time.y * 0.002) * 0.6 + 0.7;
                col += _Glow.rgb * (exp(-hp * 7.0) * 0.55 * hz + exp(-hp * 38.0) * 0.55) * _Haze;

                // ③ 星星：疏密随大尺度噪声变化 + 一条斜着跨过天空的淡淡星带（星带里星更密，底下一层极淡的雾光）
                float3 bandN = normalize(float3(0.35, 0.55, 0.76));
                float bandK = exp(-pow(dot(d, bandN) / 0.2, 2.0)) * _Band;
                float bandTex = N(float2(az * 0.9, h * 1.7) + 0.31) * N(float2(az * 2.3, h * 3.1) + 0.73);
                float clump = N(float2(az * 0.25, h * 0.6) + 0.17) * 1.3 + bandK * 1.6;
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

                // ⑤ 云：投到一块天花板平面上，透视近大远小；噪声扭曲 + 三层叠加；云底被城市照亮，月亮旁薄边一道银边
                float2 cp = d.xz / (hp * 0.8 + 0.3) * _CloudScale;   // 分母下限留大：地平线附近不会拉成放射状的长条
                cp.x /= _CloudStretch;
                cp += _Time.y * float2(0.0035, 0.0012);
                float2 w = float2(N(cp * 0.37 + 0.11), N(cp * 0.37 + 0.57)) - 0.5;
                cp += w * 0.55;
                float n = N(cp) * 0.52 + N(cp * 2.03 + 0.31) * 0.3 + N(cp * 4.41 + 0.77) * 0.18;
                float dens = smoothstep(_CloudAmt, _CloudAmt + 0.045, n) * smoothstep(0.02, 0.16, h);   // 云边干脆（三渲二），贴地平线的一段淡出到霭里
                float thick = smoothstep(_CloudAmt + 0.06, _CloudAmt + 0.3, n);
                float lit = exp(-hp * 3.5) * 0.7 + 0.3;
                float rim = step(0.5, 1.0 - thick) * (pow(sdp, 30.0) * 2.0 + pow(sdp, 6.0) * 0.2) * _Sun.a;   // 银边也是一阶硬边
                float shade = saturate(lit * (1.0 - thick * 0.3) + 0.12);   // 厚处只压暗一点（压太狠在三阶下会像破洞）
                shade = (floor(shade * 3.0) + smoothstep(0.42, 0.58, frac(shade * 3.0))) / 3.0;   // 卡通三阶：明暗分成三层、层与层之间一小段过渡（和城市的三渲二一致）
                half3 cc = lerp(_CloudDark.rgb, _CloudLit.rgb, 0.4 + 0.6 * shade);   // 最暗一阶也比云暗面色亮：厚处是“阴影”不是“破洞”
                cc += _Sun.rgb * rim + _Glow.rgb * exp(-hp * 9.0) * 0.35 * _Haze;

                // 合成：星星、星带、月亮都在云后面
                col += bandCol * bandK * (bandTex * 1.3 + 0.12) * vis * _Stars * (1.0 - dens);
                col += starCol * stars * _Stars * (1.0 - dens);
                col += _Sun.rgb * haloK * (1.0 - dens * 0.6);
                col = lerp(col, moonCol, moon * (1.0 - dens * 0.9));
                col = lerp(col, cc, dens * 0.92);
                // 地平线以下：融进雾里的地面
                col = h >= 0 ? col : lerp(_Horizon.rgb + _Glow.rgb * 1.1 * _Haze, _Ground.rgb, smoothstep(0.0, -0.12, h));
                return half4(col * _Fade, _Fade);
            }
            ENDHLSL
        }
    }
}
