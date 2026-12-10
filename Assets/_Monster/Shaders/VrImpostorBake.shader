// 12-10 VR 远景楼烘焙用（只在编辑器里用，见 Editor/VrImpostorBake.cs）：把真实楼模块正交拍成立面贴图。
//  _Mode 0：底色（贴图 × 朝向明暗：正对镜头的面最亮、侧着的面暗一点、朝下的面再暗 —— 远景楼是平面盒子，靠这个留住阳台、窗洞的进深感）
//  _Mode 1：自发光 RGB（÷5 存，运行时 ×5）+ α = 窗户编号（0 = 不是窗户 / 不发光；窗户 0.2～0.9 八档，运行时按楼、按层哈希决定亮不亮）
Shader "Hidden/Monster/ImpostorBake"
{
    Properties
    {
        _BaseMap ("底色", 2D) = "white" {}
        _EmissionMap ("自发光", 2D) = "black" {}
        _EmisScale ("自发光倍数", Color) = (1,1,1,1)
        _Tint ("颜色", Color) = (1,1,1,1)
    }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite On ZTest LEqual
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4x4 _MVP; float4 _ViewOS; float _Mode, _WinMode; float4 _EmisScale, _Tint;
            sampler2D _BaseMap, _EmissionMap;
            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; float2 lit : TEXCOORD1; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 lit : TEXCOORD1; float3 n : TEXCOORD2; };
            V vert(A v) { V o; o.pos = mul(_MVP, float4(v.pos.xyz, 1)); o.uv = v.uv; o.lit = v.lit; o.n = v.n; return o; }
            float4 frag(V i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.n) * (front ? 1 : -1);
                if (_Mode < 0.5)
                {
                    float3 c = tex2D(_BaseMap, i.uv).rgb * _Tint.rgb;
                    float facing = saturate(dot(n, -_ViewOS.xyz));
                    float shade = lerp(0.6, 1.0, facing);
                    shade *= lerp(1.0, 0.72, saturate(-n.y * 1.5));
                    if (_ViewOS.y < -0.5) shade = lerp(0.75, 1.0, saturate(n.y));   // 顶视图：朝上的面亮、立着的面暗
                    return float4(c * shade, 1);
                }
                float3 e = tex2D(_EmissionMap, i.uv).rgb * _EmisScale.rgb;
                float glow = max(e.r, max(e.g, e.b));
                float id = (_WinMode > 0.5 && i.lit.x < 1.5 && glow > 0.03) ? 0.2 + 0.1 * floor(frac(i.lit.x * 13.71 + 0.137) * 8) : 0;   // 8 档、间隔 0.1：贴图压缩的误差不会让同一扇窗编号变
                return float4(e, id);
            }
            ENDHLSL
        }
    }
}
