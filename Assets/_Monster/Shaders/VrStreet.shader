// 12-10 VR「全境沉浸」远景地面：接着可玩城区的马路网一直铺到地平线（不是一张黑地皮）。
//  街区网格和城区一致（街区间距 _P、路宽 _Road，城区正中那个街区在 (0, 0)）；_Ids 是每个小街区一格的编号图（点采样）：
//    RG = 所属大街区的编号（同一个大街区里的小街区之间不出路），B = 地块类型（0 城区 / 无，0.33 楼，0.66 公园，1 广场）
//  路上：沥青 + 黄色中线 + 路边路灯光斑（12-11 起路上的车是真车模型 VrTraffic，不再画流动的车灯光点）；
//  所有细线和亮点都按屏幕像素大小做盒式过滤（远处自然变成一条均匀的光带，不闪）
Shader "Monster/VrStreet"
{
    Properties
    {
        _Ids ("街区编号", 2D) = "black" {}
        _IdsN ("编号图格数", Float) = 261
        _P ("街区间距", Float) = 0.6
        _Road ("路宽", Float) = 0.2
        _Fog ("雾色", Color) = (0.16, 0.08, 0.2, 1)
        _FogNear ("雾起始距离", Float) = 3
        _FogFar ("雾到顶距离", Float) = 60
        _Lit ("亮灯程度", Range(0, 1)) = 1
        _LitR ("亮灯波半径", Float) = -1000
        _Org ("原点", Vector) = (0,0,0,0)
        _AxR ("右轴", Vector) = (1,0,0,0)
        _AxF ("前轴", Vector) = (0,0,1,0)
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
            TEXTURE2D(_Ids);
            CBUFFER_START(UnityPerMaterial)
                half4 _Fog; float4 _Org, _AxR, _AxF; float _IdsN, _P, _Road, _FogNear, _FogFar, _Lit, _LitR;
            CBUFFER_END
            struct A { float4 pos : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.wp = TransformObjectToWorld(i.pos.xyz); o.pos = TransformWorldToHClip(o.wp); return o;
            }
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
            float H1(float x) { return frac(sin(x) * 43758.5453); }
            float4 Cell(float2 c)
            {
                float2 uv = (c + floor(_IdsN * 0.5) + 0.5) / _IdsN;
                if (any(uv < 0) || any(uv > 1)) return 0;
                return SAMPLE_TEXTURE2D_LOD(_Ids, sampler_PointClamp, uv, 0);
            }
            bool Same(float4 a, float4 b) { return all(abs(a.rg - b.rg) < 0.001); }
            // 盒式过滤：宽 2h 的条带在 x 处、像素宽 fw 时的覆盖率
            float Box(float x, float h, float fw)
            {
                fw = max(fw, 1e-5);
                return (clamp(x + h, -fw * 0.5, fw * 0.5) - clamp(x - h, -fw * 0.5, fw * 0.5)) / fw;
            }
            half4 frag(V i) : SV_Target
            {
                float3 rel = i.wp - _Org.xyz;
                float2 l = float2(dot(rel, _AxR.xyz), dot(rel, _AxF.xyz));
                float2 fw = fwidth(l);
                float3 crel = _WorldSpaceCameraPos - _Org.xyz; float2 camL = float2(dot(crel, _AxR.xyz), dot(crel, _AxF.xyz));
                float2 c = floor(l / _P + 0.5);
                float2 f = l - c * _P;               // 小街区内的位置（-P/2 ~ P/2）
                float hb = (_P - _Road) * 0.5;       // 街区半宽
                float4 me = Cell(c);
                float2 sg = sign(f);
                bool inX = abs(f.x) > hb, inZ = abs(f.y) > hb;
                bool roadX = inX && !Same(me, Cell(c + float2(sg.x, 0)));
                bool roadZ = inZ && !Same(me, Cell(c + float2(0, sg.y)));
                bool corner = inX && inZ && !Same(me, Cell(c + sg));
                bool road = roadX || roadZ || corner;

                half3 asphalt = half3(0.018, 0.02, 0.028), walk = half3(0.045, 0.045, 0.055), lot = half3(0.03, 0.03, 0.038);
                half3 park = half3(0.012, 0.03, 0.02), plaza = half3(0.06, 0.055, 0.06);
                half3 col;
                float d = distance(i.wp.xz, _WorldSpaceCameraPos.xz);
                float glowK = _Lit * saturate((d - _LitR) / 1.5 + 0.4);
                half3 em = 0;
                if (!road)
                {
                    col = me.b > 0.9 ? plaza : me.b > 0.5 ? park : lot;
                    // 人行道：街区边上一圈浅色
                    float ex = hb - abs(f.x), ez = hb - abs(f.y);
                    float edge = min(inX ? 1 : ex, inZ ? 1 : ez);
                    col = lerp(col, walk, saturate(1 - (edge - 0.03) / max(max(fw.x, fw.y), 1e-4)));
                    // 店面透出来的光洒在人行道上：每个街区每条边随机（有的店关着），冷暖不一，离墙越远越淡
                    if (me.b > 0.2 && me.b < 0.5)
                    {
                        float side = abs(f.x) > abs(f.y) ? (f.x > 0 ? 1 : 2) : (f.y > 0 ? 3 : 4);
                        float hs = H1(dot(c, float2(7.13, 3.71)) + side * 1.37);
                        half3 shop = hs < 0.35 ? half3(1.0, 0.62, 0.3) : hs < 0.55 ? half3(0.6, 0.8, 1.0) : hs < 0.62 ? half3(1.0, 0.3, 0.5) : 0;
                        em += shop * 0.28 * exp(-max(edge, 0) / 0.014) * saturate(edge / 0.004 + 1);
                    }
                }
                else
                {
                    col = asphalt;
                    // 这一段路沿哪个方向走：roadX = 竖着的路（沿 F），横向坐标 f.x；roadZ = 横着的路（沿 R）
                    for (int k = 0; k < 2; k++)
                    {
                        bool on = k == 0 ? roadX : roadZ;
                        if (!on) continue;
                        float across = (k == 0 ? f.x : f.y) - (k == 0 ? sg.x : sg.y) * _P * 0.5;   // 离路中线
                        float along = k == 0 ? l.y : l.x;
                        float fa = k == 0 ? fw.x : fw.y, fl = k == 0 ? fw.y : fw.x;
                        float lineId = (k == 0 ? c.x + sg.x * 0.5 : c.y + sg.y * 0.5) * 13.7 + k * 71.3;
                        // 黄色虚线中线
                        em += half3(0.55, 0.42, 0.08) * 0.35 * Box(across, 0.004, fa) * saturate(Box(frac(along / 0.09) - 0.25, 0.25, fl / 0.09) );
                        // 12-11：原来这里画两条车道流动的车灯光点（贴图车流），已换成真车模型（VrTraffic），这里不再画
                        // 路灯光斑：两侧路沿，每 0.3 米一盏
                        float la = frac(along / 0.3 + 0.5) - 0.5;
                        float r2 = (la * 0.3) * (la * 0.3) + pow(abs(across) - 0.085, 2);
                        float pool = exp(-r2 / 0.0009);
                        // 12-17 路湿：灯在湿路面上的倒影 —— 从光斑朝玩家拉成一道长条（dv = 这一点相对路灯，按 沿路 / 离路边 分解；vd = 朝玩家的方向）
                        float sgA = across >= 0 ? 1 : -1; float2 vc = camL - l;
                        float2 dv = float2(la * 0.3, abs(across) - 0.085);
                        float2 vd = normalize(float2(k == 0 ? vc.y : vc.x, (k == 0 ? vc.x : vc.y) * sgA) + 1e-5);
                        float par = dot(dv, vd), perp = dv.x * vd.y - dv.y * vd.x, sl = par > 0 ? 1 + 4.8 * _Wet : 1;
                        float streak = exp(-(perp * perp * 2.8 + par * par / (sl * sl)) / 0.00095) * _Wet;
                        // 12-18 雨夜赛博路面：除暖黄路灯倒影拉丝外，叠加克制的沿街青/粉霓虹湿面反光条（严格控制亮度不过曝）
                        float nh = H1(floor(along * 4.5) * 19.3 + lineId);
                        half3 neonRef = nh < 0.45 ? half3(0.24, 0.88, 1.0) : (nh < 0.8 ? half3(1.0, 0.34, 0.68) : half3(1.0, 0.68, 0.26));
                        float nStreak = exp(-pow(abs(across) - 0.068, 2) / 0.00045) * step(0.52, nh) * _Wet * 0.24 * (0.65 + 0.35 * sin(along * 28.0));
                        em += half3(1.0, 0.6, 0.28) * lerp(0.3 * pool + 0.44 * streak, 0.3 + 0.1 * _Wet, smoothstep(0.01, 0.04, fl)) + neonRef * nStreak;
                    }
                }
                if (_Wet > 0)
                {
                    float3 vdir = normalize(_WorldSpaceCameraPos - i.wp); half fres = 0.025 + 0.5 * pow(1 - saturate(vdir.y), 4);
                    col = col * (1 - 0.35 * _Wet) + _WetSky.rgb * (fres * 0.8 * _Wet + RippleK(l, max(fw.x, fw.y)) * _RainAmt * 0.9 * (1 - smoothstep(1.2, 2.2, d)));
                }
                col += em * glowK;
                float fg = saturate((d - _FogNear) / (_FogFar - _FogNear)); fg = fg * fg * (3 - 2 * fg);
                col = lerp(col, _Fog.rgb, fg);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
